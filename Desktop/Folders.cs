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
    readonly Dictionary<long,string> folderIcons=new();
    long mainUnread,archiveUnread;
    void DrawFolders(){
        FolderTabs.Children.Clear();
        void Add(string name,string icon,long count,bool active,Action handler){
            var grid=new Grid{Width=62,Height=53};
            var fg=BrushOf(active?"Muted":"AyuIcon");
            if(icon is "\uE8B7" or "\uE8F2"){
                var data=icon=="\uE8B7"?"M1 4 Q1 2 3 2 H8 L11 5 H18 Q20 5 20 7 V15 Q20 17 18 17 H3 Q1 17 1 15Z":
                    "M2 9 C2 4 6 1 11 1 C16 1 20 4 20 9 C20 14 16 17 11 17 L3 19 L5 15 Q2 13 2 9Z";
                grid.Children.Add(new System.Windows.Shapes.Path{Data=Geometry.Parse(data),Fill=fg,HorizontalAlignment=HorizontalAlignment.Center,
                    VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,10,0,0)});
            }else grid.Children.Add(new TextBlock{Text=icon,FontFamily=new FontFamily("Segoe MDL2 Assets"),Foreground=fg,HorizontalAlignment=HorizontalAlignment.Center,
                Margin=new Thickness(0,8,0,0),FontSize=20});
            grid.Children.Add(new TextBlock{Text=name,TextAlignment=TextAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis,
                VerticalAlignment=VerticalAlignment.Bottom,Foreground=fg,FontWeight=FontWeights.Normal,Margin=new Thickness(2,0,2,6),FontSize=10.5});
            if(opts.FolderCounts&&count>0)grid.Children.Add(Badge(count));
            var button=new Button{Style=(Style)FindResource("Flat"),Background=BrushOf(active?"AyuPanel":"AyuBase"),Padding=new Thickness(0),Content=grid,ToolTip=name};
            button.Click+=(_,_)=>handler();FolderTabs.Children.Add(button);
        }
        Add(L("All chats","Все чаты"),"\uE8F2",mainUnread,!archive&&!listingContacts&&folderId==0,()=>Tabs(false));
        foreach(var (id,name) in folders){
            string icon=folderIcons.GetValueOrDefault(id) switch{
                "All"=>"\uE8F2","Star" or "Favorite"=>"\uE735","Groups"=>"\uE716","Private"=>"\uE77B","Bots"=>"\uE99A",
                "Channels"=>"\uE789","Work"=>"\uE821","Travel"=>"\uE709","Music"=>"\uE8D6","Home"=>"\uE80F",_=>"\uE8B7"};
            Add(name,icon,folderCounts.GetValueOrDefault(id),id==folderId,()=>{
                Tabs(false);folderId=id;UpdateTabs();ListChats();LoadMore(null,null);
            });
        }
        Add(L("Edit","Изменить"),"\uE9E9",0,false,EditFolders);
    }
    Border Badge(long count)=>new(){
        HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,4,7,0),
        Background=BrushOf("AyuBadge"),BorderBrush=BrushOf("AyuBase"),BorderThickness=new Thickness(1.5),CornerRadius=new CornerRadius(10),Padding=new Thickness(4,0,4,1),
        Child=new TextBlock{Text=count.ToString(),Foreground=Brushes.White,FontSize=10.5,FontWeight=FontWeights.SemiBold}
    };
    void Decorate(){
        var today=DateTime.Today;
        bool season=(today.Month==12&&today.Day>=20)||(today.Month==1&&today.Day<=10);
        if(opts.Holiday==1||opts.Holiday==0&&season)Title+="  ❄";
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
