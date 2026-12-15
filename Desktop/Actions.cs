using System.IO.Compression;
using Microsoft.Win32;
using System.Text;
namespace Zephyr;
public partial class Main {
    string SignedText(string text)=>Active("outgoing_signature")?store.Invoke("outgoing_signature",new{text,signature=opts.Signature}):text;
    void Extras(Chat c,JsonNode m,JsonNode body,string text,ContextMenu menu,Border border){
        var mid=m.N("id");
        bool allow=m.B("can_be_saved")&&!c.Protected&&!body.B("is_secret")&&m["self_destruct_type"]==null;
        void Item(string label,Action action){var i=new MenuItem{Header=UI(label)};i.Click+=(_,_)=>action();menu.Items.Add(i);}
        void Details()=>MessageBox.Show(this,$"Чат {c.Id}\nСообщение {mid}\nОтправитель {m["sender_id"].N("user_id")}\n{DateTimeOffset.FromUnixTimeSeconds(m.N("date")).LocalDateTime:G}\n{body.Kind()}","Сведения");
        async void ToSaved()=>await Run(async()=>{
            if(!allow)return;
            var target=await td.Ask("createPrivateChat",new {user_id=me,force=true});
            var result=await td.Ask("forwardMessages",new {chat_id=target.N("id"),from_chat_id=c.Id,message_ids=new[]{mid}});
            Say(result.A("messages").FirstOrDefault()!=null?"Сохранено в избранном":"Пересылка недоступна");
        });
        if(allow&&!opts.NoShare)Item("Переслать без автора…",async()=>await Run(()=>Forward(c.Id,mid,true)));
        if(allow&&opts.SaveMenu)Item("В избранное",ToSaved);
        if(allow&&opts.CopyPhoto&&body.Kind()=="messagePhoto")Item("Копировать фото",async()=>await Run(async()=>{
            var path=await Download(Media(body));Clipboard.SetImage((BitmapSource)Picture(await File.ReadAllBytesAsync(path)));
        }));
        if(opts.Details)Item("Сведения о сообщении",Details);
        if(c.SecretId==0&&Active("copy_message_id"))Item("Копировать ID",()=>Clipboard.SetText(store.Invoke("copy_message_id",new{id=mid})));
        if(journal.Any(j=>j.Chat==c.Id&&j.Message==mid))Item("История правок",()=>HistoryView(this,c.Id,mid));
        if(allow&&body.Kind()=="messageText"&&opts.Model!="")Item("Предложить ответ с ИИ",async()=>{
            if(MessageBox.Show(this,"Отправить текст этого сообщения на "+opts.Host+" для подготовки черновика?","ИИ",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
            await Run(async()=>{
                var answer=await Complete(new(){new("system","Подготовь только ответ собеседнику. "+opts.SystemPrompt),new("user",text)},default);
                proposals[c.Id]=answer;ShowDraft();Say("Черновик готов");
            });
        });
        border.MouseLeftButtonDown+=(_,e)=>{
            if(e.ClickCount!=2||e.OriginalSource is Image||e.Source is Button)return;
            switch(m.B("is_outgoing")?opts.DoubleOut:opts.DoubleIn){
                case 1:editId=0;replyId=mid;Context("Ответ · "+text);break;
                case 2:if(allow)Clipboard.SetText(text);break;
                case 3:ToSaved();break;
                case 4:_=Run(()=>React(c.Id,mid,"👍",false));break;
                case 5:Details();break;
                case 6:if(allow&&!opts.NoShare)_=Run(()=>Forward(c.Id,mid));break;
                case 7:
                    if(MessageBox.Show(this,"Удалить это сообщение только у вас?","ZephyrGram",MessageBoxButton.YesNo)==MessageBoxResult.Yes)
                        _=Run(()=>td.Ask("deleteMessages",new {chat_id=c.Id,message_ids=new[]{mid},revoke=false}));
                    break;
                case 8:
                    if(m.B("is_outgoing")&&body.Kind()=="messageText"){
                        replyId=0;editId=mid;Compose.Text=text;Compose.CaretIndex=text.Length;Context("Редактирование");
                    }
                    break;
            }
        };
        if(body.Kind() is "messageVideo" or "messageVideoNote" or "messageAudio" or "messageVoiceNote" or "messageAnimation"){
            if(body.B("is_secret")||m["self_destruct_type"]!=null)return;
            var stack=(StackPanel)border.Child;
            stack.Children.Add(Act(body.Kind()=="messageVoiceNote"?"Прослушать / остановить":"Воспроизвести",async()=>await Run(async()=>{
                if(body.Kind()=="messageVoiceNote"){await PlayVoice(Media(body),c.Id,mid);return;}
                var path=await Download(Media(body));
                if(!NoViews)td.Fire("openMessageContent",new{chat_id=c.Id,message_id=mid});
                Player(path,c.Title);
            })));
        }
    }
    void Player(string path,string title){
        var w=Sheet(this,title,760,530);
        var media=new MediaElement{LoadedBehavior=MediaState.Manual,UnloadedBehavior=MediaState.Close,Source=new Uri(path)};
        var panel=new DockPanel();w.Content=panel;
        void Seek(int seconds)=>media.Position=TimeSpan.FromSeconds(Math.Max(0,media.Position.TotalSeconds+seconds));
        int step=opts.SeekSeconds;
        var buttons=Row(panel,Act("−"+step+" с",()=>Seek(-step)),Act("Пауза",media.Pause),Act("Играть",media.Play),Act("+"+step+" с",()=>Seek(step)));
        buttons.HorizontalAlignment=HorizontalAlignment.Center;DockPanel.SetDock(buttons,Dock.Bottom);panel.Children.Add(media);
        media.MediaFailed+=(_,_)=>{MessageBox.Show(w,"Кодек недоступен. Сохраните файл для воспроизведения во внешнем приложении.");w.Close();};
        w.StateChanged+=(_,_)=>{if(opts.AutoPause&&w.WindowState==WindowState.Minimized)media.Pause();};
        w.Closed+=(_,_)=>media.Close();w.Loaded+=(_,_)=>media.Play();w.ShowDialog();
    }
    void HistoryView(Window owner,long chat,long mid=0){
        var w=Sheet(owner,"История · только на этом ПК",670);
        var body=new StackPanel{Margin=new Thickness(20)};w.Content=new ScrollViewer{Content=body};
        var selected=journal.Where(j=>(chat==0||j.Chat==chat)&&(mid==0||mid==j.Message)).ToList();
        if(chat==current&&mid!=0&&messages.TryGetValue(mid,out var live)&&live.B("can_be_saved")&&!chats[chat].Protected)
            selected.Insert(0,new(chat,mid,chats[chat].Title,Summary(live["content"]),"Сейчас",DateTime.Now));
        if(selected.Count==0)body.Children.Add(Txt("Пока нет сохранённых сообщений."));
        foreach(var j in selected){
            var box=Card(body,j.Action+" · "+j.Name,j.At.ToString("g")+" · "+j.Message);
            box.Children.Add(Txt(j.Body));
            Row(box,Act("Копировать",()=>Clipboard.SetText(j.Body)));
        }
        w.ShowDialog();
    }
    void ChatActions(object s,RoutedEventArgs e){
        if(!chats.TryGetValue(current,out var c))return;
        var menu=new ContextMenu{PlacementTarget=(Button)s};
        void Item(string label,Action action){var i=new MenuItem{Header=UI(label)};i.Click+=(_,_)=>action();menu.Items.Add(i);}
        if(c.SecretId!=0){
            Item("Безопасность и таймер",()=>SecretInfo(null,null));
            Item("Открыть обычный чат",async()=>await Run(async()=>Open(StoreChat(await td.Ask("createPrivateChat",new{user_id=c.User,force=true})))));
            menu.IsOpen=true;return;
        }
        if(Peer(c)){
            Item("Аудиозвонок",()=>Dial(null,null));
            Item("Видеозвонок",()=>StartAudioCall(c,true));
            Item("Начать секретный чат",async()=>await Run(()=>CreateSecret(c)));
        }
        if(c.Type is "Группа" or "Канал")Item("Групповой звонок",()=>OpenGroup(c));
        if(CanUseAi(c)&&c.Id!=me&&c.Id!=777000&&!bots.Contains(c.User))Item("Быстрые настройки ИИ",AiQuickActions);
        Item("Запланированные сообщения",()=>ShowScheduled(null,null));
        Item("Приватность и призрак",()=>Panel(1));Item("Автоответчик для чата",()=>Panel(5));
        Item("Истории",async()=>await Run(()=>Stories(c)));
        if(!NoViews)Item("Смотреть истории без отметки",async()=>await Run(()=>Stories(c,true)));
        Item("Стикеры и GIF…",()=>Collection(c));
        Item("Сохранённые правки и удаления",()=>HistoryView(this,c.Id));
        Item("Магазин плагинов",()=>Panel(2));
        if(Active("chat_history_export")&&!c.Protected)Item("Экспортировать историю…",async()=>await Run(()=>Export(c)));
        Item("Инлайн-боты…",()=>Inline(c));
        if(c.Type!="Личный чат"){
            Item("Участники",async()=>await Run(()=>People(c,0)));
            Item("Администраторы",async()=>await Run(()=>People(c,1)));
            Item("Последние действия",async()=>await Run(()=>People(c,2)));
            Item("Разрешения",async()=>await Run(()=>People(c,3)));
        }
        menu.IsOpen=true;
    }
    async Task People(Chat c,int mode){
        var w=Sheet(this,c.Title,610);
        var p=new StackPanel{Margin=new Thickness(16)};
        w.Content=new ScrollViewer{Content=p};
        if(mode==3){
            var item=await td.Ask("getChat",new {chat_id=c.Id});
            foreach(var pair in item["permissions"].AsObject().Where(k=>k.Key!="@type"))p.Children.Add(Txt((pair.Value.GetValue<bool>()?"✓ ":"− ")+pair.Key.Replace('_',' ')));
        }else if(mode==2){
            var log=await td.Ask("getChatEventLog",new{chat_id=c.Id,query="",limit=100,from_event_id="0"});
            foreach(var entry in log.A("events"))p.Children.Add(Txt(Stamp(entry,true)+" · "+users.GetValueOrDefault(entry["member_id"].N("user_id"),"")+" · "+entry["action"].Kind().Replace("chatEvent","")));
        }else{
            var list=mode==1?(await td.Ask("getChatAdministrators",new {chat_id=c.Id})).A("administrators"):
                (await td.Ask("searchChatMembers",new {chat_id=c.Id,query="",limit=100})).A("members");
            foreach(var entry in list){
                long id=mode==1?entry.N("user_id"):entry["member_id"].N("user_id");
                p.Children.Add(Txt(users.GetValueOrDefault(id,"")+"   ·   "+id));
            }
        }
        if(p.Children.Count==0)p.Children.Add(Txt("Список пуст."));w.ShowDialog();
    }
    async Task Stories(Chat c,bool invisible=false){
        var data=await td.Ask("getChatActiveStories",new{chat_id=c.Id});
        var list=data.A("stories");
        if(list.Count==0){Say("Нет активных историй");return;}
        foreach(var item in list){
            var args=new{story_poster_chat_id=c.Id,story_id=item.N("story_id")};
            var story=await td.Ask("getStory",args);
            var media=story["content"];
            bool isPhoto=media.Kind()=="storyContentPhoto";
            var file=isPhoto?media["photo"].A("sizes").LastOrDefault()?["photo"]:media["video"]?["video"];
            if(file==null)continue;
            var path=await Download(file);
            bool mark=!NoViews&&!invisible;
            if(mark)td.Fire("openStory",args);
            try{
                if(!isPhoto)Player(path,c.Title);
                else{
                    var w=Sheet(this,"История · "+c.Title,620,740);var p=new DockPanel();w.Content=p;
                    var text=Txt(story["caption"].S("text"));DockPanel.SetDock(text,Dock.Bottom);p.Children.Add(text);
                    p.Children.Add(new Image{Source=Picture(await File.ReadAllBytesAsync(path),1280),Stretch=Stretch.Uniform});w.ShowDialog();
                }
            }finally{if(mark)td.Fire("closeStory",args);}
            if(item!=list.Last()&&MessageBox.Show(this,"Показать следующую историю?",c.Title,MessageBoxButton.YesNo)!=MessageBoxResult.Yes)break;
        }
    }
    async Task Export(Chat chat){
        var dialog=new SaveFileDialog{FileName="Chat-"+chat.Id+".zip",Filter="ZIP|*.zip"};
        if(chat.Protected||dialog.ShowDialog(this)!=true)return;
        long before=0;var exported=new HashSet<long>();bool complete=false;
        var progress=Sheet(this,"Экспорт истории",570,400);var p=new StackPanel{Margin=new Thickness(24)};progress.Content=p;
        var info=Txt("Загрузка…");p.Children.Add(info);
        bool stop=false;progress.Closed+=(_,_)=>stop=true;p.Children.Add(Act("Отмена",()=>progress.Close()));progress.Show();
        var temp=dialog.FileName+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var zip=ZipFile.Open(temp,ZipArchiveMode.Create))
            using(var spool=new FileStream(temp+".rows",FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,65536,FileOptions.DeleteOnClose)){
                using(var writer=new StreamWriter(spool,new UTF8Encoding(false),65536,true)){
                    while(!stop&&Active("chat_history_export")&&!chat.Protected){
                        var page=(await td.Ask("getChatHistory",new {chat_id=chat.Id,from_message_id=before,limit=100,only_local=false})).A("messages");
                        if(page.Count==0){complete=true;break;}
                        var cursor=page.Last().N("id");if(cursor==before){complete=true;break;}before=cursor;
                        foreach(var m in page){
                            if(m["self_destruct_type"]!=null||m["content"].B("is_secret")||!m.B("can_be_saved")||!exported.Add(m.N("id")))continue;
                            writer.WriteLine(JsonSerializer.Serialize(new {id=m.N("id"),date=DateTimeOffset.FromUnixTimeSeconds(m.N("date")).ToString("O"),author=users.GetValueOrDefault(m["sender_id"].N("user_id"),chat.Title),text=Summary(m["content"]),reply=m["reply_to"].N("message_id"),topic=m["topic_id"]}));
                        }
                        info.Text="Сохранено сообщений · "+exported.Count;
                    }
                }
                if(stop||!Active("chat_history_export")||chat.Protected)return;
                spool.Position=0;
                using(var stream=zip.CreateEntry("messages.jsonl").Open())await spool.CopyToAsync(stream);
                spool.Position=0;
                using(var input=new StreamReader(spool))
                using(var output=new StreamWriter(zip.CreateEntry("history.txt").Open())){
                    while(!input.EndOfStream){
                        var batch=new List<JsonNode>();
                        for(int i=0;i<80&&!input.EndOfStream;i++)batch.Add(JsonNode.Parse(input.ReadLine()));
                        output.WriteLine(store.Invoke("chat_history_export",new{rows=batch}));
                        await Task.Yield();if(stop)return;
                    }
                }
                using(var meta=new StreamWriter(zip.CreateEntry("manifest.json").Open()))meta.Write(JsonSerializer.Serialize(new{chat=chat.Id,count=exported.Count,complete}));
            }
            if(!stop&&!chat.Protected&&Active("chat_history_export")){File.Move(temp,dialog.FileName,true);Say("Экспортировано · "+exported.Count);}
        }finally{if(progress.IsVisible)progress.Close();if(File.Exists(temp))File.Delete(temp);}
    }
}
