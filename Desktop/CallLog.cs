namespace Zephyr;
public partial class Main {
    static string CallDescription(JsonNode body){
        string kind=body.B("is_video")?"Видеозвонок":"Аудиозвонок";
        long duration=body.N("duration");
        if(duration>0)return kind+" · "+TimeSpan.FromSeconds(duration).ToString(@"hh\:mm\:ss");
        return kind+(body["discard_reason"].Kind() switch{
            "callDiscardReasonDeclined"=>" · отклонён","callDiscardReasonMissed"=>" · нет ответа",
            "callDiscardReasonDisconnected"=>" · связь прервана",_=>""
        });
    }
    void CallLog(){
        var w=Sheet(this,"Звонки и входящие запросы",660,720);
        var body=new StackPanel{Margin=new Thickness(18)};
        w.Content=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        var session=Card(body,"Этот компьютер","Разрешения Telegram для текущего сеанса. Вызов принимается вручную. Передача видео включается только по вашему выбору.");
        var status=Txt("Проверка разрешений…");session.Children.Add(status);
        var log=Card(body,"Журнал звонков");
        var list=new StackPanel();
        var missed=Toggle(log,"Только пропущенные",false);
        var feedback=Txt("");log.Children.Add(feedback);
        log.Children.Add(list);string offset="";int generation=0;
        Button more=null;more=Act("Загрузить ещё",()=>Load(false));log.Children.Add(more);
        async void Load(bool first){
            if(first){list.Children.Clear();offset="";}
            int stamp=++generation;
            more.IsEnabled=false;feedback.Text="Загрузка…";
            try{
                var result=await td.Ask("searchCallMessages",new{offset,limit=30,only_missed=missed.IsChecked==true});
                if(!w.IsVisible||stamp!=generation)return;
                foreach(var message in result.A("messages")){
                    var id=message.N("chat_id");
                    var who=chats.GetValueOrDefault(id);
                    var item=new StackPanel{Margin=new Thickness(0,6,0,6)};
                    item.Children.Add(Txt((message.B("is_outgoing")?"↗  ":"↙  ")+(who?.Title??users.GetValueOrDefault(id,"Контакт")),15,true));
                    item.Children.Add(Txt(Stamp(message,true)+"   ·   "+CallDescription(message["content"]),13));
                    if(who!=null){
                        var actions=Row(item,Act("Открыть чат",()=>{w.Close();Open(who);}));
                        if(Peer(who)&&who.SecretId==0)actions.Children.Add(Act("Позвонить",()=>{w.Close();StartAudioCall(who);}));
                    }
                    list.Children.Add(item);
                }
                feedback.Text=list.Children.Count==0?"Звонков пока нет.":"";
                string next=result.S("next_offset");
                more.Visibility=ShowIf(next!=""&&offset!=next);offset=next;
            }catch(Exception ex){if(stamp==generation)feedback.Text=ex.Message;}
            finally{if(stamp==generation)more.IsEnabled=true;}
        }
        missed.Click+=(_,_)=>Load(true);
        w.Loaded+=async(_,_)=>{
            Load(true);
            try{
                var here=(await td.Ask("getActiveSessions")).A("sessions").FirstOrDefault(n=>n.B("is_current"));
                if(!w.IsVisible||here==null){status.Text="Не удалось проверить разрешения";return;}
                status.Text="";
                void Permission(string caption,string field,string request){
                    var box=Toggle(session,caption,here.B(field));
                    box.Click+=async(_,_)=>{
                        bool value=box.IsChecked==true;
                        box.IsEnabled=false;
                        try{
                            var payload=new JsonObject{["session_id"]=here.S("id"),[field]=value};
                            await td.Ask(request,payload);status.Text="Разрешение обновлено";
                        }catch(Exception ex){box.IsChecked=!value;status.Text=ex.Message;}
                        finally{box.IsEnabled=true;}
                    };
                }
                Permission("Принимать входящие звонки","can_accept_calls","toggleSessionCanAcceptCalls");
                Permission("Принимать новые секретные чаты","can_accept_secret_chats","toggleSessionCanAcceptSecretChats");
            }catch(Exception ex){status.Text=ex.Message;}
        };
        w.ShowDialog();
    }
}
