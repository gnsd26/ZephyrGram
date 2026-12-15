namespace Zephyr;
public partial class Main {
    void StopAuto(){
        opts.Running=false;StopAiConversation();CancelAll();proposals.Clear();ShowDraft();
    }
    void AssistantPage(Window w,Panel body,Action<int> go){
        var p=Card(body,"Подключение","Совместимый с OpenAI сервер. Ключ хранится под защитой Windows. HTTPS или локальный HTTP.");
        var host=Entry(p,"Сервер, например https://example.org/v1",opts.Host);
        p.Children.Add(Txt("Ключ API · не передавайте его собеседникам",13,true));
        var key=new PasswordBox{Password=opts.Token,Padding=new Thickness(9),Background=BrushOf("AyuField"),Foreground=BrushOf("Ink"),BorderThickness=new Thickness(0)};
        p.Children.Add(key);
        var model=Entry(p,"Модель",opts.Model);
        var prompt=Entry(p,"Инструкция ассистенту и автоответчику",opts.SystemPrompt,true);
        var info=Txt("");
        bool Save(){
            try{
                var url=BaseUrl(host.Text);
                if(opts.Host.Length>0&&url!=opts.Host&&key.Password!=""&&key.Password==opts.Token)
                    throw new IOException("Для нового сервера укажите новый ключ или очистите поле.");
                if(url!=opts.Host||opts.Token!=key.Password||opts.Model!=model.Text.Trim())StopAuto();
                CancelAll();opts.Host=url;opts.Token=key.Password.Trim();opts.Model=model.Text.Trim();opts.SystemPrompt=prompt.Text;SaveOptions();Sub();
                info.Text="Сохранено";return true;
            }catch(Exception e){info.Text=e.Message;return false;}
        }
        Row(p,Act("Сохранить",()=>Save(),true),Act("Список моделей",async()=>{
            if(!Save())return;
            try{
                var result=await CallAi("/models",null,default);
                var names=result.A("data").Select(n=>n.S("id")).Where(n=>n.Length>0).ToArray();
                if(names.Length==0)throw new IOException("Сервер вернул пустой список");
                model.Text=names[0];Select(p,"Выберите модель и сохраните",names,0,i=>model.Text=names[i]);
            }catch(Exception e){info.Text=e.Message;}
        }),Act("Автоответчик",()=>go(5)));
        p.Children.Add(info);
        var q=Card(body,"Личный ассистент","Запрос и последние 40 реплик отправляются настроенному серверу. Ответы видны только здесь.");
        var dialog=Entry(q,"Диалог",string.Join("\n\n",opts.Dialog.TakeLast(40).Select(l=>(l.role=="user"?"Вы":"ИИ")+" · "+l.content)),true);
        dialog.IsReadOnly=true;dialog.MinHeight=145;dialog.ScrollToEnd();
        var input=Entry(q,"Запрос","",true);
        var status=Txt("");bool busy=false;
        Row(q,Act("Спросить",async()=>{
            if(busy||input.Text.Trim()==""||!Save())return;
            busy=true;status.Text="Ожидание ответа…";
            try{
                var message=new Line("user",input.Text.Trim());
                var lines=new List<Line>{new("system",opts.SystemPrompt)};lines.AddRange(opts.Dialog.TakeLast(39));lines.Add(message);
                var response=await Complete(lines,default);
                opts.Dialog.Add(message);opts.Dialog.Add(new("assistant",response));opts.Dialog=opts.Dialog.TakeLast(200).ToList();SaveOptions();
                dialog.AppendText("\nВы · "+message.content+"\nИИ · "+response+"\n");dialog.ScrollToEnd();input.Clear();status.Text="";
            }catch(Exception ex){status.Text=ex.Message;}finally{busy=false;}
        },true),Act("Очистить диалог",()=>{if(!busy){opts.Dialog.Clear();SaveOptions();dialog.Clear();}}));
        q.Children.Add(status);
    }
    void AutoPage(Window w,Panel body,Action<int> go){
        var p=Card(body,"ИИ-автоответчик","Только выбранные чаты, пока клиент запущен. В группах — только упоминания. Входящие сообщения и выбранный контекст передаются вашему ИИ-серверу.");
        if(!Active("ai_autoreply")){
            Row(p,Act("Установить и включить в магазине",()=>go(2),true));CloudMemoryPanel(w,body);return;
        }
        if(opts.Model==""||opts.Host==""){
            Row(p,Act("Настроить сервер и модель",()=>go(4),true));CloudMemoryPanel(w,body);return;
        }
        p.Children.Add(Txt(opts.Host+"  ·  "+opts.Model));
        Toggle(p,"Разрешить обработку выбранных чатов",opts.Running,x=>{
            if(!x)StopAuto();else {opts.Running=true;InitAiConversation();}SaveOptions();Sub();
        });
        Row(p,Act("Настройки ИИ",()=>go(4)),Act("Журнал",()=>go(6)));
        CloudMemoryPanel(w,body);
        var available=chats.Values.Where(c=>CanUseAi(c)&&c.Id!=me&&c.Id!=777000&&!bots.Contains(c.User))
            .OrderByDescending(c=>c.Id==current).ThenByDescending(c=>c.Order).ToArray();
        if(available.Length>0){
            var q=Card(body,"Правила по чатам","Обычный ответ с вашей стороны отменяет ожидающий запрос. При частых сообщениях ответ сохраняется черновиком.");
            var list=Select(q,"Чат",available.Select(c=>c.Title+"   ·   "+c.Id).ToArray());
            list.IsTextSearchEnabled=true;
            var fields=new StackPanel();q.Children.Add(fields);
            void Render(){
                fields.Children.Clear();var c=available[list.SelectedIndex];var mode=opts.Replies.GetValueOrDefault(c.Id,new Mode(1,"",0,6,0,true,false));
                var kind=Select(fields,"Режим",new[]{"Отключён","Только черновик","Отправлять автоматически"},mode.Kind);
                var tone=Select(fields,"Стиль",new[]{"Нейтрально","Дружелюбно","По делу","Сдержанно"},mode.Tone);
                var prompt=Entry(fields,"Контекст и инструкция для этого чата",mode.Prompt,true);
                var language=Entry(fields,"Язык ответа · пусто для автоопределения",mode.Language);
                var gender=Select(fields,"Обращение к собеседнику",new[]{"Без предпочтений","Мужской род","Женский род"},mode.Gender);
                var about=Entry(fields,"О собеседнике · отправляется модели",mode.About,true);
                var notes=Entry(fields,"Заметки для модели · хранятся на этом ПК",mode.Notes,true);
                var delay=Entry(fields,"Пауза в секундах · 2–120",mode.Delay.ToString());
                var memory=Entry(fields,"Предыдущие сообщения для контекста · 0–30",mode.Context.ToString());
                var links=Toggle(fields,"Пропускать ссылки",mode.SkipLinks);
                var shortMsg=Toggle(fields,"Пропускать короткие подтверждения",mode.Short);
                var photo=Toggle(fields,"Передавать фотографии модели",mode.Photos);
                var voice=Toggle(fields,"Распознавать голосовые через сервер",mode.Voices);
                var reactions=Toggle(fields,"В авторежиме разрешить реакцию вместо ответа",mode.Reactions);
                Row(fields,Act("Сохранить для чата",()=>{
                    if(!int.TryParse(delay.Text,out int d)||d<2||d>120||!int.TryParse(memory.Text,out int ctx)||ctx<0||ctx>30){MessageBox.Show(w,"Проверьте паузу и размер контекста.");return;}
                    if(kind.SelectedIndex==2&&MessageBox.Show(w,"Автоматически отправлять ответы от вашего имени в «"+c.Title+"»?","Автоответчик",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
                    CancelReply(c.Id);proposals.Remove(c.Id);
                    if(kind.SelectedIndex==0)opts.Replies.Remove(c.Id);
                    else opts.Replies[c.Id]=new(kind.SelectedIndex,prompt.Text,tone.SelectedIndex,d,ctx,links.IsChecked==true,shortMsg.IsChecked==true,photo.IsChecked==true,voice.IsChecked==true,
                        language.Text.Trim(),gender.SelectedIndex,about.Text,notes.Text,reactions.IsChecked==true);
                    SaveOptions();Sub();go(5);
                },true));
            }
            list.SelectionChanged+=(_,_)=>Render();Render();
        }
        var selected=new HashSet<long>();
        if(opts.Replies.Count>0){
            var bulk=Card(body,"Несколько чатов","Отметьте чаты ниже, затем выберите действие.");
            void ChangeSelected(bool remove){
                if(selected.Count==0)return;
                if(remove&&MessageBox.Show(w,"Удалить выбранные правила вместе с заметками?","Автоответчик",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
                foreach(long id in selected){
                    CancelReply(id);proposals.Remove(id);
                    if(remove)opts.Replies.Remove(id);else opts.Replies[id]=opts.Replies[id] with{Kind=1};
                }
                SaveOptions();Sub();go(5);
            }
            Row(bulk,Act("Только черновики",()=>ChangeSelected(false)),Act("Удалить правила",()=>ChangeSelected(true)));
        }
        foreach(var pair in opts.Replies.ToList()){
            var row=Card(body,chats.GetValueOrDefault(pair.Key)?.Title??pair.Key.ToString(),pair.Value.Kind==1?"Черновик":"Автоматическая отправка");
            Toggle(row,"Выбрать",false,x=>{if(x)selected.Add(pair.Key);else selected.Remove(pair.Key);});
            Row(row,Act("Отключить",()=>{opts.Replies.Remove(pair.Key);CancelReply(pair.Key);proposals.Remove(pair.Key);SaveOptions();Sub();go(5);}));
        }
    }
}
