#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using System.Threading.Tasks;
using static Zephyr.NtgCallsNative;

namespace Zephyr;

internal enum CallMediaState { Connecting, Connected, Failed, Closed, Reconnecting }

internal sealed class CallEngine : IDisposable
{
    private const int EncryptionKeySize = 256;
    private const string DefaultMicrophone = "{\"is_microphone\":true,\"index\":0,\"uid\":\"\",\"automatic_restart\":true}";
    private const string DefaultSpeaker = "{\"is_microphone\":false,\"index\":0,\"uid\":\"\",\"automatic_restart\":true}";

    private readonly object _gate = new();
    private readonly Channel<MediaEvent> _events = Channel.CreateUnbounded<MediaEvent>(new UnboundedChannelOptions { SingleReader = true });
    private readonly SignalingCallback _signalingCallback;
    private readonly ConnectionCallback _connectionCallback;
    private Instance? _instance;
    private long _peerId;
    private bool _disposed;
    private bool _muted;

    public CallEngine()
    {
        _signalingCallback = OnSignalingData;
        _connectionCallback = OnConnectionStateChanged;
    }

    public int CallId { get; private set; }
    public event Action<int, byte[]>? SignalingData;
    public event Action<int, CallMediaState>? StateChanged;

    public static JsonObject GetProtocol()
    {
        Check(NtgCallsNative.GetProtocol(out var protocol), "чтение протокола звонков");
        try
        {
            if (protocol.Versions == IntPtr.Zero || protocol.VersionCount == 0)
                throw new InvalidOperationException("NTgCalls не сообщил поддерживаемые версии протокола.");

            var versions = new JsonArray();
            for (int i = 0; i < checked((int)protocol.VersionCount); i++)
                versions.Add(Marshal.PtrToStringUTF8(Marshal.ReadIntPtr(protocol.Versions, i * IntPtr.Size)));

            return new JsonObject
            {
                ["@type"] = "callProtocol",
                ["min_layer"] = protocol.MinLayer,
                ["max_layer"] = protocol.MaxLayer,
                ["udp_p2p"] = protocol.UdpP2p != 0,
                ["udp_reflector"] = protocol.UdpReflector != 0,
                ["library_versions"] = versions
            };
        }
        finally
        {
            FreeProtocol(ref protocol);
        }
    }

    public static void SelfTest()
    {
        string? version = Marshal.PtrToStringUTF8(GetVersion());
        var protocol = GetProtocol();
        if (version is not ("3.0.2" or "v3.0.2") ||
            (int)protocol["min_layer"]! != 92 || (int)protocol["max_layer"]! != 92 ||
            !(bool)protocol["udp_p2p"]! || !(bool)protocol["udp_reflector"]!)
            throw new InvalidOperationException("NTgCalls вернул неожиданные параметры протокола.");

        var key = RandomNumberGenerator.GetBytes(EncryptionKeySize);
        try
        {
            // CreateCall configures in-memory streams. Connect and physical device setup are omitted.
            using var caller = CreateInstance();
            using var callee = CreateInstance();
            TestSession(caller, key, outgoing: true);
            TestSession(callee, key, outgoing: false);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }

        static void TestSession(Instance instance, byte[] key, bool outgoing)
        {
            const long peer = 1L << 45;
            if (instance.IsInvalid)
                throw new InvalidOperationException("Не удалось запустить NTgCalls.");

            Check(CreateCall(instance, peer), "создание тестовой медиасессии");
            Check(UseTdlibKey(instance, peer, key, (nuint)key.Length, outgoing), "передача тестового ключа");
            Check(GetCallType(instance, peer, out var type), "определение типа тестового звонка");
            if (type != CallType.P2p)
                throw new InvalidOperationException("NTgCalls вернул неожиданный тип тестового звонка.");
            Check(SetStreamSources(instance, peer, StreamMode.Playback, default), "настройка тестового потока");
        }
    }

    public void Start(JsonNode call, bool muted)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (CallId != 0)
                throw new InvalidOperationException("Медиасеанс уже использован для звонка.");

            if (call["state"] is not JsonObject ready || (string?)ready["@type"] != "callStateReady")
                throw new ArgumentException("TDLib ещё не подготовил медиасеанс звонка.", nameof(call));

            int callId = (int)call["id"]!;
            long peerId = (long)call["user_id"]!;
            if (callId <= 0 || peerId <= 0)
                throw new ArgumentException("TDLib передал недопустимый идентификатор звонка.", nameof(call));

            using var arguments = new NativeArguments();
            var servers = ReadServers(ready["servers"]?.AsArray(), arguments);
            var versions = ReadVersions(ready["protocol"]?["library_versions"]?.AsArray(), arguments);
            string? parameters = (string?)ready["custom_parameters"];
            bool allowP2p = (bool)ready["allow_p2p"]!;
            bool outgoing = (bool)call["is_outgoing"]!;
            byte[] key = Convert.FromBase64String((string)ready["encryption_key"]!);

            try
            {
                if (key.Length != EncryptionKeySize)
                    throw new ArgumentException("TDLib передал ключ звонка недопустимого размера.", nameof(call));

                CallId = callId;
                _peerId = peerId;
                _instance = CreateInstance();
                if (_instance.IsInvalid)
                    throw new InvalidOperationException("Не удалось запустить NTgCalls.");

                Check(OnSignaling(_instance, _signalingCallback, IntPtr.Zero), "регистрация сигнализации");
                Check(OnConnectionChanged(_instance, _connectionCallback, IntPtr.Zero), "регистрация состояния звонка");
                Check(CreateCall(_instance, _peerId), "создание медиасеанса");
                Check(UseTdlibKey(_instance, _peerId, key, (nuint)key.Length, outgoing), "передача ключа TDLib");

                // P2P attaches the remote audio track to the Microphone slot in Playback mode.
                SetDevice(StreamMode.Playback, DefaultSpeaker);
                if (!muted)
                    SetDevice(StreamMode.Capture, DefaultMicrophone);

                Check(Connect(_instance, _peerId, servers, (nuint)servers.Length, versions,
                    (nuint)versions.Length, allowP2p, string.IsNullOrWhiteSpace(parameters) ? null : parameters),
                    "подключение голосового звонка");

                if (muted)
                    Check(Mute(_instance, _peerId, out _), "отключение микрофона");
                _muted = muted;
                _ = Task.Run(DispatchEventsAsync);
            }
            catch
            {
                Dispose();
                throw;
            }
            finally
            {
                CryptographicOperations.ZeroMemory(key);
            }
        }
    }

    public void ReceiveSignaling(byte[] data)
    {
        lock (_gate)
        {
            if (_instance is null || data.Length == 0)
                return;

            int result = NtgCallsNative.ReceiveSignaling(_instance, _peerId, data, (nuint)data.Length);
            if (result != ConnectionNotFound)
                Check(result, "приём сигнализации");
        }
    }

    public void SetMuted(bool muted)
    {
        lock (_gate)
        {
            if (_instance is null || _muted == muted)
                return;

            if (muted)
            {
                Check(Mute(_instance, _peerId, out _), "отключение микрофона");
                _muted = true;
                SetDevice(StreamMode.Capture, null);
            }
            else
            {
                SetDevice(StreamMode.Capture, DefaultMicrophone);
                Check(Unmute(_instance, _peerId, out _), "включение микрофона");
                _muted = false;
            }
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
                return;

            _disposed = true;
            _events.Writer.TryComplete();
            _instance?.Dispose();
            _instance = null;
            // Destroy joins native callback threads. Keep both delegates alive until it returns.
            GC.KeepAlive(_signalingCallback);
            GC.KeepAlive(_connectionCallback);
        }
    }

    private void SetDevice(StreamMode mode, string? metadata)
    {
        var media = new MediaDescription();
        if (metadata is null)
        {
            Check(SetStreamSources(_instance!, _peerId, mode, media), "остановка захвата звука");
            return;
        }

        IntPtr input = Marshal.StringToCoTaskMemUTF8(metadata);
        IntPtr native = IntPtr.Zero;
        try
        {
            native = Marshal.AllocCoTaskMem(Marshal.SizeOf<AudioDescription>());
            Marshal.StructureToPtr(new AudioDescription
            {
                Source = DeviceSource,
                SampleRate = 48000,
                ChannelCount = 1,
                Input = input
            }, native, false);
            media.Microphone = native;
            Check(SetStreamSources(_instance!, _peerId, mode, media), "настройка звукового устройства Windows");
        }
        finally
        {
            Marshal.FreeCoTaskMem(native);
            Marshal.FreeCoTaskMem(input);
        }
    }

    private void OnSignalingData(IntPtr instance, long peer, IntPtr data, nuint length, IntPtr userData)
    {
        if (peer != _peerId || data == IntPtr.Zero || length == 0 || length > int.MaxValue)
            return;

        // The native bytes expire when the callback returns.
        var packet = new byte[(int)length];
        Marshal.Copy(data, packet, 0, packet.Length);
        _events.Writer.TryWrite(new MediaEvent(packet, default));
    }

    private void OnConnectionStateChanged(IntPtr instance, long peer, ConnectionInfo info, IntPtr userData)
    {
        if (peer != _peerId || info.Kind != 0)
            return;

        CallMediaState? state = info.State switch
        {
            ConnectionState.Connecting => CallMediaState.Connecting,
            ConnectionState.Connected => CallMediaState.Connected,
            ConnectionState.Failed or ConnectionState.Timeout => CallMediaState.Failed,
            ConnectionState.Closed => CallMediaState.Closed,
            _ => null
        };
        if (state.HasValue)
            _events.Writer.TryWrite(new MediaEvent(null, state.Value));
    }

    private async Task DispatchEventsAsync()
    {
        bool connected = false;
        await foreach (var update in _events.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            lock (_gate)
            {
                if (_disposed)
                    return;
            }

            try
            {
                if (update.Packet is byte[] data)
                {
                    SignalingData?.Invoke(CallId, data);
                }
                else
                {
                    var state = update.State;
                    if (state == CallMediaState.Connected)
                        connected = true;
                    else if (state == CallMediaState.Connecting && connected)
                        state = CallMediaState.Reconnecting;
                    StateChanged?.Invoke(CallId, state);
                }
            }
            catch (Exception ex)
            {
                Trace.TraceError("Ошибка обработчика медиасеанса: {0}", ex.Message);
            }
        }
    }

    private static IntPtr[] ReadVersions(JsonArray? array, NativeArguments arguments)
    {
        if (array is null || array.Count == 0)
            throw new InvalidOperationException("TDLib не сообщил версии протокола собеседника.");

        var versions = new IntPtr[array.Count];
        for (int i = 0; i < versions.Length; i++)
            versions[i] = arguments.Utf8((string)array[i]!);
        return versions;
    }

    private static RtcServer[] ReadServers(JsonArray? array, NativeArguments arguments)
    {
        var servers = new List<RtcServer>();
        if (array is null)
            return servers.ToArray();

        foreach (var server in array)
        {
            if (server?["type"] is not JsonObject type)
                continue;

            string? kind = (string?)type["@type"];
            if (kind is not ("callServerTypeTelegramReflector" or "callServerTypeWebrtc"))
                continue;

            // TDLib serializes int64 as a decimal string. Preserve the signed bits in the C uint64.
            long id = long.Parse(server["id"]!.ToString(), CultureInfo.InvariantCulture);
            var item = new RtcServer
            {
                Id = unchecked((ulong)id),
                Ipv4 = arguments.Utf8((string?)server["ip_address"]),
                Ipv6 = arguments.Utf8((string?)server["ipv6_address"]),
                Port = checked((ushort)(int)server["port"]!)
            };

            if (kind == "callServerTypeTelegramReflector")
            {
                var tag = Convert.FromBase64String((string)type["peer_tag"]!);
                if (tag.Length != 16)
                    throw new InvalidOperationException("TDLib передал недопустимый тег ретранслятора звонка.");
                item.Turn = 1;
                item.Tcp = (bool)type["is_tcp"]! ? (byte)1 : (byte)0;
                item.PeerTag = arguments.Bytes(tag);
                item.PeerTagLength = (nuint)tag.Length;
            }
            else
            {
                item.Username = arguments.Utf8((string?)type["username"]);
                item.Password = arguments.Utf8((string?)type["password"]);
                item.Turn = (bool)type["supports_turn"]! ? (byte)1 : (byte)0;
                item.Stun = (bool)type["supports_stun"]! ? (byte)1 : (byte)0;
            }

            servers.Add(item);
        }
        return servers.ToArray();
    }

    private readonly record struct MediaEvent(byte[]? Packet, CallMediaState State);

    private sealed class NativeArguments : IDisposable
    {
        private readonly List<IntPtr> _allocations = new();

        public IntPtr Utf8(string? value)
        {
            if (value is null)
                return IntPtr.Zero;

            IntPtr pointer = Marshal.StringToCoTaskMemUTF8(value);
            _allocations.Add(pointer);
            return pointer;
        }

        public IntPtr Bytes(byte[] value)
        {
            IntPtr pointer = Marshal.AllocCoTaskMem(value.Length);
            _allocations.Add(pointer);
            Marshal.Copy(value, 0, pointer, value.Length);
            return pointer;
        }

        public void Dispose()
        {
            foreach (IntPtr pointer in _allocations)
                Marshal.FreeCoTaskMem(pointer);
        }
    }
}
