using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Zephyr;

public partial class App : Application {
    protected override void OnStartup(StartupEventArgs e){
        base.OnStartup(e);
        if(e.Args.FirstOrDefault()=="--call-audio"){
            ShutdownMode=ShutdownMode.OnExplicitShutdown;
            Shutdown(AudioWorker.Run(e.Args));
            return;
        }
        StartupUri=new Uri("Main.xaml",UriKind.Relative);
    }
}

// One process per connected call. WebRTC in NTgCalls 3.0.2 can block during
// Windows DLL detach, even after the audio stream and instance have closed.
internal sealed class AudioWorker : IDisposable {
    static readonly UTF8Encoding Utf8=new(false,true);
    readonly AnonymousPipeServerStream commands=new(PipeDirection.Out,HandleInheritability.Inheritable);
    readonly AnonymousPipeServerStream eventsOut=new(PipeDirection.In,HandleInheritability.Inheritable);
    readonly TaskCompletionSource<bool> stopped=new(TaskCreationOptions.RunContinuationsAsynchronously);
    Process child;
    StreamWriter writer;
    int id;
    volatile bool disposed;
    internal event Action<int,byte[]> SignalingData;
    internal event Action<int,CallMediaState> StateChanged;

    void Launch(){
        var info=new ProcessStartInfo(Environment.ProcessPath){UseShellExecute=false,CreateNoWindow=true};
        info.ArgumentList.Add("--call-audio");
        info.ArgumentList.Add(commands.GetClientHandleAsString());
        info.ArgumentList.Add(eventsOut.GetClientHandleAsString());
        child=Process.Start(info)??throw new IOException("Не удалось запустить звук");
        commands.DisposeLocalCopyOfClientHandle();
        eventsOut.DisposeLocalCopyOfClientHandle();
        writer=new StreamWriter(commands,Utf8){AutoFlush=true};
        _=Task.Run(Pump);
    }
    void Send(object command){
        if(disposed)return;
        // Only the private pipe carries the key and the signaling packets.
        writer.WriteLineAsync(JsonSerializer.Serialize(command)).WaitAsync(TimeSpan.FromSeconds(4)).GetAwaiter().GetResult();
    }
    internal void Start(JsonNode call,bool muted){
        id=(int)call.N("id");
        Launch();Send(new{op="start",call,muted});
    }
    internal void ReceiveSignaling(byte[] data)=>Send(new{op="signal",data});
    internal void SetMuted(bool muted)=>Send(new{op="mute",muted});
    async Task Pump(){
        bool clean=false;
        try{
            using var input=new StreamReader(eventsOut,Utf8);
            while(await input.ReadLineAsync() is string line){
                var data=JsonNode.Parse(line);
                if(data.B("stopped")){clean=true;break;}
                if(data.S("signal")!="")SignalingData?.Invoke(id,Convert.FromBase64String(data.S("signal")));
                if(Enum.TryParse<CallMediaState>(data.S("state"),out var state))StateChanged?.Invoke(id,state);
            }
        }catch(Exception){clean=false;}
        finally{
            stopped.TrySetResult(clean);
            if(!disposed)StateChanged?.Invoke(id,CallMediaState.Failed);
        }
    }
    public void Dispose(){
        if(disposed)return;
        disposed=true;
        if(child!=null){
            try{
                if(!stopped.Task.IsCompleted&&writer!=null){
                    try{writer.WriteLineAsync("{\"op\":\"stop\"}").Wait(300);}catch{}
                    stopped.Task.Wait(1700);
                }
                // Only reap our dedicated worker after the normal close attempt.
                if(!child.WaitForExit(350)){child.Kill();child.WaitForExit(800);}
            }catch(InvalidOperationException){}finally{child.Dispose();}
        }
        commands.Dispose();eventsOut.Dispose();
    }
    internal static void CheckSessions(){
        using var worker=new AudioWorker();
        worker.Launch();
        worker.Send(new{op="check"});
        if(!worker.stopped.Task.WaitAsync(TimeSpan.FromSeconds(12)).GetAwaiter().GetResult())
            throw new InvalidDataException("NTgCalls offline session check failed");
    }

    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe,out uint processId);

    internal static int Run(string[] args){
        try{
            if(args.Length!=3)return 2;
            using var input=new AnonymousPipeClientStream(PipeDirection.In,args[1]);
            using var output=new AnonymousPipeClientStream(PipeDirection.Out,args[2]);
            if(!GetNamedPipeServerProcessId(input.SafePipeHandle,out uint pid)||
               !GetNamedPipeServerProcessId(output.SafePipeHandle,out uint other)||pid!=other||pid==Environment.ProcessId)return 3;
            using var parent=Process.GetProcessById(checked((int)pid));
            if(!string.Equals(parent.MainModule?.FileName,Environment.ProcessPath,StringComparison.OrdinalIgnoreCase))return 4;
            parent.Exited+=(_,_)=>Process.GetCurrentProcess().Kill();
            parent.EnableRaisingEvents=true;
            using var reader=new StreamReader(input,Utf8);
            using var sink=new StreamWriter(output,Utf8){AutoFlush=true};
            void Notify(object data){lock(sink)sink.WriteLine(JsonSerializer.Serialize(data));}
            using(var engine=new CallEngine()){
                engine.SignalingData+=(_,signal)=>Notify(new{signal});
                engine.StateChanged+=(_,state)=>Notify(new{state=state.ToString()});
                while(reader.ReadLine() is string line){
                    var data=JsonNode.Parse(line);
                    var command=data.S("op");
                    if(command=="stop")break;
                    if(command=="check"){CallEngine.SelfTest();break;}
                    switch(command){
                        case "start":engine.Start(data["call"],data.B("muted"));break;
                        case "signal":engine.ReceiveSignaling(Convert.FromBase64String(data.S("data")));break;
                        case "mute":engine.SetMuted(data.B("muted"));break;
                        default:return 5;
                    }
                }
            }
            Notify(new{stopped=true});
            return 0;
        }catch{return 1;}
    }
}
