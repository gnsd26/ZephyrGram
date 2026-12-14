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
    public static string Home {get;}=Environment.GetCommandLineArgs().Contains("--self-test")
        ?Path.Combine(Path.GetTempPath(),"ZephyrGram-test-"+Guid.NewGuid().ToString("N"))
        :Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ZephyrGram","Desktop");
    static string Marker=>Path.Combine(Home,"active-profile.txt");
    public static string Root {get;private set;}=Home;
    public static void SelectProfile(){
        if(!File.Exists(Marker)){Root=Home;return;}
        var id=File.ReadAllText(Marker).Trim();
        if(!Guid.TryParseExact(id,"N",out var guid))throw new InvalidDataException("Неверный указатель профиля.");
        var path=Path.Combine(Home,"profile-"+guid.ToString("N"));
        if(!Directory.Exists(path)||(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
            throw new InvalidDataException("Папка выбранного профиля недоступна.");
        Root=path;
    }
    public static bool HasDatabase(){
        var path=Path.Combine(Root,"db");
        try{return Directory.EnumerateFileSystemEntries(path).Any();}
        catch(DirectoryNotFoundException){return false;}
        catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){return true;}
    }
    public static void PrepareProfile(Config previous){
        var id=Guid.NewGuid().ToString("N");
        string path=Path.Combine(Home,"profile-"+id);
        Directory.CreateDirectory(path);
        if(previous!=null){
            var fresh=previous with{Key=RandomNumberGenerator.GetBytes(32)};
            fresh.SaveTo(path);
        }
        DesktopStore.Atomic(Marker,System.Text.Encoding.ASCII.GetBytes(id));
        // The current TDLib client keeps its directory until shutdown.
    }
    static string FileName=>Path.Combine(Root,"profile.bin");
    public static Config Load(){
        if(!File.Exists(FileName))return null;
        var profile=JsonSerializer.Deserialize<Config>(ProtectedData.Unprotect(File.ReadAllBytes(FileName),null,DataProtectionScope.CurrentUser));
        if(profile?.Key?.Length!=32||profile.Id<=0||profile.Hash?.Length!=32)
            throw new InvalidDataException("Некорректный файл профиля.");
        return profile;
    }
    public void Save()=>SaveTo(Root);
    void SaveTo(string path){
        Directory.CreateDirectory(path);
        DesktopStore.Atomic(Path.Combine(path,"profile.bin"),ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(this),null,DataProtectionScope.CurrentUser));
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
    public readonly TaskCompletionSource ReceiverStopped=new(TaskCreationOptions.RunContinuationsAsynchronously);
    public void Start(){
        td_execute(Obj("setLogVerbosityLevel",new {new_verbosity_level=0}).ToJsonString());
        id=td_create_client_id();
        new Thread(()=>{try{Receive();}finally{ReceiverStopped.TrySetResult();}}){IsBackground=true,Name="TDLib"}.Start();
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
