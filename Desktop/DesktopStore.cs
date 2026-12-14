using System.Net.Http;
using System.Security.Cryptography;
using Jint;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;

namespace Zephyr;
record Plugin(string Id,string Name,int Version,string Info,string Code);
record Catalog(string Product,int Sequence,Plugin[] Plugins);
record Envelope(byte[] Payload,byte[] Signature);
sealed class DesktopStore {
    internal const string Url="https://raw.githubusercontent.com/gnsd26/ZephyrGram-Plugins/desktop/windows/desktop-store.json";
    const string Key="6198630b9c35ac56bfc81d07f4e01fc3f589672ecb6def169fb1f0d32b344c23";
    readonly string folder;
    byte[] bytes;
    public Catalog Index {get;private set;}
    public string Status {get;private set;}="Встроенный каталог";
    readonly Dictionary<string,Plugin> installed=new();
    public DesktopStore(string root){
        folder=Path.Combine(root,"extensions");
        Directory.CreateDirectory(folder);
        using var stream=typeof(DesktopStore).Assembly.GetManifestResourceStream("desktop-store.json");
        using var mem=new MemoryStream();stream.CopyTo(mem);
        bytes=mem.ToArray();Index=Verify(bytes);
        var path=Path.Combine(folder,"catalog");
        if(File.Exists(path))try{Accept(File.ReadAllBytes(path),false);}catch{Status="Повреждён кеш. Используется встроенный каталог";}
        foreach(var p in Index.Plugins){
            var f=Path.Combine(folder,p.Id);
            if(!File.Exists(f))continue;
            try{
                var a=Verify(File.ReadAllBytes(f)).Plugins.Single(x=>x.Id==p.Id);
                if(a.Version<=p.Version)installed[a.Id]=a;
            }catch{Status="Установленный пакет не прошёл проверку";}
        }
    }
    public static Catalog Verify(byte[] data){
        if(data.Length>2097152)throw new InvalidDataException("Слишком большой каталог");
        var doc=JsonSerializer.Deserialize<Envelope>(data);
        var check=new Ed25519Signer();
        check.Init(false,new Ed25519PublicKeyParameters(Convert.FromHexString(Key),0));
        check.BlockUpdate(doc.Payload,0,doc.Payload.Length);
        if(doc.Signature.Length!=64||!check.VerifySignature(doc.Signature))throw new InvalidDataException("Подпись каталога недействительна");
        var index=JsonSerializer.Deserialize<Catalog>(doc.Payload);
        if(index.Product!="gnsd26/ZephyrGram-Plugins/windows/1"||index.Sequence<1||index.Plugins.Select(p=>p.Id).Distinct().Count()!=index.Plugins.Length||
            index.Plugins.Any(p=>p.Version<1||p.Code.Length>65536||!System.Text.RegularExpressions.Regex.IsMatch(p.Id,"^[a-z][a-z0-9_]{1,63}$")))throw new InvalidDataException("Неверный формат каталога");
        return index;
    }
    public static void Atomic(string dest,byte[] content){
        File.WriteAllBytes(dest+".new",content);File.Move(dest+".new",dest,true);
    }
    public void Accept(byte[] raw,bool persist){
        var next=Verify(raw);
        if(next.Sequence<Index.Sequence||next.Sequence==Index.Sequence&&!JsonSerializer.Deserialize<Envelope>(raw).Payload.SequenceEqual(JsonSerializer.Deserialize<Envelope>(bytes).Payload))
            throw new InvalidDataException("Отклонена устаревшая или подменённая версия магазина");
        foreach(var p in next.Plugins){
            var old=Index.Plugins.FirstOrDefault(x=>x.Id==p.Id);
            if(old!=null&&(p.Version<old.Version||p.Version==old.Version&&p.Code!=old.Code))throw new InvalidDataException("Ошибка версии плагина");
        }
        if(persist)Atomic(Path.Combine(folder,"catalog"),raw);
        bytes=raw;Index=next;Status=persist?"Проверено на GitHub":"Подписанный каталог";
        foreach(var id in installed.Keys.ToArray())if(!next.Plugins.Any(p=>p.Id==id))Remove(id);
    }
    public int Version(string id)=>installed.TryGetValue(id,out var p)?p.Version:0;
    public void Install(string id){
        var p=Index.Plugins.Single(x=>x.Id==id);
        Atomic(Path.Combine(folder,p.Id),bytes);installed[id]=p;
    }
    public void Remove(string id){
        if(!installed.ContainsKey(id))return;
        File.Delete(Path.Combine(folder,id));installed.Remove(id);
    }
    public async Task Refresh(bool upgrade){
        using var client=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false}){Timeout=TimeSpan.FromSeconds(18),MaxResponseContentBufferSize=2097152};
        Accept(await client.GetByteArrayAsync(Url),true);
        if(upgrade)foreach(var p in Index.Plugins)if(Version(p.Id)>0&&p.Version>Version(p.Id))Install(p.Id);
    }
    // Only the explicit event data crosses this boundary. No CLR or file/network bindings.
    public string Invoke(string id,object value){
        var plugin=installed[id];
        using var engine=new Engine(o=>o.MaxStatements(5000).LimitRecursion(32).LimitMemory(8*1024*1024).TimeoutInterval(TimeSpan.FromSeconds(1)));
        engine.SetValue("eventJson",JsonSerializer.Serialize(value));
        return engine.Evaluate("("+plugin.Code+")(JSON.parse(eventJson))").AsString();
    }
}
