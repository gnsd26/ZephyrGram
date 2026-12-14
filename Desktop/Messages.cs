using Microsoft.Win32;
using System.Windows.Controls.Primitives;
namespace Zephyr;
public partial class Main {
    readonly SortedDictionary<long,JsonNode> messages=new();
    long editId,replyId,cursor,oldestLoaded;
    int generation;
    bool searching;
    int typingToken;
    async void Typing(long chat){
        int token=++typingToken;
        Subtitle.Text="печатает…";
        await Task.Delay(5000);
        if(current==chat&&token==typingToken)Sub();
    }
    async Task React(long chat,long id,string emoji,bool remove){
        await td.Ask(remove?"removeMessageReaction":"addMessageReaction",new {
            chat_id=chat,message_id=id,reaction_type=Obj("reactionTypeEmoji",new {emoji})
        });
    }
    async Task Forward(long from,long id,bool copy=false){
        var picker=new Window{Owner=this,Title="Переслать сообщение",Width=390,Height=510,
            Background=Brushes.White,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var root=new DockPanel{Margin=new Thickness(16)};
        var filter=new TextBox{Background=Brushes.AliceBlue,Margin=new Thickness(0,0,0,12)};
        var list=new ListBox{DisplayMemberPath="Title",FontSize=16,BorderThickness=new Thickness(0)};
        var confirm=new Button{Content="Переслать",IsEnabled=false,Margin=new Thickness(0,10,0,0)};
        DockPanel.SetDock(filter,Dock.Top);DockPanel.SetDock(confirm,Dock.Bottom);
        root.Children.Add(filter);root.Children.Add(confirm);root.Children.Add(list);picker.Content=root;
        void Find()=>list.ItemsSource=chats.Values.Where(c=>c.SecretId==0&&c.Order>0&&c.Title.Contains(filter.Text,StringComparison.OrdinalIgnoreCase)).OrderByDescending(c=>c.Order).ToList();
        filter.TextChanged+=(_,_)=>Find();Find();
        list.SelectionChanged+=(_,_)=>confirm.IsEnabled=list.SelectedItem!=null;
        confirm.Click+=(_,_)=>picker.DialogResult=true;
        if(picker.ShowDialog()!=true||list.SelectedItem is not Chat destination)return;
        var result=await td.Ask("forwardMessages",new {chat_id=destination.Id,from_chat_id=from,send_copy=copy,message_ids=new[]{id}});
        Say(result.A("messages").FirstOrDefault()==null?"Пересылка недоступна":"Переслано в «"+destination.Title+"»");
    }
    readonly Dictionary<long,ImageSource> previews=new();
    static JsonObject TextContent(string text)=>Obj("inputMessageText",new {text=Obj("formattedText",new {text}),clear_draft=true});
    void SearchInChat(object s,RoutedEventArgs e){SearchBar.Visibility=Visibility.Visible;InChat.Focus();}
    void InChatKey(object s,KeyEventArgs e){if(e.Key==Key.Enter)RunSearch(null,null);if(e.Key==Key.Escape)EndSearch(null,null);}
    void EndSearch(object s,RoutedEventArgs e){SearchBar.Visibility=Visibility.Collapsed;InChat.Clear();HistoryStart(false);}
    void RunSearch(object s,RoutedEventArgs e)=>HistoryStart(!string.IsNullOrWhiteSpace(InChat.Text));
    void HistoryStart(bool query){
        searching=query;generation++;cursor=oldestLoaded=0;messages.Clear();Bubbles.Children.Clear();
        Earlier.Visibility=Visibility.Visible;LoadEarlier(null,null);
    }
    async void LoadEarlier(object s,RoutedEventArgs e){
        int stamp=generation;long id=current,old=cursor;
        Earlier.IsEnabled=false;
        double height=History.ScrollableHeight,offset=History.VerticalOffset;
        await Run(async()=>{
            var data=searching?await td.Ask("searchChatMessages",new {chat_id=id,query=InChat.Text.Trim(),from_message_id=cursor,limit=50}):
                await td.Ask("getChatHistory",new {chat_id=id,from_message_id=cursor,offset=0,limit=50,only_local=false});
            if(stamp!=generation)return;
            var page=data.A("messages");
            foreach(var m in page){Remember(m);messages[m.N("id")]=m;}
            cursor=searching?data.N("next_from_message_id"):page.LastOrDefault().N("id");
            Earlier.Visibility=ShowIf(cursor!=0&&cursor!=old);
            Draw(old==0);
            if(old!=0){History.UpdateLayout();History.ScrollToVerticalOffset(offset+History.ScrollableHeight-height);}
            if(messages.Count==0&&searching)Say("Ничего не найдено");
            if(old==0&&page.Count==1&&!searching&&cursor!=0)LoadEarlier(null,null);
        });
        if(stamp==generation)Earlier.IsEnabled=true;
    }
    void MarkRead(object s,RoutedEventArgs e)=>ReadVisible(true);
    long readChat,readId;
    void ReadVisible(bool manual=false){
        if(!ready||test||searching||current==0||(!manual&&(NoRead||!IsActive||History.ScrollableHeight-History.VerticalOffset>100)))return;
        var ids=messages.Values.Where(m=>!m.B("is_outgoing")).Select(m=>m.N("id")).TakeLast(100).ToArray();
        if(ids.Length==0||(!manual&&readChat==current&&readId==ids[^1]))return;
        readChat=current;readId=ids[^1];
        td.Fire("viewMessages",new {chat_id=current,message_ids=ids,source=Obj("messageSourceChatHistory"),force_read=true});
    }
    static JsonNode Media(JsonNode content){
        if(content==null)return null;
        if(content.Kind()=="messagePhoto")return content["photo"].A("sizes").LastOrDefault()?["photo"];
        string key=content.Kind() switch {
            "messageDocument"=>"document","messageVideo"=>"video","messageAudio"=>"audio","messageVoiceNote"=>"voice_note",
            "messageVideoNote"=>"video_note","messageAnimation"=>"animation",_=>null};
        return key==null?null:content[key]?[key];
    }
    async Task<string> Download(JsonNode file){
        var f=await td.Ask("downloadFile",new {file_id=file.N("id"),priority=18,synchronous=true},600);
        if(!f["local"].B("is_downloading_completed"))throw new IOException("Загрузка прервана");
        return f["local"].S("path");
    }
    async Task Preview(JsonNode f,Image view){
        long key=f.N("id");
        if(previews.TryGetValue(key,out var img)){view.Source=img;return;}
        string path=await Download(f);
        var bytes=await File.ReadAllBytesAsync(path);
        if(previews.Count>96)previews.Clear();
        view.Source=previews[key]=Picture(bytes,560);
    }
    async Task Zoom(JsonNode file,long chat,long message){
        if(!NoViews)td.Fire("openMessageContent",new {chat_id=chat,message_id=message});
        string path=await Download(file);
        var bytes=await File.ReadAllBytesAsync(path);
        var source=Picture(bytes,1800);
        var view=new Image{Source=source,Stretch=Stretch.Uniform};
        var modal=new Window{Owner=this,Title="Фотография",Width=Width*.87,Height=Height*.9,Background=Brushes.Black,WindowStartupLocation=WindowStartupLocation.CenterOwner,Content=view};
        modal.KeyDown+=(_,e)=>{if(e.Key==Key.Escape)modal.Close();};
        modal.Show();
    }
    async Task SaveFile(JsonNode file,JsonNode c){
        string filename=Path.GetFileName(c["document"].S("file_name"));
        if(filename.Length==0)filename=c.Kind() switch{
            "messagePhoto"=>"photo.jpg","messageVoiceNote"=>"voice.ogg","messageAudio"=>"audio.mp3",_=>"video.mp4"};
        var d=new SaveFileDialog{FileName=filename,OverwritePrompt=true};
        if(d.ShowDialog(this)!=true)return;
        Say("Загрузка файла…");
        string path=await Download(file);
        await Task.Run(()=>File.Copy(path,d.FileName,true));Say("Файл сохранён");
    }
    void Draw(bool follow){
        if(current==0||!chats.TryGetValue(current,out var c))return;
        double old=History.VerticalOffset;
        Bubbles.Children.Clear();
        if(messages.Count!=0&&(oldestLoaded==0||messages.First().Key<oldestLoaded))oldestLoaded=messages.First().Key;
        var deleted=!searching&&opts.SaveDeleted&&!c.Protected?journal
            .Where(j=>j.Chat==current&&j.Action=="Удалено"&&!messages.ContainsKey(j.Message)
                &&j.Message>=oldestLoaded)
            .DistinctBy(j=>j.Message).ToDictionary(j=>j.Message):new Dictionary<long,HistoryItem>();
        foreach(var key in messages.Keys.Concat(deleted.Keys).Order()){
            if(deleted.TryGetValue(key,out var entry)){
                var saved=new StackPanel();
                saved.Children.Add(Txt("Удалено  ·  "+entry.At.ToString("g"),12,true));
                saved.Children.Add(Txt(entry.Body,opts.FontSize));
                var bubble=new Border{Child=saved,Background=Brushes.FloralWhite,CornerRadius=new CornerRadius(12),
                    HorizontalAlignment=HorizontalAlignment.Left,Padding=new Thickness(14,5,14,5),MaxWidth=480,Margin=new Thickness(2,3,2,3)};
                var history=new MenuItem{Header="История и копирование"};
                history.Click+=(_,_)=>HistoryView(this,c.Id,key);
                bubble.ContextMenu=new ContextMenu();bubble.ContextMenu.Items.Add(history);Bubbles.Children.Add(bubble);continue;
            }
            var m=messages[key];
            if(Hidden(m))continue;
            long mid=m.N("id");var body=m["content"];
            bool mine=m.B("is_outgoing");
            var box=new StackPanel();
            void LabelLine(string value,int size,Brush color,bool right=false){
                box.Children.Add(new TextBlock{Text=value,FontSize=size,Foreground=color,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,2,0,2),HorizontalAlignment=right?HorizontalAlignment.Right:HorizontalAlignment.Left});
            }
            if(!mine&&c.Type=="Группа")LabelLine(users.GetValueOrDefault(m["sender_id"].N("user_id"),c.Title),13,(Brush)FindResource("Accent"));
            if(m["reply_to"] is JsonNode reply)LabelLine("↪ "+(messages.TryGetValue(reply.N("message_id"),out var orig)?Summary(orig["content"]).Split('\n')[0].TakeText(85):"Ответ на сообщение"),13,(Brush)FindResource("Accent"));
            var file=Media(body);
            if(body.Kind()=="messageSticker"&&body["sticker"] is JsonNode sticker){
                var thumb=sticker["thumbnail"]?["file"];
                if(thumb!=null)StickerPreview(box,thumb,opts.StickerSize);
            }
            if(body.Kind()=="messagePhoto"&&!body.B("is_secret")&&!body.B("has_spoiler")&&m["self_destruct_type"]==null){
                var small=body["photo"].A("sizes").FirstOrDefault(p=>p.N("width")>=300)?["photo"]??file;
                if(small!=null&&small.N("size")<4000000){
                    var image=new Image{MaxHeight=opts.PictureSize,MaxWidth=opts.PictureSize,Stretch=Stretch.Uniform};
                    image.Cursor=Cursors.Hand;
                    image.MouseLeftButtonUp+=async(_,_)=>await Run(()=>Zoom(file,c.Id,mid));
                    box.Children.Add(image);
                    _=Run(()=>Preview(small,image));
                }
            }
            var text=Summary(body);
            LabelLine(text,opts.FontSize,(Brush)FindResource("Ink"));
            foreach(System.Text.RegularExpressions.Match link in System.Text.RegularExpressions.Regex.Matches(text,@"https?://[^\s<>]+").Take(4)){
                if(!Uri.TryCreate(link.Value,UriKind.Absolute,out var url)||url.UserInfo.Length!=0||url.Host.Length==0)continue;
                var button=new Button{Content="↗  "+url.IdnHost.TakeText(44),ToolTip=url.AbsoluteUri,HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,4,0,2)};
                button.Click+=(_,_)=>{
                    if(MessageBox.Show(this,url.AbsoluteUri.TakeText(320),"Открыть в браузере?",MessageBoxButton.YesNo)==MessageBoxResult.Yes)Browse(url.AbsoluteUri);
                };
                box.Children.Add(button);
            }
            var reactions=m["interaction_info"]?["reactions"].A("reactions")??new JsonArray();
            var chips=new WrapPanel();
            foreach(var r in reactions){
                string emoji=r["type"].S("emoji");if(emoji=="")continue;
                bool selected=r.B("is_chosen");
                var chip=new Button{Content=emoji+" "+r.N("total_count"),Padding=new Thickness(6,3,6,3),Margin=new Thickness(0,3,4,0),
                    Background=selected?Brushes.LightSkyBlue:Brushes.AliceBlue};
                chip.Click+=async(_,_)=>await Run(()=>React(c.Id,mid,emoji,selected));chips.Children.Add(chip);
            }
            if(chips.Children.Count>0)box.Children.Add(chips);
            if(file!=null&&m.B("can_be_saved")&&!c.Protected){
                var save=new Button{Content="Сохранить файл",HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,5,0,2)};
                save.Click+=async(_,_)=>await Run(()=>SaveFile(file,body));box.Children.Add(save);
            }
            var status=mine?m["sending_state"]?.Kind() switch{
                "messageSendingStatePending"=>"  ◷","messageSendingStateFailed"=>"  Ошибка",_=>mid<=c.LastRead?"  ✓✓":"  ✓"}:"";
            if(!opts.HideStickerTime||body.Kind()!="messageSticker")LabelLine((m.N("edit_date")!=0?"изменено  ":"")+Stamp(m,true)+(opts.Seconds?DateTimeOffset.FromUnixTimeSeconds(m.N("date")).LocalDateTime.ToString(":ss"):"")+status,11,(Brush)FindResource("Muted"),true);
            var border=new Border{Child=box,CornerRadius=opts.Cards?new CornerRadius(14,14,mine?4:14,mine?14:4):new CornerRadius(2),Margin=new Thickness(2,3,2,3),
                Padding=new Thickness(14,7,14,6),MaxWidth=Math.Clamp(ActualWidth*.50,300,720),HorizontalAlignment=mine?HorizontalAlignment.Right:HorizontalAlignment.Left,
                Background=mine?new SolidColorBrush(Color.FromRgb(205,232,255)):Brushes.White};
            var menu=new ContextMenu();
            void ActionItem(string title,Action action){var item=new MenuItem{Header=title};item.Click+=(_,_)=>action();menu.Items.Add(item);}
            ActionItem("Ответить",()=>{editId=0;replyId=mid;Context("Ответ · "+text);});
            var react=new MenuItem{Header="Реакция"};
            foreach(string em in new[]{"👍","❤️","🔥","👏","😁","😢","👎"}){
                var item=new MenuItem{Header=em};
                item.Click+=async(_,_)=>await Run(()=>React(c.Id,mid,em,reactions.Any(r=>r.B("is_chosen")&&r["type"].S("emoji")==em)));
                react.Items.Add(item);
            }
            menu.Items.Add(react);
            if(!c.Protected&&!opts.NoShare)ActionItem("Переслать…",async()=>await Run(()=>Forward(c.Id,mid)));
            if(!c.Protected&&m.B("can_be_saved"))ActionItem("Копировать",()=>Clipboard.SetText(text));
            if(mine&&body.Kind()=="messageText")ActionItem("Изменить",()=>{replyId=0;editId=mid;Compose.Text=text;Compose.CaretIndex=text.Length;Context("Редактирование");});
            ActionItem("Удалить у меня",async()=>{
                if(MessageBox.Show(this,"Удалить это сообщение только у вас?","ZephyrGram",MessageBoxButton.YesNo)==MessageBoxResult.Yes)
                    await Run(()=>td.Ask("deleteMessages",new {chat_id=c.Id,message_ids=new[]{mid},revoke=false}));
            });
            Extras(c,m,body,text,menu,border);border.ContextMenu=menu;Bubbles.Children.Add(border);
        }
        History.UpdateLayout();
        if(follow)History.ScrollToEnd();else History.ScrollToVerticalOffset(old);
        Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(()=>ReadVisible()));
    }
    void Context(string value){ContextBar.Visibility=Visibility.Visible;ContextLabel.Text=value;Compose.Focus();}
    void CancelContext(object s,RoutedEventArgs e){if(editId!=0&&s!=null)Compose.Clear();editId=replyId=0;ContextBar.Visibility=Visibility.Collapsed;}
    void Enter(object s,KeyEventArgs e){
        if(e.Key==Key.Enter&&!Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)){e.Handled=true;Send(null,null);}
        else if(e.Key==Key.Escape)CancelContext(this,null);
    }
    async void Send(object s,RoutedEventArgs e){
        if(string.IsNullOrWhiteSpace(Compose.Text))return;
        await Transmit(TextContent(editId==0&&chats.GetValueOrDefault(current)?.SecretId==0?SignedText(Compose.Text.Trim()):Compose.Text.Trim()));
    }
    async void Attach(object s,RoutedEventArgs e){
        if(editId!=0){Say("Сначала завершите редактирование");return;}
        var dialog=new OpenFileDialog();
        if(dialog.ShowDialog(this)!=true)return;
        string path=dialog.FileName;
        if(MessageBox.Show(this,"Отправить «"+Path.GetFileName(path)+"» в чат «"+ChatName.Text+"»?","ZephyrGram",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
        var f=Obj("inputFileLocal",new {path});var caption=Obj("formattedText",new {text=Compose.Text});
        if(!opts.Original&&new[]{".jpg",".jpeg",".png"}.Contains(Path.GetExtension(path).ToLowerInvariant()))
            await Transmit(Obj("inputMessagePhoto",new {photo=Obj("inputPhoto",new {photo=f}),caption}));
        else await Transmit(Obj("inputMessageDocument",new {document=Obj("inputDocument",new {document=f}),caption}));
    }
    bool sending;
    async Task Transmit(JsonObject content){
        if(current==0||sending||!Composer.IsEnabled)return;
        long chat=current,edit=editId,reply=replyId;
        CancelReply(chat);string original=Compose.Text;sending=true;
        try{
            var result=edit!=0?await td.Ask("editMessageText",new {chat_id=chat,message_id=edit,input_message_content=content}):
                await td.Ask("sendMessage",new {chat_id=chat,reply_to=reply==0?null:Obj("inputMessageReplyToMessage",new {message_id=reply}),input_message_content=content});
            if(chat!=current)return;
            if(Compose.Text==original)Compose.Clear();
            CancelContext(null,null);
            if(searching)EndSearch(null,null);
            else {messages[result.N("id")]=result;Draw(true);}
            Compose.Focus();
        }catch(Exception ex){Error(ex);}finally{sending=false;}
    }
    void SampleChat(){
        ready=true;Gate.Visibility=Visibility.Collapsed;Shell.Visibility=Visibility.Visible;
        Network.Text="Проверка интерфейса";current=1;
        string[] titles={"Избранное","Дизайн","Новости проекта","Команда"};
        long n=0;
        foreach(var title in titles){
            long id=++n;
            var m=Obj("message",new {id,chat_id=1,date=DateTimeOffset.Now.ToUnixTimeSeconds(),is_outgoing=n%2==0,
                content=Obj("messageText",new{text=Obj("formattedText",new{text=new[]{"Проверка переписки","Сообщения и вложения","ZephyrGram для Windows","Нативный клиент на TDLib"}[n-1]})})});
            chats[id]=new Chat{Id=id,Title=title,Order=10-id,Last=m,Unread=id==3?2:0,Type="Личный чат"};messages[id]=m;
        }
        ListChats();Sub();ChatName.Text=titles[0];Empty.Visibility=Visibility.Collapsed;Conversation.Visibility=Visibility.Visible;Draw(true);
    }
}
static class StringEx {public static string TakeText(this string s,int count)=>s.Length<=count?s:s.Substring(0,count)+"…";}
