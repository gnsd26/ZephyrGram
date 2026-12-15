using System.Diagnostics;
using System.Windows.Threading;

namespace Zephyr;
public partial class Main {
    sealed class Phone {
        internal int Id;
        internal long User;
        internal bool Outgoing, Accepted, Muted, Started, Ended;
        internal Window Window;
        internal bool Video,CameraOn;
        internal Button Camera,AudioOnly;
        internal Image Picture;
        internal int Drawing;
        internal TextBlock Status, Time, Keys;
        internal Button Answer, Mute, Hang;
        internal readonly Stopwatch Duration=new();
        internal readonly DispatcherTimer Clock=new(){Interval=TimeSpan.FromSeconds(1)};
        internal readonly Queue<byte[]> Early=new();
        internal Task Work=Task.CompletedTask;
        internal AudioWorker Engine;
        internal DateTime LastProgress=DateTime.UtcNow;
        internal int Queued;
    }
    Phone phone;
    bool InCall=>phone!=null||InGroup;
    Task releasingAudio=Task.CompletedTask;
    readonly HashSet<int> endedCalls=new();
    static string Elapsed(Phone p)=>p.Duration.Elapsed.ToString(@"hh\:mm\:ss");
    static JsonObject AudioProtocol(){
        var protocol=CallEngine.GetProtocol();
        if(protocol.Kind()!="callProtocol"||protocol.A("library_versions").Count==0)
            throw new IOException("Нет совместимого протокола звонков.");
        return protocol;
    }
    void Dial(object sender,RoutedEventArgs e){
        if(!chats.TryGetValue(current,out var c)||!Peer(c)||c.SecretId!=0)return;
        StartAudioCall(c);
    }
    async void StartAudioCall(Chat c,bool video=false){
        if(!Peer(c)||c.SecretId!=0||test||closing||!ready)return;
        if(phone!=null){phone.Window.WindowState=WindowState.Normal;phone.Window.Activate();return;}
        if(InGroup){Say("Сначала выйдите из группового звонка");return;}
        if(RecordingVoice||roundWindow!=null){Say("Сначала завершите запись голосового сообщения");return;}
        string devices=video?"камера и микрофон":"микрофон";
        if(MessageBox.Show(this,$"Позвонить «{c.Title}»? После ответа включатся {devices} Windows.",video?"Видеозвонок":"Аудиозвонок",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes||InCall||closing||roundWindow!=null||RecordingVoice)return;
        var p=OpenPhone(c.User,0,true,video);
        try{
            var protocol=await Task.Run(AudioProtocol);
            if(p.Ended)return;
            var result=await td.Ask("createCall",new{user_id=c.User,protocol,is_video=video});
            int id=(int)result.N("id");
            if(p.Ended){if(!endedCalls.Contains(id))DiscardPhone(id,false,0,video);return;}
            if(id==0||p.Id!=0&&p.Id!=id)throw new IOException("Ошибка идентификатора звонка");
            p.Id=id;
        }catch(Exception ex){if(!p.Ended)Finish(p,"Вызов не удался · "+CallError(ex),true,true);}
    }
    static string CallError(Exception ex)=>ex switch{
        DllNotFoundException or BadImageFormatException or EntryPointNotFoundException=>"проверьте библиотеку NTgCalls и среду Visual C++ x64",
        TimeoutException=>"истекло время ожидания",
        IOException when ex.Message.Contains("PRIVACY")=>"ограничения приватности собеседника",
        _=>"проверьте сеть и аудиоустройства Windows"
    };
    Phone OpenPhone(long user,int id,bool outgoing,bool video=false){
        StopVoicePlayback();
        var p=phone=new Phone{Id=id,User=user,Outgoing=outgoing,Accepted=outgoing,Video=video,CameraOn=video&&outgoing};
        string name=users.GetValueOrDefault(user,chats.Values.FirstOrDefault(c=>c.User==user)?.Title??"Контакт Telegram");
        // Palette from Android VoIpGradientLayout.bgBlueGreenDark.
        var gradient=new LinearGradientBrush(new GradientStopCollection{
            new(ChatColor(0x2d60d6),0),new(ChatColor(0x2c6adf),.28),new(ChatColor(0x009595),.76),new(ChatColor(0x0291c9),1)},55);
        var w=p.Window=new Window{Width=video?570:430,Height=Math.Min(665,SystemParameters.WorkArea.Height),
            MinHeight=Math.Min(450,SystemParameters.WorkArea.Height),MinWidth=380,Background=gradient,
            WindowStartupLocation=WindowStartupLocation.CenterScreen,Title=video?"ZephyrGram  ·  Видеозвонок":"ZephyrGram  ·  Аудиозвонок",FontFamily=FontFamily};
        var layout=new Grid();w.Content=layout;
        if(video){
            p.Picture=new Image{Stretch=Stretch.Uniform};
            layout.Children.Add(p.Picture);
        }
        var overlay=new Grid{Background=new LinearGradientBrush(new GradientStopCollection{
            new(Color.FromArgb(95,0,10,26),0),new(Colors.Transparent,.37),new(Colors.Transparent,.56),new(Color.FromArgb(140,0,12,28),1)},90)};
        layout.Children.Add(overlay);
        var body=new StackPanel{Margin=new Thickness(10,32,10,0),VerticalAlignment=VerticalAlignment.Top};overlay.Children.Add(body);
        TextBlock Line(string value,int size,bool bold=false){
            var t=Txt(value,size,bold);t.TextAlignment=TextAlignment.Center;t.Foreground=Brushes.White;
            t.MaxWidth=340;t.Margin=new Thickness(0,2,0,3);body.Children.Add(t);return t;
        }
        Line(name.TakeText(28),27,true).MaxHeight=65;
        p.Status=Line(outgoing?"Вызов…":video?"Входящий видеозвонок":"Входящий звонок",16);
        p.Time=Line("",15);
        var avatar=new Grid{Width=140,Height=140,Margin=new Thickness(0,0,0,39)};
        var photo=chats.Values.FirstOrDefault(c=>c.User==user)?.Avatar;
        avatar.Children.Add(new System.Windows.Shapes.Ellipse{Fill=photo==null?AvatarPaint(user):new ImageBrush(photo){Stretch=Stretch.UniformToFill}});
        if(photo==null)avatar.Children.Add(new TextBlock{Text=Initials(name),Foreground=Brushes.White,FontSize=50,FontWeight=FontWeights.SemiBold,
            VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center});
        overlay.Children.Add(avatar);
        p.Picture?.SetValue(FrameworkElement.TagProperty,avatar);
        var bottom=new StackPanel{VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(0,0,0,34)};
        overlay.Children.Add(bottom);
        p.Keys=new TextBlock{Text=video?"Камера и микрофон Windows":"Микрофон Windows",Foreground=Brushes.White,FontSize=14,
            Margin=new Thickness(0,0,0,23),TextAlignment=TextAlignment.Center};
        bottom.Children.Add(p.Keys);
        var row=Row(bottom);row.HorizontalAlignment=HorizontalAlignment.Center;
        p.Answer=Act(video?"С камерой":"Принять",()=>AnswerCall(p,video),true);
        p.AudioOnly=Act("Без камеры",()=>AnswerCall(p,false));p.AudioOnly.Visibility=ShowIf(video&&!outgoing);
        p.Camera=Act("Выключить камеру",()=>{
            if(p.Ended)return;
            bool next=p.CameraOn=!p.CameraOn;
            p.Camera.Tag=next?"\uE714":"\uE8EA";p.Camera.Content=next?"Выключить камеру":"Включить камеру";
            if(p.Started)EngineWork(p,()=>p.Engine.SetCamera(next));
        });
        p.Camera.Visibility=ShowIf(video&&outgoing);p.Answer.Visibility=ShowIf(!outgoing);
        p.Mute=Act("Выключить микрофон",()=>{
            if(p.Ended)return;
            bool next=p.Muted=!p.Muted;
            p.Mute.Tag=next?"\uEC54":"\uE720";p.Mute.Content=next?"Включить микрофон":"Выключить микрофон";
            if(p.Started)EngineWork(p,()=>p.Engine.SetMuted(next));
        });
        p.Mute.Visibility=ShowIf(outgoing);
        p.Hang=Act(outgoing?"Отмена":"Отклонить",()=>Finish(p,"Вызов завершён",true));
        void Control(Button button,string icon,Brush fill=null){
            button.Style=(Style)FindResource("PhoneControl");button.Margin=new Thickness(0);button.Tag=icon;
            if(fill!=null)button.Background=fill;
        }
        Control(p.Answer,video?"\uE714":"\uE717",ChatBrush(0x34c759));Control(p.Hang,"\uE137",ChatBrush(0xff3b30));
        Control(p.AudioOnly,"\uE717");Control(p.Mute,"\uE720");Control(p.Camera,"\uE714");
        row.Children.Add(p.Answer);row.Children.Add(p.AudioOnly);row.Children.Add(p.Camera);row.Children.Add(p.Mute);row.Children.Add(p.Hang);
        w.Closed+=(_,_)=>{if(!p.Ended)Finish(p,"Вызов завершён",true);};
        p.Clock.Tick+=(_,_)=>{
            if(p.Duration.IsRunning)p.Time.Text=Elapsed(p);
            if(!p.Duration.IsRunning&&(DateTime.UtcNow-p.LastProgress).TotalSeconds>75)Finish(p,"Нет соединения",true,true);
        };
        if(test){
            w.WindowStartupLocation=WindowStartupLocation.Manual;w.Left=w.Top=-30000;w.ShowActivated=false;w.ShowInTaskbar=false;
        }
        w.Show();p.Clock.Start();
        if(!outgoing&&!test&&notify){System.Media.SystemSounds.Exclamation.Play();tray?.ShowBalloonTip(5000,"Входящий звонок",name, System.Windows.Forms.ToolTipIcon.Info);}
        return p;
    }
    async void AnswerCall(Phone p,bool camera){
        if(p.Ended||p.Accepted||test||closing)return;
        if(InGroup||RecordingVoice||roundWindow!=null){p.Status.Text="Завершите запись голосового сообщения";return;}
        p.CameraOn=p.Video&&camera;p.Camera.Content=camera?"Выключить камеру":"Включить камеру";
        p.AudioOnly.Visibility=Visibility.Collapsed;p.Camera.Visibility=ShowIf(p.Video);
        p.Accepted=true;p.Answer.Visibility=Visibility.Collapsed;p.Mute.Visibility=Visibility.Visible;p.Hang.Content="Завершить";
        p.Status.Text="Подключение…";p.LastProgress=DateTime.UtcNow;
        try{
            var protocol=await Task.Run(AudioProtocol);
            if(!p.Ended)await td.Ask("acceptCall",new{call_id=p.Id,protocol});
        }catch(Exception ex){if(!p.Ended)Finish(p,CallError(ex),true,true);}
    }
    void CallUpdate(JsonNode call){
        int id=(int)call.N("id");long user=call.N("user_id");
        if(id<=0||endedCalls.Contains(id)||closing||!ready)return;
        var state=call["state"];var type=state.Kind();
        bool outgoing=call.B("is_outgoing");
        var p=phone;
        if(p==null){
            if(outgoing||type!="callStatePending"||user<=0)return;
            if(InGroup){endedCalls.Add(id);DiscardPhone(id,false,0,call.B("is_video"));return;}
            p=OpenPhone(user,id,false,call.B("is_video"));
        }
        if(p.Outgoing!=outgoing||p.User!=user||p.Id!=0&&p.Id!=id)return;
        p.Id=id;
        switch(type){
            case "callStatePending":
                if(outgoing)p.Status.Text=state.B("is_received")?"Идёт гудок…":"Вызов…";
                break;
            case "callStateExchangingKeys":p.Status.Text="Обмен ключами…";p.LastProgress=DateTime.UtcNow;break;
            case "callStateReady":
                if(p.Started||!p.Accepted||test)return;
                p.Started=true;p.LastProgress=DateTime.UtcNow;p.Hang.Content="Завершить";
                p.Keys.Text="Сверьте с собеседником\n"+string.Join("   ",state.A("emojis").Select(x=>x.ToString()));
                p.Status.Text=p.Video?"Настройка видео и звука…":"Настройка звука…";
                var snapshot=call.DeepClone();snapshot["is_video"]=p.Video;bool mute=p.Muted,camera=p.CameraOn;
                EngineWork(p,()=>{
                    var engine=p.Engine=new AudioWorker();
                    engine.SignalingData+=(n,bytes)=>Dispatcher.BeginInvoke(new Action(()=>{
                        if(!p.Ended&&p.Id==n)td.Fire("sendCallSignalingData",new{call_id=n,data=bytes});
                    }));
                    engine.StateChanged+=(n,status)=>Dispatcher.BeginInvoke(new Action(()=>{if(n==p.Id)MediaStateChanged(p,status);}));
                    if(p.Video)engine.Video+=frame=>{
                        if(System.Threading.Interlocked.Exchange(ref p.Drawing,1)!=0)return;
                        Dispatcher.BeginInvoke(new Action(()=>{
                            if(!p.Ended){
                                ((Grid)p.Picture.Tag).Visibility=Visibility.Collapsed;
                                p.Window.Background=ChatBrush(0x191f26);
                                p.Picture.Source=frame;
                            }
                            System.Threading.Volatile.Write(ref p.Drawing,0);
                        }));
                    };
                    engine.Start(snapshot,mute,camera);
                });
                while(p.Early.TryDequeue(out var packet))EnqueueSignal(p,packet);
                break;
            case "callStateHangingUp":Finish(p,"Завершение звонка",false);break;
            case "callStateDiscarded":
                Finish(p,state["reason"].Kind() switch{
                    "callDiscardReasonDeclined"=>"Звонок отклонён","callDiscardReasonMissed"=>"Пропущенный звонок",
                    "callDiscardReasonDisconnected"=>"Соединение прервано",_=>"Звонок завершён"
                },false);break;
            case "callStateError":Finish(p,"Ошибка звонка · "+state["error"].S("message").TakeText(100),false);break;
        }
    }
    void MediaStateChanged(Phone p,CallMediaState status){
        if(p.Ended)return;
        switch(status){
            case CallMediaState.Connected:
                p.Status.Text="Разговор";p.Duration.Start();break;
            case CallMediaState.Failed:Finish(p,p.Video?"Сбой видеосвязи. Проверьте сеть и разрешения камеры и микрофона.":"Не удалось подключить звук",true,true);break;
            case CallMediaState.Closed:Finish(p,"Соединение закрыто",true);break;
            case CallMediaState.Reconnecting:
                p.Duration.Stop();p.LastProgress=DateTime.UtcNow;p.Status.Text="Восстановление связи…";break;
            default:p.Status.Text="Соединение…";break;
        }
    }
    void CallSignal(JsonNode data){
        if(phone is not Phone p||p.Id!=data.N("call_id")||p.Ended)return;
        if(data.S("data").Length>1400000||p.Early.Count+p.Queued>256){Finish(p,"Ошибка обмена данными",true,true);return;}
        try{
            var packet=Convert.FromBase64String(data.S("data"));
            if(!p.Started)p.Early.Enqueue(packet);else EnqueueSignal(p,packet);
        }catch(FormatException){Finish(p,"Неверные данные звонка",true,true);}
    }
    void EnqueueSignal(Phone p,byte[] packet)=>EngineWork(p,()=>p.Engine.ReceiveSignaling(packet));
    void EngineWork(Phone p,Action work){
        p.Queued++;var previousRelease=releasingAudio;
        p.Work=Execute(p.Work);
        async Task Execute(Task previous){
            try{
                await previous;await previousRelease;
                if(!p.Ended)await Task.Run(work);
            }catch(Exception ex){if(!p.Ended)Finish(p,CallError(ex),true,true);}
            finally{p.Queued--;}
        }
    }
    void DiscardPhone(int id,bool failed,int duration,bool video){
        if(!test&&id!=0)td.Fire("discardCall",new{call_id=id,is_disconnected=failed,duration,is_video=video,connection_id="0",invite_link=""});
    }
    void Finish(Phone p,string reason,bool send,bool failed=false){
        if(p.Ended)return;
        p.Ended=true;p.Clock.Stop();p.Duration.Stop();p.Early.Clear();
        if(p.Id!=0)endedCalls.Add(p.Id);
        if(send)DiscardPhone(p.Id,failed,(int)p.Duration.Elapsed.TotalSeconds,p.Video);
        if(phone==p)phone=null;
        if(p.Window.IsVisible)p.Window.Close();
        if(p.Started)releasingAudio=Release(p);
        if(!closing&&!test)Say(reason+(p.Duration.Elapsed.TotalSeconds>=1?" · "+Elapsed(p):""));
        async Task Release(Phone session){
            await session.Work;
            try{await Task.Run(()=>session.Engine?.Dispose());}catch{}
        }
    }
    void EndCall(){if(phone!=null)Finish(phone,"Звонок завершён",true);}
    async Task CallTest(){
        var proto=await Task.Run(AudioProtocol);
        if(proto.N("max_layer")<proto.N("min_layer"))throw new InvalidDataException("Call protocol range");
        await Task.Run(AudioWorker.CheckSessions);
        var call=Obj("call",new{id=77,user_id=2,is_video=false,is_outgoing=false,state=Obj("callStatePending")});
        CallUpdate(call);await Task.Delay(100);
        if(phone==null||phone.Accepted||phone.Started)throw new InvalidDataException("Incoming call consent");
        Capture("call.png",phone.Window);
        CallSignal(Obj("updateNewCallSignalingData",new{call_id=77,data=new byte[]{1,2}}));
        if(phone.Early.Count!=1)throw new InvalidDataException("Early signaling");
        call["state"]=Obj("callStateDiscarded");CallUpdate(call);
        if(InCall)throw new InvalidDataException("Call cleanup");
        call["id"]=78;call["is_video"]=true;call["state"]=Obj("callStatePending");
        CallUpdate(call);
        if(phone==null||!phone.Video||phone.CameraOn||phone.Accepted)throw new InvalidDataException("Camera consent");
        Capture("video-call.png",phone.Window);
        call["state"]=Obj("callStateDiscarded");CallUpdate(call);
    }
}
