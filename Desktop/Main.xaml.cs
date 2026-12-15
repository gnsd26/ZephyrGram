using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using QRCoder;
using Forms=System.Windows.Forms;

namespace Zephyr;
public partial class Main:Window {
    readonly Td td=new();
    Mutex mutex;
    Config config;
    string phase="";
    bool ready,closing,done,reset,restartProfile,unreadableProfile;
    int toastId;
    readonly bool test=Environment.GetCommandLineArgs().Contains("--self-test");
    Forms.NotifyIcon tray;
    public Main(){
        InitializeComponent();ReadInterface();
        if(test){IsHitTestVisible=false;ShowInTaskbar=false;ShowActivated=false;WindowStartupLocation=WindowStartupLocation.Manual;Left=-30000;Top=-30000;}
        Compose.TextChanged+=(_,_)=>{
            bool empty=string.IsNullOrWhiteSpace(Compose.Text);
            Placeholder.Visibility=ShowIf(Compose.Text.Length==0);
            VoiceButton.Visibility=ShowIf(empty);SendButton.Visibility=ShowIf(!empty);
        };
        History.ScrollChanged+=(_,_)=>ReadVisible();
        PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.Escape&&Drawer.Visibility==Visibility.Visible){Drawer.Visibility=Visibility.Collapsed;e.Handled=true;return;}
            if(ready&&e.Key==Key.Escape&&Query.Text==""&&!Query.IsKeyboardFocusWithin&&SearchBar.Visibility!=Visibility.Visible&&editId==0&&replyId==0){CloseChat();e.Handled=true;return;}
            if(!ready||Keyboard.Modifiers!=ModifierKeys.Control)return;
            if(e.Key==Key.K){Drawer.Visibility=Visibility.Collapsed;SearchMode(true);e.Handled=true;}
            if(e.Key==Key.F&&current!=0){SearchInChat(null,null);e.Handled=true;}
        };
        Loaded+=Start;
        StateChanged+=(_,_)=>{ZoomWindow.Content=WindowState==WindowState.Maximized?"\uE923":"\uE922";if(ready&&opts.Tray&&WindowState==WindowState.Minimized)Hide();};
        Closing+=async (_,e)=>{
            if(done)return;
            e.Cancel=true;
            if(closing)return;
            closing=true;StopProxy();EndFeatures();StopRoundVideo();StopVoice();EndGroup();EndCall();
            Hide();tray?.Dispose();td.Fire("close");
            await Task.WhenAny(Task.WhenAll(td.Done.Task,releasingAudio),Task.Delay(5000));
            done=true;
            if(reset||restartProfile){
                mutex?.ReleaseMutex();mutex?.Dispose();
                try{
                    Process.Start(new ProcessStartInfo(Environment.ProcessPath){UseShellExecute=false,Arguments=restartProfile?"":"--configure"});
                }catch(Exception){
                    MessageBox.Show("Автоматический перезапуск не удался. Снова откройте этот EXE вручную.","ZephyrGram",MessageBoxButton.OK,MessageBoxImage.Warning);
                }
            }
            Close();
        };
        Activated+=(_,_)=>ReadVisible();
        Dispatcher.UnhandledException+=(_,e)=>{
            if(test){File.WriteAllText("selftest-error.txt",e.Exception.ToString());Environment.Exit(1);}
            e.Handled=true;Error(e.Exception);
        };
    }
    async void Start(object sender,RoutedEventArgs e){
        Loaded-=Start;
        try {
            if(!test){
                mutex=new Mutex(true,@"Local\ZephyrGram.Windows.0_2",out bool first);
                if(!first){MessageBox.Show("ZephyrGram уже открыт.");done=true;Close();return;}
                try{Config.SelectProfile();config=Config.Load();}
                catch(Exception error)when(error is CryptographicException or JsonException or InvalidDataException or IOException or UnauthorizedAccessException){unreadableProfile=true;}
            }
            ReadRoute();
            td.Update+=Update;
            td.Update+=VoiceUpdate;
            td.Start();
            if(test)await SelfTest();
        }catch(Exception ex){
            if(test){File.WriteAllText("selftest-error.txt",ex.ToString());Environment.Exit(1);}
            Heading.Text="Не удалось запустить";Problem.Text=ex.Message;
        }
    }
    async Task SelfTest(){
        td.Update+=n=>{if(n.Kind()=="updateAuthorizationState")File.AppendAllText("selftest-states.txt",n["authorization_state"].Kind()+"\n");};
        var v=await td.Ask("getOption",new {name="version"});
        if(!v.S("value").StartsWith("1.8.")||phase!="WaitTdlibParameters")throw new Exception(v.ToJsonString()+" "+phase);
        Capture("setup.png");
        td.Fire("setNetworkType",new {type=Obj("networkTypeNone")});
        var root=Config.Root;
        if(Directory.Exists(root))throw new IOException("Test profile already exists");
        Input.Text="10001";Secret.Password=new string('a',31);
        await SubmitAuth();
        if(string.IsNullOrEmpty(Problem.Text)||File.Exists(Path.Combine(root,"profile.bin")))throw new InvalidDataException("Invalid hash accepted");
        Input.Text="10001";Secret.Password=new string('A',32);
        await SubmitAuth();
        if(Problem.Text.Length>0)throw new IOException("API setup: "+Problem.Text);
        var saved=Config.Load();
        if(saved==null||saved.Id!=10001||saved.Hash!=new string('a',32)||!saved.Key.SequenceEqual(config.Key))
            throw new InvalidDataException("API profile round-trip failed");
        for(int i=0;i<100&&phase=="WaitTdlibParameters";i++)await Task.Delay(50);
        if(phase!="WaitPhoneNumber")throw new Exception(phase);
        Capture("phone.png");
        await ProxyTest();ScheduledTest();ProfilesTest();
        Auth(Obj("authorizationStateWaitOtherDeviceConfirmation",new{link="tg://login?token=sample"}));
        Capture("qr.png");
        me=99;users[2]="Тест";LoadFeatures(root);
        Width=691;Height=869;
        SampleChat();
        await Task.Delay(350);
        Capture("chat.png");
        await CaptureAyu();

        SearchMode(true);Query.Text="Мария";Capture("search.png");SearchMode(false);
        Compose.Text="Спасибо!";Capture("compose.png");Compose.Clear();
        Width=1050;Height=760;messages.Remove(5);
        await FeatureTest(root);
        AiStyleTest();await AiVideoTest();await GroupTest();await RoundTest();
        SecretTest();await VoiceTest(root);await MemoryTest(root);await CallTest();
        td.Fire("close");await td.Done.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await td.ReceiverStopped.Task.WaitAsync(TimeSpan.FromSeconds(4));
        await ProfileRecoveryTest(root,saved);
        Directory.Delete(root,true);
        File.WriteAllText("selftest-ok.txt",v.S("value")+" · offline TDLib, Ayu desktop, language and theme persistence, proxy routing and rotation, scheduled options, account profiles, API form, encrypted profile, database recovery, phone, QR, chats, ghost, signatures, plugins, filters, journal, simulated AI, video extraction and style filters, group worker and mute permissions, H264/AAC video note, video pipe, settings, secret chats, voice codec, memory, call engine, shutdown OK");
        done=true;Close();
    }
    void Capture(string name,Window w=null){
        w??=this;w.UpdateLayout();
        var img=new RenderTargetBitmap((int)w.ActualWidth,(int)w.ActualHeight,96,96,PixelFormats.Pbgra32);
        img.Render(w);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(img));
        using var s=File.Create(name);png.Save(s);
    }
    async void Say(string text){
        var ticket=++toastId;Notice.Text=UI(text);Toast.Visibility=Visibility.Visible;
        await Task.Delay(4700);
        if(toastId==ticket)Toast.Visibility=Visibility.Collapsed;
    }
    void Error(Exception e){
        if(closing||e is TaskCanceledException)return;
        if(phase=="WaitTdlibParameters"&&WrongDatabaseKey(e)){ShowRecovery();return;}
        var msg=e is TimeoutException?"Сервер не ответил. Проверьте подключение.":e.Message;
        if(!ready){Problem.Text=msg;Next.IsEnabled=Alt.IsEnabled=true;}
        else Say(msg);
    }
    async Task Run(Func<Task> action){try{await action();}catch(Exception ex){Error(ex);}}
    static void Browse(string url)=>Process.Start(new ProcessStartInfo(url){UseShellExecute=true});
    void OpenApi(object sender,RoutedEventArgs e)=>Browse("https://my.telegram.org/apps");
    bool roundMode,shortTap;
    long pressedAt;
    void RecordPress(object s,MouseButtonEventArgs e){pressedAt=Environment.TickCount64;shortTap=false;}
    void RecordRelease(object s,MouseButtonEventArgs e){shortTap=Environment.TickCount64-pressedAt<250&&VoiceButton.IsMouseOver;}
    void RecordModeClick(object s,RoutedEventArgs e){
        if(shortTap){
            shortTap=false;roundMode=!roundMode;
            VoiceButton.Content=roundMode?"\uE714":"\uE720";
            VoiceButton.ToolTip=roundMode?L("Click for voice. Hold and release to record video.","Нажмите для переключения на голос, удерживайте для записи кружка"):UI("Нажмите для переключения на кружок, удерживайте для записи голоса");
            Say(roundMode?L("Video message · hold and release to record","Видеосообщение · удерживайте и отпустите для записи"):L("Voice message · hold and release to record","Голосовое сообщение · удерживайте и отпустите для записи"));
            return;
        }
        if(roundMode)RecordRound(s,e);else RecordVoice(s,e);
    }
    void AccountsClick(object s,RoutedEventArgs e)=>OpenAccounts();
    void AuthKey(object sender,KeyEventArgs e){if(e.Key==Key.Enter&&Next.IsEnabled)Submit(null,null);}
    void ResetApi(object sender,RoutedEventArgs e){
        if(phase=="WaitTdlibParameters"){Setup();return;}
        reset=true;Close();
    }
    string[] promptLabels;
    void Prompt(string title,string hint,string label="",string secret="",string alt=""){
        Recover.Visibility=Visibility.Collapsed;
        promptLabels=new[]{title,hint,label,secret,alt};
        Heading.Text=UI(title);Hint.Text=UI(hint);Input.Clear();Secret.Clear();Problem.Text="";
        InputBlock.Visibility=ShowIf(label!="");PassBlock.Visibility=ShowIf(secret!="");
        Next.Visibility=ShowIf(label!=""||secret!="");Next.IsEnabled=Alt.IsEnabled=true;
        Label.Text=UI(label);PassLabel.Text=UI(secret);
        Next.Content=phase=="WaitTdlibParameters"?L("Continue to sign in","Перейти ко входу"):L("Continue","Продолжить");
        Alt.Content=UI(alt);Alt.Visibility=ShowIf(alt!="");
        Qr.Visibility=ApiSite.Visibility=Visibility.Collapsed;
        Reset.Visibility=ShowIf(phase!="WaitTdlibParameters"&&!closing);
        if(label!="")Input.Focus();else if(secret!="")Secret.Focus();
    }
    void Setup(){
        Prompt("Настройка Telegram API","Откройте API development tools и скопируйте данные своего приложения. Они хранятся на этом устройстве в зашифрованном виде.","API ID","API Hash");
        ApiSite.Visibility=Visibility.Visible;Theme();
    }
    async Task Parameters(){
        await SetParameters(td,Config.Root,config);
        if(!test&&!closing)StartProxy();
    }
    static async Task SetParameters(Td client,string root,Config config){
        Directory.CreateDirectory(root);
        await client.Ask("setTdlibParameters",new {database_directory=Path.Combine(root,"db"),files_directory=Path.Combine(root,"files"),
            database_encryption_key=config.Key,use_file_database=true,use_chat_info_database=true,use_message_database=true,
            use_secret_chats=true,api_id=config.Id,api_hash=config.Hash,system_language_code=russian?"ru":"en",device_model="Windows PC",
            system_version=Environment.OSVersion.Version.ToString(),application_version="0.2.13-preview.6"});
    }
    async void Auth(JsonNode state){
        phase=state.Kind().Replace("authorizationState","");
        if(closing)return;
        ready=phase=="Ready";if(!ready){CancelAll();EndGroup();EndCall();StopRoundVideo();StopVoice();}
        Gate.Visibility=ShowIf(!ready);Shell.Visibility=ShowIf(ready);
        switch(phase){
            case "WaitTdlibParameters":
                if(unreadableProfile||(config==null&&Config.HasDatabase())){ShowRecovery();break;}
                Setup();
                if(!test&&config!=null&&!Environment.GetCommandLineArgs().Contains("--configure")){
                    Next.IsEnabled=false;await Run(Parameters);
                }break;
            case "WaitPhoneNumber":Prompt("Вход в Telegram","Введите номер в международном формате или используйте уже подключённый телефон.","Номер телефона","","Войти по QR-коду");Input.Text="+";Input.CaretIndex=1;break;
            case "WaitOtherDeviceConfirmation":
                Prompt("Вход по QR-коду","На телефоне откройте Telegram → Настройки → Устройства → Подключить устройство.","","","Войти по телефону");
                using(var code=QRCodeGenerator.GenerateQrCode(state.S("link"),QRCodeGenerator.ECCLevel.M))
                using(var qr=new PngByteQRCode(code)){Qr.Source=Picture(qr.GetGraphic(7));Qr.Visibility=Visibility.Visible;}
                break;
            case "WaitCode":Prompt("Подтверждение","Проверьте сообщения Telegram или SMS.","Код входа","","Отправить код повторно");break;
            case "WaitPassword":Prompt("Облачный пароль","Подсказка: "+state.S("password_hint"),"","Пароль двухэтапной проверки");break;
            case "WaitEmailAddress":Prompt("Почта для входа","Telegram запрашивает адрес электронной почты.","Электронная почта");break;
            case "WaitEmailCode":Prompt("Проверьте почту","Введите полученный по электронной почте код.","Код");break;
            case "WaitRegistration":Prompt("Нужен аккаунт","Зарегистрируйтесь в официальном приложении Telegram, затем повторите вход.");break;
            case "Ready":
                if(test)break;
                Shell.IsEnabled=false;
                await Run(async()=>{var myself=await td.Ask("getMe");me=myself.N("id");_=OwnPhoto(myself);if(me<=0)throw new IOException("Не удалось определить аккаунт");InitChats();Shell.IsEnabled=true;});break;
            case "Closed":if(!test){done=true;tray?.Dispose();Close();}break;
            case "LoggingOut":case "Closing":Prompt("Завершение сеанса","");break;
            default:Prompt("Дополнительная проверка","Завершите вход в официальном приложении Telegram и повторите попытку.");break;
        }
    }
    async void Alternative(object sender,RoutedEventArgs e){
        if(phase=="WaitOtherDeviceConfirmation"){Prompt("Вход в Telegram","Введите номер в международном формате.","Номер телефона","","Войти по QR-коду");phase="WaitPhoneNumber";return;}
        Alt.IsEnabled=false;
        await Run(async()=>{if(phase=="WaitCode")await td.Ask("resendAuthenticationCode");else await td.Ask("requestQrCodeAuthentication",new {other_user_ids=Array.Empty<long>()});});
        Alt.IsEnabled=true;
    }
    async void Submit(object sender,RoutedEventArgs e)=>await SubmitAuth();
    async Task SubmitAuth(){
        if(!Next.IsEnabled||Next.Visibility!=Visibility.Visible)return;
        Next.IsEnabled=false;Problem.Text="";
        string value=Input.Text.Trim(),password=Secret.Password;
        await Run(async()=>{
            switch(phase){
                case "WaitTdlibParameters":
                    if(!int.TryParse(value,out int id)||id<=0)throw new IOException("API ID должен быть положительным целым числом.");
                    if(!Regex.IsMatch(password.Trim(),"^[0-9a-fA-F]{32}$"))throw new IOException("API Hash должен содержать 32 символа от 0 до 9 и от a до f.");
                    bool existing=Config.HasDatabase();
                    if(unreadableProfile||(existing&&config==null)){ShowRecovery();return;}
                    var candidate=new Config(id,password.Trim().ToLowerInvariant(),config?.Key??RandomNumberGenerator.GetBytes(32));
                    if(!existing)candidate.Save();
                    config=candidate;Secret.Clear();await Parameters();
                    if(existing)candidate.Save();
                    break;
                case "WaitPhoneNumber":await td.Ask("setAuthenticationPhoneNumber",new {phone_number=value});break;
                case "WaitCode":await td.Ask("checkAuthenticationCode",new {code=value});break;
                case "WaitPassword":Secret.Clear();await td.Ask("checkAuthenticationPassword",new {password});break;
                case "WaitEmailAddress":await td.Ask("setAuthenticationEmailAddress",new {email_address=value});break;
                case "WaitEmailCode":await td.Ask("checkAuthenticationEmailCode",new {code=Obj("emailAddressAuthenticationCode",new {code=value})});break;
            }
        });
        Next.IsEnabled=true;
    }
    void Settings(object sender,RoutedEventArgs e){
        var menu=new ContextMenu();
        void Item(string label,Action action){var i=new MenuItem{Header=UI(label)};i.Click+=(_,_)=>action();menu.Items.Add(i);}
        Item("Режим призрака",()=>Panel(1));Item("ИИ-автоответчик",()=>Panel(5));Item("Магазин плагинов",()=>Panel(2));Item(archive?"К списку чатов":"Архив",()=>{if(archive)Tabs(false);else Archive();});
        if(chats.TryGetValue(current,out var c)){
            if(c.Order>0)Item(c.Pinned?"Открепить чат":"Закрепить чат",async()=>await Run(()=>td.Ask("toggleChatIsPinned",new{chat_list=Obj("chatListMain"),chat_id=c.Id,is_pinned=!c.Pinned})));
            Item(c.ArchiveOrder>0?"Вернуть из архива":"Убрать чат в архив",async()=>await Run(()=>td.Ask("addChatToList",new{chat_id=c.Id,chat_list=Obj(c.ArchiveOrder>0?"chatListMain":"chatListArchive")})));
            menu.Items.Add(new Separator());
        }
        Item("Звонки и входящие запросы",CallLog);
        Item("Настройки ZephyrGram",()=>Panel(0));Item("История и фильтры",()=>Panel(3));Item("Проверить обновления",async()=>await Run(()=>FindUpdate(true)));
        Item((notify?"✓ ":"")+"Уведомления Windows",()=>{notify=!notify;SavePrefs();});
        Item("Скачать обновления",()=>Browse("https://github.com/gnsd26/ZephyrGram/releases"));
        Item("О приложении",()=>{using var reader=new StreamReader(typeof(Main).Assembly.GetManifestResourceStream("ZephyrGram.ThirdParty.txt"));new Window{Title="ZephyrGram 0.2.13 · TDLib",Owner=this,Width=580,Height=440,Content=new TextBox{IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Text=reader.ReadToEnd()}}.ShowDialog();});
        Item("Выйти из аккаунта",async()=>{if(MessageBox.Show(this,"Завершить сеанс на этом компьютере?","ZephyrGram",MessageBoxButton.YesNo)==MessageBoxResult.Yes)await Run(()=>td.Ask("logOut"));});
        menu.PlacementTarget=(Button)sender;menu.IsOpen=true;
    }
}
