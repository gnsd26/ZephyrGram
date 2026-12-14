#nullable enable

using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Zephyr;

internal static class NtgCallsNative
{
    private const string Library = "ntgcalls.dll";
    private const CallingConvention Convention = CallingConvention.Cdecl;

    internal sealed class Instance : SafeHandleZeroOrMinusOneIsInvalid
    {
        private Instance() : base(ownsHandle: true) { }

        protected override bool ReleaseHandle()
        {
            DestroyInstance(handle);
            return true;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Protocol
    {
        internal int MinLayer;
        internal int MaxLayer;
        internal byte UdpP2p;
        internal byte UdpReflector;
        internal IntPtr Versions;
        internal nuint VersionCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct RtcServer
    {
        internal ulong Id;
        internal IntPtr Ipv4;
        internal IntPtr Ipv6;
        internal ushort Port;
        internal IntPtr Username;
        internal IntPtr Password;
        internal byte Turn;
        internal byte Stun;
        internal byte Tcp;
        internal IntPtr PeerTag;
        internal nuint PeerTagLength;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct AudioDescription
    {
        internal int Source;
        internal uint SampleRate;
        internal byte ChannelCount;
        internal IntPtr Input;
        internal byte KeepOpen;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct MediaDescription
    {
        internal IntPtr Microphone;
        internal IntPtr Speaker;
        internal IntPtr Camera;
        internal IntPtr Screen;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct ConnectionInfo
    {
        internal ConnectionState State;
        internal int Kind;
    }

    internal enum ConnectionState { Connecting, Connected, Failed, Timeout, Closed }
    internal enum StreamMode { Capture, Playback }
    internal enum CallType { Group, Outgoing, Incoming, P2p, Conference }
    internal const int DeviceSource = 4;
    internal const int ConnectionNotFound = -201;

    [UnmanagedFunctionPointer(Convention)]
    internal delegate void SignalingCallback(IntPtr instance, long call, IntPtr data, nuint length, IntPtr userData);

    [UnmanagedFunctionPointer(Convention)]
    internal delegate void ConnectionCallback(IntPtr instance, long call, ConnectionInfo info, IntPtr userData);

    [DllImport(Library, EntryPoint = "ntg_get_version", CallingConvention = Convention, ExactSpelling = true)]
    internal static extern IntPtr GetVersion();

    [DllImport(Library, EntryPoint = "ntg_last_error", CallingConvention = Convention, ExactSpelling = true)]
    private static extern IntPtr LastError();

    [DllImport(Library, EntryPoint = "ntg_get_protocol", CallingConvention = Convention, ExactSpelling = true)]
    internal static extern int GetProtocol(out Protocol protocol);

    [DllImport(Library, EntryPoint = "ntg_protocol_free", CallingConvention = Convention, ExactSpelling = true)]
    internal static extern void FreeProtocol(ref Protocol protocol);

    [DllImport(Library, EntryPoint = "ntg_instance_create", CallingConvention = Convention, ExactSpelling = true)]
    internal static extern Instance CreateInstance();

    [DllImport(Library, EntryPoint = "ntg_instance_destroy", CallingConvention = Convention, ExactSpelling = true)]
    private static extern void DestroyInstance(IntPtr instance);

    [DllImport(Library, EntryPoint = "ntg_create_p2p_call", CallingConvention = Convention, ExactSpelling = true)]
    internal static extern int CreateCall(Instance instance, long call);

    [DllImport(Library, EntryPoint = "ntg_get_call_type", CallingConvention = Convention, ExactSpelling = true)]
    internal static extern int GetCallType(Instance instance, long call, out CallType type);

    [DllImport(Library, EntryPoint = "ntg_skip_exchange", CallingConvention = Convention, ExactSpelling = true)]
    internal static extern int UseTdlibKey(Instance instance, long call, [In] byte[] key, nuint length,
        [MarshalAs(UnmanagedType.I1)] bool outgoing);

    [DllImport(Library, EntryPoint = "ntg_connect_p2p", CallingConvention = Convention, ExactSpelling = true)]
    internal static extern int Connect(Instance instance, long call, [In] RtcServer[] servers, nuint serverCount,
        [In] IntPtr[] versions, nuint versionCount, [MarshalAs(UnmanagedType.I1)] bool allowP2p,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string? customParameters);

    [DllImport(Library, EntryPoint = "ntg_set_stream_sources", CallingConvention = Convention, ExactSpelling = true)]
    internal static extern int SetStreamSources(Instance instance, long call, StreamMode mode, MediaDescription media);

    [DllImport(Library, EntryPoint = "ntg_send_signaling_data", CallingConvention = Convention, ExactSpelling = true)]
    internal static extern int ReceiveSignaling(Instance instance, long call, [In] byte[] data, nuint length);

    [DllImport(Library, EntryPoint = "ntg_mute", CallingConvention = Convention, ExactSpelling = true)]
    internal static extern int Mute(Instance instance, long call, out byte changed);

    [DllImport(Library, EntryPoint = "ntg_unmute", CallingConvention = Convention, ExactSpelling = true)]
    internal static extern int Unmute(Instance instance, long call, out byte changed);

    [DllImport(Library, EntryPoint = "ntg_on_signaling_data_callback", CallingConvention = Convention, ExactSpelling = true)]
    internal static extern int OnSignaling(Instance instance, SignalingCallback callback, IntPtr userData);

    [DllImport(Library, EntryPoint = "ntg_on_connection_change_callback", CallingConvention = Convention, ExactSpelling = true)]
    internal static extern int OnConnectionChanged(Instance instance, ConnectionCallback callback, IntPtr userData);

    internal static void Check(int result, string operation)
    {
        if (result == 0)
            return;

        string? detail = Marshal.PtrToStringUTF8(LastError());
        throw new InvalidOperationException(string.IsNullOrEmpty(detail) ?
            $"NTgCalls: {operation} ({result})." : $"NTgCalls: {operation} ({result}). {detail}");
    }
}
