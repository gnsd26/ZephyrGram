namespace Zephyr;
public partial class Main {
    Window AyuActionWindow(string title,Panel body){
        var w=Sheet(this,title,480,520);w.Background=(Brush)FindResource("AyuBase");
        w.Foreground=(Brush)FindResource("Ink");w.Content=new ScrollViewer{Content=body};return w;
    }
    void MyProfile(){
        if(!ready||me==0){Say("Профиль недоступен");return;}
        var body=new StackPanel{Margin=new Thickness(20)};var w=AyuActionWindow(UI("Мой профиль"),body);
        var avatar=new Image{Width=96,Height=96,HorizontalAlignment=HorizontalAlignment.Left,Stretch=Stretch.UniformToFill};body.Children.Add(avatar);
        var name=Txt(UI("Загрузка…"),20,true);var username=Txt("");var bio=Txt("");var phone=Txt("");
        body.Children.Add(name);body.Children.Add(username);body.Children.Add(bio);body.Children.Add(phone);
        string number="";body.Children.Add(Act("Показать телефон",()=>phone.Text=number.Length==0?"Телефон не указан":"+"+number));
        body.Children.Add(Act(UI("Аккаунты"),()=>{w.Close();OpenAccounts();}));
        w.Loaded+=async (_,_)=>{
            try{
                var user=await td.Ask("getMe",new{});var full=await td.Ask("getUserFullInfo",new{user_id=me});
                name.Text=(user.S("first_name")+" "+user.S("last_name")).Trim();
                var names=user["usernames"].A("active_usernames");username.Text=names.Count>0?"@"+names[0].ToString():"Имя пользователя не задано";
                bio.Text=full["bio"].S("text");number=user.S("phone_number");
                var photo=user["profile_photo"]?["small"];
                if(photo!=null){var path=await Download(photo);if(w.IsVisible)avatar.Source=Picture(await File.ReadAllBytesAsync(path),96);}
            }catch(Exception ex){if(w.IsVisible)Error(ex);}
        };
        w.ShowDialog();
    }
    void NewGroup()=>CreateAyuChat(false);
    void NewChannel()=>CreateAyuChat(true);
    void CreateAyuChat(bool channel){
        var body=new StackPanel{Margin=new Thickness(20)};var w=AyuActionWindow(channel?UI("Новый канал"):UI("Новая группа"),body);
        var title=Entry(body,UI("Название"),"",false);var description=channel?Entry(body,"Описание","",true):null;
        var selected=new List<CheckBox>();
        if(!channel){
            body.Children.Add(Txt(UI("Участники"),14,true));
            foreach(var c in chats.Values.Where(c=>c.Type=="Личный чат"&&c.User>0&&c.User!=me&&!bots.Contains(c.User)).OrderBy(c=>c.Title)){
                var check=new CheckBox{Content=c.Title,Foreground=(Brush)FindResource("Ink"),Tag=c.User,Margin=new Thickness(0,5,0,5)};body.Children.Add(check);selected.Add(check);
            }
        }
        bool busy=false;
        body.Children.Add(Act(UI("Создать"),async()=>{
            var name=title.Text.Trim();var ids=selected.Where(x=>x.IsChecked==true).Select(x=>(long)x.Tag).Distinct().ToArray();
            if(name.Length==0||!channel&&ids.Length==0){MessageBox.Show(w,UI("Укажите название и выберите участников группы."));return;}
            if(busy||MessageBox.Show(w,L($"Create “{name}” in Telegram?",$"Создать «{name}» в Telegram?"),UI("Подтверждение"),MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
            busy=true;try{
                var result=channel?await td.Ask("createNewSupergroupChat",new{title=name,is_channel=true,is_forum=false,description=description.Text, message_auto_delete_time=0,for_import=false}):await td.Ask("createNewBasicGroupChat",new{title=name,user_ids=ids,message_auto_delete_time=0});
                w.Close();var chat=channel?result:await td.Ask("getChat",new{chat_id=result.N("chat_id")});if(ready&&!closing)Open(StoreChat(chat));Say(UI("Создано в Telegram"));
            }catch(Exception ex){Error(ex);}finally{busy=false;}
        },true));w.ShowDialog();
    }
    async void ReadOnServer(){
        if(current==0||!chats.TryGetValue(current,out var c)){Say(UI("Выберите чат"));return;}
        long chat=current;var ids=messages.Values.Where(m=>!m.B("is_outgoing")&&m["scheduling_state"]==null).Select(m=>m.N("id")).Where(id=>id>0).ToArray();
        if(ids.Length==0){Say("Нет загруженных входящих сообщений");return;}
        if(MessageBox.Show(this,L($"Mark loaded messages in “{c.Title}” as read on Telegram?",$"Отметить загруженные сообщения чата «{c.Title}» прочитанными на сервере?"),L("Read on Server","Подтверждение прочтения"),MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        try{await td.Ask("viewMessages",new{chat_id=chat,message_ids=ids,source=Obj("messageSourceChatHistory"),force_read=true});Say(UI("Прочитано на сервере"));}catch(Exception ex){Error(ex);}
    }
    void EditFolders(){
        var body=new StackPanel{Margin=new Thickness(20)};var w=AyuActionWindow(UI("Папки"),body);
        foreach(var pair in folders.ToArray()){
            long id=pair.Key;var row=new StackPanel{Margin=new Thickness(0,0,0,12)};body.Children.Add(row);
            var name=Entry(row,UI("Название папки"),pair.Value);
            row.Children.Add(Act(UI("Сохранить"),async()=>{
                if(string.IsNullOrWhiteSpace(name.Text))return;
                try{
                    var folder=await td.Ask("getChatFolder",new{chat_folder_id=id});
                    folder["name"]=Obj("chatFolderName",new{text=Obj("formattedText",new{text=name.Text.Trim(),entities=Array.Empty<object>()}),animate_custom_emoji=false});
                    await td.Ask("editChatFolder",new{chat_folder_id=id,folder});Say(UI("Папка сохранена"));
                }catch(Exception ex){Error(ex);}
            }));
        }
        if(folders.Count==0)body.Children.Add(Txt(UI("Папок пока нет")));
        var title=Entry(body,UI("Название новой папки"),"");var checks=new List<CheckBox>();
        body.Children.Add(Txt(UI("Выберите чаты"),14,true));
        foreach(var c in chats.Values.Where(c=>c.Order>0).OrderBy(c=>c.Title)){
            var check=new CheckBox{Content=c.Title,Tag=c.Id,Foreground=(Brush)FindResource("Ink"),Margin=new Thickness(0,4,0,4)};checks.Add(check);body.Children.Add(check);
        }
        bool creating=false;
        body.Children.Add(Act(UI("Создать папку"),async()=>{
            var name=title.Text.Trim();var ids=checks.Where(x=>x.IsChecked==true).Select(x=>(long)x.Tag).ToArray();
            if(name.Length==0||ids.Length==0){MessageBox.Show(w,UI("Укажите название и выберите хотя бы один чат."));return;}
            if(creating||MessageBox.Show(w,L($"Create folder “{name}”?",$"Создать папку «{name}»?"),UI("Новая папка"),MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
            creating=true;
            try{
                var folder=Obj("chatFolder",new{name=Obj("chatFolderName",new{text=Obj("formattedText",new{text=name,entities=Array.Empty<object>()}),animate_custom_emoji=false}),color_id=-1,pinned_chat_ids=Array.Empty<long>(),included_chat_ids=ids,excluded_chat_ids=Array.Empty<long>()});
                await td.Ask("createChatFolder",new{folder});w.Close();Say(UI("Папка создана"));
            }catch(Exception ex){Error(ex);}finally{creating=false;}
        },true));w.ShowDialog();
    }
}
