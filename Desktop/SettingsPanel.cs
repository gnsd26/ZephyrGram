using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using System.Windows.Shapes;
using Forms=System.Windows.Forms;

namespace Zephyr;
public partial class Main {
    static readonly ControlTemplate SettingsSwitchTemplate=CreateSettingsSwitchTemplate();
    static readonly Lazy<ResourceDictionary> SharedSheetStyles=new(CreateSheetStyles);
    const string SettingsVersion="0.2.13 Preview 6";

    static Brush SettingsBrush(byte red,byte green,byte blue){
        var brush=new SolidColorBrush(Color.FromRgb(red,green,blue));
        brush.Freeze();
        return brush;
    }

    string statusStore="";
    void StoreClick(object s,RoutedEventArgs e)=>Panel(2);
    void AiClick(object s,RoutedEventArgs e)=>Panel(4);
    static TextBlock Txt(string text,int size=13,bool bold=false){
        var value=new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,FontSize=size,
            FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,Margin=new Thickness(0,4,0,4)};
        value.SetResourceReference(TextBlock.ForegroundProperty,bold?"Ink":"Muted");
        return value;
    }
    static Button Act(string label,Action action,bool primary=false){
        var b=new Button{Content=UI(label),Margin=new Thickness(0,4,6,4),Padding=new Thickness(11,5,11,5),MinHeight=29,FontSize=12};
        if(primary)b.Style=(Style)Application.Current.Resources["Primary"];
        else{
            b.SetResourceReference(Control.BackgroundProperty,"AyuField");
            b.SetResourceReference(Control.ForegroundProperty,"Ink");
        }
        b.Click+=(_,_)=>action();return b;
    }
    static StackPanel Card(Panel parent,string title,string hint=""){
        var card=new StackPanel();
        var surface=new Border{BorderThickness=new Thickness(0,0,0,1),CornerRadius=new CornerRadius(5),
            Padding=new Thickness(13,6,13,7),Margin=new Thickness(0,0,0,8),Child=card};
        surface.SetResourceReference(Border.BackgroundProperty,"AyuPanel");
        surface.SetResourceReference(Border.BorderBrushProperty,"AyuLine");
        parent.Children.Add(surface);
        var heading=Txt(UI(title),14,true);
        heading.SetResourceReference(TextBlock.ForegroundProperty,"Accent");
        AutomationProperties.SetHeadingLevel(heading,AutomationHeadingLevel.Level2);
        card.Children.Add(heading);
        if(hint.Length>0)card.Children.Add(Txt(hint,12));
        return card;
    }
    static WrapPanel Row(Panel p,params UIElement[] items){
        var row=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};
        foreach(var item in items)row.Children.Add(item);p.Children.Add(row);return row;
    }
    static CheckBox Toggle(Panel p,string name,bool value,Action<bool> apply=null){
        var label=new TextBlock{Text=UI(name),TextWrapping=TextWrapping.Wrap};
        var b=new CheckBox{
            Content=label,FontSize=13,IsChecked=value,MinHeight=33,Cursor=Cursors.Hand,Template=SettingsSwitchTemplate
        };
        b.SetResourceReference(Control.ForegroundProperty,"Ink");
        AutomationProperties.SetName(b,label.Text);
        b.Click+=(_,_)=>apply?.Invoke(b.IsChecked==true);
        p.Children.Add(b);
        return b;
    }

    static ControlTemplate CreateSettingsSwitchTemplate(){
        var row=new FrameworkElementFactory(typeof(Border),"SwitchRow");
        row.SetValue(Border.BackgroundProperty,Brushes.Transparent);
        row.SetResourceReference(Border.BorderBrushProperty,"AyuLine");
        row.SetValue(Border.BorderThicknessProperty,new Thickness(0,0,0,1));
        row.SetValue(Border.PaddingProperty,new Thickness(4,5,3,5));

        var layout=new FrameworkElementFactory(typeof(DockPanel));
        row.AppendChild(layout);

        var track=new FrameworkElementFactory(typeof(Border),"SwitchTrack");
        track.SetValue(DockPanel.DockProperty,Dock.Right);
        track.SetValue(FrameworkElement.WidthProperty,32d);
        track.SetValue(FrameworkElement.HeightProperty,17d);
        track.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
        track.SetValue(FrameworkElement.MarginProperty,new Thickness(12,0,0,0));
        track.SetValue(Border.CornerRadiusProperty,new CornerRadius(9));
        track.SetResourceReference(Border.BackgroundProperty,"AyuField");
        layout.AppendChild(track);

        var thumb=new FrameworkElementFactory(typeof(Border),"SwitchThumb");
        thumb.SetValue(FrameworkElement.WidthProperty,11d);
        thumb.SetValue(FrameworkElement.HeightProperty,11d);
        thumb.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Left);
        thumb.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
        thumb.SetValue(FrameworkElement.MarginProperty,new Thickness(3,0,3,0));
        thumb.SetValue(Border.CornerRadiusProperty,new CornerRadius(6));
        thumb.SetResourceReference(Border.BackgroundProperty,"Muted");
        track.AppendChild(thumb);

        var content=new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
        layout.AppendChild(content);

        var template=new ControlTemplate(typeof(CheckBox)){VisualTree=row};
        var hover=new Trigger{Property=UIElement.IsMouseOverProperty,Value=true};
        hover.Setters.Add(new Setter(Border.BackgroundProperty,new DynamicResourceExtension("AyuField"),"SwitchRow"));
        template.Triggers.Add(hover);
        var focused=new Trigger{Property=UIElement.IsKeyboardFocusedProperty,Value=true};
        focused.Setters.Add(new Setter(Border.BackgroundProperty,new DynamicResourceExtension("AyuField"),"SwitchRow"));
        template.Triggers.Add(focused);
        var on=new Trigger{Property=ToggleButton.IsCheckedProperty,Value=true};
        on.Setters.Add(new Setter(Border.BackgroundProperty,new DynamicResourceExtension("Accent"),"SwitchTrack"));
        on.Setters.Add(new Setter(Border.BackgroundProperty,new DynamicResourceExtension("Ink"),"SwitchThumb"));
        on.Setters.Add(new Setter(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Right,"SwitchThumb"));
        template.Triggers.Add(on);
        var disabled=new Trigger{Property=UIElement.IsEnabledProperty,Value=false};
        disabled.Setters.Add(new Setter(UIElement.OpacityProperty,0.5,"SwitchRow"));
        template.Triggers.Add(disabled);
        return template;
    }
    static TextBox Entry(Panel p,string label,string value="",bool multi=false){
        p.Children.Add(Txt(UI(label),12,true));
        var input=new TextBox{Text=value,AcceptsReturn=multi,TextWrapping=multi?TextWrapping.Wrap:TextWrapping.NoWrap,
            MinHeight=multi?66:29,MaxHeight=156,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(0,0,0,5)};
        input.SetResourceReference(Control.BackgroundProperty,"AyuField");
        input.SetResourceReference(Control.ForegroundProperty,"Ink");
        AutomationProperties.SetName(input,label);
        p.Children.Add(input);return input;
    }
    static ComboBox Select(Panel p,string title,string[] items,int selected=0,Action<int> change=null){
        p.Children.Add(Txt(UI(title),12,true));
        var field=new ComboBox{ItemsSource=items,SelectedIndex=selected,Margin=new Thickness(0,0,0,5)};
        AutomationProperties.SetName(field,title);
        field.SelectionChanged+=(_,_)=>change?.Invoke(field.SelectedIndex);p.Children.Add(field);return field;
    }
    static Window Sheet(Window owner,string title,int width=860,int height=680){
        var area=SystemParameters.WorkArea;
        var window=new Window{Owner=owner,Title=UI(title),Width=Math.Min(width,area.Width),Height=Math.Min(height,area.Height),
            MinWidth=Math.Min(Math.Min(width,440),area.Width),MinHeight=Math.Min(Math.Min(height,360),area.Height),
            WindowStartupLocation=WindowStartupLocation.CenterOwner,FontSize=13,FontFamily=new FontFamily("Segoe UI"),
            UseLayoutRounding=true};
        window.Resources.MergedDictionaries.Add(SharedSheetStyles.Value);
        void Fallback(string key,byte red,byte green,byte blue){
            if(Application.Current.TryFindResource(key)==null)window.Resources[key]=SettingsBrush(red,green,blue);
        }
        Fallback("AyuBase",24,25,29);
        Fallback("AyuPanel",40,46,51);
        Fallback("AyuField",61,68,75);
        Fallback("AyuLine",52,59,65);
        window.SetResourceReference(Control.BackgroundProperty,"AyuBase");
        window.SetResourceReference(Control.ForegroundProperty,"Ink");
        window.SourceInitialized+=(_,_)=>{
            var handle=new System.Windows.Interop.WindowInteropHelper(window).Handle;
            var background=System.ComponentModel.DependencyPropertyDescriptor.FromProperty(Control.BackgroundProperty,typeof(Window));
            void SetTitleBar(object sender,EventArgs args){
                if(window.Background is not SolidColorBrush brush)return;
                var c=brush.Color;
                int dark=(c.R*299+c.G*587+c.B*114)<128000?1:0;
                if(SettingsDwmAttribute(handle,20,ref dark,sizeof(int))!=0)
                    SettingsDwmAttribute(handle,19,ref dark,sizeof(int));
            }
            SetTitleBar(window,EventArgs.Empty);
            background.AddValueChanged(window,SetTitleBar);
            window.Closed+=(_,_)=>background.RemoveValueChanged(window,SetTitleBar);
        };
        return window;
    }

    [DllImport("dwmapi.dll",EntryPoint="DwmSetWindowAttribute")]
    static extern int SettingsDwmAttribute(IntPtr window,int attribute,ref int value,int size);

    static ResourceDictionary CreateSheetStyles()=>(ResourceDictionary)System.Windows.Markup.XamlReader.Parse("""
        <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                            xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
          <Style TargetType="TextBox">
            <Setter Property="Background" Value="{DynamicResource AyuField}"/>
            <Setter Property="Foreground" Value="{DynamicResource Ink}"/>
            <Setter Property="CaretBrush" Value="{DynamicResource Ink}"/>
            <Setter Property="BorderBrush" Value="{DynamicResource AyuLine}"/>
            <Setter Property="BorderThickness" Value="1"/>
            <Setter Property="Padding" Value="7,5"/>
            <Setter Property="VerticalContentAlignment" Value="Center"/>
          </Style>
          <Style TargetType="PasswordBox">
            <Setter Property="Background" Value="{DynamicResource AyuField}"/>
            <Setter Property="Foreground" Value="{DynamicResource Ink}"/>
            <Setter Property="CaretBrush" Value="{DynamicResource Ink}"/>
            <Setter Property="BorderBrush" Value="{DynamicResource AyuLine}"/>
            <Setter Property="BorderThickness" Value="1"/>
            <Setter Property="Padding" Value="7,5"/>
          </Style>
          <Style TargetType="ListBox">
            <Setter Property="Background" Value="{DynamicResource AyuPanel}"/>
            <Setter Property="Foreground" Value="{DynamicResource Ink}"/>
            <Setter Property="BorderBrush" Value="{DynamicResource AyuLine}"/>
          </Style>
          <Style TargetType="ComboBoxItem">
            <Setter Property="Background" Value="Transparent"/>
            <Setter Property="Foreground" Value="{DynamicResource Ink}"/>
            <Setter Property="Template">
              <Setter.Value>
                <ControlTemplate TargetType="ComboBoxItem">
                  <Border Background="{TemplateBinding Background}" Padding="8,5">
                    <ContentPresenter VerticalAlignment="Center"/>
                  </Border>
                  <ControlTemplate.Triggers>
                    <Trigger Property="IsHighlighted" Value="True">
                      <Setter Property="Background" Value="{DynamicResource AyuField}"/>
                    </Trigger>
                    <Trigger Property="IsSelected" Value="True">
                      <Setter Property="Foreground" Value="{DynamicResource Accent}"/>
                    </Trigger>
                  </ControlTemplate.Triggers>
                </ControlTemplate>
              </Setter.Value>
            </Setter>
          </Style>
          <Style TargetType="ComboBox">
            <Setter Property="Background" Value="{DynamicResource AyuField}"/>
            <Setter Property="Foreground" Value="{DynamicResource Ink}"/>
            <Setter Property="BorderBrush" Value="{DynamicResource AyuLine}"/>
            <Setter Property="BorderThickness" Value="1"/>
            <Setter Property="MinHeight" Value="29"/>
            <Setter Property="Template">
              <Setter.Value>
                <ControlTemplate TargetType="ComboBox">
                  <Grid>
                    <ToggleButton IsChecked="{Binding IsDropDownOpen, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}"
                                  ClickMode="Press" Focusable="False">
                      <ToggleButton.Template>
                        <ControlTemplate TargetType="ToggleButton">
                          <Border Background="Transparent"/>
                        </ControlTemplate>
                      </ToggleButton.Template>
                    </ToggleButton>
                    <Border x:Name="Surface" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}"
                            BorderThickness="{TemplateBinding BorderThickness}" CornerRadius="4" IsHitTestVisible="False">
                      <DockPanel Margin="8,4">
                        <TextBlock DockPanel.Dock="Right" Text="&#x25BE;" Margin="7,0,0,0" VerticalAlignment="Center"
                                   Foreground="{DynamicResource Muted}"/>
                        <ContentPresenter VerticalAlignment="Center" Content="{TemplateBinding SelectionBoxItem}"
                                          ContentTemplate="{TemplateBinding SelectionBoxItemTemplate}"
                                          ContentTemplateSelector="{TemplateBinding ItemTemplateSelector}"/>
                      </DockPanel>
                    </Border>
                    <Popup x:Name="PART_Popup" IsOpen="{TemplateBinding IsDropDownOpen}" Placement="Bottom"
                           AllowsTransparency="True" Focusable="False">
                      <Border MinWidth="{Binding ActualWidth, RelativeSource={RelativeSource TemplatedParent}}"
                              MaxHeight="{TemplateBinding MaxDropDownHeight}" Background="{DynamicResource AyuPanel}"
                              BorderBrush="{DynamicResource AyuLine}" BorderThickness="1" CornerRadius="4">
                        <ScrollViewer VerticalScrollBarVisibility="Auto">
                          <ItemsPresenter/>
                        </ScrollViewer>
                      </Border>
                    </Popup>
                  </Grid>
                  <ControlTemplate.Triggers>
                    <Trigger Property="IsKeyboardFocusWithin" Value="True">
                      <Setter TargetName="Surface" Property="BorderBrush" Value="{DynamicResource Accent}"/>
                    </Trigger>
                    <Trigger Property="IsEnabled" Value="False">
                      <Setter TargetName="Surface" Property="Opacity" Value=".55"/>
                    </Trigger>
                  </ControlTemplate.Triggers>
                </ControlTemplate>
              </Setter.Value>
            </Setter>
          </Style>
        </ResourceDictionary>
        """);

    Border SettingsProfile(){
        var name=users.GetValueOrDefault(me,"ZephyrGram").Trim();
        if(name.Length==0)name="ZephyrGram";
        var handle=handles.GetValueOrDefault(me,"");
        var initial=System.Globalization.StringInfo.GetNextTextElement(name).ToUpperInvariant();
        var profile=new StackPanel();
        var avatar=new Border{Width=36,Height=36,CornerRadius=new CornerRadius(18),
            HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,0,0,8)};
        avatar.SetResourceReference(Border.BackgroundProperty,"Accent");
        if(chats.GetValueOrDefault(me)?.Avatar is ImageSource photo){
            avatar.Background=new ImageBrush(photo){Stretch=Stretch.UniformToFill};
        }else{
            avatar.Child=new TextBlock{Text=initial,FontSize=16,Foreground=Brushes.White,FontWeight=FontWeights.SemiBold,
                HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        }
        profile.Children.Add(avatar);
        var account=Txt(name,14,true);
        account.Margin=new Thickness(0,0,0,4);
        profile.Children.Add(account);
        var subtitle=Txt(handle.Length==0?L("ZephyrGram for Windows","ZephyrGram для Windows"):"@"+handle,12);
        subtitle.Margin=new Thickness(0);
        profile.Children.Add(subtitle);
        var border=new Border{Child=profile,Padding=new Thickness(13,13,11,10),
            BorderThickness=new Thickness(0,0,0,1),Margin=new Thickness(0,0,0,8)};
        border.SetResourceReference(Border.BorderBrushProperty,"AyuLine");
        return border;
    }

    static ControlTemplate CreateSettingsNavigationTemplate(){
        var selection=new FrameworkElementFactory(typeof(Border));
        selection.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Control.BackgroundProperty));
        var row=new FrameworkElementFactory(typeof(Border),"NavigationRow");
        row.SetValue(Border.PaddingProperty,new Thickness(9,5,8,5));
        selection.AppendChild(row);
        var content=new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
        row.AppendChild(content);
        var template=new ControlTemplate(typeof(Button)){VisualTree=selection};
        var hover=new Trigger{Property=UIElement.IsMouseOverProperty,Value=true};
        hover.Setters.Add(new Setter(Border.BackgroundProperty,new DynamicResourceExtension("AyuField"),"NavigationRow"));
        template.Triggers.Add(hover);
        return template;
    }

    void ChatAppearance(Window owner,Panel body){
        var card=Card(body,L("Chat appearance","Оформление переписки"));
        var preview=new Grid{MinHeight=104,Margin=new Thickness(0,4,0,8),ClipToBounds=true};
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
        var incoming=Sample(L("Hi! How are you?","Привет! Как дела?"),false);
        var outgoing=Sample(L("Great, thanks!","Отлично, спасибо!"),true);
        incoming.SetResourceReference(Border.BackgroundProperty,"AyuIncoming");
        incoming.SetResourceReference(Border.BorderBrushProperty,"AyuLine");
        ((TextBlock)incoming.Child).SetResourceReference(TextBlock.ForegroundProperty,"Ink");
        var outgoingLabel=(TextBlock)outgoing.Child;
        incoming.BorderThickness=new Thickness(1);
        var values=CardRange(L("Text size","Размер текста"),Math.Clamp(opts.FontSize,12,30),12,30);
        var radius=CardRange(L("Message bubble radius","Скругление сообщений"),opts.Cards?Math.Clamp(opts.BubbleRadius,0,17):0,0,17);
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
            if(opts.OutgoingBubbleColor is int rgb){
                outgoing.Background=ChatBrush(rgb);
                outgoingLabel.Foreground=BubbleForeground(rgb);
            }else{
                outgoing.SetResourceReference(Border.BackgroundProperty,"AyuOutgoing");
                outgoingLabel.SetResourceReference(TextBlock.ForegroundProperty,"Ink");
            }
            incoming.CornerRadius=ChatBubbleCorners(amount,false);
            outgoing.CornerRadius=ChatBubbleCorners(amount,true);
            ((TextBlock)incoming.Child).FontSize=values.Value;
            outgoingLabel.FontSize=values.Value;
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
        Row(card,Act(L("Apply sizes","Применить размеры"),()=>{
            opts.FontSize=(int)values.Value;
            opts.BubbleRadius=(int)radius.Value;
            opts.Cards=opts.BubbleRadius>0;
            Commit();
        },true),Act(L("Outgoing bubble color","Цвет исходящих"),()=>{
            int currentColor=opts.OutgoingBubbleColor??DefaultOutgoingBubbleColor;
            if(opts.OutgoingBubbleColor==null&&BrushOf("AyuOutgoing") is SolidColorBrush themeColor){
                var rgb=themeColor.Color;
                currentColor=(rgb.R<<16)|(rgb.G<<8)|rgb.B;
            }
            if(PickColor(currentColor) is not int color)return;
            opts.OutgoingBubbleColor=color;
            Commit();
        }),Act(L("Reset outgoing color","Сбросить цвет исходящих"),()=>{
            opts.OutgoingBubbleColor=null;
            Commit();
        }));

        var backgrounds=Card(body,L("Chat background","Фон диалога"));
        string[] englishWallpapers={"Pink and blue","Turquoise and pink","Blue and lilac","Blue and mint","Pastel",
            "Green and blue","Warm coral","Peach and lilac","Blue gray","Light olive","Sand","Dusty pink","Light lilac"};
        var presets=new[]{L("Theme default","По умолчанию"),L("Mint","Мятный"),L("Lavender","Лавандовый")}
            .Concat(AndroidWallpapers.Select((palette,index)=>L(englishWallpapers.ElementAtOrDefault(index)??palette.Name,palette.Name))).ToArray();
        var selected=Select(backgrounds,L("Wallpaper palette","Палитра обоев"),presets,opts.WallpaperColor==null&&!opts.UseWallpaperImage?WallpaperPreset:-1);
        var currentWallpaper=Txt("",13);
        backgrounds.Children.Add(currentWallpaper);
        var pattern=Toggle(backgrounds,L("Show pattern","Показывать узор"),false,enabled=>{opts.WallpaperPattern=enabled;Commit();});
        void ShowWallpaper(){
            bool photo=opts.UseWallpaperImage&&LoadWallpaperImage()!=null;
            pattern.IsEnabled=!photo;
            pattern.IsChecked=texture.Visibility==Visibility.Visible;
            currentWallpaper.Text=opts.UseWallpaperImage?(photo?L("Photo","Фотография"):L("Photo unavailable","Фотография недоступна")):
                opts.WallpaperColor is int color?L($"Solid color · #{color:X6}",$"Однотонный фон · #{color:X6}"):"";
            currentWallpaper.Visibility=ShowIf(currentWallpaper.Text.Length>0);
        }
        void CommitWallpaper(){
            Commit();
            ShowWallpaper();
        }
        selected.SelectionChanged+=(_,_)=>{
            if(selected.SelectedIndex<0)return;
            opts.Bubble=selected.SelectedIndex;
            opts.WallpaperColor=null;
            opts.UseWallpaperImage=false;
            CommitWallpaper();
        };
        Row(backgrounds,Act(L("Choose color","Выбрать цвет"),()=>{
            if(PickColor(opts.WallpaperColor??0xdbddbb) is not int color)return;
            opts.WallpaperColor=color;
            opts.UseWallpaperImage=false;
            selected.SelectedIndex=-1;
            CommitWallpaper();
        }),Act(L("Choose photo","Выбрать фотографию"),()=>{
            var file=new Microsoft.Win32.OpenFileDialog{
                Filter=L("Images (*.jpg;*.jpeg;*.png;*.bmp)|*.jpg;*.jpeg;*.png;*.bmp","Изображения (*.jpg;*.jpeg;*.png;*.bmp)|*.jpg;*.jpeg;*.png;*.bmp")
            };
            if(file.ShowDialog(owner)!=true)return;
            try{
                ImportWallpaperImage(file.FileName);
            }catch(Exception error){
                MessageBox.Show(owner,L("Could not load the image. ","Не удалось загрузить изображение. ")+error.Message,"ZephyrGram");
                return;
            }
            opts.WallpaperColor=null;
            opts.UseWallpaperImage=true;
            selected.SelectedIndex=-1;
            CommitWallpaper();
        }),Act(L("Reset background","Сбросить фон"),()=>{
            opts.Bubble=0;
            opts.WallpaperColor=null;
            opts.UseWallpaperImage=false;
            opts.WallpaperPattern=null;
            if(selected.SelectedIndex!=0)selected.SelectedIndex=0;
            else CommitWallpaper();
        }));
        PaintPreview();
        ShowWallpaper();
    }

    void Panel(int start){
        if(store==null)return;
        var w=Sheet(this,L("Settings · ZephyrGram","Настройки · ZephyrGram"));
        var root=new Grid{UseLayoutRounding=true};w.Content=root;
        root.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(190)});
        root.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
        var nav=new StackPanel();
        nav.Children.Add(SettingsProfile());
        var side=new Border{BorderThickness=new Thickness(0,0,1,0),
            Child=new ScrollViewer{Content=nav,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}};
        side.SetResourceReference(Border.BackgroundProperty,"AyuPanel");
        side.SetResourceReference(Border.BorderBrushProperty,"AyuLine");
        root.Children.Add(side);

        var main=new DockPanel();
        Grid.SetColumn(main,1);
        root.Children.Add(main);
        var heading=Txt("",18,true);
        heading.Margin=new Thickness(12,0,12,0);
        heading.VerticalAlignment=VerticalAlignment.Center;
        AutomationProperties.SetHeadingLevel(heading,AutomationHeadingLevel.Level1);
        var header=new Border{Child=heading,MinHeight=42,BorderThickness=new Thickness(0,0,0,1)};
        header.SetResourceReference(Border.BackgroundProperty,"AyuPanel");
        header.SetResourceReference(Border.BorderBrushProperty,"AyuLine");
        DockPanel.SetDock(header,Dock.Top);
        main.Children.Add(header);
        var body=new StackPanel{Margin=new Thickness(9,9,9,1)};
        var scroll=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        main.Children.Add(scroll);

        string[] labels={L("Appearance","Оформление"),L("Ghost Mode","Призрак"),L("Plugin Store","Магазин плагинов"),L("History and Filters","История и фильтры"),L("AI Assistant","ИИ-ассистент"),L("Auto-Reply","Автоответчик"),L("Diagnostics","Диагностика")};
        string[] icons={"\uE713","\uE72E","\uE719","\uE71C","\uE945","\uE724","\uE9D9"};
        var iconFont=new FontFamily("Segoe MDL2 Assets");
        var navigationTemplate=CreateSettingsNavigationTemplate();
        var buttons=new List<Button>();
        for(int i=0;i<labels.Length;i++){
            int n=i;
            var content=new DockPanel();
            var icon=new TextBlock{Text=icons[i],FontFamily=iconFont,FontSize=14,Width=23,VerticalAlignment=VerticalAlignment.Center};
            content.Children.Add(icon);
            content.Children.Add(new TextBlock{Text=labels[i],TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center});
            var item=Act(labels[i],()=>Go(n));
            item.Content=content;
            item.Template=navigationTemplate;
            item.Margin=new Thickness(5,1,5,1);
            item.MinHeight=32;
            item.FontSize=13;
            AutomationProperties.SetName(item,labels[i]);
            buttons.Add(item);nav.Children.Add(item);
        }
        var footer=Txt(SettingsVersion,12);
        footer.Margin=new Thickness(13,10,10,13);
        nav.Children.Add(footer);
        int section=-1;
        void Go(int index)=>ShowSection(index,0);
        void ShowSection(int index,double offset){
            section=index;
            body.Children.Clear();
            scroll.ScrollToVerticalOffset(offset);
            for(int i=0;i<labels.Length;i++){
                bool selected=i==index;
                if(selected)buttons[i].SetResourceReference(Control.BackgroundProperty,"AyuField");
                else buttons[i].Background=Brushes.Transparent;
                buttons[i].SetResourceReference(Control.ForegroundProperty,selected?"Accent":"Ink");
                buttons[i].FontWeight=selected?FontWeights.SemiBold:FontWeights.Normal;
            }
            heading.Text=labels[index];
            void ShowError(string text)=>MessageBox.Show(w,text,"ZephyrGram");
            void Flag(Panel p,string label,bool value,Action<bool> set)=>Toggle(p,label,value,b=>{set(b);SaveOptions();ApplyStyle();});
            void Choice(Panel p,string label,string[] names,int value,Action<int> set)=>Select(p,label,names,value,n=>{set(n);SaveOptions();ApplyStyle();});
            void Update()=>ShowSection(index,scroll.VerticalOffset);
            if(index==0){
                ChatAppearance(w,body);
                var p=Card(body,L("General appearance","Внешний вид"));
                Choice(p,L("Title","Заголовок"),new[]{"ZephyrGram",L("My name","Моё имя"),"Telegram",L("My @username","Мой @username")},opts.TitleMode,x=>opts.TitleMode=x);
                Choice(p,L("Folder tabs","Вкладки папок"),new[]{L("Filled","Заливка"),L("Underlined","Подчёркивание"),L("Text only","Только текст")},opts.FolderStyle,x=>opts.FolderStyle=x);
                Flag(p,L("Unread chat counts in folders","Счётчики непрочитанных чатов в папках"),opts.FolderCounts,x=>opts.FolderCounts=x);
                Choice(p,L("Holiday decorations","Праздничное оформление"),new[]{L("Follow the calendar","По календарю"),L("Always","Всегда"),L("Never","Никогда")},opts.Holiday,x=>opts.Holiday=x);
                Flag(p,L("Snow in chats","Снег в чате"),opts.Snow,x=>opts.Snow=x);
                Choice(p,L("Avatar shape","Форма аватаров"),new[]{L("Circle","Круг"),L("Rounded square","Скруглённый квадрат"),L("Square","Квадрат")},opts.Avatar==23?0:opts.Avatar==10?1:2,x=>opts.Avatar=new[]{23,10,0}[x]);
                Flag(p,L("Center the chat title","Заголовок чата по центру"),opts.Center,x=>opts.Center=x);
                Flag(p,L("Show chat ID","Показывать ID чата"),opts.ShowId,x=>opts.ShowId=x);
                Flag(p,L("Hide the status line","Скрывать строку статуса"),opts.NoStatus,x=>opts.NoStatus=x);
                Flag(p,L("Show seconds in timestamps","Время с секундами"),opts.Seconds,x=>opts.Seconds=x);
                Flag(p,L("Hide sticker timestamps","Скрывать время у стикеров"),opts.HideStickerTime,x=>opts.HideStickerTime=x);
                var a=Card(body,L("Actions and media","Действия и медиа"));
                string[] actions={L("None","Нет"),L("Reply","Ответить"),L("Copy","Копировать"),L("Save to Saved Messages","В избранное"),L("React with 👍","Реакция 👍"),L("Details","Сведения"),L("Forward","Переслать"),L("Delete for me","Удалить у меня"),L("Edit my message","Изменить свой текст")};
                Choice(a,L("Double-click incoming messages","Двойной щелчок по входящему"),actions,opts.DoubleIn,x=>opts.DoubleIn=x);
                Choice(a,L("Double-click outgoing messages","Двойной щелчок по исходящему"),actions,opts.DoubleOut,x=>opts.DoubleOut=x);
                Choice(a,L("Photo size in chats","Размер фото в чате"),new[]{L("Small","Небольшой"),L("Medium","Обычный"),L("Large","Крупный")},(opts.PictureSize-220)/100,x=>opts.PictureSize=220+100*x);
                Choice(a,L("Sticker size","Размер стикеров"),new[]{L("Small","Маленький"),L("Medium","Обычный"),L("Large","Большой")},(opts.StickerSize-90)/60,x=>opts.StickerSize=90+60*x);
                int[] seconds={5,10,15,30};
                Choice(a,L("Seek step in seconds","Шаг перемотки в секундах"),seconds.Select(x=>x.ToString()).ToArray(),Array.IndexOf(seconds,opts.SeekSeconds),x=>opts.SeekSeconds=seconds[x]);
                Flag(a,L("Pause when minimizing the player","Пауза при сворачивании плеера"),opts.AutoPause,x=>opts.AutoPause=x);
                Flag(a,L("Send photos as uncompressed files","Отправлять фото как файл без сжатия"),opts.Original,x=>opts.Original=x);
                Flag(a,L("Hide forwarding","Скрыть пересылку"),opts.NoShare,x=>opts.NoShare=x);
                Flag(a,L("Show Save to Saved Messages","Показывать «В избранное»"),opts.SaveMenu,x=>opts.SaveMenu=x);
                Flag(a,L("Show Copy Photo","Показывать «Копировать фото»"),opts.CopyPhoto,x=>opts.CopyPhoto=x);
                Flag(a,L("Show message details","Показывать сведения о сообщении"),opts.Details,x=>opts.Details=x);
                Flag(a,L("Minimize to the notification area","Сворачивать в область уведомлений"),opts.Tray,x=>opts.Tray=x);
                Flag(a,L("Check for Windows updates daily","Проверять обновления Windows ежедневно"),opts.Updates,x=>opts.Updates=x);
            }else if(index==1){
                var p=Card(body,L("Ghost mode","Режим призрака"),L("Enables every restriction below. When ghost mode is off, each switch works independently.","Включает все ограничения сразу. Когда режим выключен, действуют отдельные переключатели."));
                Toggle(p,L("Ghost Mode","Призрак"),ghost,v=>GhostClick(null,null));
                var q=Card(body,L("Individual settings","Отдельные настройки"),L("These restrictions apply to this client. Messages, reactions and other sessions can reveal your activity.","Ограничения относятся к этому клиенту. Сообщения, реакции и другие сеансы могут выдать активность."));
                Flag(q,L("Disable read receipts","Не отправлять отметки о прочтении"),opts.NoRead,x=>opts.NoRead=x);
                Flag(q,L("Hide typing indicators","Не показывать «печатает…»"),opts.NoTyping,x=>opts.NoTyping=x);
                Flag(q,L("Hide online status","Не устанавливать статус «в сети»"),opts.Offline,x=>opts.Offline=x);
                Flag(q,L("Disable story and media view receipts","Не отмечать просмотр историй и медиа"),opts.NoViews,x=>opts.NoViews=x);
                q.Children.Add(Txt(L("When automatic read receipts are off, use Mark as Read in the chat.","При отключённом автопрочтении доступна ручная кнопка «Прочитать» в чате.")));
            }else if(index==2){
                int count=store.Index.Plugins.Length;
                var p=Card(body,L($"Windows · {count} plugins",$"Windows · {count} плагинов"),
                    SettingsStoreStatus(store.Status)+" · Ed25519 · #"+store.Index.Sequence+"  "+SettingsStoreStatus(statusStore));
                Toggle(p,L("Update installed plugins every 3 hours","Обновлять установленные плагины каждые 3 часа"),opts.AutoUpdates,x=>{opts.AutoUpdates=x;SaveOptions();});
                Row(p,Act(L("Check for updates","Проверить обновления"),async()=>{
                    try{await store.Refresh(true);statusStore="";}catch(Exception ex){statusStore=ex.Message;}
                    if(w.IsVisible&&section==2)Update();
                }),Act(L("Source code","Исходники"),()=>Browse("https://github.com/gnsd26/ZephyrGram-Plugins/tree/desktop/windows")));
                foreach(var plugin in store.Index.Plugins){
                    var id=plugin.Id;int installed=store.Version(id);
                    var (name,info)=SettingsPluginText(plugin);
                    var item=Card(body,name+"   ·   v"+plugin.Version,info);
                    if(installed==0)Row(item,Act(L("Install","Установить"),()=>{store.Install(id);SaveOptions();Update();},true));
                    else{
                        Toggle(item,L("Enabled","Включён"),Active(id),value=>{
                            if(value)opts.Enabled.Add(id);else {opts.Enabled.Remove(id);if(id=="ai_autoreply")StopAuto();}
                            SaveOptions();Sub();Update();
                        });
                        var actions=Row(item);
                        if(installed<plugin.Version)actions.Children.Add(Act(L("Update","Обновить"),()=>{store.Install(id);Update();}));
                        if(id=="ai_autoreply")actions.Children.Add(Act(L("Configure","Настроить"),()=>Go(5)));
                        if(id=="outgoing_signature"){
                            var text=Entry(item,L("Signature","Подпись"),opts.Signature,true);
                            item.Children.Add(Act(L("Save signature","Сохранить подпись"),()=>{opts.Signature=text.Text.Trim();SaveOptions();Update();}));
                        }
                        actions.Children.Add(Act(L("Remove","Удалить"),()=>{store.Remove(id);opts.Enabled.Remove(id);if(id=="ai_autoreply")StopAuto();SaveOptions();Sub();Update();}));
                    }
                }
            }else if(index==3){
                var p=Card(body,L("Local history","Локальная история"),L("Stores up to 1,000 eligible text events received by this PC while enabled. Protected and disappearing messages are excluded.","Сохраняются доступные тексты, которые этот ПК получил при включённой настройке. До 1000 событий. Защищённые и исчезающие сообщения исключены."));
                Flag(p,L("Keep deleted messages","Сохранять удалённые"),opts.SaveDeleted,x=>{opts.SaveDeleted=x;UpdateHistory();});
                Flag(p,L("Keep earlier versions of edited messages","Хранить версии до редактирования"),opts.SaveEdited,x=>{opts.SaveEdited=x;UpdateHistory();});
                Row(p,Act(L("Open · ","Открыть · ")+journal.Count,()=>HistoryView(w,0)),Act(L("Clear","Очистить"),()=>{
                    if(MessageBox.Show(w,L("Clear local history?","Очистить локальную историю?"),"ZephyrGram",MessageBoxButton.YesNo)==MessageBoxResult.Yes){journal.Clear();seen.Clear();UpdateHistory();FlushJournal();Draw(false);Update();}
                }));
                var q=Card(body,L("Filters","Фильтры"),L("Hides matching incoming messages from the chat, notifications and AI processing. Telegram counters are unaffected.","Скрывают входящие сообщения, уведомления и обработку ИИ. Счётчики Telegram не меняются."));
                var pat=Entry(q,L("Text or regular expression","Текст или регулярное выражение"));
                var sender=Entry(q,L("Sender ID · optional","ID отправителя · необязательно"));
                var regex=Toggle(q,L("Regular expression","Регулярное выражение"),false);
                var exact=Toggle(q,L("Match case","Учитывать регистр"),false);
                var here=Toggle(q,L("Current chat only","Только текущий чат"),false);here.IsEnabled=current!=0;
                Row(q,Act(L("Add","Добавить"),()=>{
                    var pattern=pat.Text.Trim();long user=0;
                    if(pattern.Length<1||pattern.Length>300||sender.Text!=""&&!long.TryParse(sender.Text,out user)){ShowError(L("Check the text and sender ID.","Проверьте текст и ID."));return;}
                    if(regex.IsChecked==true)try{_=new Regex(pattern,RegexOptions.NonBacktracking);}catch{ShowError(L("Invalid or unsupported regular expression.","Некорректное или неподдерживаемое выражение."));return;}
                    opts.Filters.Add(new(pattern,regex.IsChecked==true,exact.IsChecked==true,here.IsChecked==true?current:0,user));CancelAll();SaveOptions();Update();ApplyStyle();
                }));
                foreach(var f in opts.Filters.ToArray()){
                    string chat=f.Chat==0?L("any","любой"):f.Chat.ToString();
                    string senderId=f.Sender==0?L("any","любой"):f.Sender.ToString();
                    var item=Card(body,f.Pattern,L($"Chat {chat} · sender {senderId}",$"Чат {chat} · отправитель {senderId}"));
                    Toggle(item,L("Active","Активен"),f.Enabled,x=>{opts.Filters[opts.Filters.IndexOf(f)]=f with{Enabled=x};CancelAll();SaveOptions();ApplyStyle();Update();});
                    Row(item,Act(L("Remove","Удалить"),()=>{opts.Filters.Remove(f);SaveOptions();ApplyStyle();Update();}));
                }
            }else if(index==4)AssistantPage(w,body,Go);
            else if(index==5)AutoPage(w,body,Go);
            else{
                var p=Card(body,"ZephyrGram · "+SettingsVersion,Network.Text+" · TDLib 1.8.71 · "+L($"{chats.Count} chats",$"{chats.Count} чатов"));
                Row(p,Act(L("Check for a new release","Проверить выпуск"),async()=>await Run(()=>FindUpdate(true))));
                Row(p,Act(L("Reset settings","Сбросить настройки"),()=>{
                    if(MessageBox.Show(w,L("Reset settings, AI key, assistant conversation, filters and auto-reply rules? Plugins will be disabled. Edit history and Telegram sign-in will be kept. Cloud data will remain in storage, and the keys on this PC will be reset. To delete cloud data, revoke consent in Auto-Reply settings first.","Сбросить настройки, ключ ИИ, диалог ассистента, фильтры и правила автоответчика? Плагины отключатся. История правок и вход в Telegram сохранятся. Облачные данные останутся в хранилище, а ключи к ним на этом ПК будут сброшены. Для удаления из облака сначала отзовите согласие в настройках автоответчика."),"ZephyrGram",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
                    StopAuto();seen.Clear();opts=new Options();ghost=false;notify=true;SavePrefs();SaveOptions();ApplyStyle();Go(0);
                }));
                var log=Card(body,L("Auto-Reply","Автоответчик"),
                    L($"Queued: {running.Count}. Shows the last 50 decisions without message text.",
                        $"В очереди: {running.Count}. Последние 50 решений без текста сообщений."));
                foreach(var s in activity.Reverse())log.Children.Add(Txt(s,13));
                if(activity.Count==0)log.Children.Add(Txt(L("No events yet.","Пока нет событий.")));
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

    static string SettingsStoreStatus(string status)=>status switch{
        "Встроенный каталог"=>L("Built-in catalog",status),
        "Повреждён кеш. Используется встроенный каталог"=>L("The cache is damaged. Using the built-in catalog.",status),
        "Установленный пакет не прошёл проверку"=>L("An installed package failed verification.",status),
        "Проверено на GitHub"=>L("Verified on GitHub",status),
        "Подписанный каталог"=>L("Signed catalog",status),
        "Нет связи с каталогом. Доступны проверенные локальные пакеты."=>
            L("The catalog is unavailable. Verified local packages are still available.",status),
        _=>status
    };

    static (string Name,string Info) SettingsPluginText(Plugin plugin)=>plugin.Id switch{
        "ai_autoreply"=>(L("AI Auto-Reply",plugin.Name),
            L("Sends replies or drafts in selected chats. Uses message text and the configured AI server.",plugin.Info)),
        "chat_history_export"=>(L("Chat History Export",plugin.Name),
            L("Saves available messages to a local ZIP archive when requested.",plugin.Info)),
        "inline_as_own"=>(L("Send Inline Media as Your Own",plugin.Name),
            L("Select an inline bot result and send available media without the bot attribution.",plugin.Info)),
        "copy_message_id"=>(L("Copy Message ID",plugin.Name),
            L("Adds a message menu command that copies the ID to the clipboard.",plugin.Info)),
        "outgoing_signature"=>(L("Message Signature",plugin.Name),
            L("Automatically appends your signature to outgoing text messages.",plugin.Info)),
        _=>(plugin.Name,plugin.Info)
    };
}
