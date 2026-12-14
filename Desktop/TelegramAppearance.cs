using System.Xml.Linq;
using System.Globalization;
using ShapePath=System.Windows.Shapes.Path;
namespace Zephyr;

public partial class Main {
    static XElement AndroidResource(string name){
        using var stream=typeof(Main).Assembly.GetManifestResourceStream("Android."+name);
        return XElement.Load(stream);
    }
    static readonly Lazy<Brush> Doodles=new(()=>{
        // Use the APK's 1440 × 2960 SVG once, then tile the cached drawing at display resolution.
        var visual=new DrawingVisual();
        using(var dc=visual.RenderOpen()){
            dc.PushTransform(new ScaleTransform(.75,.75));
            var ink=new SolidColorBrush(Color.FromRgb(31,83,49));
            foreach(var path in AndroidResource("Wallpaper").Elements().Where(e=>e.Name.LocalName=="path")){
                var geometry=Geometry.Parse("F1 "+path.Attribute("d").Value);
                geometry.Freeze();dc.DrawGeometry(ink,null,geometry);
            }
            dc.Pop();
        }
        var image=new RenderTargetBitmap(1080,2220,96,96,PixelFormats.Pbgra32);
        image.Render(visual);image.Freeze();
        var tile=new ImageBrush(image){ViewportUnits=BrushMappingMode.Absolute,Viewport=new Rect(0,0,510,1048.33),TileMode=TileMode.Tile,Stretch=Stretch.Fill};
        tile.Freeze();return tile;
    });
    void PaintWallpaper(){
        if(Pattern.Fill==null)Pattern.Fill=Doodles.Value;
        Conversation.Background=Brushes.Transparent;
        Wallpaper.Background=opts.Bubble switch{
            1=>new LinearGradientBrush(Color.FromRgb(199,226,234),Color.FromRgb(154,200,189),75),
            2=>new LinearGradientBrush(Color.FromRgb(230,216,237),Color.FromRgb(202,180,215),55),
            _=>new LinearGradientBrush(new GradientStopCollection{
                new(Color.FromRgb(219,221,187),0),new(Color.FromRgb(136,184,132),.52),new(Color.FromRgb(107,165,135),1)},30)
        };
        Wallpaper.Children[0].Visibility=ShowIf(opts.Bubble==0);
    }
    void PaintGhost(){
        XNamespace android="http://schemas.android.com/apk/res/android";
        var icon=new Canvas{Width=24,Height=24,IsHitTestVisible=false};
        Brush color=ghost?(Brush)FindResource("Accent"):(Brush)FindResource("Ink");
        foreach(var path in AndroidResource(ghost?"GhostOn":"GhostOff").Elements("path")){
            var shape=new ShapePath{Data=Geometry.Parse(path.Attribute(android+"pathData").Value)};
            if(path.Attribute(android+"strokeWidth") is XAttribute width){
                shape.Stroke=color;shape.StrokeThickness=double.Parse(width.Value,CultureInfo.InvariantCulture);
                shape.StrokeLineJoin=PenLineJoin.Round;
            }else shape.Fill=color;
            icon.Children.Add(shape);
        }
        GhostButton.Content=icon;
        GhostButton.ToolTip=(ghost?"Призрак включён":"Призрак выключен")+" · правый щелчок для настройки";
    }
    void GhostDetails(object sender,MouseButtonEventArgs e){e.Handled=true;Panel(1);}
    void SearchMode(bool active){
        SidebarTitle.Visibility=ShowIf(!active);GlobalSearch.Visibility=ShowIf(active);
        if(active){Query.Focus();Query.SelectAll();}else Query.Clear();
    }
    void ToggleSearch(object s,RoutedEventArgs e)=>SearchMode(GlobalSearch.Visibility!=Visibility.Visible);
    void ScrollFolders(object sender,MouseWheelEventArgs e){
        var viewer=(ScrollViewer)sender;
        viewer.ScrollToHorizontalOffset(viewer.HorizontalOffset-e.Delta);e.Handled=true;
    }
    void UpdateTabs(){
        void Tab(Button b,bool selected){
            b.Background=Brushes.Transparent;
            b.Foreground=(Brush)FindResource(selected?"Accent":"Muted");
            var label=new TextBlock{Text=b==Book?"Контакты":archive?"← Чаты":"Чаты"};
            b.Content=new Border{Child=label,Padding=new Thickness(3,9,3,9),
                BorderThickness=new Thickness(0,0,0,3),BorderBrush=selected?b.Foreground:Brushes.Transparent};
            b.Padding=new Thickness(8,0,8,0);
        }
        Tab(All,!listingContacts&&folderId==0);Tab(Book,listingContacts);
    }
    void DismissDrawer(object s,MouseButtonEventArgs e)=>Drawer.Visibility=Visibility.Collapsed;
    void ToggleDrawer(object s,RoutedEventArgs e){
        if(Drawer.Visibility==Visibility.Visible){Drawer.Visibility=Visibility.Collapsed;return;}
        DrawerItems.Children.Clear();
        var name=users.GetValueOrDefault(me,"ZephyrGram");
        DrawerName.Text=name;DrawerAccount.Text=handles.GetValueOrDefault(me,"") is {Length:>0} handle?"@"+handle:"ZephyrGram";
        DrawerInitial.Text=string.IsNullOrWhiteSpace(name)?"Z":StringInfo.GetNextTextElement(name).ToUpperInvariant();
        void Item(string icon,string title,Action handler){
            var row=new StackPanel{Orientation=Orientation.Horizontal};
            row.Children.Add(new TextBlock{Text=icon,FontFamily=new FontFamily("Segoe MDL2 Assets"),FontSize=18,Width=44,Foreground=(Brush)FindResource("Muted"),VerticalAlignment=VerticalAlignment.Center});
            row.Children.Add(new TextBlock{Text=title,FontSize=15,FontWeight=FontWeights.SemiBold});
            var action=new Button{Content=row,Style=(Style)FindResource("Flat"),HorizontalContentAlignment=HorizontalAlignment.Left,
                Padding=new Thickness(20,12,10,12),Foreground=(Brush)FindResource("Ink")};
            action.Click+=(_,_)=>{Drawer.Visibility=Visibility.Collapsed;handler();};DrawerItems.Children.Add(action);
        }
        void Divider()=>DrawerItems.Children.Add(new Border{Height=1,Background=Brushes.Gainsboro,Margin=new Thickness(0,5,0,5)});
        Item("\uE77B","Контакты",()=>Contacts(null,null));
        Item("\uE717","Звонки",CallLog);
        Item("\uE734","Избранное",()=>Saved(null,null));
        Item("\uE7B8",archive?"Все чаты":"Архив",()=>{if(archive)Tabs(false);else Archive();});
        Divider();
        Item("\uE713","Настройки ZephyrGram",()=>Panel(0));
        Item("\uE72E","Призрак",()=>Panel(1));
        Item("\uE74C","Магазин плагинов",()=>Panel(2));
        Item("\uE8BD","История и фильтры",()=>Panel(3));
        Item("\uE8F2","ИИ-ассистент",()=>Panel(4));
        Item("\uE8F5","Автоответчик",()=>Panel(5));
        Divider();
        Item("\uE712","Другие действия",()=>Settings(MenuButton,null));
        Drawer.Visibility=Visibility.Visible;
    }
    static string Initials(string title){
        var parts=title.Split(' ',StringSplitOptions.RemoveEmptyEntries);
        if(parts.Length==0)return "?";
        string a=StringInfo.GetNextTextElement(parts[0]);
        return (a+(parts.Length>1?StringInfo.GetNextTextElement(parts[^1]):"")).ToUpperInvariant();
    }
    static Brush AvatarPaint(long id){
        var pair=new[]{("#F6AB64","#E66A4B"),("#69C9F0","#398ADB"),("#B394EF","#8164D5"),("#8AD77C","#46AF78"),("#FB95BA","#DA5988"),("#6ACEC6","#259DBA"),("#FBCC6B","#EF963E")}[Math.Abs(id)%7];
        var b=new LinearGradientBrush((Color)ColorConverter.ConvertFromString(pair.Item1),(Color)ColorConverter.ConvertFromString(pair.Item2),90);b.Freeze();return b;
    }
}
