namespace Zephyr;
public partial class Main {
    record DesktopAppearance(bool Night=true,bool Russian=false);
    static bool russian;
    static bool night=true;
    static string ThemeFile=>Path.Combine(Config.Home,"interface.json");
    static Brush BrushOf(string key)=>(Brush)Application.Current.FindResource(key);
    static string L(string english,string ru)=>russian?ru:english;
    static readonly Dictionary<string,string> MainLabels=new(){
        ["Загрузка…"]="Loading…",
        ["Номер телефона"]="Phone number",
        ["Вход в Telegram"]="Sign in to Telegram",
        ["Введите номер в международном формате или используйте уже подключённый телефон."]="Enter your number in international format or use a phone already signed in to Telegram.",
        ["Войти по QR-коду"]="Log in by QR Code",
        ["Вход по QR-коду"]="Log in by QR Code",
        ["На телефоне откройте Telegram → Настройки → Устройства → Подключить устройство."]="Open Telegram on your phone. Go to Settings → Devices → Link Desktop Device.",
        ["Войти по телефону"]="Log in by phone number",
        ["Введите номер в международном формате."]="Enter your phone number in international format.",
        ["Подтверждение"]="Confirmation",
        ["Проверьте сообщения Telegram или SMS."]="Check your Telegram messages or SMS.",
        ["Код входа"]="Login code",
        ["Отправить код повторно"]="Resend code",
        ["Облачный пароль"]="Two-Step Verification",
        ["Пароль двухэтапной проверки"]="Password",
        ["Почта для входа"]="Login email",
        ["Telegram запрашивает адрес электронной почты."]="Telegram needs your email address.",
        ["Электронная почта"]="Email",
        ["Проверьте почту"]="Check your email",
        ["Введите полученный по электронной почте код."]="Enter the code from your email.",
        ["Код"]="Code",
        ["Нужен аккаунт"]="Account required",
        ["Зарегистрируйтесь в официальном приложении Telegram, затем повторите вход."]="Sign up in the official Telegram app, then try again.",
        ["Завершение сеанса"]="Signing out",
        ["Дополнительная проверка"]="Additional verification",
        ["Завершите вход в официальном приложении Telegram и повторите попытку."]="Finish signing in through the official Telegram app and try again.",
        ["в сети"]="online",
        ["был(а) недавно"]="last seen recently",
        ["был(а) на этой неделе"]="last seen within a week",
        ["был(а) в этом месяце"]="last seen within a month",
        ["Личный чат"]="Private chat",
        ["Секретный чат"]="Secret chat",
        ["Группа"]="Group",
        ["Канал"]="Channel",
        ["Выберите чат"]="Select a chat",
        ["Действия в чате"]="Chat actions",
        ["Поиск в чате (Ctrl+F)"]="Find in this chat (Ctrl+F)",
        ["Настройки автоответчика этого чата"]="Auto-reply settings",
        ["Аудиозвонок"]="Voice call",
        ["Прочитать"]="Mark as read",
        ["Закрыть"]="Close",
        ["Найти"]="Search",
        ["Нажмите для переключения на кружок, удерживайте для записи голоса"]="Click to switch to video. Hold and release to record voice.",
        ["Голосовое сообщение"]="Voice message",
        ["Видеосообщение"]="Video message",
        ["Отправить · правая кнопка — варианты отправки"]="Send · right-click for more options",
        ["Отправить без звука"]="Send without sound",
        ["Отправить позже…"]="Schedule message…",
        ["Запланированные сообщения"]="Scheduled messages",
        ["Вставить"]="Insert",
        ["Стикеры и GIF"]="Stickers and GIFs",
        ["Прикрепить файл"]="Attach file",
        ["Аккаунты"]="Accounts",
        ["Прокси"]="Proxy",
        ["Видеозвонок"]="Video call",
        ["Групповой звонок"]="Group call",
        ["Быстрые настройки ИИ"]="AI quick settings",
        ["Мой профиль"]="My Profile",
        ["Показать телефон"]="Show phone number",
        ["Телефон не указан"]="No phone number",
        ["Новый канал"]="New Channel",
        ["Новая группа"]="New Group",
        ["Описание"]="Description",
        ["Название"]="Name",
        ["Участники"]="Members",
        ["Создать"]="Create",
        ["Папки"]="Chat Folders",
        ["Название папки"]="Folder name",
        ["Сохранить"]="Save",
        ["Папок пока нет"]="No folders yet",
        ["Название новой папки"]="New folder name",
        ["Выберите чаты"]="Choose chats",
        ["Создать папку"]="Create folder",
        ["Новая папка"]="New folder",
        ["Укажите название и выберите хотя бы один чат."]="Enter a name and select at least one chat.",
        ["Укажите название и выберите участников группы."]="Enter a name and select group members.",
        ["Создано в Telegram"]="Created in Telegram",
        ["Папка создана"]="Folder created",
        ["Папка сохранена"]="Folder saved",
        ["Прочитано на сервере"]="Marked as read on the server",
        ["Призрак включён"]="Ghost Mode enabled",
        ["Действуют отдельные настройки приватности"]="Individual privacy settings are active",
        ["Автоответчик для чата"]="Auto-reply for this chat",
        ["Приватность и призрак"]="Privacy and Ghost Mode",
        ["Начать секретный чат"]="Start secret chat",
        ["Стикеры и GIF…"]="Stickers and GIFs…",
        ["Сохранённые правки и удаления"]="Message history",
        ["Истории"]="Stories",
        ["Смотреть истории без отметки"]="View stories privately",
        ["Экспортировать историю…"]="Export chat history…",
        ["Инлайн-боты…"]="Inline bots…",
        ["Настройки ZephyrGram"]="ZephyrGram Preferences",
        ["Архив"]="Archived chats",
        ["Звонки и входящие запросы"]="Calls",
        ["Проверить обновления"]="Check for updates",
        ["О приложении"]="About",
        ["Выйти из аккаунта"]="Log out",
        ["Скачать обновления"]="Download updates",
        ["Уведомления Windows"]="Windows notifications",
        ["Снять закрепление"]="Unpin",
        ["Закрепить чат"]="Pin chat",
        ["Открепить чат"]="Unpin chat",
        ["Убрать чат в архив"]="Archive chat",
        ["Вернуть из архива"]="Unarchive chat",
        ["Подключение…"]="Connecting…",
        ["Нет сети"]="Waiting for network",
        ["Синхронизация…"]="Updating…",
        ["Подключение к прокси…"]="Connecting to proxy…",
        ["Отменить"]="Cancel",
        ["История и копирование"]="History and copy",
    };
    static string UI(string label)=>russian||string.IsNullOrEmpty(label)?label:MainLabels.GetValueOrDefault(label)??EnglishStrings.GetValueOrDefault(label,label);
    void ReadInterface(){
        try{
            if(File.Exists(ThemeFile)){
                var saved=JsonSerializer.Deserialize<DesktopAppearance>(File.ReadAllBytes(ThemeFile));
                if(saved!=null){night=saved.Night;russian=saved.Russian;}
            }
        }catch(Exception e)when(e is JsonException or IOException or UnauthorizedAccessException){}
        Theme();
    }
    void SaveInterface(){
        {
            Directory.CreateDirectory(Config.Home);
            DesktopStore.Atomic(ThemeFile,JsonSerializer.SerializeToUtf8Bytes(new DesktopAppearance(night,russian)));
        }
        Theme();
        if(ready){ApplyStyle();Sub();}
        if(Drawer.Visibility==Visibility.Visible)BuildDrawer();
    }
    void Theme(){
        var colors=new Dictionary<string,(int Dark,int Light)>{
            ["Ink"]=(0xF5F6F7,0x17212B),
            ["Muted"]=(0x939CA7,0x78828D),
            ["Accent"]=(0x68AEDD,0x168ACD),
            ["AyuBase"]=(0x18191D,0xE9EEF2),
            ["AyuPanel"]=(0x282E33,0xFFFFFF),
            ["AyuField"]=(0x3D444B,0xEEF2F5),
            ["AyuLine"]=(0x24292E,0xE4E8EB),
            ["AyuService"]=(0x2F343B,0x9FABBA),
            ["AyuIncoming"]=(0x282E33,0xFFFFFF),
            ["AyuOutgoing"]=(0x31556F,0xEFFFDE),
            ["AyuTime"]=(0x8A99A8,0x829099),
            ["AyuTimeOut"]=(0x9BCEE8,0x5DA64E),
            ["AyuHover"]=(0x32393F,0xF1F4F6),
            ["AyuSelected"]=(0x3E6580,0xD7E9F8),
            ["AyuTitle"]=(0x3A4047,0xE0E6EB),
            ["AyuIcon"]=(0x8E96A2,0x75818D),
            ["AyuBadge"]=(0x515A65,0x9FAAB5),
            ["AyuControl"]=(0xD1D4D7,0x5B6772),
        };
        foreach(var pair in colors)Application.Current.Resources[pair.Key]=ChatBrush(night?pair.Value.Dark:pair.Value.Light);
        foreach(var label in MainLabels.Keys)Application.Current.Resources["Lng."+label]=UI(label);
        if(promptLabels!=null){
            Heading.Text=UI(promptLabels[0]);Hint.Text=UI(promptLabels[1]);Label.Text=UI(promptLabels[2]);PassLabel.Text=UI(promptLabels[3]);Alt.Content=UI(promptLabels[4]);
            Next.Content=L("Continue","Продолжить");
        }
        MenuButton.ToolTip=L("Main menu","Главное меню");
        SearchHint.Text=L("Search","Поиск");
        EmptyLabel.Text=L("Select a chat to start messaging","Выберите чат для общения");
        Placeholder.Text=L("Write a message…","Сообщение");
        GateLanguage.Content=L("Language","Язык");
        QuickAI.Content=L("AI","ИИ");
        More.Content=L("Load more","Загрузить ещё");
        Earlier.Content=L("Load previous messages","Загрузить предыдущие");
        Reset.Content=L("Change API settings","Изменить параметры API");
        Recover.Content=L("Create a separate profile","Создать отдельный профиль");
        GateAccounts.Content=L("Accounts","Аккаунты");
        if(!ready&&phase=="WaitTdlibParameters"&&Recover.Visibility!=Visibility.Visible){
            Heading.Text=L("Telegram API setup","Настройка Telegram API");
            Hint.Text=L("Open API development tools and enter your application's API ID and API Hash. They are encrypted on this device.","Откройте API development tools и скопируйте данные своего приложения. Они хранятся на этом устройстве в зашифрованном виде.");
            Next.Content=L("Continue to sign in","Перейти ко входу");
        }
        ReportRoute(proxyStatus);
    }
    void LanguageClick(object s,RoutedEventArgs e)=>ChooseLanguage();
    void ChooseLanguage(){
        var w=Sheet(this,L("Language","Язык"),400,260);w.MinWidth=310;w.MinHeight=200;w.Height=225;w.Width=350;
        var body=new StackPanel{Margin=new Thickness(10)};w.Content=body;
        var page=Card(body,L("Language","Язык"));
        foreach(var ru in new[]{false,true}){
            var b=Act((russian==ru?"✓   ":"     ")+(ru?"Русский":"English"),()=>{russian=ru;SaveInterface();w.Close();});
            b.HorizontalContentAlignment=HorizontalAlignment.Left;page.Children.Add(b);
        }
        w.ShowDialog();
    }
    void MinimizeWindow(object s,RoutedEventArgs e)=>SystemCommands.MinimizeWindow(this);
    void MaximizeWindow(object s,RoutedEventArgs e){if(WindowState==WindowState.Maximized)SystemCommands.RestoreWindow(this);else SystemCommands.MaximizeWindow(this);}
    void CloseWindow(object s,RoutedEventArgs e)=>Close();
    void ProfileClick(object s,RoutedEventArgs e){Drawer.Visibility=Visibility.Collapsed;Panel(0);}
    void AboutClick(object s,RoutedEventArgs e){
        Drawer.Visibility=Visibility.Collapsed;
        using var reader=new StreamReader(typeof(Main).Assembly.GetManifestResourceStream("ZephyrGram.ThirdParty.txt"));
        var w=Sheet(this,"ZephyrGram Desktop · "+SettingsVersion,620,600);
        w.Content=new TextBox{IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Text=reader.ReadToEnd()};
        w.ShowDialog();
    }
    void BuildDrawer(){
        DrawerItems.Children.Clear();
        var name=users.GetValueOrDefault(me,"ZephyrGram");
        DrawerName.Text=name;DrawerInitial.Text=Initials(name);
        DrawerAccount.Text=L("ZephyrGram Preferences","Настройки ZephyrGram");
        VersionLine.Text=L("Version 0.2.13 x64 – About","Версия 0.2.13 x64 – О программе");
        DrawerPhoto.ImageSource=chats.GetValueOrDefault(me)?.Avatar??selfAvatar;
        void Item(string glyph,string title,Action handler,bool? toggle=null){
            var row=new DockPanel{Height=34,Margin=new Thickness(20,0,16,0)};
            var icon=new TextBlock{Text=glyph,FontFamily=new FontFamily("Segoe MDL2 Assets"),FontSize=16,VerticalAlignment=VerticalAlignment.Center,Width=33,Foreground=BrushOf("AyuControl")};
            row.Children.Add(icon);
            if(toggle.HasValue){
                var track=new Border{Width=28,Height=16,CornerRadius=new CornerRadius(10),Background=toggle.Value?BrushOf("AyuField"):Brushes.Gray,
                    Child=new System.Windows.Shapes.Ellipse{Width=10,Height=10,Fill=BrushOf("AyuPanel"),Margin=new Thickness(3),
                        HorizontalAlignment=toggle.Value?HorizontalAlignment.Right:HorizontalAlignment.Left}};
                DockPanel.SetDock(track,Dock.Right);row.Children.Add(track);
            }
            row.Children.Add(new TextBlock{Text=title,FontSize=12,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center,Foreground=BrushOf("Ink")});
            var action=new Button{Content=row,Style=(Style)FindResource("Flat"),HorizontalContentAlignment=HorizontalAlignment.Stretch,Padding=new Thickness(0)};
            action.Click+=(_,_)=>{if(!toggle.HasValue)Drawer.Visibility=Visibility.Collapsed;handler();};
            string geometry=glyph switch{
                "\uE77B"=>"M1,8.5 A7.5,7.5 0 1 1 16,8.5 A7.5,7.5 0 1 1 1,8.5 M6,6 A2.5,2.5 0 1 1 11,6 A2.5,2.5 0 1 1 6,6 M4,14 Q5,10 8.5,10 Q12,10 13,14",
                "\uE8D4"=>"M5,5 A3.5,3.5 0 1 0 12,5 A3.5,3.5 0 1 0 5,5 M2,15 Q2,10.5 8.5,10.5 Q15,10.5 15,15",
                "\uE8A4"=>"M3,15 V2 Q3,1 5,1 H12 Q14,1 14,2 V15 L8.5,11 Z",
                "\uE715"=>"M1,4 Q1,2.5 3,2.5 H14 Q16,2.5 16,4 V12 Q16,14 14,14 H3 Q1,14 1,12 Z M3,4 L8.5,8 L14,4",
                "\uE789"=>"M2,6 H6 L15,2 V14 L6,10 H2 Z M4,10 L6,15 H8 L7,10",
                "\uE708"=>"M6,1 A7.5,7.5 0 1 0 16,11 A7.5,7.5 0 0 1 6,1 Z",
                "ghost"=>"M2,16 L2,8 A7,7 0 0 1 16,8 L16,16 12.5,14 9,16 5.5,14 Z M6,7 L6,9 M12,7 L12,9",
                _=>null};
            if(geometry!=null){
                row.Children.Remove(icon);
                var shape=new System.Windows.Shapes.Path{Stroke=BrushOf("AyuControl"),StrokeThickness=1.2,StrokeLineJoin=PenLineJoin.Round,
                    Data=Geometry.Parse(geometry),Width=18,Height=18,Margin=new Thickness(0,0,15,0),VerticalAlignment=VerticalAlignment.Center};
                row.Children.Insert(0,shape);
                if(glyph=="ghost")action.PreviewMouseRightButtonUp+=GhostDetails;
            }
            DrawerItems.Children.Add(action);
        }
        Item("\uE77B",L("My Profile","Мой профиль"),MyProfile);
        DrawerItems.Children.Add(new Border{Height=1,Background=BrushOf("AyuLine"),Margin=new Thickness(0,6,0,4)});
        Item("\uE716",L("New Group","Создать группу"),NewGroup);
        Item("\uE789",L("New Channel","Создать канал"),NewChannel);
        Item("\uE8D4",L("Contacts","Контакты"),()=>Contacts(null,null));
        Item("\uE717",L("Calls","Звонки"),CallLog);
        Item("\uE8A4",L("Saved Messages","Избранное"),()=>Saved(null,null));
        Item("\uE715",L("Read on Server","Прочитать на сервере"),ReadOnServer);
        Item("\uE713",L("Settings","Настройки"),DesktopSettings);
        Item("\uE708",L("Night Mode","Ночной режим"),()=>{night=!night;SaveInterface();},night);
        Item("ghost",L("Ghost Mode","Призрак"),()=>GhostClick(null,null),ghost);
    }
    void DesktopSettings(){
        var w=Sheet(this,L("Settings","Настройки"),480,590);w.MinWidth=360;w.Width=430;
        var body=new StackPanel{Margin=new Thickness(9)};w.Content=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        var card=Card(body,L("Settings","Настройки"));
        void RowAction(string name,Action action){
            var button=Act(name,()=>{w.Close();action();});button.Style=(Style)FindResource("Flat");
            button.Foreground=BrushOf("Ink");button.HorizontalContentAlignment=HorizontalAlignment.Left;
            button.Padding=new Thickness(4,11,0,11);button.Margin=new Thickness(0);card.Children.Add(button);
        }
        RowAction(L("Language · English","Язык · Русский"),ChooseLanguage);
        RowAction(L("Accounts","Аккаунты"),OpenAccounts);
        RowAction(L("Proxy","Прокси"),OpenProxy);
        RowAction(L("ZephyrGram Preferences","Настройки ZephyrGram"),()=>Panel(0));
        RowAction(L("Ghost Mode","Призрак"),()=>Panel(1));
        RowAction(L("Plugin Store","Магазин плагинов"),()=>Panel(2));
        RowAction(L("Message History and Filters","История и фильтры"),()=>Panel(3));
        RowAction(L("AI Assistant","ИИ-ассистент"),()=>Panel(4));
        RowAction(L("Auto-Reply","Автоответчик"),()=>Panel(5));
        RowAction(L("More Actions","Другие действия"),()=>Settings(MenuButton,null));
        w.ShowDialog();
    }
    ImageSource selfAvatar;
    readonly Dictionary<long,long> storyOrder=new();
    async Task OwnPhoto(JsonNode user){
        var file=user["profile_photo"]?["small"];if(file==null||test)return;
        try{
            if(!file["local"].B("is_downloading_completed"))file=await td.Ask("downloadFile",new{file_id=file.N("id"),priority=1,synchronous=true});
            if(file["local"].B("is_downloading_completed"))selfAvatar=Picture(await File.ReadAllBytesAsync(file["local"].S("path")),84);
            if(Drawer.Visibility==Visibility.Visible)DrawerPhoto.ImageSource=selfAvatar;
        }catch(Exception e)when(e is IOException or TimeoutException or NotSupportedException or ArgumentException){}
    }
    void ShowRailData(){
        var query=Query.Text.Length!=0;
        SearchHint.Visibility=ShowIf(!query);
        ClearQuery.Visibility=ShowIf(query);
        StoryHeads.Children.Clear();
        if(!query){
            foreach(var pair in storyOrder.OrderByDescending(x=>x.Value).Where(x=>chats.ContainsKey(x.Key)).Take(3).Reverse()){
                var chat=chats[pair.Key];
                var tile=new Grid{Width=22,Height=22};
                tile.Children.Add(new System.Windows.Shapes.Ellipse{Fill=chat.Avatar==null?chat.AvatarColor:new ImageBrush(chat.Avatar){Stretch=Stretch.UniformToFill},Stroke=BrushOf("Accent"),StrokeThickness=1.5});
                if(chat.Avatar==null)tile.Children.Add(new TextBlock{Text=chat.Initial,Foreground=Brushes.White,FontSize=8,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center});
                var button=new Button{Content=tile,Style=(Style)FindResource("Flat"),ToolTip=chat.Title,Padding=new Thickness(0),Margin=new Thickness(-7,0,0,0)};
                button.Click+=async(_,_)=>await Run(()=>Stories(chat));StoryHeads.Children.Add(button);
            }
        }
        var preview=chats.Values.Where(c=>c.ArchiveOrder>0).OrderByDescending(c=>c.ArchiveOrder).Take(4).ToList();
        ArchiveRow.Visibility=ShowIf(archive||listingContacts||!query&&folderId==0&&(preview.Count>0||archiveUnread>0));
        ArchiveTitle.Text=archive||listingContacts?L("‹  All chats","‹  Все чаты"):L("Archived chats","Архив");
        ArchivePreview.Text=archive?L("Archived chats","Архив"):listingContacts?L("Contacts","Контакты"):string.Join(", ",preview.Select(c=>c.Title));
        ArchiveBadge.Visibility=ShowIf(archiveUnread>0&&!archive&&!listingContacts);
        ArchiveCount.Text=archiveUnread.ToString();
    }
    void ArchiveClick(object s,RoutedEventArgs e){if(archive||listingContacts)Tabs(false);else Archive();}
    void ChatScroll(object sender,ScrollChangedEventArgs e){
        if(!test&&ready&&!listingContacts&&!refreshing&&More.IsEnabled&&More.Visibility==Visibility.Visible&&
           e.VerticalChange>0&&e.VerticalOffset+e.ViewportHeight>=e.ExtentHeight-4)LoadMore(null,null);
    }
    void CloseChat(){
        if(current==0)return;
        if(!test)td.Fire("closeChat",new{chat_id=current});
        if(editId==0)drafts[current]=Compose.Text;
        current=0;Compose.Clear();CancelContext(null,null);messages.Clear();Bubbles.Children.Clear();
        Empty.Visibility=Visibility.Visible;Conversation.Visibility=Visibility.Collapsed;ListChats();
    }
    async Task CaptureAyu(){
        if(!test)return;
        long saved=current;
        current=0;Empty.Visibility=Visibility.Visible;Conversation.Visibility=Visibility.Collapsed;
        folders[10]="Personal";folders[11]="Music";folders[12]="Projects";folders[13]="News";
        mainUnread=27;folderCounts[10]=3;folderCounts[12]=10;archiveUnread=5;folderIcons[12]="Star";
        for(int i=1;i<=3;i++)storyOrder[i]=i;
        var examples=new[]{"Мастерская","Читальный зал","Музыка","Фото дня","Прогулки","Олег Ильин","Спорт","Афиша","Путешествия","Городские новости"};
        for(int i=0;i<examples.Length;i++){
            int id=i+100;
            chats[id]=new Chat{Id=id,Title=examples[i],Order=i<8?10-i:0,ArchiveOrder=i>=8?id:0,Last=chats[i%9+1].Last,Type=i%3==0?"Группа":"Канал",Muted=true,Unread=i%2==0?i*3:0};
        }
        chats[1].Order=17;chats[2].Order=20;chats[4].Order=19;
        foreach(var i in new[]{2,4}){
            chats[i].Forum=true;chats[i].Type="Группа";chats[i].Pinned=true;
            chats[i].Topics[1]="General";chats[i].Topics[2]=i==2?"Проекты":"Фото";
        }
        DrawFolders();ListChats();await Task.Delay(150);
        Capture("ayu.png");ToggleDrawer(null,null);Capture("drawer.png");ToggleDrawer(null,null);
        night=false;russian=true;SaveInterface();
        var savedPrefs=JsonSerializer.Deserialize<DesktopAppearance>(File.ReadAllBytes(ThemeFile));
        if(!savedPrefs.Russian||savedPrefs.Night)throw new InvalidDataException("Preferences");
        if(SearchHint.Text!="Поиск"||EmptyLabel.Text=="Select a chat to start messaging")throw new InvalidDataException("Locale");
        Capture("light.png");night=true;russian=false;SaveInterface();
        foreach(var i in new[]{2,4}){chats[i].Forum=false;chats[i].Type="Личный чат";chats[i].Pinned=false;chats[i].Topics.Clear();chats[i].Order=20-i;}
        chats[1].Order=19;
        for(int i=100;i<110;i++)chats.Remove(i);
        folders.Clear();folderCounts.Clear();folderIcons.Clear();storyOrder.Clear();mainUnread=archiveUnread=0;
        current=saved;Empty.Visibility=Visibility.Collapsed;Conversation.Visibility=Visibility.Visible;
        DrawFolders();ListChats();Sub();Draw(true);
    }
}
