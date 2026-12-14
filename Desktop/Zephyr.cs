using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Net.Http;

namespace Zephyr;
record Rule(string Pattern,bool Regex,bool Case,long Chat,long Sender,bool Enabled=true);
record HistoryItem(long Chat,long Message,string Name,string Body,string Action,DateTime At);
record Line(string role,string content);
record Mode(int Kind,string Prompt,int Tone,int Delay,int Context,bool SkipLinks,bool Short,bool Photos=false,bool Voices=false,
    string Language="",int Gender=0,string About="",string Notes="",bool Reactions=false);
sealed class Options {
    public bool Offline{get;set;}
    public bool NoTyping{get;set;}
    public bool NoRead{get;set;}
    public bool NoViews{get;set;}
    public bool Seconds{get;set;}
    public bool HideStickerTime{get;set;}
    public bool NoStatus{get;set;}
    public bool ShowId{get;set;}
    public bool Original{get;set;}
    public bool NoShare{get;set;}
    public bool Details{get;set;}=true;
    public bool AutoUpdates{get;set;}=true;
    public bool Updates{get;set;}=true;
    public bool SaveDeleted{get;set;}
    public bool SaveEdited{get;set;}
    public bool Cards{get;set;}=true;
    public bool SaveMenu{get;set;}=true;
    public bool CopyPhoto{get;set;}=true;
    public bool Center{get;set;}
    public int FontSize{get;set;}=15;
    public int PictureSize{get;set;}=320;
    public int StickerSize{get;set;}=150;
    public int SeekSeconds{get;set;}=10;
    public bool AutoPause{get;set;}=true;
    public int TitleMode{get;set;}
    public int DoubleIn{get;set;}
    public int DoubleOut{get;set;}
    public int Bubble{get;set;}
    public int Avatar{get;set;}=23;
    public bool Tray{get;set;}
    public bool FolderCounts{get;set;}=true;
    public int FolderStyle{get;set;}
    public int Holiday{get;set;}
    public bool Snow{get;set;}
    public string Signature{get;set;}="";
    public HashSet<string> Enabled{get;set;}=new();
    public List<Rule> Filters{get;set;}=new();
    public string Host{get;set;}="";
    public string Token{get;set;}="";
    public string Model{get;set;}="";
    public string SystemPrompt{get;set;}="";
    public List<Line> Dialog{get;set;}=new();
    public Dictionary<long,Mode> Replies{get;set;}=new();
    public Dictionary<long,MemoryConsent> CloudMemories{get;set;}=new();
    public bool Running{get;set;}
    public DateTime Checked{get;set;}
}
public partial class Main {
    Options opts=new();
    DesktopStore store;
    string dataFolder;
    List<HistoryItem> journal=new();
    readonly Dictionary<(long,long),string> seen=new();
    readonly HashSet<long> bots=new();
    readonly DispatcherTimer periodic=new(){Interval=TimeSpan.FromHours(3)};
    readonly DispatcherTimer journalTimer=new(){Interval=TimeSpan.FromSeconds(2)};
    readonly DispatcherTimer typingTimer=new(){Interval=TimeSpan.FromSeconds(5)};
    string SafeFile(string name)=>Path.Combine(dataFolder,name+".bin");
    void Protect<T>(string name,T value){
        if(dataFolder==null)return;
        DesktopStore.Atomic(SafeFile(name),ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(value),config.Key,DataProtectionScope.CurrentUser));
    }
    T Restore<T>(string name,T fallback)=>!File.Exists(SafeFile(name))?fallback:
        JsonSerializer.Deserialize<T>(ProtectedData.Unprotect(File.ReadAllBytes(SafeFile(name)),config.Key,DataProtectionScope.CurrentUser));
    bool Active(string id)=>store!=null&&opts.Enabled.Contains(id)&&store.Version(id)>0;
    bool NoRead=>ghost||opts.NoRead;
    bool NoViews=>ghost||opts.NoViews;
    bool NoTyping=>ghost||opts.NoTyping;
    bool Offline=>ghost||opts.Offline;
    void SaveOptions()=>Protect("preferences",opts);
    void LoadFeatures(string root){
        dataFolder=root;Directory.CreateDirectory(root);
        store=new DesktopStore(root);
        opts=Restore("preferences",new Options());
        journal=Restore("history",new List<HistoryItem>());
        ApplyStyle();
        if(test)return;
        journalTimer.Tick+=(_,_)=>FlushJournal();
        periodic.Tick+=async(_,_)=>await RefreshBackground();periodic.Start();
        typingTimer.Tick+=(_,_)=>typingTimer.Stop();
        Compose.TextChanged+=(_,_)=>{
            if(Compose.IsKeyboardFocused&&Compose.Text.Length>0&&!NoTyping&&!typingTimer.IsEnabled&&current!=0&&ready&&editId==0){
                td.Fire("sendChatAction",new {chat_id=current,action=Obj("chatActionTyping")});typingTimer.Start();
            }
        };
        _=RefreshBackground();
    }
    async Task RefreshBackground(){
        if(opts.AutoUpdates)try{await store.Refresh(true);}catch{statusStore="Нет связи с каталогом. Доступны проверенные локальные пакеты.";}
        if(opts.Updates&&DateTime.UtcNow-opts.Checked>TimeSpan.FromDays(1))try{await FindUpdate(false);}catch{}
    }
    async Task FindUpdate(bool manual){
        using var http=new HttpClient(){Timeout=TimeSpan.FromSeconds(12)};
        http.DefaultRequestHeaders.UserAgent.ParseAdd("ZephyrGram-Windows/0.2.13");
        var list=JsonNode.Parse(await http.GetStringAsync("https://api.github.com/repos/gnsd26/ZephyrGram/releases?per_page=100")).AsArray();
        foreach(var release in list){
            var tag=release.S("tag_name");
            if(release.B("draft")||!tag.StartsWith("windows-")||!Version.TryParse(tag.Substring(8),out var version)||!release.A("assets").Any(a=>a.S("name").EndsWith("windows-x64.exe")))continue;
            opts.Checked=DateTime.UtcNow;SaveOptions();
            if(version>new Version(0,2,13)){
                if(MessageBox.Show(this,"Доступна Windows "+version+". Открыть страницу загрузки?","ZephyrGram",MessageBoxButton.YesNo)==MessageBoxResult.Yes)
                    Browse("https://github.com/gnsd26/ZephyrGram/releases/tag/windows-"+version);
            }else if(manual)MessageBox.Show(this,"Установлена последняя версия для Windows.");
            return;
        }
        if(manual)Browse("https://github.com/gnsd26/ZephyrGram/releases");
    }
    void GhostClick(object s,RoutedEventArgs e){
        ghost=!ghost;SavePrefs();ApplyPrivacy();
        Say(ghost?"Призрак включён":"Действуют отдельные настройки приватности");
    }
    void ApplyPrivacy(){
        if(!test){
            td.Fire("setOption",new {name="online",value=Obj("optionValueBoolean",new {value=!Offline})});
            if(NoTyping&&typingTimer.IsEnabled&&current!=0)td.Fire("sendChatAction",new {chat_id=current,action=Obj("chatActionCancel")});
        }
        GhostButton.Content=ghost?"Призрак  ✓":"Призрак";
        GhostButton.Background=ghost?Brushes.DarkSlateBlue:Brushes.AliceBlue;
        GhostButton.Foreground=ghost?Brushes.White:(Brush)FindResource("Accent");
        Sub();
    }
    void ApplyStyle(){
        ApplyPrivacy();
        Brand.Text=opts.TitleMode switch{1=>users.GetValueOrDefault(me,"ZephyrGram"),2=>"Telegram",3 when handles.GetValueOrDefault(me,"")!=""=>"@"+handles[me],_=>"ZephyrGram"};
        Decorate();DrawFolders();
        ChatName.TextAlignment=opts.Center?TextAlignment.Center:TextAlignment.Left;
        Subtitle.TextAlignment=ChatName.TextAlignment;
        Subtitle.Visibility=ShowIf(!opts.NoStatus);
        Conversation.Background=opts.Bubble switch{1=>Brushes.Honeydew,2=>Brushes.Lavender,_=>Brushes.Transparent};
        Compose.FontSize=opts.FontSize;
        Application.Current.Resources["AvatarRadius"]=(double)opts.Avatar;
        ListChats();Draw(false);
    }
    void FlushJournal(){
        journalTimer.Stop();
        if(dataFolder!=null)Protect("history",journal);
    }
    void UpdateHistory(){
        if(!opts.SaveDeleted&&!opts.SaveEdited)seen.Clear();
        else foreach(var m in messages.Values)Remember(m);
    }
    void Remember(JsonNode m){
        if(m==null||(!opts.SaveEdited&&!opts.SaveDeleted)||Hidden(m))return;
        long chat=m.N("chat_id");
        if(!chats.TryGetValue(chat,out var c)||c.Protected||m["self_destruct_type"]!=null||m["content"].B("is_secret")||!m.B("can_be_saved")||m["auto_delete_in"] is JsonNode ttl&&ttl.GetValue<double>()>0)return;
        var body=Summary(m["content"]).TakeText(4096);
        if(body=="")return;
        seen[(chat,m.N("id"))]=body;
        if(seen.Count>5000)seen.Remove(seen.Keys.First());
    }
    void Changed(long chat,long id,JsonNode next){
        if(!seen.Remove((chat,id),out var old))return;
        if(!chats.TryGetValue(chat,out var c)||c.Protected)return;
        if(next!=null){
            string now=Summary(next).TakeText(4096);seen[(chat,id)]=now;
            if(!opts.SaveEdited||old==now)return;
        }else if(!opts.SaveDeleted)return;
        journal.Insert(0,new(chat,id,c.Title,old,next==null?"Удалено":"До правки",DateTime.Now));
        if(journal.Count>1000)journal.RemoveRange(1000,journal.Count-1000);
        if(!journalTimer.IsEnabled)journalTimer.Start();
    }
    bool Hidden(JsonNode message){
        if(message==null||message.B("is_outgoing")||opts.Filters.Count==0)return false;
        string text=Summary(message["content"]).TakeText(4096);
        var sender=message["sender_id"].N("user_id");
        foreach(var f in opts.Filters){
            if(!f.Enabled||f.Chat!=0&&f.Chat!=message.N("chat_id")||f.Sender!=0&&f.Sender!=sender)continue;
            try{
                if(f.Regex?Regex.IsMatch(text,f.Pattern,RegexOptions.NonBacktracking|(f.Case?RegexOptions.None:RegexOptions.IgnoreCase),TimeSpan.FromMilliseconds(50)):
                    text.Contains(f.Pattern,f.Case?StringComparison.Ordinal:StringComparison.OrdinalIgnoreCase))return true;
            }catch(RegexMatchTimeoutException){}
        }
        return false;
    }
    void EndFeatures(){
        periodic.Stop();CancelAll();if(journalTimer.IsEnabled)FlushJournal();
    }
}
