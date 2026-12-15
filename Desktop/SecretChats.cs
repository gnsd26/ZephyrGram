namespace Zephyr;
public partial class Main {
    sealed record SecretSession(string State,byte[] Hash);
    readonly Dictionary<long,SecretSession> secretStates=new();
    bool Peer(Chat c)=>c!=null&&c.User>0&&c.User!=me&&c.User!=777000&&!bots.Contains(c.User);
    void ReceiveSecret(JsonNode value){
        var id=value.N("id");
        if(id==0)return;
        var state=value["state"].Kind();
        var key=state=="secretChatStateReady"?Convert.FromBase64String(value.S("key_hash")):Array.Empty<byte>();
        secretStates[id]=new(state,key);
        foreach(var chat in chats.Values.Where(c=>c.SecretId==id)){
            if(chat.Id==current)Sub();
            if(state=="secretChatStateClosed"){
                drafts.Remove(chat.Id);
                if(chat.Id==current){Compose.Clear();CancelContext(null,null);}
            }
        }
        Change();
    }
    void UpdatePrivateHeader(Chat c){
        CallButton.Visibility=ShowIf(Peer(c)&&c.SecretId==0);
        bool secret=c!=null&&c.SecretId!=0;
        PrivacyStrip.Visibility=ShowIf(secret);
        if(!secret){Composer.IsEnabled=true;return;}
        string state=secretStates.GetValueOrDefault(c.SecretId)?.State;
        Composer.IsEnabled=state=="secretChatStateReady";
        PrivacyStrip.Content=state switch{
            "secretChatStateReady"=>"🔒   Сверить ключ   ·   "+(c.Ttl==0?"Таймер выключен":"Таймер "+c.Ttl+" с"),
            "secretChatStateClosed"=>"Секретный чат закрыт",
            "secretChatStatePending"=>"Ожидание подключения собеседника…",
            _=>"Проверка состояния чата…"
        };
    }
    async Task CreateSecret(Chat c){
        if(!Peer(c)||c.SecretId!=0)return;
        if(MessageBox.Show(this,"Начать секретный чат с «"+c.Title+"» на этом ПК? Он доступен только на устройствах участников, на которых создан.","Секретный чат",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
        var data=await td.Ask("createNewSecretChat",new{user_id=c.User});
        Tabs(false);Open(StoreChat(data));
    }
    static string KeyText(byte[] hash)=>string.Join("\n",hash.Take(32).Chunk(8).Select(row=>string.Join(" ",row.Select(b=>b.ToString("X2")))));
    static ImageSource KeyGrid(byte[] hash){
        uint[] colors={0xffffffff,0xffd5e6f3,0xff2d5775,0xff2f99c9};
        var pixels=new uint[144];
        for(int i=0;i<144;i++)pixels[i]=colors[(hash[i/4]>>(2*(i%4)))&3];
        var bmp=BitmapSource.Create(12,12,96,96,PixelFormats.Bgra32,null,pixels,48);
        bmp.Freeze();return bmp;
    }
    void SecretInfo(object s,RoutedEventArgs e){
        if(!chats.TryGetValue(current,out var c)||c.SecretId==0)return;
        var w=Sheet(this,"Секретный чат  ·  "+c.Title,620,740);
        var body=new StackPanel{Margin=new Thickness(20)};
        w.Content=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        var state=secretStates.GetValueOrDefault(c.SecretId);
        var card=Card(body,"Сквозное шифрование","Здесь отключены плагины, экспорт, журнал правок и обработка сообщений ИИ. Содержимое секретных чатов не синхронизируется с другими устройствами.");
        if(state?.State=="secretChatStateReady"){
            if(state.Hash.Length>=32){
                card.Children.Add(Txt("Сравните изображение и код с экраном собеседника при личной встрече или по другому доверенному каналу."));
                if(state.Hash.Length==36){
                    var image=new Image{Source=KeyGrid(state.Hash),Height=156,Width=156,Margin=new Thickness(8)};
                    RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.NearestNeighbor);card.Children.Add(image);
                }
                var code=Txt(KeyText(state.Hash),17,true);code.FontFamily=new FontFamily("Consolas");code.HorizontalAlignment=HorizontalAlignment.Center;card.Children.Add(code);
            }else card.Children.Add(Txt("Отпечаток ключа пока недоступен."));
            int[] seconds=new[]{0,1,2,3,4,5,10,15,30,60,3600,86400,604800,c.Ttl}.Distinct().Order().ToArray();
            var timer=Card(body,"Самоуничтожение","Действует для новых сообщений после прочтения. Изменение увидят оба участника.");
            var field=Select(timer,"Интервал",seconds.Select(n=>n switch{0=>"Выключено",60=>"1 минута",3600=>"1 час",86400=>"1 день",604800=>"1 неделя",_=>n+" с"}).ToArray(),Array.IndexOf(seconds,c.Ttl));
            timer.Children.Add(Act("Применить",async()=>await Run(async()=>{
                int ttl=seconds[field.SelectedIndex];
                await td.Ask("setChatMessageAutoDeleteTime",new{chat_id=c.Id,message_auto_delete_time=ttl});
                c.Ttl=ttl;Sub();w.Close();
            }),true));
        }else card.Children.Add(Txt(PrivacyStrip.Content.ToString()));
        if(state?.State!="secretChatStateClosed")Row(body,Act("Завершить секретный чат",async()=>{
            if(MessageBox.Show(w,"Закрыть этот секретный чат для обоих участников? Возобновить его будет нельзя.","ZephyrGram",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
            await Run(async()=>{await td.Ask("closeSecretChat",new{secret_chat_id=c.SecretId});w.Close();});
        }));
        if(test){
            w.WindowStartupLocation=WindowStartupLocation.Manual;w.Left=w.Top=-30000;w.ShowActivated=false;w.ShowInTaskbar=false;
            w.Loaded+=async(_,_)=>{await Task.Delay(100);Capture("secret.png",w);w.Close();};
        }
        w.ShowDialog();
    }
    void SecretTest(){
        var previous=current;
        var c=StoreChat(Obj("chat",new{id=-2000000001L,type=Obj("chatTypeSecret",new{secret_chat_id=123,user_id=2}),title="Собеседник"}));
        current=c.Id;
        var hash=Enumerable.Range(0,36).Select(i=>(byte)(i*13)).ToArray();
        void State(string state)=>Update(Obj("updateSecretChat",new{secret_chat=Obj("secretChat",new{id=123,state=Obj("secretChatState"+state),key_hash=hash})}));
        State("Pending");
        if(Composer.IsEnabled||!c.Protected||c.Preview!=L("Secret chat","Секретный чат"))throw new InvalidDataException("Pending secret");
        State("Ready");Update(Obj("updateChatMessageAutoDeleteTime",new{chat_id=current,message_auto_delete_time=30}));
        Update(Obj("updateChatHasProtectedContent",new{chat_id=current,has_protected_content=false}));
        if(!Composer.IsEnabled||c.Ttl!=30||!c.Protected||KeyText(hash).Split('\n').Length!=4)throw new InvalidDataException("Secret key");
        SecretInfo(null,null);
        State("Closed");if(Composer.IsEnabled)throw new InvalidDataException("Closed secret");
        chats.Remove(current);current=previous;Sub();
    }
}
