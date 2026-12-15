using System.Text.RegularExpressions;
using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using System.Windows.Shapes;
using Forms=System.Windows.Forms;

namespace Zephyr;
public partial class Main {
    static readonly Brush SettingsBackground=SettingsBrush(240,242,245);
    static readonly Brush SettingsDivider=SettingsBrush(228,233,238);
    static readonly Brush SettingsHover=SettingsBrush(244,247,250);
    static readonly Brush SettingsSelection=SettingsBrush(227,241,251);
    static readonly Brush SettingsTrack=SettingsBrush(164,176,188);
    static readonly ControlTemplate SettingsSwitchTemplate=CreateSettingsSwitchTemplate();
    const string SettingsVersion="0.2.13 Preview 5";

    static Brush SettingsBrush(byte red,byte green,byte blue){
        var brush=new SolidColorBrush(Color.FromRgb(red,green,blue));
        brush.Freeze();
        return brush;
    }

    string statusStore="";
    void StoreClick(object s,RoutedEventArgs e)=>Panel(2);
    void AiClick(object s,RoutedEventArgs e)=>Panel(4);
    static TextBlock Txt(string text,int size=14,bool bold=false)=>new(){
        Text=text,TextWrapping=TextWrapping.Wrap,FontSize=size,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
        Foreground=(Brush)Application.Current.FindResource(bold?"Ink":"Muted"),Margin=new Thickness(0,5,0,6)};
    static Button Act(string label,Action action,bool primary=false){
        var b=new Button{Content=label,Margin=new Thickness(0,5,7,5)};
        if(primary)b.Style=(Style)Application.Current.Resources["Primary"];
        b.Click+=(_,_)=>action();return b;
    }
    static StackPanel Card(Panel parent,string title,string hint=""){
        var card=new StackPanel();
        parent.Children.Add(new Border{
            Background=Brushes.White,BorderBrush=SettingsDivider,BorderThickness=new Thickness(0,0,0,1),
            Padding=new Thickness(18,9,18,10),Margin=new Thickness(0,0,0,10),Child=card
        });
        var heading=Txt(title,15,true);
        heading.Foreground=(Brush)Application.Current.FindResource("Accent");
        AutomationProperties.SetHeadingLevel(heading,AutomationHeadingLevel.Level2);
        card.Children.Add(heading);
        if(hint.Length>0)card.Children.Add(Txt(hint,13));
        return card;
    }
    static WrapPanel Row(Panel p,params UIElement[] items){
        var row=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};
        foreach(var item in items)row.Children.Add(item);p.Children.Add(row);return row;
    }
    static CheckBox Toggle(Panel p,string name,bool value,Action<bool> apply=null){
        var label=new TextBlock{Text=name,TextWrapping=TextWrapping.Wrap};
        var b=new CheckBox{
            Content=label,FontSize=14,IsChecked=value,MinHeight=42,Cursor=Cursors.Hand,
            Foreground=(Brush)Application.Current.FindResource("Ink"),Template=SettingsSwitchTemplate
        };
        AutomationProperties.SetName(b,name);
        b.Click+=(_,_)=>apply?.Invoke(b.IsChecked==true);
        p.Children.Add(b);
        return b;
    }

    static ControlTemplate CreateSettingsSwitchTemplate(){
        var row=new FrameworkElementFactory(typeof(Border),"SwitchRow");
        row.SetValue(Border.BackgroundProperty,Brushes.Transparent);
        row.SetValue(Border.BorderBrushProperty,SettingsDivider);
        row.SetValue(Border.BorderThicknessProperty,new Thickness(0,0,0,1));
        row.SetValue(Border.PaddingProperty,new Thickness(0,8,1,8));

        var layout=new FrameworkElementFactory(typeof(DockPanel));
        row.AppendChild(layout);

        var track=new FrameworkElementFactory(typeof(Border),"SwitchTrack");
        track.SetValue(DockPanel.DockProperty,Dock.Right);
        track.SetValue(FrameworkElement.WidthProperty,36d);
        track.SetValue(FrameworkElement.HeightProperty,20d);
        track.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
        track.SetValue(FrameworkElement.MarginProperty,new Thickness(12,0,0,0));
        track.SetValue(Border.CornerRadiusProperty,new CornerRadius(10));
        track.SetValue(Border.BackgroundProperty,SettingsTrack);
        layout.AppendChild(track);

        var thumb=new FrameworkElementFactory(typeof(Border),"SwitchThumb");
        thumb.SetValue(FrameworkElement.WidthProperty,14d);
        thumb.SetValue(FrameworkElement.HeightProperty,14d);
        thumb.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Left);
        thumb.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
        thumb.SetValue(FrameworkElement.MarginProperty,new Thickness(3,0,3,0));
        thumb.SetValue(Border.CornerRadiusProperty,new CornerRadius(7));
        thumb.SetValue(Border.BackgroundProperty,Brushes.White);
        track.AppendChild(thumb);

        var content=new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
        layout.AppendChild(content);

        var template=new ControlTemplate(typeof(CheckBox)){VisualTree=row};
        var hover=new Trigger{Property=UIElement.IsMouseOverProperty,Value=true};
        hover.Setters.Add(new Setter(Border.BackgroundProperty,SettingsHover,"SwitchRow"));
        template.Triggers.Add(hover);
        var focused=new Trigger{Property=UIElement.IsKeyboardFocusedProperty,Value=true};
        focused.Setters.Add(new Setter(Border.BackgroundProperty,SettingsHover,"SwitchRow"));
        template.Triggers.Add(focused);
        var on=new Trigger{Property=ToggleButton.IsCheckedProperty,Value=true};
        on.Setters.Add(new Setter(Border.BackgroundProperty,new DynamicResourceExtension("Accent"),"SwitchTrack"));
        on.Setters.Add(new Setter(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Right,"SwitchThumb"));
        template.Triggers.Add(on);
        var disabled=new Trigger{Property=UIElement.IsEnabledProperty,Value=false};
        disabled.Setters.Add(new Setter(UIElement.OpacityProperty,0.5,"SwitchRow"));
        template.Triggers.Add(disabled);
        return template;
    }
    static TextBox Entry(Panel p,string label,string value="",bool multi=false){
        p.Children.Add(Txt(label,13,true));
        var input=new TextBox{Text=value,AcceptsReturn=multi,TextWrapping=multi?TextWrapping.Wrap:TextWrapping.NoWrap,
            MinHeight=multi?76:36,MaxHeight=156,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Background=SettingsHover,Margin=new Thickness(0,0,0,6)};
        AutomationProperties.SetName(input,label);
        p.Children.Add(input);return input;
    }
    static ComboBox Select(Panel p,string title,string[] items,int selected=0,Action<int> change=null){
        p.Children.Add(Txt(title,13,true));
        var field=new ComboBox{ItemsSource=items,SelectedIndex=selected,MinHeight=34,Padding=new Thickness(10,6,6,6),
            Margin=new Thickness(0,0,0,7),BorderBrush=SettingsDivider,Background=Brushes.White};
        AutomationProperties.SetName(field,title);
        field.SelectionChanged+=(_,_)=>change?.Invoke(field.SelectedIndex);p.Children.Add(field);return field;
    }
    static Window Sheet(Window owner,string title,int width=860,int height=680)=>new(){
        Owner=owner,Title=title,Width=Math.Min(width,SystemParameters.WorkArea.Width),Height=Math.Min(height,SystemParameters.WorkArea.Height),
        MinWidth=Math.Min(560,SystemParameters.WorkArea.Width),MinHeight=Math.Min(400,SystemParameters.WorkArea.Height),
        WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=SettingsBackground,FontSize=15};

    Border SettingsProfile(Brush accent){
        var name=users.GetValueOrDefault(me,"ZephyrGram").Trim();
        if(name.Length==0)name="ZephyrGram";
        var handle=handles.GetValueOrDefault(me,"");
        var initial=System.Globalization.StringInfo.GetNextTextElement(name).ToUpperInvariant();
        var profile=new StackPanel();
        var avatar=new Border{Width=46,Height=46,CornerRadius=new CornerRadius(23),Background=accent,
            HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,0,0,8)};
        if(chats.GetValueOrDefault(me)?.Avatar is ImageSource photo){
            avatar.Background=new ImageBrush(photo){Stretch=Stretch.UniformToFill};
        }else{
            avatar.Child=new TextBlock{Text=initial,FontSize=20,Foreground=Brushes.White,FontWeight=FontWeights.SemiBold,
                HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        }
        profile.Children.Add(avatar);
        var account=Txt(name,16,true);
        account.Margin=new Thickness(0,0,0,4);
        profile.Children.Add(account);
        var subtitle=Txt(handle.Length==0?"ZephyrGram для Windows":"@"+handle,12);
        subtitle.Margin=new Thickness(0);
        profile.Children.Add(subtitle);
        return new Border{Child=profile,Padding=new Thickness(18,18,14,14),BorderBrush=SettingsDivider,
            BorderThickness=new Thickness(0,0,0,1),Margin=new Thickness(0,0,0,8)};
    }

    static ControlTemplate CreateSettingsNavigationTemplate(){
        var selection=new FrameworkElementFactory(typeof(Border));
        selection.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Control.BackgroundProperty));
        var row=new FrameworkElementFactory(typeof(Border),"NavigationRow");
        row.SetValue(Border.PaddingProperty,new Thickness(12,9,10,9));
        selection.AppendChild(row);
        var content=new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
        row.AppendChild(content);
        var template=new ControlTemplate(typeof(Button)){VisualTree=selection};
        var hover=new Trigger{Property=UIElement.IsMouseOverProperty,Value=true};
        hover.Setters.Add(new Setter(Border.BackgroundProperty,SettingsHover,"NavigationRow"));
        template.Triggers.Add(hover);
        var selectedHover=new MultiTrigger();
        selectedHover.Conditions.Add(new System.Windows.Condition(UIElement.IsMouseOverProperty,true));
        selectedHover.Conditions.Add(new System.Windows.Condition(FrameworkElement.TagProperty,true));
        selectedHover.Setters.Add(new Setter(Border.BackgroundProperty,SettingsSelection,"NavigationRow"));
        template.Triggers.Add(selectedHover);
        return template;
    }

    void ChatAppearance(Window owner,Panel body){
        var card=Card(body,"Оформление переписки");
        var preview=new Grid{MinHeight=114,Margin=new Thickness(0,4,0,10),ClipToBounds=true};
        var highlight=new Rectangle{Fill=((Shape)Wallpaper.Children[0]).Fill};
        var texture=new Rectangle{Opacity=Pattern.Opacity};
        var samples=new StackPanel{Margin=new Thickness(14,12,14,12)};
        preview.Children.Add(highlight);
        preview.Children.Add(texture);
        preview.Children.Add(samples);
        card.Children.Add(preview);
        Border Sample(string text,bool mine){
            var bubble=new Border{Child=new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap},Padding=new Thickness(11,7,11,7),
                Margin=new Thickness(0,3,0,3),HorizontalAlignment=mine?HorizontalAlignment.Right:HorizontalAlignment.Left};
            samples.Children.Add(bubble);
            return bubble;
        }
        var incoming=Sample("Привет! Как дела?",false);
        var outgoing=Sample("Отлично, спасибо!",true);
        incoming.Background=Brushes.White;
        incoming.BorderBrush=SettingsDivider;
        incoming.BorderThickness=new Thickness(1);
        var values=CardRange("Размер текста",Math.Clamp(opts.FontSize,12,30),12,30);
        var radius=CardRange("Скругление сообщений",opts.Cards?Math.Clamp(opts.BubbleRadius,0,17):0,0,17);
        Slider CardRange(string label,int value,int min,int max){
            var title=Txt("",13,true);
            card.Children.Add(title);
            var slider=new Slider{Minimum=min,Maximum=max,Value=value,TickFrequency=1,IsSnapToTickEnabled=true,
                SmallChange=1,LargeChange=1,Margin=new Thickness(0,1,0,8)};
            AutomationProperties.SetName(slider,label);
            void ShowValue()=>title.Text=$"{label} · {(int)slider.Value}";
            ShowValue();
            slider.ValueChanged+=(_,_)=>ShowValue();
            card.Children.Add(slider);
            return slider;
        }
        void PaintPreview(){
            PaintChatWallpaper(preview,highlight,texture);
            int amount=(int)radius.Value;
            int rgb=opts.OutgoingBubbleColor??DefaultOutgoingBubbleColor;
            outgoing.Background=ChatBrush(rgb);
            incoming.CornerRadius=ChatBubbleCorners(amount,false);
            outgoing.CornerRadius=ChatBubbleCorners(amount,true);
            ((TextBlock)incoming.Child).FontSize=values.Value;
            ((TextBlock)outgoing.Child).FontSize=values.Value;
            ((TextBlock)outgoing.Child).Foreground=BubbleForeground(rgb);
        }
        values.ValueChanged+=(_,_)=>PaintPreview();
        radius.ValueChanged+=(_,_)=>PaintPreview();
        void Commit(){
            SaveOptions();
            ApplyStyle();
            PaintPreview();
        }
        int? PickColor(int rgb){
            using var dialog=new Forms.ColorDialog{FullOpen=true,Color=System.Drawing.Color.FromArgb(rgb|unchecked((int)0xff000000))};
            return dialog.ShowDialog()==Forms.DialogResult.OK?dialog.Color.ToArgb()&0xffffff:null;
        }
        Row(card,Act("Применить размеры",()=>{
            opts.FontSize=(int)values.Value;
            opts.BubbleRadius=(int)radius.Value;
            opts.Cards=opts.BubbleRadius>0;
            Commit();
        },true),Act("Цвет исходящих",()=>{
            if(PickColor(opts.OutgoingBubbleColor??DefaultOutgoingBubbleColor) is not int color)return;
            opts.OutgoingBubbleColor=color;
            Commit();
        }),Act("Сбросить цвет исходящих",()=>{
            opts.OutgoingBubbleColor=null;
            Commit();
        }));

        var backgrounds=Card(body,"Фон диалога");
        var presets=new[]{"Telegram","Мятный","Лавандовый"}.Concat(AndroidWallpapers.Select(palette=>palette.Name)).ToArray();
        var selected=Select(backgrounds,"Палитра обоев",presets,opts.WallpaperColor==null&&!opts.UseWallpaperImage?WallpaperPreset:-1);
        var currentWallpaper=Txt("",13);
        backgrounds.Children.Add(currentWallpaper);
        var pattern=Toggle(backgrounds,"Показывать узор",false,enabled=>{opts.WallpaperPattern=enabled;Commit();});
        void ShowWallpaper(){
            bool photo=opts.UseWallpaperImage&&LoadWallpaperImage()!=null;
            pattern.IsEnabled=!photo;
            pattern.IsChecked=pattern.IsEnabled&&(opts.WallpaperPattern??DefaultWallpaperPattern);
            currentWallpaper.Text=opts.UseWallpaperImage?(photo?"Фотография":"Фотография недоступна"):
                opts.WallpaperColor is int color?$"Однотонный фон · #{color:X6}":"";
            currentWallpaper.Visibility=ShowIf(currentWallpaper.Text.Length>0);
        }
        void CommitWallpaper(){
            ShowWallpaper();
            Commit();
        }
        selected.SelectionChanged+=(_,_)=>{
            if(selected.SelectedIndex<0)return;
            opts.Bubble=selected.SelectedIndex;
            opts.WallpaperColor=null;
            opts.UseWallpaperImage=false;
            CommitWallpaper();
        };
        Row(backgrounds,Act("Выбрать цвет",()=>{
            if(PickColor(opts.WallpaperColor??0xdbddbb) is not int color)return;
            opts.WallpaperColor=color;
            opts.UseWallpaperImage=false;
            selected.SelectedIndex=-1;
            CommitWallpaper();
        }),Act("Выбрать фотографию",()=>{
            var file=new Microsoft.Win32.OpenFileDialog{
                Filter="Изображения (*.jpg;*.jpeg;*.png;*.bmp)|*.jpg;*.jpeg;*.png;*.bmp"
            };
            if(file.ShowDialog(owner)!=true)return;
            try{
                ImportWallpaperImage(file.FileName);
            }catch(Exception error){
                MessageBox.Show(owner,"Не удалось загрузить изображение. "+error.Message,"ZephyrGram");
                return;
            }
            opts.WallpaperColor=null;
            opts.UseWallpaperImage=true;
            selected.SelectedIndex=-1;
            CommitWallpaper();
        }),Act("Сбросить фон",()=>{
            opts.Bubble=0;
            opts.WallpaperColor=null;
            opts.UseWallpaperImage=false;
            opts.WallpaperPattern=null;
            if(selected.SelectedIndex!=0)selected.SelectedIndex=0;
            else CommitWallpaper();
        }));
        ShowWallpaper();
        PaintPreview();
    }

    void Panel(int start){
        if(store==null)return;
        var w=Sheet(this,"Настройки · ZephyrGram");
        var ink=(Brush)FindResource("Ink");
        var accent=(Brush)FindResource("Accent");
        var root=new Grid{UseLayoutRounding=true};w.Content=root;
        root.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(218)});
        root.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
        var nav=new StackPanel{Background=Brushes.White};
        nav.Children.Add(SettingsProfile(accent));
        var side=new Border{Background=Brushes.White,BorderBrush=SettingsDivider,BorderThickness=new Thickness(0,0,1,0),
            Child=new ScrollViewer{Content=nav,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}};
        root.Children.Add(side);

        var main=new DockPanel();
        Grid.SetColumn(main,1);
        root.Children.Add(main);
        var heading=Txt("",22,true);
        heading.Margin=new Thickness(16,0,16,0);
        heading.VerticalAlignment=VerticalAlignment.Center;
        AutomationProperties.SetHeadingLevel(heading,AutomationHeadingLevel.Level1);
        var header=new Border{Child=heading,MinHeight=54,Background=Brushes.White,BorderBrush=SettingsDivider,
            BorderThickness=new Thickness(0,0,0,1)};
        DockPanel.SetDock(header,Dock.Top);
        main.Children.Add(header);
        var body=new StackPanel{Margin=new Thickness(12,12,12,2)};
        var scroll=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        main.Children.Add(scroll);

        string[] labels={"Оформление","Призрак","Магазин плагинов","История и фильтры","ИИ-ассистент","Автоответчик","Диагностика"};
        string[] icons={"\uE713","\uE72E","\uE719","\uE71C","\uE945","\uE724","\uE9D9"};
        var iconFont=new FontFamily("Segoe MDL2 Assets");
        var navigationTemplate=CreateSettingsNavigationTemplate();
        var buttons=new List<Button>();
        for(int i=0;i<labels.Length;i++){
            int n=i;
            var content=new DockPanel();
            var icon=new TextBlock{Text=icons[i],FontFamily=iconFont,FontSize=17,Width=28,VerticalAlignment=VerticalAlignment.Center};
            content.Children.Add(icon);
            content.Children.Add(new TextBlock{Text=labels[i],TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center});
            var item=Act(labels[i],()=>Go(n));
            item.Content=content;
            item.Template=navigationTemplate;
            item.Margin=new Thickness(7,1,7,1);
            item.MinHeight=42;
            item.FontSize=14;
            AutomationProperties.SetName(item,labels[i]);
            buttons.Add(item);nav.Children.Add(item);
        }
        var footer=Txt(SettingsVersion,12);
        footer.Margin=new Thickness(18,12,12,16);
        nav.Children.Add(footer);
        int section=-1;
        void Go(int index)=>ShowSection(index,0);
        void ShowSection(int index,double offset){
            section=index;
            body.Children.Clear();
            scroll.ScrollToVerticalOffset(offset);
            for(int i=0;i<labels.Length;i++){
                bool selected=i==index;
                buttons[i].Tag=selected;
                buttons[i].Background=selected?SettingsSelection:Brushes.Transparent;
                buttons[i].Foreground=selected?accent:ink;
                buttons[i].FontWeight=selected?FontWeights.SemiBold:FontWeights.Normal;
            }
            heading.Text=labels[index];
            void ShowError(string text)=>MessageBox.Show(w,text,"ZephyrGram");
            void Flag(Panel p,string label,bool value,Action<bool> set)=>Toggle(p,label,value,b=>{set(b);SaveOptions();ApplyStyle();});
            void Choice(Panel p,string label,string[] names,int value,Action<int> set)=>Select(p,label,names,value,n=>{set(n);SaveOptions();ApplyStyle();});
            void Update()=>ShowSection(index,scroll.VerticalOffset);
            if(index==0){
                ChatAppearance(w,body);
                var p=Card(body,"Внешний вид");
                Choice(p,"Заголовок",new[]{"ZephyrGram","Моё имя","Telegram","Мой @username"},opts.TitleMode,x=>opts.TitleMode=x);
                Choice(p,"Вкладки папок",new[]{"Заливка","Подчёркивание","Только текст"},opts.FolderStyle,x=>opts.FolderStyle=x);
                Flag(p,"Счётчики непрочитанных чатов в папках",opts.FolderCounts,x=>opts.FolderCounts=x);
                Choice(p,"Праздничное оформление",new[]{"По календарю","Всегда","Никогда"},opts.Holiday,x=>opts.Holiday=x);
                Flag(p,"Снег в чате",opts.Snow,x=>opts.Snow=x);
                Choice(p,"Форма аватаров",new[]{"Круг","Скруглённый квадрат","Квадрат"},opts.Avatar==23?0:opts.Avatar==10?1:2,x=>opts.Avatar=new[]{23,10,0}[x]);
                Flag(p,"Заголовок чата по центру",opts.Center,x=>opts.Center=x);
                Flag(p,"Показывать ID чата",opts.ShowId,x=>opts.ShowId=x);
                Flag(p,"Скрывать строку статуса",opts.NoStatus,x=>opts.NoStatus=x);
                Flag(p,"Время с секундами",opts.Seconds,x=>opts.Seconds=x);
                Flag(p,"Скрывать время у стикеров",opts.HideStickerTime,x=>opts.HideStickerTime=x);
                var a=Card(body,"Действия и медиа");
                string[] actions={"Нет","Ответить","Копировать","В избранное","Реакция 👍","Сведения","Переслать","Удалить у меня","Изменить свой текст"};
                Choice(a,"Двойной щелчок по входящему",actions,opts.DoubleIn,x=>opts.DoubleIn=x);
                Choice(a,"Двойной щелчок по исходящему",actions,opts.DoubleOut,x=>opts.DoubleOut=x);
                Choice(a,"Размер фото в чате",new[]{"Небольшой","Обычный","Крупный"},(opts.PictureSize-220)/100,x=>opts.PictureSize=220+100*x);
                Choice(a,"Размер стикеров",new[]{"Маленький","Обычный","Большой"},(opts.StickerSize-90)/60,x=>opts.StickerSize=90+60*x);
                int[] seconds={5,10,15,30};
                Choice(a,"Шаг перемотки в секундах",seconds.Select(x=>x.ToString()).ToArray(),Array.IndexOf(seconds,opts.SeekSeconds),x=>opts.SeekSeconds=seconds[x]);
                Flag(a,"Пауза при сворачивании плеера",opts.AutoPause,x=>opts.AutoPause=x);
                Flag(a,"Отправлять фото как файл без сжатия",opts.Original,x=>opts.Original=x);
                Flag(a,"Скрыть пересылку",opts.NoShare,x=>opts.NoShare=x);
                Flag(a,"Показывать «В избранное»",opts.SaveMenu,x=>opts.SaveMenu=x);
                Flag(a,"Показывать «Копировать фото»",opts.CopyPhoto,x=>opts.CopyPhoto=x);
                Flag(a,"Показывать сведения о сообщении",opts.Details,x=>opts.Details=x);
                Flag(a,"Сворачивать в область уведомлений",opts.Tray,x=>opts.Tray=x);
                Flag(a,"Проверять обновления Windows ежедневно",opts.Updates,x=>opts.Updates=x);
            }else if(index==1){
                var p=Card(body,"Режим призрака","Включает все ограничения сразу. Когда режим выключен, действуют отдельные переключатели.");
                Toggle(p,"Призрак",ghost,v=>GhostClick(null,null));
                var q=Card(body,"Отдельные настройки","Ограничения относятся к этому клиенту. Сообщения, реакции и другие сеансы могут выдать активность.");
                Flag(q,"Не отправлять отметки о прочтении",opts.NoRead,x=>opts.NoRead=x);
                Flag(q,"Не показывать «печатает…»",opts.NoTyping,x=>opts.NoTyping=x);
                Flag(q,"Не устанавливать статус «в сети»",opts.Offline,x=>opts.Offline=x);
                Flag(q,"Не отмечать просмотр историй и медиа",opts.NoViews,x=>opts.NoViews=x);
                q.Children.Add(Txt("При отключённом автопрочтении доступна ручная кнопка «Прочитать» в чате."));
            }else if(index==2){
                var p=Card(body,"Windows   ·   "+store.Index.Plugins.Length+" плагинов",store.Status+" · Ed25519 · № "+store.Index.Sequence+"  "+statusStore);
                Toggle(p,"Обновлять установленные плагины каждые 3 часа",opts.AutoUpdates,x=>{opts.AutoUpdates=x;SaveOptions();});
                Row(p,Act("Проверить обновления",async()=>{
                    try{await store.Refresh(true);statusStore="";}catch(Exception ex){statusStore=ex.Message;}
                    if(w.IsVisible&&section==2)Update();
                }),Act("Исходники",()=>Browse("https://github.com/gnsd26/ZephyrGram-Plugins/tree/desktop/windows")));
                foreach(var plugin in store.Index.Plugins){
                    var id=plugin.Id;int installed=store.Version(id);
                    var item=Card(body,plugin.Name+"   ·   v"+plugin.Version,plugin.Info);
                    if(installed==0)Row(item,Act("Установить",()=>{store.Install(id);SaveOptions();Update();},true));
                    else{
                        Toggle(item,"Включён",Active(id),value=>{
                            if(value)opts.Enabled.Add(id);else {opts.Enabled.Remove(id);if(id=="ai_autoreply")StopAuto();}
                            SaveOptions();Sub();Update();
                        });
                        var actions=Row(item);
                        if(installed<plugin.Version)actions.Children.Add(Act("Обновить",()=>{store.Install(id);Update();}));
                        if(id=="ai_autoreply")actions.Children.Add(Act("Настроить",()=>Go(5)));
                        if(id=="outgoing_signature"){
                            var text=Entry(item,"Подпись",opts.Signature,true);
                            item.Children.Add(Act("Сохранить подпись",()=>{opts.Signature=text.Text.Trim();SaveOptions();Update();}));
                        }
                        actions.Children.Add(Act("Удалить",()=>{store.Remove(id);opts.Enabled.Remove(id);if(id=="ai_autoreply")StopAuto();SaveOptions();Sub();Update();}));
                    }
                }
            }else if(index==3){
                var p=Card(body,"Локальная история","Сохраняются доступные тексты, которые этот ПК получил при включённой настройке. До 1000 событий. Защищённые и исчезающие сообщения исключены.");
                Flag(p,"Сохранять удалённые",opts.SaveDeleted,x=>{opts.SaveDeleted=x;UpdateHistory();});
                Flag(p,"Хранить версии до редактирования",opts.SaveEdited,x=>{opts.SaveEdited=x;UpdateHistory();});
                Row(p,Act("Открыть · "+journal.Count,()=>HistoryView(w,0)),Act("Очистить",()=>{
                    if(MessageBox.Show(w,"Очистить локальную историю?","ZephyrGram",MessageBoxButton.YesNo)==MessageBoxResult.Yes){journal.Clear();seen.Clear();UpdateHistory();FlushJournal();Draw(false);Update();}
                }));
                var q=Card(body,"Фильтры","Скрывают входящие сообщения, уведомления и обработку ИИ. Счётчики Telegram не меняются.");
                var pat=Entry(q,"Текст или регулярное выражение");
                var sender=Entry(q,"ID отправителя · необязательно");
                var regex=Toggle(q,"Регулярное выражение",false);
                var exact=Toggle(q,"Учитывать регистр",false);
                var here=Toggle(q,"Только текущий чат",false);here.IsEnabled=current!=0;
                Row(q,Act("Добавить",()=>{
                    var pattern=pat.Text.Trim();long user=0;
                    if(pattern.Length<1||pattern.Length>300||sender.Text!=""&&!long.TryParse(sender.Text,out user)){ShowError("Проверьте текст и ID.");return;}
                    if(regex.IsChecked==true)try{_=new Regex(pattern,RegexOptions.NonBacktracking);}catch{ShowError("Некорректное или неподдерживаемое выражение.");return;}
                    opts.Filters.Add(new(pattern,regex.IsChecked==true,exact.IsChecked==true,here.IsChecked==true?current:0,user));CancelAll();SaveOptions();Update();ApplyStyle();
                }));
                foreach(var f in opts.Filters.ToArray()){
                    var item=Card(body,f.Pattern,"Чат "+(f.Chat==0?"любой":f.Chat)+" · отправитель "+(f.Sender==0?"любой":f.Sender));
                    Toggle(item,"Активен",f.Enabled,x=>{opts.Filters[opts.Filters.IndexOf(f)]=f with{Enabled=x};CancelAll();SaveOptions();ApplyStyle();Update();});
                    Row(item,Act("Удалить",()=>{opts.Filters.Remove(f);SaveOptions();ApplyStyle();Update();}));
                }
            }else if(index==4)AssistantPage(w,body,Go);
            else if(index==5)AutoPage(w,body,Go);
            else{
                var p=Card(body,"ZephyrGram · "+SettingsVersion,Network.Text+" · TDLib 1.8.71 · "+chats.Count+" чатов");
                Row(p,Act("Проверить выпуск",async()=>await Run(()=>FindUpdate(true))));
                Row(p,Act("Сбросить настройки",()=>{
                    if(MessageBox.Show(w,"Сбросить настройки, ключ ИИ, диалог ассистента, фильтры и правила автоответчика? Плагины отключатся. История правок и вход в Telegram сохранятся. Облачные данные останутся в хранилище, а ключи к ним на этом ПК будут сброшены. Для удаления из облака сначала отзовите согласие в настройках автоответчика.","ZephyrGram",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
                    StopAuto();seen.Clear();opts=new Options();ghost=false;notify=true;SavePrefs();SaveOptions();ApplyStyle();Go(0);
                }));
                var log=Card(body,"Автоответчик","В очереди: "+running.Count+". Последние 50 решений без текста сообщений.");
                foreach(var s in activity.Reverse())log.Children.Add(Txt(s,13));
                if(activity.Count==0)log.Children.Add(Txt("Пока нет событий."));
            }
        }
        if(test){
            w.ShowActivated=false;w.ShowInTaskbar=false;w.WindowStartupLocation=WindowStartupLocation.Manual;w.Left=w.Top=-30000;
            w.Loaded+=async(_,_)=>{
                for(int i=0;i<labels.Length;i++){Go(i);await Task.Delay(100);Capture("panel-"+i+".png",w);}
                w.Close();
            };
        }
        Go(start);w.ShowDialog();
    }
}
