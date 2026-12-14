using System.Windows.Media.Animation;
namespace Zephyr;
public partial class Main {
    readonly Dictionary<long,string> folders=new(),handles=new();
    readonly Dictionary<long,long> folderCounts=new();
    long folderId;
    void PickSticker(object s,RoutedEventArgs e){if(chats.TryGetValue(current,out var c))Collection(c);}
    void SetPositions(Chat c,JsonNode data){
        c.Order=c.ArchiveOrder=0;c.Pinned=false;c.Folders.Clear();
        foreach(var p in data.A("positions"))Position(c,p);
    }
    void DrawFolders(){
        FolderTabs.Children.Clear();
        FolderScroll.Visibility=ShowIf(folders.Count!=0);
        foreach(var (id,name) in folders){
            var count=folderCounts.GetValueOrDefault(id);
            var b=Act(name+(opts.FolderCounts&&count>0?"  "+count:""),()=>{
                Tabs(false);folderId=id;All.Background=Brushes.Transparent;DrawFolders();ListChats();LoadMore(null,null);
            });
            bool active=id==folderId;
            b.FontSize=13;b.Padding=new Thickness(10,6,10,6);
            b.Background=active&&opts.FolderStyle==0?(Brush)FindResource("Accent"):Brushes.Transparent;
            b.Foreground=active?opts.FolderStyle==0?Brushes.White:(Brush)FindResource("Accent"):(Brush)FindResource("Muted");
            FolderTabs.Children.Add(new Border{Child=b,BorderThickness=new Thickness(0,0,0,active&&opts.FolderStyle==1?2:0),BorderBrush=(Brush)FindResource("Accent")});
        }
    }
    void Decorate(){
        var today=DateTime.Today;
        bool season=(today.Month==12&&today.Day>=20)||(today.Month==1&&today.Day<=10);
        if(opts.Holiday==1||opts.Holiday==0&&season)Brand.Text+="  ❄";
        foreach(UIElement old in Snowflakes.Children)old.BeginAnimation(Canvas.TopProperty,null);
        Snowflakes.Children.Clear();
        if(!opts.Snow)return;
        for(int i=0;i<42;i++){
            int size=Random.Shared.Next(3,8);
            var flake=new System.Windows.Shapes.Ellipse{Width=size,Height=size,Fill=Brushes.White,Opacity=.85};
            Snowflakes.Children.Add(flake);
            Canvas.SetLeft(flake,Random.Shared.NextDouble()*Math.Max(820,ActualWidth-324));
            var animation=new DoubleAnimation(-10,Math.Max(800,ActualHeight),TimeSpan.FromSeconds(Random.Shared.Next(10,25))){
                BeginTime=TimeSpan.FromSeconds(-Random.Shared.NextDouble()*22),RepeatBehavior=RepeatBehavior.Forever};
            flake.BeginAnimation(Canvas.TopProperty,animation);
        }
    }
}
