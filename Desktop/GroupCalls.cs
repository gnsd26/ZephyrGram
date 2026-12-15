namespace Zephyr;
public partial class Main {
    sealed class GroupSession {
        internal int Id; internal bool Joined,Closing,Muted=true,CanUnmute=true,Changing,Loading; internal JsonNode Self;
        internal GroupWorker Worker; internal Window Window; internal TextBlock Status,Participants; internal Button Mute;
        internal readonly Dictionary<string,JsonNode> Members=new();
    }
    GroupSession group;
    bool InGroup=>group!=null;
    async void OpenGroup(Chat c){
        if(c==null||closing||!ready||test)return;
        if(InGroup){group.Window?.Activate();return;}
        if(InCall||RecordingVoice||roundWindow!=null){Say("Сначала завершите звонок или запись");return;}
        if(c.Type is not ("Группа" or "Канал")){Say("Откройте группу или канал");return;}
        var g=group=new GroupSession();
        try{
            var chat=await td.Ask("getChat",new{chat_id=c.Id});if(group!=g)return;
            int id=(int)chat["video_chat"].N("group_call_id");
            if(id==0){
                if(MessageBox.Show(this,"Начать голосовой чат в «"+c.Title+"»?","Групповой звонок",MessageBoxButton.YesNo)!=MessageBoxResult.Yes){group=null;return;}
                var created=await td.Ask("createVideoChat",new{chat_id=c.Id,title="",start_date=0,is_rtmp_stream=false});id=(int)created.N("id");
            }else if(MessageBox.Show(this,"Присоединиться к голосовому чату «"+c.Title+"»? Микрофон сначала выключен.","Групповой звонок",MessageBoxButton.YesNo)!=MessageBoxResult.Yes){group=null;return;}
            if(group!=g)return;if(id<=0)throw new IOException("Не получен идентификатор звонка");g.Id=id;
            var info=await td.Ask("getGroupCall",new{group_call_id=id});if(group!=g)return;
            if(!info.B("is_active")||info.B("is_rtmp_stream"))throw new IOException("Этот звонок не поддерживается или ещё не начался");
            g.Window=new Window{Title="Групповой звонок · "+c.Title,Width=420,Height=480,Owner=this,WindowStartupLocation=WindowStartupLocation.CenterOwner};
            var body=new StackPanel{Margin=new Thickness(20)};g.Window.Content=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            body.Children.Add(Txt(c.Title,20,true));
            g.Status=new TextBlock{Text="Подключение…",FontSize=17,TextWrapping=TextWrapping.Wrap};body.Children.Add(g.Status);
            g.Participants=new TextBlock{Text="Загрузка участников…",Margin=new Thickness(0,16,0,16),TextWrapping=TextWrapping.Wrap};body.Children.Add(g.Participants);
            g.Mute=new Button{Content="Включить микрофон",IsEnabled=false};g.Mute.Click+=async (_,_)=>await GroupMute(g);body.Children.Add(g.Mute);
            var leave=new Button{Background=Brushes.Firebrick,Foreground=Brushes.White,Content="Покинуть звонок",Margin=new Thickness(0,10,0,0)};leave.Click+=(_,_)=>EndGroup();body.Children.Add(leave);
            g.Window.Closed+=(_,_)=>{if(group==g)EndGroup();};g.Window.Show();
            g.Worker=new GroupWorker();g.Worker.Event+=n=>Dispatcher.BeginInvoke(new Action(()=>GroupWorkerEvent(g,n)));
            var prepared=await g.Worker.Start(id);if(group!=g)return;
            var joined=await td.Ask("joinVideoChat",new{group_call_id=id,participant_id=(object)null,join_parameters=prepared["parameters"],invite_hash=""});
            if(group!=g){td.Fire("leaveGroupCall",new{group_call_id=id});return;}
            g.Joined=true;g.Worker.Send(new{op="connect",payload=joined.S("text")});GroupPaint(g);GroupMappings(g);
            await GroupLoad(g);
        }catch(Exception ex){if(group==g){EndGroup();Say("Групповой звонок: "+ex.Message);}}
    }
    async Task GroupLoad(GroupSession g){
        if(g.Loading||!g.Joined||group!=g)return;g.Loading=true;
        try{for(int i=0;i<20&&group==g;i++){var info=await td.Ask("getGroupCall",new{group_call_id=g.Id});if(info.B("loaded_all_participants"))break;await td.Ask("loadGroupCallParticipants",new{group_call_id=g.Id,limit=100});}}
        catch(Exception ex)when(ex is IOException or TimeoutException){}finally{g.Loading=false;}
    }
    async Task GroupMute(GroupSession g){
        if(group!=g||!g.Joined||g.Self==null||g.Changing)return;
        bool next=!g.Muted;if(!next&&!g.CanUnmute){g.Status.Text="Организатор не разрешил включить микрофон";return;}
        g.Changing=true;g.Mute.IsEnabled=false;
        try{
            // Stop capture first when muting; start only after server permits unmute.
            if(next)g.Worker.Send(new{op="mute",muted=true});
            await td.Ask("toggleGroupCallParticipantIsMuted",new{group_call_id=g.Id,participant_id=g.Self,is_muted=next});
            if(group!=g||!next&&!g.CanUnmute)return;if(!next)g.Worker.Send(new{op="mute",muted=false});g.Muted=next;GroupPaint(g);
        }catch(Exception ex){g.Muted=true;try{g.Worker.Send(new{op="mute",muted=true});}catch{}g.Status.Text="Микрофон · "+ex.Message;}
        finally{g.Changing=false;if(group==g)GroupPaint(g);}
    }
    void GroupPaint(GroupSession g){if(g.Mute==null)return;g.Mute.Content=g.Muted?"Включить микрофон":"Выключить микрофон";g.Mute.IsEnabled=!g.Changing&&g.Joined&&g.Self!=null&&(g.CanUnmute||!g.Muted);g.Participants.Text="Участников: "+g.Members.Count+"\n"+string.Join("\n",g.Members.Values.Take(20).Select(p=>{var sender=p["participant_id"];long id=sender.N("user_id");return (id!=0?users.GetValueOrDefault(id,"Пользователь "+id):"Канал "+sender.N("chat_id"))+(p.B("is_speaking")?" · говорит":"");}));}
    void GroupWorkerEvent(GroupSession g,JsonNode n){
        if(group!=g||g.Closing)return;
        if(n.S("error")!=""||n.S("state")=="Failed"){Say("Аудиосоединение прервано");EndGroup();return;}
        if(n.S("state")=="Connected")g.Status.Text="Подключено";
        if(n["sources"] is JsonArray){GroupMappings(g);_=GroupLoad(g);}
    }
    void GroupMappings(GroupSession g){
        if(!g.Joined||g.Worker==null||g.Closing)return;
        var mappings=g.Members.Values.Select(p=>new{userId=p["participant_id"].N("user_id"),ssrc=(int)p.N("audio_source_id")}).Where(x=>x.userId!=0&&x.ssrc!=0).ToArray();
        if(mappings.Length>0)try{g.Worker.Send(new{op="mappings",mappings});}catch(IOException){EndGroup();}
    }
    void GroupUpdate(JsonNode update){
        var g=group;if(g==null||g.Closing)return;
        if(update.Kind()=="updateGroupCall"){
            var call=update["group_call"];if(call.N("id")!=g.Id)return;
            if(!call.B("is_active")||call.B("need_rejoin")){Say("Звонок завершён или требуется повторное подключение");EndGroup();return;}
        }else if(update.Kind()=="updateGroupCallParticipant"&&update.N("group_call_id")==g.Id){
            var p=update["participant"];var sender=p["participant_id"];string key=sender.ToJsonString();
            bool changed=!g.Members.TryGetValue(key,out var old)||old.N("audio_source_id")!=p.N("audio_source_id");
            if(p.S("order")==""){changed=g.Members.Remove(key);if(p.B("is_current_user")){EndGroup();return;}}
            else g.Members[key]=p.DeepClone();
            if(p.B("is_current_user")){
                g.Self=sender.DeepClone();g.CanUnmute=!p.B("is_muted_for_all_users")||p.B("can_unmute_self");
                if(p.B("is_muted_for_all_users")&&!g.Muted){g.Muted=true;try{g.Worker?.Send(new{op="mute",muted=true});}catch{}}
            }
            if(changed)GroupMappings(g);GroupPaint(g);
        }
    }
    void EndGroup(){
        var g=group;if(g==null||g.Closing)return;g.Closing=true;group=null;
        if(g.Joined)td.Fire("leaveGroupCall",new{group_call_id=g.Id});
        if(g.Window?.IsVisible==true)g.Window.Close();g.Window=null;
        var worker=g.Worker;if(worker!=null)releasingAudio=Task.WhenAll(releasingAudio,Task.Run(()=>worker.Dispose()));
    }
    async Task GroupTest(){
        var session=group=new GroupSession{Id=123456789};
        try{
            var participant=Obj("groupCallParticipant",new{participant_id=Obj("messageSenderUser",new{user_id=me}),audio_source_id=1256,
                order="1",is_current_user=true,is_muted_for_all_users=true,can_unmute_self=false});
            GroupUpdate(Obj("updateGroupCallParticipant",new{group_call_id=session.Id,participant}));
            if(session.Members.Count!=1||session.Self.N("user_id")!=me||session.CanUnmute||!session.Muted)throw new InvalidDataException("Group consent");
            participant["order"]="";
            GroupUpdate(Obj("updateGroupCallParticipant",new{group_call_id=session.Id,participant}));
            if(InGroup)throw new InvalidDataException("Group departure");
        }finally{EndGroup();}
        using var worker=new GroupWorker();var result=await worker.Start(123456789);if(result["parameters"].N("audio_source_id")==0||result["parameters"].S("payload")=="")throw new InvalidDataException("Пустые параметры группового звонка");
    }
}
