using Forms=System.Windows.Forms;
using System.Globalization;
namespace Zephyr;
public partial class Main {
    sealed class Chat {
        public long Id,Order,ArchiveOrder,LastRead,User;
        public bool Pinned;
        public string Title{get;set;}="";
        public long SecretId;
        public int Ttl;
        public string DisplayTitle=>SecretId!=0?"🔒 "+Title:Title;
        public string Type="";
        public int Unread{get;set;}
        public bool Muted,Protected;
        public readonly Dictionary<long,long> Folders=new();
        public bool ServerDraft;
        public Visibility Badge=>ShowIf(Unread>0);
        public Brush AvatarColor=>AvatarPaint(Id);
        public Brush BadgeColor=>BrushOf(Muted?"AyuBadge":night?"AyuField":"Accent");
        public double Radius=>Forum?10:Math.Min(20,Application.Current.Resources["AvatarRadius"] is double r?r:20);
        public bool Forum;
        public readonly Dictionary<long,string> Topics=new();
        public string TopicLine=>string.Join("    ",Topics.OrderByDescending(p=>p.Key==Last?["topic_id"].N("forum_topic_id")).Take(3).Select(p=>"# "+p.Value));
        public Visibility ShowTopics=>ShowIf(Forum&&Topics.Count>0);
        public int TileHeight=>ShowTopics==Visibility.Visible?68:53;
        public string Checks=>Last.B("is_outgoing")&&SecretId==0?(Last.N("id")<=LastRead?"✓✓  ":"✓  "):"";
        public string KindGlyph=>Type=="Группа"?"\uE716 ":Type=="Канал"?"\uE789 ":"";
        public Visibility Pin=>ShowIf(Pinned&&Unread==0);
        public string Initial=>Initials(Title);
        public ImageSource Avatar{get;set;}
        public JsonNode Last;
        public bool Filtered;
        public string Preview=>SecretId!=0?UI("Секретный чат"):Filtered?L("Hidden by filter","Скрыто фильтром"):(Last.B("is_outgoing")?L("You: ","Вы: "):"")+Summary(Last?["content"]).Replace('\n',' ').Replace('\r',' ');
        public string Time{
            get{
                if(Last==null)return "";
                var t=DateTimeOffset.FromUnixTimeSeconds(Last.N("date")).LocalDateTime;
                var culture=CultureInfo.GetCultureInfo(russian?"ru-RU":"en-US");
                return t.Date==DateTime.Today?t.ToString(russian?"HH:mm":"h:mm tt",culture).ToLowerInvariant():
                    t.Date>DateTime.Today.AddDays(-7)?t.ToString("ddd",culture):t.ToString("dd/MM/yyyy",culture);
            }
        }
    }
    static string Stamp(JsonNode m,bool full=false){
        var time=DateTimeOffset.FromUnixTimeSeconds(m.N("date")).LocalDateTime;
        return time.ToString(time.Date==DateTime.Today?"HH:mm":full?"dd.MM.yy HH:mm":"dd.MM");
    }
    static string Summary(JsonNode c){
        if(c==null)return "";
        var text=c.Kind() switch {
            "messageText"=>c["text"].S("text"),"messagePhoto"=>"Фотография","messageDocument"=>c["document"].S("file_name"),
            "messageVoiceNote"=>"Голосовое сообщение","messageVideoNote"=>"Видеосообщение","messageVideo"=>"Видео",
            "messageAudio"=>"Аудио · "+c["audio"].S("title"),"messageSticker"=>c["sticker"].S("emoji")+" Стикер",
            "messagePoll"=>"Опрос · "+c["poll"]?["question"].S("text"),"messageAnimation"=>"GIF",
            "messageContact"=>"Контакт · "+c["contact"].S("first_name"),"messageLocation"=>"Местоположение",
            "messageCall"=>CallDescription(c),"messagePinMessage"=>"Закреплённое сообщение","messageChatAddMembers"=>"Добавлены участники",
            "messageChatSetMessageAutoDeleteTime"=>c.N("message_auto_delete_time")==0?"Таймер выключен":"Таймер сообщений · "+c.N("message_auto_delete_time")+" с",
            "messageScreenshotTaken"=>"Сделан снимок экрана",
            "messageExpiredPhoto" or "messageExpiredVideo" or "messageExpiredVideoNote" or "messageExpiredVoiceNote"=>"Срок просмотра истёк",
            "messageChatDeleteMember"=>"Участник покинул чат",_=>"Служебное сообщение или неподдерживаемое вложение"
        };
        var caption=c["caption"].S("text");
        return text+(caption.Length==0?"":"\n"+caption);
    }
    readonly Dictionary<long,Chat> chats=new();
    readonly Dictionary<long,string> users=new();
    readonly Dictionary<long,string> drafts=new();
    readonly Dictionary<long,long> avatars=new();
    readonly HashSet<long> contacts=new();
    readonly DispatcherTimer refresh=new(){Interval=TimeSpan.FromMilliseconds(160)};
    long current,me;
    bool listingContacts,archive,ghost,notify,refreshing;
    string Prefs=>Path.Combine(Config.Root,"options.json");
    void SavePrefs()=>File.WriteAllText(Prefs,JsonSerializer.Serialize(new{ghost,notify}));
    void InitChats(){
        if(File.Exists(Prefs)){
            try{var data=JsonNode.Parse(File.ReadAllText(Prefs));ghost=data.B("ghost");notify=data.B("notify");}catch{}
        }
        tray=new Forms.NotifyIcon{Icon=System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath),Text="ZephyrGram",Visible=true};
        tray.DoubleClick+=(_,_)=>{Show();WindowState=WindowState.Normal;Activate();};
        refresh.Tick+=(_,_)=>{refresh.Stop();ListChats();};
        AllChats(null,null);
        LoadFeatures(Path.Combine(Config.Root,"account-"+me));
        InitAiConversation();
        td.Fire("loadChats",new{chat_list=Obj("chatListArchive"),limit=30});td.Fire("loadActiveStories",new{story_list=Obj("storyListMain")});
        LoadMore(null,null);
    }
    void Change(){if(ready&&!refresh.IsEnabled)refresh.Start();}
    void Position(Chat c,JsonNode p){
        if(p?["list"].Kind()=="chatListFolder")c.Folders[p["list"].N("chat_folder_id")]=p.N("order");
        if(p?["list"].Kind()=="chatListMain"){c.Order=p.N("order");c.Pinned=p.B("is_pinned");}
        if(p?["list"].Kind()=="chatListArchive")c.ArchiveOrder=p.N("order");
    }
    Chat StoreChat(JsonNode data){
        long id=data.N("id");
        if(!chats.TryGetValue(id,out Chat c))chats[id]=c=new Chat{Id=id};
        c.Title=data.S("title");c.User=data["type"].N("user_id");c.Muted=data["notification_settings"].N("mute_for")>0;
        c.SecretId=data["type"].N("secret_chat_id");c.Ttl=(int)data.N("message_auto_delete_time");
        c.Protected=c.SecretId!=0||data.B("has_protected_content");c.Last=data["last_message"];c.Unread=(int)data.N("unread_count");
        c.LastRead=data.N("last_read_outbox_message_id");
        c.Type=data["type"].Kind() switch{"chatTypeSecret"=>"Секретный чат","chatTypePrivate"=>"Личный чат","chatTypeSupergroup" when data["type"].B("is_channel")=>"Канал",_=>"Группа"};
        c.ServerDraft=data["draft_message"]!=null;
        c.Forum=data.B("view_as_topics")||c.Last?["topic_id"].Kind()=="messageTopicForum";
        SetPositions(c,data);
        Avatar(c,data["photo"]?["small"]);Change();return c;
    }
    void Avatar(Chat c,JsonNode file){
        if(file==null)return;
        if(file["local"].B("is_downloading_completed")){
            try{c.Avatar=Picture(File.ReadAllBytes(file["local"].S("path")),128);if(current==c.Id){HeaderPhoto.DataContext=null;HeaderPhoto.DataContext=c;}}catch{}
        }else if(c.Order>0&&avatars.Count<120&&c.Avatar==null){
            avatars[file.N("id")]=c.Id;td.Fire("downloadFile",new {file_id=file.N("id"),priority=1});
        }
    }
    void Update(JsonNode u){
        GroupUpdate(u);
        var id=u.N("chat_id");
        chats.TryGetValue(id,out var c);
        switch(u.Kind()){
            case "updateSecretChat":ReceiveSecret(u["secret_chat"]);return;
            case "updateChatMessageAutoDeleteTime" when c!=null:
                c.Ttl=(int)u.N("message_auto_delete_time");
                if(c.Ttl>0){CancelReply(id);proposals.Remove(id);}
                if(id==current)Sub();return;
            case "updateCall":CallUpdate(u["call"]);return;
            case "updateNewCallSignalingData":CallSignal(u);return;
            case "updateAuthorizationState":Auth(u["authorization_state"]);return;
            case "updateConnectionState":
                ConnectionChanged(u["state"].Kind());
                Network.Visibility=ShowIf(!online);
                Network.Text=UI(u["state"].Kind() switch{"connectionStateReady"=>"В сети","connectionStateWaitingForNetwork"=>"Нет сети","connectionStateConnectingToProxy"=>"Подключение к прокси…","connectionStateUpdating"=>"Синхронизация…",_=>"Подключение…"});return;
            case "updateUserStatus":Presence(u.N("user_id"),u["status"]);return;
            case "updateUser":var user=u["user"];if(user["type"].Kind()=="userTypeBot")bots.Add(user.N("id"));users[user.N("id")]=(user.S("first_name")+" "+user.S("last_name")).Trim();handles[user.N("id")]=user["usernames"].A("active_usernames").FirstOrDefault()?.ToString()??"";Presence(user.N("id"),user["status"]);return;
            case "updateChatActiveStories":
                var active=u["active_stories"];long sourceId=active.N("chat_id");
                if(active.N("order")>0&&active["list"].Kind()=="storyListMain")storyOrder[sourceId]=active.N("order");else storyOrder.Remove(sourceId);
                break;
            case "updateUnreadChatCount" when u["chat_list"].Kind()=="chatListMain":mainUnread=u.N("unread_count");DrawFolders();break;
            case "updateUnreadChatCount" when u["chat_list"].Kind()=="chatListArchive":archiveUnread=u.N("unread_count");break;
            case "updateChatFolders":
                folderIcons.Clear();
                foreach(var f in u.A("chat_folders"))folderIcons[f.N("id")]=f["icon"].S("name");
                folders.Clear();
                foreach(var f in u.A("chat_folders"))folders[f.N("id")]=f["name"]?["text"].S("text")??"";
                if(!folders.ContainsKey(folderId))folderId=0;
                DrawFolders();break;
            case "updateUnreadChatCount" when u["chat_list"].Kind()=="chatListFolder":
                folderCounts[u["chat_list"].N("chat_folder_id")]=u.N("unread_count");DrawFolders();return;
            case "updateChatDraftMessage" when c!=null:
                c.ServerDraft=u["draft_message"]!=null;SetPositions(c,u);break;
            case "updateNewChat":StoreChat(u["chat"]);return;
            case "updateFile":
                var file=u["file"];
                if(file["local"].B("is_downloading_completed")&&avatars.Remove(file.N("id"),out long owner)&&chats.TryGetValue(owner,out Chat ch)){Avatar(ch,file);Change();}
                return;
            case "updateChatViewAsTopics" when c!=null:c.Forum=u.B("view_as_topics");break;
            case "updateForumTopicInfo":
                var topic=u["info"];if(chats.TryGetValue(topic.N("chat_id"),out var ownerChat)){
                    var tid=topic.N("forum_topic_id");
                    if(topic.B("is_hidden"))ownerChat.Topics.Remove(tid);
                    else ownerChat.Topics[tid]=topic.S("name");
                }
                break;
            case "updateChatPosition" when c!=null:Position(c,u["position"]);break;
            case "updateChatPhoto" when c!=null:c.Avatar=null;Avatar(c,u["photo"]?["small"]);break;
            case "updateChatTitle" when c!=null:c.Title=u.S("title");if(current==id)ChatName.Text=c.DisplayTitle;break;
            case "updateChatHasProtectedContent" when c!=null:
                c.Protected=c.SecretId!=0||u.B("has_protected_content");
                if(c.Protected){CancelReply(id);proposals.Remove(id);ShowDraft();foreach(var k in seen.Keys.Where(x=>x.Item1==id).ToArray())seen.Remove(k);}
                break;
            case "updateChatReadInbox" when c!=null:c.Unread=(int)u.N("unread_count");break;
            case "updateChatReadOutbox" when c!=null:c.LastRead=u.N("last_read_outbox_message_id");if(id==current)Draw(false);break;
            case "updateChatNotificationSettings" when c!=null:c.Muted=u["notification_settings"].N("mute_for")>0;break;
            case "updateChatLastMessage" when c!=null:
                c.Last=u["last_message"];SetPositions(c,u);break;
            case "updateNewMessage":case "updateMessageSendSucceeded":case "updateMessageSendFailed":
                var m=u["message"];long chat=m.N("chat_id");
                if(m["scheduling_state"]!=null)return;
                if(u.Kind()=="updateNewMessage"){Remember(m);OnIncoming(m);}
                if(chat==current&&current!=0&&!searching){
                    bool follow=History.ScrollableHeight-History.VerticalOffset<90||m.B("is_outgoing");
                    messages.Remove(u.N("old_message_id"));messages[m.N("id")]=m;Draw(follow);
                }
                if(u.Kind()=="updateMessageSendFailed")Say("Не отправлено · "+u["error"].S("message"));
                if(u.Kind()=="updateNewMessage"&&!Hidden(m)&&ready&&notify&&!m.B("is_outgoing")&&(!IsActive||chat!=current)&&chats.TryGetValue(chat,out var sender)&&!sender.Muted)
                    tray?.ShowBalloonTip(3500,sender.SecretId!=0?"Секретный чат":sender.Title,"Новое сообщение",Forms.ToolTipIcon.Info);
                return;
            case "updateDeleteMessages" when !u.B("from_cache"):
                foreach(var n in u.A("message_ids")){
                    long deleted=n.GetValue<long>();InvalidateReply(id,deleted);
                    if(playingVoice==(id,deleted))StopVoicePlayback();
                    if(u.B("is_permanent"))Changed(id,deleted,null);
                }
                if(id!=current)return;
                foreach(var n in u.A("message_ids"))messages.Remove(n.GetValue<long>());Draw(false);return;
            case "updateMessageContent":
                if(playingVoice==(id,u.N("message_id"))&&u["new_content"].Kind()!="messageVoiceNote")StopVoicePlayback();
                Changed(id,u.N("message_id"),u["new_content"]);InvalidateReply(id,u.N("message_id"));
                if(id!=current)return;
                if(messages.TryGetValue(u.N("message_id"),out var msg)){msg["content"]=u["new_content"].DeepClone();Draw(false);}return;
            case "updateMessageInteractionInfo" when id==current:
                if(messages.TryGetValue(u.N("message_id"),out var reaction)){reaction["interaction_info"]=u["interaction_info"]?.DeepClone();Draw(false);}return;
            case "updateMessageEdited" when id==current:
                if(messages.TryGetValue(u.N("message_id"),out var edit)){edit["edit_date"]=u.N("edit_date");Draw(false);}return;
            case "updateChatAction" when id==current:
                if(u["action"].Kind()=="chatActionTyping")Typing(id);else Sub();return;
            default:return;
        }
        Change();
    }
    void Filter(object s,TextChangedEventArgs e){if(Chats!=null)ListChats();}
    void ListChats(){
        refreshing=true;
        long Order(Chat c)=>folderId!=0?c.Folders.GetValueOrDefault(folderId):archive?c.ArchiveOrder:c.Order;
        var list=chats.Values.Where(c=>(listingContacts?contacts.Contains(c.User):Order(c)>0||folderId==0&&!archive&&c.Id==current)
            &&c.Title.Contains(Query.Text.Trim(),StringComparison.OrdinalIgnoreCase)).OrderByDescending(Order).ThenBy(c=>c.Title).ToList();
        foreach(var entry in list)entry.Filtered=Hidden(entry.Last);
        ShowRailData();Chats.ItemsSource=list;Chats.SelectedItem=list.FirstOrDefault(c=>c.Id==current);refreshing=false;
    }
    async void LoadMore(object s,RoutedEventArgs e){
        More.IsEnabled=false;
        try{await td.Ask("loadChats",new {chat_list=folderId!=0?Obj("chatListFolder",new{chat_folder_id=folderId}):Obj(archive?"chatListArchive":"chatListMain"),limit=100});}
        catch(IOException ex)when(ex.Message.Contains("Not Found",StringComparison.OrdinalIgnoreCase)){More.Visibility=Visibility.Collapsed;}
        catch(Exception ex){Error(ex);}
        finally{More.IsEnabled=true;ListChats();}
    }
    void Tabs(bool book){
        folderId=0;DrawFolders();SearchMode(false);
        listingContacts=book;archive=false;More.Visibility=ShowIf(!book);UpdateTabs();
        Query.Clear();ListChats();
    }
    void AllChats(object s,RoutedEventArgs e)=>Tabs(false);
    void Archive(){
        Tabs(false);archive=true;UpdateTabs();ListChats();LoadMore(null,null);
    }
    async void Contacts(object s,RoutedEventArgs e)=>await Run(async()=>{
        Tabs(true);var ids=(await td.Ask("getContacts")).A("user_ids");
        contacts.Clear();
        foreach(var i in ids){
            long uid=i.GetValue<long>();contacts.Add(uid);
            if(!chats.Values.Any(c=>c.User==uid&&c.SecretId==0))td.Fire("createPrivateChat",new {user_id=uid,force=false});
        }
        ListChats();if(ids.Count==0)Say("Список контактов пуст");
    });
    async void Saved(object s,RoutedEventArgs e)=>await Run(async()=>{
        if(me==0)me=(await td.Ask("getMe")).N("id");
        var chat=await td.Ask("createPrivateChat",new{user_id=me,force=true});Tabs(false);Open(StoreChat(chat));
    });
    void QueryKey(object s,KeyEventArgs e){if(e.Key==Key.Enter)FindPublic(null,null);else if(e.Key==Key.Escape)SearchMode(false);}
    async void FindPublic(object s,RoutedEventArgs e)=>await Run(async()=>{
        string name=Query.Text.Trim().TrimStart('@');
        if(name.Length==0){Say("Введите имя пользователя или канала");return;}
        var data=await td.Ask("searchPublicChat",new {username=name});Tabs(false);Open(StoreChat(data));
    });
    void Choose(object s,SelectionChangedEventArgs e){if(!refreshing&&Chats.SelectedItem is Chat c)Open(c);}
    readonly Dictionary<long,string> presence=new();
    void Presence(long id,JsonNode status){
        presence[id]=status.Kind() switch{
            "userStatusOnline"=>"в сети","userStatusRecently"=>"был(а) недавно",
            "userStatusLastWeek"=>"был(а) на этой неделе","userStatusLastMonth"=>"был(а) в этом месяце",
            "userStatusOffline" when status.N("was_online")>0=>"был(а) "+DateTimeOffset.FromUnixTimeSeconds(status.N("was_online")).LocalDateTime.ToString("dd.MM в HH:mm"),
            _=>""};
        if(chats.TryGetValue(current,out var chat)&&chat.User==id)SetSubtitle(chat);
    }
    void SetSubtitle(Chat c){
        string label=Peer(c)&&c.SecretId==0&&presence.GetValueOrDefault(c.User) is {Length:>0} value?value:c.Type;
        Subtitle.Foreground=(Brush)FindResource(label=="в сети"?"Accent":"Muted");
        Subtitle.Text=UI(label)+(opts.ShowId?" · "+current:"")+(NoRead?L(" · Ghost"," · Без прочтения"):"")+(opts.Running&&Active("ai_autoreply")&&opts.Replies.ContainsKey(current)?" · ИИ":"");
    }
    void QuickAiClick(object s,RoutedEventArgs e)=>AiQuickActions();
    void Sub(){
        if(chats.TryGetValue(current,out var c))SetSubtitle(c);
        QuickAI.Visibility=ShowIf(c!=null&&c.Id!=me&&c.Id!=777000&&CanUseAi(c)&&!bots.Contains(c.User)&&Active("ai_autoreply"));
        HeaderPhoto.DataContext=c;Read.Visibility=ShowIf(NoRead);ShowDraft();UpdatePrivateHeader(c);
    }
    void Open(Chat c){
        if(current!=0){td.Fire("closeChat",new {chat_id=current});drafts[current]=editId==0?Compose.Text:"";}
        SearchMode(false);current=c.Id;Compose.Text=drafts.GetValueOrDefault(current,"");drafts.Remove(current);Compose.CaretIndex=Compose.Text.Length;
        ChatName.Text=c.DisplayTitle;Sub();CancelContext(null,null);Empty.Visibility=Visibility.Collapsed;Conversation.Visibility=Visibility.Visible;
        if(c.SecretId!=0&&!secretStates.ContainsKey(c.SecretId))_=Run(async()=>ReceiveSecret(await td.Ask("getSecretChat",new{secret_chat_id=c.SecretId})));
        InChat.Clear();SearchBar.Visibility=Visibility.Collapsed;td.Fire("openChat",new {chat_id=current});ListChats();HistoryStart(false);Compose.Focus();
    }
}
