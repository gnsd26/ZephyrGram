using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Net.NetworkInformation;

namespace Zephyr;
public partial class Main {
    const string ProxySource="https://raw.githubusercontent.com/SoliSpirit/mtproto/master/verified.txt";
    const string AutoTag="ZephyrGram RU";
    const string ManualTag="ZephyrGram manual";
    enum Route { Auto, Direct, Manual }
    Route route;
    static string RoutePath=>Path.Combine(Config.Root,"connection-mode");
    static readonly HttpClient RouteHttp=new(new HttpClientHandler{UseProxy=false,UseCookies=false,AllowAutoRedirect=false}){
        Timeout=TimeSpan.FromSeconds(7),MaxResponseContentBufferSize=256*1024};
    readonly DispatcherTimer proxyClock=new(){Interval=TimeSpan.FromSeconds(15)};
    readonly SemaphoreSlim routeLock=new(1,1);
    CancellationTokenSource routeToken=new();
    DateTime nextCheck,disconnected;
    bool proxyStarted,online,routeBusy;
    string proxyStatus="Подбор начнётся после настройки API";
    TextBlock proxyNote;
    void ReportRoute(string text){
        proxyStatus=text;if(proxyNote!=null)proxyNote.Text=text;
        ProxyButton.Content=route==Route.Auto?L("Proxy · Auto for Russia","Прокси · Авто для РФ"):route==Route.Direct?L("Proxy · Off","Прокси · Отключено"):L("Proxy · Manual","Прокси · Вручную");
        ProxyButton.ToolTip=ProxyIcon.ToolTip=text;
    }
    void ReadRoute(){
        try{
            if(File.Exists(RoutePath))route=File.ReadAllText(RoutePath).Trim() switch{
                "Auto"=>Route.Auto,"Manual"=>Route.Manual,_=>Route.Direct};
        }catch(IOException){route=Route.Direct;}catch(UnauthorizedAccessException){route=Route.Direct;}
        ReportRoute(proxyStatus);
    }
    void StartProxy(){
        if(proxyStarted)return;
        proxyStarted=true;
        NetworkChange.NetworkAddressChanged+=RouteChanged;
        proxyClock.Tick+=(_,_)=>{
            if(route==Route.Auto&&!routeBusy&&DateTime.UtcNow>=nextCheck)_=RefreshRoute();
        };
        proxyClock.Start();_=RefreshRoute();
    }
    void RouteChanged(object sender,EventArgs args){
        Dispatcher.InvokeAsync(()=>{
            if(!closing&&route==Route.Auto){
                nextCheck=DateTime.UtcNow.AddSeconds(3);routeToken.Cancel();
            }
        });
    }
    void StopProxy(){
        proxyClock.Stop();NetworkChange.NetworkAddressChanged-=RouteChanged;routeToken.Cancel();
    }
    void ConnectionChanged(string state){
        online=state=="connectionStateReady";
        if(online){disconnected=default;return;}
        if(disconnected==default)disconnected=DateTime.UtcNow;
        if(route==Route.Auto&&nextCheck>disconnected.AddSeconds(30))nextCheck=disconnected.AddSeconds(30);
    }
    static bool PublicV4(string address){
        if(!IPAddress.TryParse(address,out var ip)||ip.ToString()!=address)return false;
        var b=ip.GetAddressBytes();
        if(b.Length!=4||b[0] is 0 or 10 or 127 or >=224)return false;
        return (b[0],b[1],b[2]) switch{
            (100,>=64 and <=127,_) or (169,254,_) or (172,>=16 and <=31,_) or (192,168,_) or
            (192,0,0 or 2) or (192,88,99) or (198,18 or 19,_) or (198,51,100) or (203,0,113)=>false,
            _=>true};
    }
    static bool ValidSecret(string s)=>s.Length<=544&&s.Length%2==0&&s.All(Uri.IsHexDigit)&&
        (s.Length==32||s.Length==34&&s.StartsWith("dd",StringComparison.OrdinalIgnoreCase)||
         s.Length>34&&s.StartsWith("ee",StringComparison.OrdinalIgnoreCase));
    static JsonObject MtProxy(string host,int port,string secret)=>Obj("proxy",new{server=host,port,type=Obj("proxyTypeMtproto",new{secret})});
    static IEnumerable<JsonObject> ProxyLinks(string data){
        var seen=new HashSet<string>();
        foreach(var line in data.Split('\n')){
            if(line.Length>850)continue;
            var match=Regex.Match(line.Trim(),@"^(?:tg://proxy|https://t\.me/proxy)\?server=([0-9.]{7,15})&port=(\d{1,5})&secret=([a-fA-F0-9]+)$");
            if(!match.Success)continue;
            var host=match.Groups[1].Value;var secret=match.Groups[3].Value;
            if(PublicV4(host)&&int.TryParse(match.Groups[2].Value,out int port)&&port is >0 and <=65535&&ValidSecret(secret)&&seen.Add(host))
                yield return MtProxy(host,port,secret);
        }
    }
    static string TraceCountry(string trace){
        var match=Regex.Match(trace,@"(?m)^loc=([A-Z]{2})\r?$");
        return match.Groups[1].Value;
    }
    async Task<string> Country(bool direct,CancellationToken cancel){
        if(test)return simulatedCountry;
        try{
            var code=TraceCountry(await RouteHttp.GetStringAsync("https://www.cloudflare.com/cdn-cgi/trace",cancel));
            if(code!="")return code;
        }catch(Exception e)when(e is HttpRequestException or OperationCanceledException){}
        cancel.ThrowIfCancellationRequested();
        if(direct)try{return (await td.Ask("getCountryCode",null,5)).S("text");}
        catch(Exception e)when(e is IOException or TimeoutException){}
        return "";
    }
    async Task<double> Probe(JsonNode proxy,CancellationToken cancel){
        if(test)return proxy.S("server")=="8.8.8.8"?.1:.2;
        try{
            var reply=await td.Ask("pingProxy",new{proxy},6).WaitAsync(cancel);
            if(reply.Kind()=="seconds"&&reply["seconds"]?.GetValue<double>() is double t&&t>0&&t<30)return t;
        }catch(Exception e)when(e is IOException or TimeoutException){}
        return double.PositiveInfinity;
    }
    async Task<JsonNode> FindProxy(string avoid,CancellationToken cancel){
        string data=test?simulatedList:await RouteHttp.GetStringAsync(ProxySource,cancel);
        var candidates=ProxyLinks(data).Where(p=>p.S("server")!=avoid).Take(40).ToArray();
        Random.Shared.Shuffle(candidates);
        foreach(var group in candidates.Take(9).Chunk(3)){
            cancel.ThrowIfCancellationRequested();
            var results=await Task.WhenAll(group.Select(async p=>(proxy:p,time:await Probe(p,cancel))));
            var best=results.MinBy(p=>p.time);
            if(double.IsFinite(best.time))return best.proxy;
        }
        return null;
    }
    async Task<JsonArray> ProxyList(){
        var servers=(await td.Ask("getProxies",null,8)).A("proxies");
        ProxyIcon.Visibility=ShowIf(servers.Any(p=>p.B("is_enabled")));
        return servers;
    }
    async Task RefreshRoute(bool rotate=false){
        if(!proxyStarted||closing||routeBusy||routeLock.CurrentCount==0)return;
        routeBusy=true;
        routeToken.Dispose();routeToken=new();
        var cancel=routeToken.Token;
        await routeLock.WaitAsync();
        try{
            cancel.ThrowIfCancellationRequested();
            nextCheck=DateTime.UtcNow.AddMinutes(2);
            var all=await ProxyList();
            var active=all.FirstOrDefault(x=>x.B("is_enabled"));
            cancel.ThrowIfCancellationRequested();
            if(route==Route.Manual){
                ReportRoute(active==null?"Выберите сервер вручную":"Вручную · "+active["proxy"].S("server"));return;
            }
            if(route==Route.Direct){
                if(active!=null)await td.Ask("disableProxy");
                ReportRoute("Прямое соединение");return;
            }
            if(active!=null&&active.S("comment")!=AutoTag){
                ReportRoute("Включён ручной прокси. Для замены выберите автоматический режим.");return;
            }
            ReportRoute("Проверяем страну подключения…");
            string country=await Country(active==null,cancel);
            cancel.ThrowIfCancellationRequested();
            if(country!="RU"){
                if(active!=null)await td.Ask("disableProxy");
                if(country!="")nextCheck=DateTime.UtcNow.AddMinutes(15);
                ReportRoute(country==""?"Не удалось определить страну. Прямое соединение, повторим позже.":country+" · прямое соединение");
                return;
            }
            var saved=active??all.FirstOrDefault(p=>p.S("comment")==AutoTag);
            var last=saved?["proxy"];
            bool usable=last!=null&&PublicV4(last.S("server"))&&last["type"].Kind()=="proxyTypeMtproto";
            if(!rotate&&usable&&(active!=null&&online||double.IsFinite(await Probe(last,cancel)))){
                cancel.ThrowIfCancellationRequested();
                if(active==null)await td.Ask("enableProxy",new{proxy_id=saved.N("id")});
                ReportRoute("RU · MTProto · "+last.S("server"));nextCheck=DateTime.UtcNow.AddMinutes(15);return;
            }
            ReportRoute("RU · проверяем доступность MTProto…");
            JsonNode best=null;
            try{best=await FindProxy(last.S("server"),cancel);}
            catch(Exception e)when(e is HttpRequestException or TaskCanceledException){}
            cancel.ThrowIfCancellationRequested();
            if(best==null){
                if(active!=null&&!online)await td.Ask("disableProxy");
                ReportRoute(active!=null&&online?"Другой сервер не найден. Текущий оставлен.":"Нет доступного MTProto. Прямое соединение, повторим позже.");return;
            }
            if(saved!=null)await td.Ask("editProxy",new{proxy_id=saved.N("id"),proxy=best,enable=true,comment=AutoTag});
            else await td.Ask("addProxy",new{proxy=best,enable=true,comment=AutoTag});
            ReportRoute("RU · MTProto · "+best.S("server"));
            nextCheck=DateTime.UtcNow.AddMinutes(15);
        }catch(OperationCanceledException){}
        catch(Exception)when(!test){ReportRoute("Не удалось проверить подключение. Повторите попытку.");}
        finally{
            if(!closing&&!cancel.IsCancellationRequested){
                try{await ProxyList();}catch(Exception e)when(e is TimeoutException or IOException){}
            }
            if(!online&&disconnected!=default&&nextCheck>DateTime.UtcNow.AddMinutes(2))nextCheck=DateTime.UtcNow.AddSeconds(45);
            routeBusy=false;routeLock.Release();
        }
    }
}
