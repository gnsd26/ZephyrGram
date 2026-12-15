namespace Zephyr;
public partial class Main {
    async Task FeatureTest(string root){
        static void Check(bool ok,string name){if(!ok)throw new InvalidDataException(name);}
        ghost=true;ApplyPrivacy();Check(NoRead&&NoViews&&NoTyping&&Offline,"Ghost");
        ghost=false;ApplyPrivacy();Check(!NoRead&&!NoViews&&!NoTyping&&!Offline,"Normal");
        Update(Obj("updateChatFolders",new{chat_folders=new[]{new{id=4,name=new{text=new{text="Работа"}}}}}));
        Update(Obj("updateUnreadChatCount",new{chat_list=Obj("chatListFolder",new{chat_folder_id=4}),unread_count=3}));
        Update(Obj("updateChatPosition",new{chat_id=2,position=new{list=Obj("chatListFolder",new{chat_folder_id=4}),order=10}}));
        Check(folders[4]=="Работа"&&folderCounts[4]==3&&chats[2].Folders[4]==10,"Chat folders");
        opts.Snow=true;ApplyStyle();Check(Snowflakes.Children.Count>0,"Snow");opts.Snow=false;ApplyStyle();
        foreach(var p in store.Index.Plugins){store.Install(p.Id);opts.Enabled.Add(p.Id);}
        store=new DesktopStore(root);
        Check(opts.Enabled.All(Active),"Restore installed plugins");
        var data=JsonSerializer.Deserialize<Envelope>(File.ReadAllBytes(Path.Combine(root,"extensions","ai_autoreply")));
        data.Payload[5]^=1;
        bool rejected=false;
        try{DesktopStore.Verify(JsonSerializer.SerializeToUtf8Bytes(data));}catch(InvalidDataException){rejected=true;}
        Check(rejected,"Signature rejection");
        Check(store.Invoke("copy_message_id",new{id=123})=="123","ID");
        Check(store.Invoke("outgoing_signature",new{text="abc",signature="def"})=="abc\ndef","Signature");
        Check(store.Invoke("inline_as_own",new{type="inlineQueryResultPhoto"})=="photo","Inline");
        Check(store.Invoke("chat_history_export",new{rows=new[]{new{date="1",author="a",text="t"}}})=="[1] a: t","Export");
        Check(store.Invoke("ai_autoreply",new{text="https://example.org",skipLinks=true})=="","Link filter");
        opts.Host="https://example.org/v1";opts.Model="test";opts.Running=true;
        opts.Replies[1]=new Mode(1,"",1,2,0,true,true);
        JsonNode Incoming(long id,string text="Привет")=>Obj("message",new{
            id,chat_id=1,can_be_saved=true,date=DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            sender_id=Obj("messageSenderUser",new{user_id=2}),
            content=Obj("messageText",new{text=Obj("formattedText",new{text})})});
        var first=Incoming(5);
        opts.Filters.Add(new("^прив",true,false,1,2));
        Check(Hidden(first)&&!Hidden(Incoming(6,"Тест")),"Filter");opts.Filters.Clear();
        opts.SaveEdited=opts.SaveDeleted=true;Remember(first);
        Changed(1,5,Incoming(5,"Тест")["content"]);Changed(1,5,null);FlushJournal();
        Check(Restore("history",new List<HistoryItem>()).Count==2,"Encrypted journal");
        Draw(false);Check(Bubbles.Children.OfType<Border>().Any(b=>b.Child is StackPanel content&&content.Children.OfType<TextBlock>().Any(label=>label.Text=="Тест")),"Deleted text in conversation");
        async Task Idle(){
            for(int i=0;i<100&&running.Count!=0;i++)await Task.Delay(30);
            Check(running.Count==0,"Auto timeout");
        }
        OnIncoming(first);await Idle();
        Check(proposals.GetValueOrDefault(1)=="Привет!"&&lastReply.Count==0,"Draft "+string.Join(",",activity));
        OnIncoming(Incoming(6));OnIncoming(messages[2]);await Idle();
        Check(!proposals.Any()&&!running.Any(),"Cancellation");
        AiQuickActions();
        await ConversationDraft(1,true);
        Check(proposals.Remove(1,out var greeting)&&greeting=="Привет!"&&!lastReply.Any(),"Conversation draft");
        Protect("ai-conversations",new Dictionary<long,ConversationSetting>{{1,new ConversationSetting(Instruction:"Test",Until:DateTimeOffset.UtcNow.ToUnixTimeSeconds()+3600)}});
        Check(AiTemporaryInstruction(1)=="Test","Temporary instruction");
        OnIncoming(Incoming(7,"Код входа 12345"));Check(!running.Any(),"Code");
        chats[1].Protected=true;OnIncoming(Incoming(7));Check(!running.Any(),"Protected");
        chats[1].Protected=false;chats[1].Type="Группа";OnIncoming(Incoming(7));Check(!running.Any(),"Group without mention");
        chats[1].Type="Личный чат";
        opts.Replies[1]=opts.Replies[1] with {Kind=2};
        OnIncoming(Incoming(8));await Idle();Check(lastReply.ContainsKey(1),"Auto");
        OnIncoming(Incoming(9));await Idle();Check(proposals.ContainsKey(1),"Cooldown");
        StopAuto();SaveOptions();Check(!Restore("preferences",new Options{Running=true}).Running,"Stop");
        Panel(2);
        chats[2].User=2;
        var window=Sheet(this,"Проверка памяти",715,760);
        var body=new StackPanel{Margin=new Thickness(10)};
        window.Content=new ScrollViewer{Content=body};
        window.WindowStartupLocation=WindowStartupLocation.Manual;window.Left=window.Top=-30000;
        window.ShowActivated=false;window.ShowInTaskbar=false;
        CloudMemoryPanel(window,body);
        window.Loaded+=async(_,_)=>{await Task.Delay(100);Capture("memory.png",window);window.Close();};
        window.ShowDialog();
        store.Remove("ai_autoreply");Check(!Active("ai_autoreply"),"Uninstall");
    }
}
