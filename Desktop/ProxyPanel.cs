namespace Zephyr;
public partial class Main {
    async Task ChangeRoute(Route mode,JsonNode custom=null,long savedId=0){
        routeToken.Cancel();
        await routeLock.WaitAsync();
        try{
            if(closing)return;
            Directory.CreateDirectory(Config.Root);
            if(proxyStarted){
                if(custom!=null)await td.Ask("addProxy",new{proxy=custom,enable=true,comment=ManualTag});
                else if(savedId>0)await td.Ask("enableProxy",new{proxy_id=savedId});
                else await td.Ask("disableProxy");
            }
            DesktopStore.Atomic(RoutePath,System.Text.Encoding.ASCII.GetBytes(mode.ToString()));
            route=mode;
            ReportRoute(mode==Route.Direct?"Прямое соединение":"Настройки сохранены");
        }finally{routeLock.Release();}
        if(proxyStarted)await RefreshRoute(mode==Route.Auto);
    }
    void ProxyClick(object s,RoutedEventArgs e)=>OpenProxy();
    void OpenProxy(){
        var w=Sheet(this,"Прокси",600,670);
        var body=new StackPanel{Margin=new Thickness(10)};
        w.Content=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        var top=Card(body,"Подключение");
        proxyNote=Txt(proxyStatus,15,true);top.Children.Add(proxyNote);
        var auto=Toggle(top,"Автоматически подключать для IP России",route==Route.Auto);
        top.Children.Add(Txt("При включённом автоподборе страна определяется по IP через Cloudflare или Telegram. Для России доступность публичных MTProto из SoliSpirit/mtproto проверяет Telegram. Операторы проверяемых серверов видят ваш IP и время соединения.",13));
        top.Children.Add(Txt("Прокси применяется к подключению TDLib. Звонки, обновления, магазин и ИИ могут использовать прямое соединение.",13));
        var entries=new StackPanel();
        async Task Perform(Func<Task> action){
            body.IsEnabled=false;
            try{await action();if(w.IsVisible)await Servers();}
            catch(Exception){if(w.IsVisible)MessageBox.Show(w,"Не удалось применить настройки подключения. Проверьте параметры и сеть.");}
            finally{auto.IsChecked=route==Route.Auto;body.IsEnabled=true;}
        }
        var refresh=new Button{Content="Подобрать другой",Margin=new Thickness(0,5,7,5)};
        auto.Click+=async(_,_)=>await Perform(()=>ChangeRoute(auto.IsChecked==true?Route.Auto:Route.Direct));
        refresh.Click+=async(_,_)=>await Perform(()=>RefreshRoute(true));
        Row(top,Act("Без прокси",()=>_=Perform(()=>ChangeRoute(Route.Direct))),refresh);
        body.Children.Add(entries);
        async Task Servers(){
            entries.Children.Clear();refresh.IsEnabled=proxyStarted&&route==Route.Auto;
            if(!proxyStarted){entries.Children.Add(Txt("Ручная настройка доступна после ввода API ID и API Hash."));return;}
            foreach(var item in await ProxyList()){
                var server=item["proxy"];long id=item.N("id");
                bool active=item.B("is_enabled");
                string kind=server["type"].Kind()=="proxyTypeMtproto"?"MTProto":"SOCKS5";
                var row=Card(entries,server.S("server")+":"+server.N("port"),kind+(active?" · выбран":"")+(item.S("comment")==AutoTag?" · автоматический":""));
                var testLine=Txt("");
                var actions=Row(row,Act("Проверить",async()=>{
                    testLine.Text="Проверяем…";
                    var latency=await Probe(server,default);
                    testLine.Text=double.IsFinite(latency)?$"{latency*1000:0} мс":"Нет ответа";
                }));
                if(item.S("comment")!=AutoTag)actions.Children.Add(Act("Использовать",()=>_=Perform(()=>ChangeRoute(Route.Manual,null,id))));
                if(!active)actions.Children.Add(Act("Удалить",()=>_=Perform(async()=>{
                    if(MessageBox.Show(w,"Удалить этот сервер из списка?","Прокси",MessageBoxButton.YesNo)==MessageBoxResult.Yes)
                        await td.Ask("removeProxy",new{proxy_id=id});
                })));
                row.Children.Add(testLine);
            }
        }
        if(proxyStarted){
            var edit=Card(body,"Добавить прокси");
            var type=Select(edit,"Тип",new[]{"MTProto","SOCKS5"});
            var host=Entry(edit,"Сервер");var port=Entry(edit,"Порт","443");
            var login=new StackPanel{Visibility=Visibility.Collapsed};edit.Children.Add(login);
            var user=Entry(login,"Имя пользователя (необязательно)");
            var label=Txt("Секрет MTProto (hex)",13,true);edit.Children.Add(label);
            var pass=new PasswordBox{MinHeight=36,MaxLength=544};edit.Children.Add(pass);
            edit.Children.Add(Act("Вставить ссылку MTProto",()=>{
                try{
                    var text=Clipboard.GetText().Trim();
                    var link=text.Length<=850&&!text.Contains('\n')?ProxyLinks(text).FirstOrDefault():null;
                    if(link==null){MessageBox.Show(w,"Нужна ссылка t.me/proxy или tg://proxy с публичным IPv4, портом и секретом hex.");return;}
                    type.SelectedIndex=0;host.Text=link.S("server");port.Text=link.S("port");pass.Password=link["type"].S("secret");
                }catch(System.Runtime.InteropServices.COMException){MessageBox.Show(w,"Буфер обмена занят.");}
            }));
            type.SelectionChanged+=(_,_)=>{pass.Clear();login.Visibility=ShowIf(type.SelectedIndex==1);
                label.Text=type.SelectedIndex==0?"Секрет MTProto (hex)":"Пароль (необязательно)";};
            edit.Children.Add(Act("Проверить и подключить",()=>_=Perform(async()=>{
                var address=host.Text.Trim();
                if(Uri.CheckHostName(address)==UriHostNameType.Unknown||!int.TryParse(port.Text,out int n)||n is <1 or >65535||
                    type.SelectedIndex==0&&!ValidSecret(pass.Password.Trim())){
                    MessageBox.Show(w,"Проверьте адрес, порт и секрет прокси.");return;}
                var candidate=type.SelectedIndex==0?MtProxy(address,n,pass.Password.Trim()):
                    Obj("proxy",new{server=address,port=n,type=Obj("proxyTypeSocks5",new{username=user.Text,password=pass.Password})});
                if(!double.IsFinite(await Probe(candidate,default))){MessageBox.Show(w,"Сервер не отвечает.");return;}
                if(!w.IsVisible)return;
                await ChangeRoute(Route.Manual,candidate);pass.Clear();
            }),true));
        }
        w.Loaded+=async(_,_)=>await Perform(()=>Task.CompletedTask);
        w.Closed+=(_,_)=>proxyNote=null;
        if(test){w.Left=w.Top=-30000;w.WindowStartupLocation=WindowStartupLocation.Manual;w.ShowActivated=false;w.ShowInTaskbar=false;w.Show();Capture("proxy.png",w);w.Close();}
        else w.ShowDialog();
    }
    string simulatedCountry="",simulatedList="";
    async Task ProxyTest(){
        var secret=new string('a',32);
        var link="https://t.me/proxy?server=8.8.8.8&port=443&secret="+secret;
        if(ProxyLinks(link+"\n"+link+"\n"+link.Replace("8.8.8.8","127.0.0.1")).Count()!=1||
           ProxyLinks(link.Replace("443","65536")).Any()||TraceCountry("ip=example\nloc=RU\n")!="RU"||
           TraceCountry("loc=RUS")!=""||PublicV4("169.254.169.254")||PublicV4("10.0.0.1")||PublicV4("::1"))
            throw new InvalidDataException("Proxy validation");
        var p=MtProxy("192.0.2.1",443,secret);
        var saved=await td.Ask("addProxy",new{proxy=p,enable=false,comment=AutoTag});
        long id=saved.N("id");
        if(id<=0||!(await ProxyList()).Any(v=>v.N("id")==id&&v.S("comment")==AutoTag))throw new InvalidDataException("Proxy round trip");
        await td.Ask("editProxy",new{proxy_id=id,proxy=p,enable=false,comment=ManualTag});
        await td.Ask("enableProxy",new{proxy_id=id});await td.Ask("disableProxy");
        await td.Ask("removeProxy",new{proxy_id=id});
        if((await ProxyList()).Count!=0)throw new InvalidDataException("Proxy delete");
        proxyStarted=true;
        simulatedCountry="RU";simulatedList=link+"\n"+link.Replace("8.8.8.8","1.1.1.1");
        async Task<string> ActiveServer()=>(await ProxyList()).SingleOrDefault(x=>x.B("is_enabled"))?["proxy"].S("server")??"";
        await RefreshRoute();
        if(await ActiveServer()!="8.8.8.8")throw new InvalidDataException("RU auto selection");
        await RefreshRoute(true);
        if(await ActiveServer()!="1.1.1.1")throw new InvalidDataException("RU rotation");
        simulatedCountry="DE";await RefreshRoute();
        if(await ActiveServer()!="")throw new InvalidDataException("Direct outside Russia");
        await ChangeRoute(Route.Direct);
        simulatedCountry="RU";await RefreshRoute();
        if(await ActiveServer()!="")throw new InvalidDataException("Disabled auto mode");
        await ChangeRoute(Route.Manual,p);
        await RefreshRoute();
        if(await ActiveServer()!="192.0.2.1")throw new InvalidDataException("Manual override");
        await ChangeRoute(Route.Auto);
        if(await ActiveServer()!="8.8.8.8")throw new InvalidDataException("Auto restore");
        simulatedCountry="";await RefreshRoute();
        if(await ActiveServer()!="")throw new InvalidDataException("Unknown country");
        foreach(var row in await ProxyList())await td.Ask("removeProxy",new{proxy_id=row.N("id")});
        OpenProxy();proxyStarted=false;
    }
}
