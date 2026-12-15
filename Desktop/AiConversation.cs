using System.Threading;
using System.Windows.Threading;
namespace Zephyr;
public partial class Main {
    record ConversationSetting(bool Daily=false,int Hour=12,int Minute=0,string Instruction="",long Until=0,string LastDay="");
    Dictionary<long,ConversationSetting> Conversations()=>Restore("ai-conversations",new Dictionary<long,ConversationSetting>());
    readonly Dictionary<long,CancellationTokenSource> conversationJobs=new();
    DispatcherTimer conversationTimer;
    void InitAiConversation(){
        if(test||conversationTimer!=null)return;
        conversationTimer=new DispatcherTimer{Interval=TimeSpan.FromMinutes(1)};
        conversationTimer.Tick+=(_,_)=>ConversationTick();conversationTimer.Start();ConversationTick();
    }
    void StopAiConversation(){
        conversationTimer?.Stop();conversationTimer=null;
        foreach(var job in conversationJobs.Values.ToArray())job.Cancel();
        conversationJobs.Clear();
    }
    void CancelAiConversation(long chat){if(conversationJobs.Remove(chat,out var job))job.Cancel();}
    string AiTemporaryInstruction(long chat){
        var c=Conversations().GetValueOrDefault(chat);
        return c!=null&&c.Until>DateTimeOffset.UtcNow.ToUnixTimeSeconds()?c.Instruction:"";
    }
    bool CanStartConversation(long chat)=>ready&&!closing&&opts.Running&&Active("ai_autoreply")&&opts.Replies.TryGetValue(chat,out var mode)&&mode.Kind>0
        &&chats.TryGetValue(chat,out var c)&&CanUseAi(c)&&c.Ttl==0&&!bots.Contains(c.User)&&chat!=me&&chat!=777000;
    void ConversationTick(){
        if(!ready||closing||!opts.Running)return;
        var now=DateTime.Now;var today=now.ToString("yyyy-MM-dd");
        foreach(var pair in Conversations()){
            var s=pair.Value;long chat=pair.Key;
            if(!s.Daily||s.LastDay==today||now.Hour*60+now.Minute<s.Hour*60+s.Minute||!CanStartConversation(chat))continue;
            if(!chats.TryGetValue(chat,out var c)||c.Type!="Личный чат"||opts.Replies[chat].Kind!=2)continue;
            var last=c.Last.N("date");
            if(last>0&&DateTimeOffset.FromUnixTimeSeconds(last).LocalDateTime.Date==now.Date)continue;
            if(c.ServerDraft||chat==current&&Compose.Text.Length>0||drafts.GetValueOrDefault(chat,"").Length>0)continue;
            if(proposals.ContainsKey(chat)||running.ContainsKey(chat)||conversationJobs.ContainsKey(chat))continue;
            var all=Conversations();all[chat]=s with{LastDay=today};Protect("ai-conversations",all);
            _=ConversationDraft(chat,false,true);
        }
    }
    async Task ConversationDraft(long chat,bool start,bool daily=false){
        if(!CanStartConversation(chat)||conversationJobs.ContainsKey(chat)||running.ContainsKey(chat)||proposals.ContainsKey(chat))return;
        var owner=me;var mode=opts.Replies[chat];var config=AiChatSetting(chat);
        var job=new CancellationTokenSource();conversationJobs[chat]=job;
        bool Valid()=>!job.IsCancellationRequested&&me==owner&&CanStartConversation(chat)&&opts.Replies.GetValueOrDefault(chat)==mode
            &&(!daily||Conversations().GetValueOrDefault(chat,new()).Daily);
        try{
            var instruction=AiTemporaryInstruction(chat);
            var prompt=opts.SystemPrompt+"\n"+mode.Prompt+"\n"+instruction+"\n"+(start?"Предложи короткое приветствие для начала диалога.":"Предложи короткую естественную реплику, чтобы освежить разговор.")+" Верни только текст черновика.";
            var lines=new List<Line>{new("system",prompt)};
            var style=AiStylePrompt(chat);
            if(style!="")lines.Add(new("system",style));
            if(!start&&mode.Context>0){
                var history=await td.Ask("getChatHistory",new {chat_id=chat,from_message_id=0,offset=0,limit=Math.Min(mode.Context,30)});
                if(!Valid())return;
                foreach(var m in history.A("messages").Reverse())if(m["content"].Kind()=="messageText"&&CanSendToAi(m,chat)&&!Hidden(m)&&!Sensitive(Summary(m["content"])))
                    lines.Add(new(m.B("is_outgoing")?"assistant":"user",Summary(m["content"]).TakeText(800)));
            }
            lines.Add(new("user",start?"Подготовь приветствие.":"Подготовь реплику для продолжения разговора."));
            if(!Valid())return;
            var answer=await Complete(lines,job.Token,null,config.Model,Math.Clamp(config.Temperature,0,10)/10d);
            if(!Valid()||proposals.ContainsKey(chat))return;
            proposals[chat]=answer;ShowDraft();Record(chat,"черновик готов");
        }catch(OperationCanceledException){}catch(Exception ex){if(!closing)Record(chat,"черновик не создан · "+ex.Message.TakeText(80));}
        finally{if(conversationJobs.GetValueOrDefault(chat)==job)conversationJobs.Remove(chat);job.Dispose();}
    }
    void AiConversationPage(Window owner,long chat){
        if(!chats.TryGetValue(chat,out var c)||!CanUseAi(c)||c.Ttl!=0)return;
        if(!CanStartConversation(chat)){MessageBox.Show(owner,"Включите обработку и выберите режим этого чата в настройках автоответчика.");return;}
        var saved=Conversations().GetValueOrDefault(chat,new());
        var w=Sheet(owner,"Общение · "+c.Title,480,500);var p=new StackPanel{Margin=new Thickness(20)};w.Content=new ScrollViewer{Content=p};
        p.Children.Add(Txt("Действия создают черновики для проверки. История чата передаётся серверу только в пределах выбранного контекста.",13));
        Row(p,Act("Начать диалог",async()=>{w.Close();await ConversationDraft(chat,true);}),Act("Освежить тему",async()=>{w.Close();await ConversationDraft(chat,false);}));
        var instruction=Entry(p,"Временная инструкция для чата",saved.Instruction,true);
        var days=Entry(p,"Срок инструкции в днях", "3");
        var daily=Toggle(p,"Ежедневный черновик",saved.Daily);
        var time=Entry(p,"Время ежедневно · ЧЧ:ММ",$"{saved.Hour:00}:{saved.Minute:00}");
        p.Children.Add(Act("Сохранить",()=>{
            if(!int.TryParse(days.Text,out var d)||d<1||d>365||!TimeSpan.TryParse(time.Text,out var t)||t<TimeSpan.Zero||t>=TimeSpan.FromDays(1)){MessageBox.Show(w,"Проверьте срок и время.");return;}
            if(daily.IsChecked==true&&!saved.Daily&&MessageBox.Show(w,"Разрешить ежедневное создание черновика с передачей выбранного контекста ИИ-серверу? Отправка сообщения выполняется вручную.","Ежедневный черновик",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            if(daily.IsChecked==true&&(c.Type!="Личный чат"||!opts.Replies.TryGetValue(chat,out var mode)||mode.Kind!=2)){MessageBox.Show(w,"Ежедневный черновик доступен для личного чата в автоматическом режиме.");return;}
            var all=Conversations();var text=instruction.Text.Trim();var until=DateTimeOffset.UtcNow.AddDays(d).ToUnixTimeSeconds();
            all[chat]=saved with{Daily=daily.IsChecked==true,Hour=t.Hours,Minute=t.Minutes,Instruction=text,Until=until};Protect("ai-conversations",all);CancelAiConversation(chat);CancelReply(chat);w.Close();
        },true));w.ShowDialog();
    }
}
