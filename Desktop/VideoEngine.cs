#nullable enable
using System.Runtime.InteropServices;
using System.Threading;
using static Zephyr.NtgCallsNative;
namespace Zephyr;

internal sealed partial class CallEngine {
    [StructLayout(LayoutKind.Sequential)]
    struct VideoSource {
        public int Source;
        public short Width,Height;
        public byte Fps;
        public IntPtr Input;
        public byte KeepOpen;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Devices {
        public IntPtr Mics;public nuint MicCount;
        public IntPtr Speakers;public nuint SpeakerCount;
        public IntPtr Cameras;public nuint CameraCount;
        public IntPtr Screens;public nuint ScreenCount;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct NativeFrame {
        public long Ssrc;
        public IntPtr Data;
        public nuint Length;
        public long Time;
        public int Rotation;
        public ushort Width,Height;
    }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate void FrameCallback(IntPtr instance,long peer,StreamMode mode,int device,IntPtr frames,nuint count,IntPtr user);
    [DllImport("ntgcalls.dll",CallingConvention=CallingConvention.Cdecl)]
    static extern int ntg_get_media_devices(out Devices devices);
    [DllImport("ntgcalls.dll",CallingConvention=CallingConvention.Cdecl)]
    static extern void ntg_media_devices_free(ref Devices devices);
    [DllImport("ntgcalls.dll",CallingConvention=CallingConvention.Cdecl)]
    static extern int ntg_on_frames_callback(Instance instance,FrameCallback callback,IntPtr user);
    bool videoCall,camera;
    string? cameraId;
    FrameCallback? callback;
    int writing;
    long nextFrame;
    internal event Action<int,int,int,byte[]>? Video;
    static string FirstCamera(){
        Check(ntg_get_media_devices(out var devices),"поиск камеры");
        try{
            if(devices.CameraCount>0&&devices.Cameras!=IntPtr.Zero&&
               Marshal.PtrToStringUTF8(Marshal.ReadIntPtr(devices.Cameras,IntPtr.Size)) is {Length:>0} metadata)return metadata;
            throw new IOException("Нет доступной камеры");
        }finally{ntg_media_devices_free(ref devices);}
    }
    internal void SetCamera(bool enable){
        lock(_gate){
            if(_instance==null||!videoCall||enable==camera)return;
            camera=enable;
            SetDevice(StreamMode.Capture,_muted?null:DefaultMicrophone);
        }
    }
    void RegisterVideo(){
        callback=ReceiveVideo;
        Check(ntg_on_frames_callback(_instance!,callback,IntPtr.Zero),"видеопоток");
    }
    void ReceiveVideo(IntPtr instance,long peer,StreamMode mode,int device,IntPtr frames,nuint count,IntPtr user){
        if(peer!=_peerId||mode!=StreamMode.Playback||device!=2||count==0||frames==IntPtr.Zero||
            Environment.TickCount64<nextFrame||Interlocked.Exchange(ref writing,1)!=0)return;
        try{
            var f=Marshal.PtrToStructure<NativeFrame>(frames);
            int size=VideoFrame.Size(f.Width,f.Height);
            if(size==0||f.Length!=(nuint)size||f.Data==IntPtr.Zero){Volatile.Write(ref writing,0);return;}
            var bytes=new byte[size];Marshal.Copy(f.Data,bytes,0,size);
            nextFrame=Environment.TickCount64+50;
            _=Task.Run(()=>{
                try{Video?.Invoke(f.Width,f.Height,f.Rotation,bytes);}
                catch(Exception e)when(e is IOException or ObjectDisposedException){}
                finally{Volatile.Write(ref writing,0);}
            });
        }catch(Exception){Volatile.Write(ref writing,0);}
    }
    static IntPtr NativeStruct<T>(T value) where T:struct{
        var pointer=Marshal.AllocCoTaskMem(Marshal.SizeOf<T>());
        Marshal.StructureToPtr(value,pointer,false);return pointer;
    }
    void SetDevice(StreamMode mode,string? metadata){
        using var args=new NativeArguments();
        var media=new MediaDescription();
        bool playback=mode==StreamMode.Playback;
        try{
            if(metadata!=null)media.Microphone=NativeStruct(new AudioDescription{
                Source=DeviceSource,SampleRate=48000,ChannelCount=1,Input=args.Utf8(metadata),KeepOpen=1});
            if(videoCall&&(playback||camera)){
                media.Camera=NativeStruct(new VideoSource{
                    Source=playback?6:DeviceSource,Width=(short)(playback?0:640),Height=(short)(playback?0:480),
                    Fps=(byte)(playback?0:24),Input=args.Utf8(playback?"":cameraId??=FirstCamera()),KeepOpen=1});
            }
            Check(SetStreamSources(_instance!,_peerId,mode,media),"устройства звонка");
        }finally{Marshal.FreeCoTaskMem(media.Microphone);Marshal.FreeCoTaskMem(media.Camera);}
    }
    static void CheckVideo(Instance instance,long peer){
        FrameCallback cb=(_,_,_,_,_,_,_)=>{};
        Check(ntg_on_frames_callback(instance,cb,IntPtr.Zero),"тест видео");
        using var args=new NativeArguments();
        var source=NativeStruct(new VideoSource{Source=6,Input=args.Utf8("")});
        try{Check(SetStreamSources(instance,peer,StreamMode.Playback,new MediaDescription{Camera=source}),"приём тестового видео");}
        finally{Marshal.FreeCoTaskMem(source);GC.KeepAlive(cb);}
    }
}

internal static class VideoFrame {
    internal static int Size(int w,int h)=>w is >0 and <=4096&&h is >0 and <=4096&&w*h<=4096*2160?w*h+2*((w+1)/2)*((h+1)/2):0;
    internal static BitmapSource Decode(int w,int h,int rotation,byte[] bytes){
        if(Size(w,h)==0||bytes.Length!=Size(w,h))throw new InvalidDataException("Invalid I420 frame");
        int stride=(w+1)/2,u=w*h,v=u+stride*((h+1)/2);
        var pixels=new byte[w*h*4];
        static byte Channel(int n)=>(byte)Math.Clamp((n+128)>>8,0,255);
        for(int y=0;y<h;y++)for(int x=0;x<w;x++){
            int i=y*w+x,j=y/2*stride+x/2;
            int l=298*(bytes[i]-16),b=bytes[u+j]-128,r=bytes[v+j]-128;
            pixels[4*i]=Channel(l+516*b);
            pixels[4*i+1]=Channel(l-100*b-208*r);
            pixels[4*i+2]=Channel(l+409*r);
        }
        BitmapSource bitmap=BitmapSource.Create(w,h,96,96,PixelFormats.Bgr32,null,pixels,w*4);
        if(rotation is >=1 and <=3)bitmap=new TransformedBitmap(bitmap,new RotateTransform(rotation*90));
        bitmap.Freeze();return bitmap;
    }
}
