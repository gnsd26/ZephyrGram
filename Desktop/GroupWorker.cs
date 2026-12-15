using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;
namespace Zephyr;
internal sealed class GroupWorker : IDisposable {
    readonly AnonymousPipeServerStream commands=new(PipeDirection.Out,HandleInheritability.Inheritable), eventsPipe=new(PipeDirection.In,HandleInheritability.Inheritable);
    readonly TaskCompletionSource<JsonNode> started=new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly TaskCompletionSource<bool> stopped=new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly System.Threading.Channels.Channel<string> queue=System.Threading.Channels.Channel.CreateBounded<string>(128); Process child; StreamWriter writer; volatile bool disposed;
    internal event Action<JsonNode> Event;
    internal async Task<JsonNode> Start(long id){
        var info=new ProcessStartInfo(Environment.ProcessPath){UseShellExecute=false,CreateNoWindow=true};
        info.ArgumentList.Add("--group-audio-worker");info.ArgumentList.Add(commands.GetClientHandleAsString());info.ArgumentList.Add(eventsPipe.GetClientHandleAsString());
        child=Process.Start(info)??throw new IOException("Не удалось запустить звук");commands.DisposeLocalCopyOfClientHandle();eventsPipe.DisposeLocalCopyOfClientHandle();
        writer=new StreamWriter(commands,new UTF8Encoding(false,true)){AutoFlush=true};_=Task.Run(Pump);_=Task.Run(WriteCommands);Send(new{op="start",id});
        return await started.Task.WaitAsync(TimeSpan.FromSeconds(15));
    }
    internal void Send(object message){
        if(disposed||!queue.Writer.TryWrite(JsonSerializer.Serialize(message))){
            if(!disposed)Event?.Invoke(Obj("failure",new{error="Очередь аудиосеанса заполнена"}));
            throw new IOException("Недоступен звуковой процесс");
        }
    }
    async Task WriteCommands(){
        try{
            await foreach(var line in queue.Reader.ReadAllAsync())
                await writer.WriteLineAsync(line).WaitAsync(TimeSpan.FromSeconds(4));
        }catch(Exception){if(!disposed)Event?.Invoke(Obj("failure",new{error="Нет связи с аудиопроцессом"}));}
    }
    async Task Pump(){try{using var reader=new StreamReader(eventsPipe,new UTF8Encoding(false,true));while(await reader.ReadLineAsync() is string line){var n=JsonNode.Parse(line);if(n.B("started"))started.TrySetResult(n);else if(n.B("stopped")){stopped.TrySetResult(true);return;}else Event?.Invoke(n);}}catch(Exception ex){started.TrySetException(ex);}finally{started.TrySetException(new IOException("Аудиопроцесс завершился"));stopped.TrySetResult(false);if(!disposed)Event?.Invoke(new JsonObject{["error"]="Аудиопроцесс завершился"});}}
    public void Dispose(){
        if(disposed)return;
        disposed=true;
        queue.Writer.TryWrite("{\"op\":\"stop\"}");queue.Writer.TryComplete();
        try{
            stopped.Task.Wait(1200);
            if(child!=null&&!child.WaitForExit(350)){child.Kill();child.WaitForExit(800);}
        }catch(Exception e)when(e is InvalidOperationException or System.ComponentModel.Win32Exception){}
        finally{child?.Dispose();commands.Dispose();eventsPipe.Dispose();}
    }
    [DllImport("kernel32.dll",SetLastError=true)] static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe,out uint id);
    internal static int Run(string[] args){try{
        if(args.Length!=3)return 2;using var input=new AnonymousPipeClientStream(PipeDirection.In,args[1]);using var output=new AnonymousPipeClientStream(PipeDirection.Out,args[2]);
        if(!GetNamedPipeServerProcessId(input.SafePipeHandle,out uint pid)||!GetNamedPipeServerProcessId(output.SafePipeHandle,out uint other)||pid!=other||pid==Environment.ProcessId)return 3;
        using var parent=Process.GetProcessById(checked((int)pid));if(!string.Equals(parent.MainModule?.FileName,Environment.ProcessPath,StringComparison.OrdinalIgnoreCase))return 4;
        parent.Exited+=(_,_)=>Process.GetCurrentProcess().Kill();parent.EnableRaisingEvents=true;
        using var reader=new StreamReader(input,new UTF8Encoding(false,true));using var sink=new StreamWriter(output,new UTF8Encoding(false,true)){AutoFlush=true};
        void Notify(object data){lock(sink)sink.WriteLine(JsonSerializer.Serialize(data));}
        GroupAudioEngine engine=null;try{while(reader.ReadLine() is string line){var n=JsonNode.Parse(line);switch(n.S("op")){
            case "start":engine=new GroupAudioEngine(n.N("id"));engine.SourcesRequested+=ids=>Notify(new{sources=ids});engine.StateChanged+=state=>Notify(new{state=state.ToString()});Notify(new{started=true,parameters=engine.JoinParameters()});break;
            case "connect":engine.Connect(n.S("payload"));break;
            case "mute":engine.SetMuted(n.B("muted"));break;
            case "mappings":var map=n.A("mappings").Select(x=>new GroupAudioEngine.Mapping{UserId=x.N("userId"),Ssrc=(int)x.N("ssrc")}).ToArray();engine.SetMappings(map);break;
            case "stop":return 0;
            default:return 5;
        }}}finally{engine?.Dispose();Notify(new{stopped=true});}
        return 0;
    }catch{return 1;}}
}
