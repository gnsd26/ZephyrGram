using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace Zephyr;
public partial class Main {
    record LocalProfile(string Id,string Path,string Name);
    static List<LocalProfile> LocalProfiles(string home){
        var result=new List<LocalProfile>();
        string Name(string path,string fallback){
            var file=System.IO.Path.Combine(path,"account-name.txt");
            try{var name=File.ReadAllText(file).Trim();return name.Length is >0 and <=80?name:fallback;}catch(IOException){return fallback;}catch(UnauthorizedAccessException){return fallback;}
        }
        result.Add(new("",home,Name(home,"Основной профиль")));
        foreach(var path in Directory.EnumerateDirectories(home,"profile-*")){
            var id=System.IO.Path.GetFileName(path).Substring(8);
            if(!Guid.TryParseExact(id,"N",out _)||(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)continue;
            result.Add(new(id,path,Name(path,"Профиль "+id.Substring(0,8))));
        }
        return result;
    }
    static void ChooseLocalProfile(string home,string id){
        var marker=System.IO.Path.Combine(home,"active-profile.txt");
        if(id==""){if(File.Exists(marker))File.Delete(marker);return;}
        if(!Guid.TryParseExact(id,"N",out var guid))throw new InvalidDataException("Неверный профиль");
        id=guid.ToString("N");var path=System.IO.Path.Combine(home,"profile-"+id);
        if(!Directory.Exists(path)||(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Профиль недоступен");
        DesktopStore.Atomic(marker,Encoding.ASCII.GetBytes(id));
    }
    static LocalProfile CreateLocalProfile(string home,string name){
        name=name.Trim();if(name.Length==0||name.Length>80)throw new InvalidDataException("Введите название до 80 символов");
        var id=Guid.NewGuid().ToString("N");var path=System.IO.Path.Combine(home,"profile-"+id);
        Directory.CreateDirectory(path);DesktopStore.Atomic(System.IO.Path.Combine(path,"account-name.txt"),Encoding.UTF8.GetBytes(name));
        return new(id,path,name);
    }
    void OpenAccounts(){
        if(test||closing)return;
        if(InCall||RecordingVoice||roundWindow!=null){Say("Сначала завершите звонок или запись");return;}
        var w=Sheet(this,"Аккаунты",450,500);var body=new StackPanel{Margin=new Thickness(20)};
        w.Content=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        void Switch(LocalProfile p){
            if(InCall||RecordingVoice||roundWindow!=null||closing){MessageBox.Show(w,"Сначала завершите звонок или запись.");return;}
            if(string.Equals(p.Path,Config.Root,StringComparison.OrdinalIgnoreCase))return;
            if(MessageBox.Show(w,"Переключиться на «"+p.Name+"» и перезапустить приложение?","Смена аккаунта",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            if(InCall||RecordingVoice||roundWindow!=null||closing)return;
            try{ChooseLocalProfile(Config.Home,p.Id);restartProfile=true;w.Close();Close();}catch(Exception ex){Error(ex);}
        }
        void Render(){
            body.Children.Clear();body.Children.Add(Txt("Локальные профили",18,true));
            foreach(var p in LocalProfiles(Config.Home)){
                var selected=string.Equals(p.Path,Config.Root,StringComparison.OrdinalIgnoreCase);
                body.Children.Add(Act(p.Name+(selected?" · текущий":""),()=>Switch(p)));
            }
            body.Children.Add(Txt("Название нового профиля"));var name=new TextBox{MaxLength=80,Margin=new Thickness(0,8,0,8)};body.Children.Add(name);
            body.Children.Add(Act("Добавить аккаунт",()=>{
                if(InCall||RecordingVoice||roundWindow!=null||closing){MessageBox.Show(w,"Сначала завершите звонок или запись.");return;}
                if(string.IsNullOrWhiteSpace(name.Text)){MessageBox.Show(w,"Введите название профиля.");return;}
                if(MessageBox.Show(w,"Создать отдельный профиль «"+name.Text.Trim()+"»? Потребуется настроить API и войти в Telegram.","Новый аккаунт",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                try{var p=CreateLocalProfile(Config.Home,name.Text);Render();Switch(p);}catch(Exception ex){Error(ex);}
            },true));
        }
        try{Directory.CreateDirectory(Config.Home);Render();w.ShowDialog();}catch(Exception ex){Error(ex);}
    }
    static void ProfilesTest(){
        var home=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"ZephyrGram-profiles-test-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(home);
        try{
            var p=CreateLocalProfile(home,"Тест");
            if(LocalProfiles(home).Count!=2||LocalProfiles(home)[1].Name!="Тест"||File.Exists(System.IO.Path.Combine(p.Path,"profile.bin")))throw new InvalidDataException("Profile creation");
            ChooseLocalProfile(home,p.Id);
            if(File.ReadAllText(System.IO.Path.Combine(home,"active-profile.txt"))!=p.Id)throw new InvalidDataException("Profile selection");
            ChooseLocalProfile(home,"");
            if(File.Exists(System.IO.Path.Combine(home,"active-profile.txt"))||!Directory.Exists(p.Path))throw new InvalidDataException("Default profile selection");
        }finally{Directory.Delete(home,true);}
    }
}
