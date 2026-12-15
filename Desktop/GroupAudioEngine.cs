#nullable enable
using System.Runtime.InteropServices;
using static Zephyr.NtgCallsNative;

namespace Zephyr;

// Experimental regular video-chat audio transport. Keep native callbacks alive until Dispose.
internal sealed class GroupAudioEngine : IDisposable
{
    const string Library = "ntgcalls.dll";
    const CallingConvention Cdecl = CallingConvention.Cdecl;
    [StructLayout(LayoutKind.Sequential)] internal struct Mapping { public long UserId; public int Ssrc; }
    [StructLayout(LayoutKind.Sequential)] struct Request { public IntPtr Sources; public nuint Length; }
    [UnmanagedFunctionPointer(Cdecl)] delegate void RequestCallback(IntPtr instance, long id, Request request, IntPtr context);
    [DllImport(Library, EntryPoint="ntg_create_call", CallingConvention=Cdecl)] static extern int Create(Instance instance, long id, out IntPtr payload);
    [DllImport(Library, EntryPoint="ntg_string_free", CallingConvention=Cdecl)] static extern void FreeString(IntPtr value);
    [DllImport(Library, EntryPoint="ntg_connect", CallingConvention=Cdecl)] static extern int ConnectNative(Instance instance, long id, [MarshalAs(UnmanagedType.LPUTF8Str)] string payload, [MarshalAs(UnmanagedType.I1)] bool presentation);
    [DllImport(Library, EntryPoint="ntg_update_audio_ssrc_mappings", CallingConvention=Cdecl)] static extern int UpdateMappings(Instance instance, long id, [In] Mapping[] mappings, nuint count);
    [DllImport(Library, EntryPoint="ntg_on_request_participants_callback", CallingConvention=Cdecl)] static extern int OnParticipants(Instance instance, RequestCallback callback, IntPtr context);
    readonly Instance instance;
    readonly long id;
    readonly RequestCallback requestCallback;
    readonly ConnectionCallback connectionCallback;
    bool disposed, muted = true;
    public string JoinPayload { get; }
    public int AudioSourceId { get; }
    public event Action<int[]>? SourcesRequested;
    public event Action<CallMediaState>? StateChanged;

    public GroupAudioEngine(long id)
    {
        if (id == 0) throw new ArgumentOutOfRangeException(nameof(id));
        this.id = id;
        requestCallback = RequestSources;
        connectionCallback = ConnectionChanged;
        instance = CreateInstance();
        if (instance.IsInvalid) throw new InvalidOperationException("NTgCalls instance unavailable");
        try {
            Check(OnParticipants(instance, requestCallback, IntPtr.Zero), "регистрация источников");
            Check(OnConnectionChanged(instance, connectionCallback, IntPtr.Zero), "регистрация соединения");
            Check(Create(instance, id, out var ptr), "создание группового звонка");
            try { JoinPayload = Marshal.PtrToStringUTF8(ptr) ?? throw new InvalidDataException("Пустой payload"); }
            finally { if (ptr != IntPtr.Zero) FreeString(ptr); }
            var json = JsonNode.Parse(JoinPayload) ?? throw new InvalidDataException("Неверный payload");
            AudioSourceId = unchecked((int)json.N("ssrc"));
            if (AudioSourceId == 0) throw new InvalidDataException("Нулевой SSRC");
            Check(Mute(instance, id, out _), "отключение микрофона");
        } catch { instance.Dispose(); throw; }
    }
    public JsonObject JoinParameters() => new() { ["@type"]="groupCallJoinParameters", ["audio_source_id"]=AudioSourceId, ["payload"]=JoinPayload, ["is_muted"]=muted, ["is_my_video_enabled"]=false };
    public void Connect(string response) { ObjectDisposedException.ThrowIf(disposed, this); Device(StreamMode.Playback,true); Check(ConnectNative(instance,id,response,false), "подключение группового звонка"); }
    public void SetMappings(Mapping[] mappings) { ObjectDisposedException.ThrowIf(disposed, this); Check(UpdateMappings(instance,id,mappings,(nuint)mappings.Length), "сопоставление источников"); }
    public void SetMuted(bool value) {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (muted == value) return;
        if (value) { Check(Mute(instance,id,out _), "отключение микрофона"); Device(StreamMode.Capture,false); }
        else { Device(StreamMode.Capture,true); Check(Unmute(instance,id,out _), "включение микрофона"); }
        muted=value;
    }
    void Device(StreamMode mode, bool enabled) {
        var media = new MediaDescription(); IntPtr input=IntPtr.Zero, audio=IntPtr.Zero;
        try {
            if (enabled) {
                input=Marshal.StringToCoTaskMemUTF8(mode==StreamMode.Capture ? "{\"is_microphone\":true,\"index\":0,\"uid\":\"\",\"automatic_restart\":true}" : "{\"is_microphone\":false,\"index\":0,\"uid\":\"\",\"automatic_restart\":true}");
                audio=Marshal.AllocCoTaskMem(Marshal.SizeOf<AudioDescription>());
                Marshal.StructureToPtr(new AudioDescription { Source=DeviceSource, SampleRate=48000, ChannelCount=1, Input=input },audio,false);
                media.Microphone=audio;
            }
            Check(SetStreamSources(instance,id,mode,media),"настройка аудиоустройства");
        } finally { Marshal.FreeCoTaskMem(audio); Marshal.FreeCoTaskMem(input); }
    }
    void RequestSources(IntPtr _, long call, Request req, IntPtr context) {
        try { if (call != id || req.Length > 4096 || req.Sources == IntPtr.Zero) return; var ids=new int[(int)req.Length]; Marshal.Copy(req.Sources,ids,0,ids.Length); SourcesRequested?.Invoke(ids); } catch { }
    }
    void ConnectionChanged(IntPtr _, long call, ConnectionInfo info, IntPtr context) {
        try { if(call!=id)return; StateChanged?.Invoke(info.State switch { ConnectionState.Connected=>CallMediaState.Connected, ConnectionState.Failed or ConnectionState.Timeout=>CallMediaState.Failed, ConnectionState.Closed=>CallMediaState.Closed, _=>CallMediaState.Connecting }); } catch { }
    }
    public void Dispose() { if(disposed)return; disposed=true; instance.Dispose(); GC.KeepAlive(requestCallback); GC.KeepAlive(connectionCallback); }
}
