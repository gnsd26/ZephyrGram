using System.Xml.Linq;
using System.Globalization;
using Shape=System.Windows.Shapes.Shape;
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
    static readonly (string Name,int[] Colors)[] AndroidWallpapers={
        ("Розово-синий",new[]{0x8dc0eb,0xb9d1ea,0xc6b1ef,0xebd7ef}),
        ("Бирюзово-розовый",new[]{0x97beeb,0xb1e9ea,0xc6b1ef,0xefb7dc}),
        ("Сине-сиреневый",new[]{0x8adbf2,0x888dec,0xe39fea,0x679ced}),
        ("Голубовато-мятный",new[]{0xb0cdeb,0x9fb0ea,0xbbead5,0xb2e3dd}),
        ("Пастельный",new[]{0xdaeac8,0xa2b4ff,0xeccbff,0xb9e2ff}),
        ("Зелёно-голубой",new[]{0xdceb92,0x8fe1d6,0x67a3f2,0x85d685}),
        ("Тёплый коралловый",new[]{0xeaa36e,0xf0e486,0xf29ebf,0xe8c06e}),
        ("Персиково-сиреневый",new[]{0xffc3b2,0xe2c0ff,0xffe7b2,0xf8cece}),
        ("Серо-голубой",new[]{0xd3dfea}),
        ("Светло-оливковый",new[]{0xd2e3a9}),
        ("Песочный",new[]{0xe6ddae}),
        ("Пыльно-розовый",new[]{0xebc0b9}),
        ("Светло-сиреневый",new[]{0xdac2ed})
    };
    static readonly int DefaultOutgoingBubbleColor=0xefffde;
    static Color ChatColor(int rgb)=>Color.FromRgb((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb);
    static Brush ChatBrush(int rgb)=>new SolidColorBrush(ChatColor(rgb));
    static Brush BubbleForeground(int rgb){
        var color=ChatColor(rgb);
        static double Linear(byte channel){
            double value=channel/255d;
            return value<=.04045?value/12.92:Math.Pow((value+.055)/1.055,2.4);
        }
        double luminance=.2126*Linear(color.R)+.7152*Linear(color.G)+.0722*Linear(color.B);
        return luminance>.179?Brushes.Black:Brushes.White;
    }

    BitmapSource wallpaperImage;
    bool wallpaperImageLoaded;
    BitmapSource LoadWallpaperImage(){
        if(wallpaperImageLoaded)return wallpaperImage;
        wallpaperImageLoaded=true;
        try{
            var bytes=Restore<byte[]>("chat-wallpaper",null);
            if(bytes!=null)wallpaperImage=(BitmapSource)Picture(bytes);
        }catch(Exception){
            // Fall back to the selected palette when the saved photo cannot be decoded.
        }
        return wallpaperImage;
    }
    void ImportWallpaperImage(string file){
        const int maxFileSize=25*1024*1024;
        using var stream=File.OpenRead(file);
        if(stream.Length>maxFileSize)throw new IOException("Выберите изображение размером до 25 МБ.");
        var source=BitmapDecoder.Create(stream,BitmapCreateOptions.DelayCreation,BitmapCacheOption.None).Frames[0];
        int width=source.PixelWidth,height=source.PixelHeight;
        bool landscape=width>=height;
        stream.Position=0;
        var resized=new BitmapImage();
        resized.BeginInit();
        resized.CacheOption=BitmapCacheOption.OnLoad;
        if(landscape)resized.DecodePixelWidth=Math.Min(1920,width);
        else resized.DecodePixelHeight=Math.Min(1920,height);
        resized.StreamSource=stream;
        resized.EndInit();
        resized.Freeze();
        var encoder=new JpegBitmapEncoder{QualityLevel=88};
        encoder.Frames.Add(BitmapFrame.Create(resized));
        using var cache=new MemoryStream();
        encoder.Save(cache);
        Protect("chat-wallpaper",cache.ToArray());
        wallpaperImage=resized;
        wallpaperImageLoaded=true;
    }

    int WallpaperPreset=>opts.Bubble>=0&&opts.Bubble<3+AndroidWallpapers.Length?opts.Bubble:0;
    bool DefaultWallpaperPattern=>opts.WallpaperColor==null&&(WallpaperPreset==0||
        WallpaperPreset>=3&&AndroidWallpapers[WallpaperPreset-3].Colors.Length>1);
    Brush ChatWallpaperBackground(){
        if(opts.UseWallpaperImage&&LoadWallpaperImage() is BitmapSource image)
            return new ImageBrush(image){Stretch=Stretch.UniformToFill};
        if(opts.WallpaperColor is int color)return ChatBrush(color);
        int preset=WallpaperPreset;
        if(preset>=3){
            var colors=AndroidWallpapers[preset-3].Colors;
            if(colors.Length==1)return ChatBrush(colors[0]);
            var stops=new GradientStopCollection();
            for(int i=0;i<colors.Length;i++)stops.Add(new GradientStop(ChatColor(colors[i]),(double)i/(colors.Length-1)));
            return new LinearGradientBrush(stops,45);
        }
        return preset switch{
            1=>new LinearGradientBrush(Color.FromRgb(199,226,234),Color.FromRgb(154,200,189),75),
            2=>new LinearGradientBrush(Color.FromRgb(230,216,237),Color.FromRgb(202,180,215),55),
            _=>new LinearGradientBrush(new GradientStopCollection{
                new(Color.FromRgb(219,221,187),0),new(Color.FromRgb(136,184,132),.52),new(Color.FromRgb(107,165,135),1)},30)
        };
    }
    void PaintChatWallpaper(Panel panel,UIElement highlight,Shape pattern){
        if(night&&!opts.UseWallpaperImage&&opts.WallpaperColor==null&&WallpaperPreset==0){
            panel.Background=(Brush)FindResource("AyuBase");highlight.Visibility=Visibility.Collapsed;
            pattern.Visibility=ShowIf(opts.WallpaperPattern==true);
            if(pattern.Visibility==Visibility.Visible)pattern.Fill=Doodles.Value;
            return;
        }
        panel.Background=ChatWallpaperBackground();
        bool hasPhoto=opts.UseWallpaperImage&&LoadWallpaperImage()!=null;
        highlight.Visibility=ShowIf(!hasPhoto&&opts.WallpaperColor==null&&WallpaperPreset==0);
        bool usePattern=!hasPhoto&&(opts.WallpaperPattern??DefaultWallpaperPattern);
        if(usePattern&&pattern.Fill==null)pattern.Fill=Doodles.Value;
        pattern.Visibility=ShowIf(usePattern);
    }
    void PaintWallpaper(){
        Conversation.Background=Brushes.Transparent;
        PaintChatWallpaper(Wallpaper,Wallpaper.Children[0],Pattern);
    }
    static CornerRadius ChatBubbleCorners(int radius,bool mine){
        if(radius<=0)return new CornerRadius(2);
        int tip=Math.Min(3,radius);
        return new CornerRadius(radius,radius,mine?tip:radius,mine?radius:tip);
    }
    void PaintGhost(){
        if(Drawer.Visibility==Visibility.Visible)BuildDrawer();
    }
    void GhostDetails(object sender,MouseButtonEventArgs e){e.Handled=true;Panel(1);}
    void SearchMode(bool active){
        if(active){Query.Focus();Query.SelectAll();}else Query.Clear();
    }
    void ToggleSearch(object s,RoutedEventArgs e){SearchMode(false);Query.Focus();}
    void UpdateTabs()=>DrawFolders();
    void DismissDrawer(object s,MouseButtonEventArgs e)=>Drawer.Visibility=Visibility.Collapsed;
    void ToggleDrawer(object s,RoutedEventArgs e){
        if(Drawer.Visibility==Visibility.Visible){Drawer.Visibility=Visibility.Collapsed;return;}
        BuildDrawer();Drawer.Visibility=Visibility.Visible;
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
