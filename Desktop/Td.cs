global using System;
global using System.IO;
global using System.Collections.Generic;
global using System.Linq;
global using System.Text.Json;
global using System.Text.Json.Nodes;
global using System.Threading.Tasks;
global using System.Windows;
global using System.Windows.Controls;
global using System.Windows.Input;
global using System.Windows.Media;
global using System.Windows.Media.Imaging;
global using System.Windows.Threading;
global using static Zephyr.Json;
using System.Runtime.InteropServices;
using System.Threading;
using System.Security.Cryptography;

namespace Zephyr;
static class Json {
    public static string S(this JsonNode n,string k)=>n?[k]?.ToString()??"";
    public static long N(this JsonNode n,string k)=>long.TryParse(n.S(k),out var v)?v:0;
    public static bool B(this JsonNode n,string k)=>n?[k]?.GetValue<bool>()==true;
    public static string Kind(this JsonNode n)=>n.S("@type");
    public static JsonArray A(this JsonNode n,string k)=>n?[k] as JsonArray??new();
    public static JsonObject Obj(string type,object fields=null){
        var o=fields==null?new JsonObject():JsonSerializer.SerializeToNode(fields).AsObject();
        o["@type"]=type;
        return o;
    }
    public static Visibility ShowIf(bool condition)=>condition?Visibility.Visible:Visibility.Collapsed;
    public static ImageSource Picture(byte[] bytes,int width=0){
        using var s=new MemoryStream(bytes);
        var b=new BitmapImage();
        b.BeginInit();b.CacheOption=BitmapCacheOption.OnLoad;b.DecodePixelWidth=width;b.StreamSource=s;b.EndInit();b.Freeze();return b;
    }
}
sealed record Config(int Id,string Hash,byte[] Key){
    public static string Root=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ZephyrGram","Desktop");
    static string FileName=>Path.Combine(Root,"profile.bin");
    public static Config Load(){
        if(!File.Exists(FileName))return null;
        return JsonSerializer.Deserialize<Config>(ProtectedData.Unprotect(File.ReadAllBytes(FileName),null,DataProtectionScope.CurrentUser));
    }
    public void Save(){
        Directory.CreateDirectory(Root);
        File.WriteAllBytes(FileName+".tmp",ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(this),null,DataProtectionScope.CurrentUser));
        File.Move(FileName+".tmp",FileName,true);
    }
}
sealed class Td {
    [DllImport("tdjson",CallingConvention=CallingConvention.Cdecl)] static extern int td_create_client_id();
    [DllImport("tdjson",CallingConvention=CallingConvention.Cdecl)] static extern void td_send(int id,[MarshalAs(UnmanagedType.LPUTF8Str)]string request);
    [DllImport("tdjson",CallingConvention=CallingConvention.Cdecl)] static extern IntPtr td_receive(double timeout);
    [DllImport("tdjson",CallingConvention=CallingConvention.Cdecl)] static extern IntPtr td_execute([MarshalAs(UnmanagedType.LPUTF8Str)]string request);
    int id,seq;
    volatile bool closed;
    readonly Dictionary<long,TaskCompletionSource<JsonNode>> pending=new();
    readonly Dispatcher ui=Dispatcher.CurrentDispatcher;
    public event Action<JsonNode> Update;
    public readonly TaskCompletionSource Done=new(TaskCreationOptions.RunContinuationsAsynchronously);
    public void Start(){
        td_execute(Obj("setLogVerbosityLevel",new {new_verbosity_level=0}).ToJsonString());
        id=td_create_client_id();
        new Thread(Receive){IsBackground=true,Name="TDLib"}.Start();
        Fire("getOption",new { name="version" });
    }
    public void Fire(string type,object fields=null){
        if(!closed&&id!=0)td_send(id,Obj(type,fields).ToJsonString());
    }
    public async Task<JsonNode> Ask(string type,object fields=null,int seconds=45){
        if(closed||id==0)throw new IOException("Сеанс завершён");
        var node=Obj(type,fields);
        var n=++seq;node["@extra"]=n;
        var t=pending[n]=new(TaskCreationOptions.RunContinuationsAsynchronously);
        try{
            td_send(id,node.ToJsonString());
            var result=await t.Task.WaitAsync(TimeSpan.FromSeconds(seconds));
            if(result.Kind()=="error")throw new IOException(result.S("message"));
            return result;
        }finally{pending.Remove(n);}
    }
    void Receive(){
        while(!closed){
            var ptr=td_receive(0.5);
            if(ptr==IntPtr.Zero)continue;
            var data=JsonNode.Parse(Marshal.PtrToStringUTF8(ptr));
            if(data.N("@client_id")!=id)continue;
            ui.BeginInvoke(new Action(()=>{
                if(pending.TryGetValue(data.N("@extra"),out var task))task.TrySetResult(data);
                else if(data.Kind().StartsWith("update"))Update?.Invoke(data);
                if(data["authorization_state"].Kind()=="authorizationStateClosed"){
                    closed=true;Done.TrySetResult();
                    foreach(var t in pending.Values)t.TrySetCanceled();
                }
            }));
        }
    }
}
