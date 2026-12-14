using System.Text.RegularExpressions;
namespace Zephyr;
public partial class Main {
    string statusStore="";
    void StoreClick(object s,RoutedEventArgs e)=>Panel(2);
    void AiClick(object s,RoutedEventArgs e)=>Panel(4);
    static TextBlock Txt(string text,int size=14,bool bold=false)=>new(){
        Text=text,TextWrapping=TextWrapping.Wrap,FontSize=size,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
        Foreground=bold?Brushes.MidnightBlue:Brushes.DarkSlateGray,Margin=new Thickness(0,5,0,6)};
    static Button Act(string label,Action action,bool primary=false){
        var b=new Button{Content=label,Margin=new Thickness(0,5,7,5)};
        if(primary)b.Style=(Style)Application.Current.Resources["Primary"];
        b.Click+=(_,_)=>action();return b;
    }
    static StackPanel Card(Panel parent,string title,string hint=""){
        var card=new StackPanel();
        parent.Children.Add(new Border{Background=Brushes.White,Padding=new Thickness(18,10,18,14),Margin=new Thickness(0,0,0,12),Child=card,CornerRadius=new CornerRadius(14)});
        card.Children.Add(Txt(title,16,true));if(hint.Length>0)card.Children.Add(Txt(hint));return card;
    }
    static WrapPanel Row(Panel p,params UIElement[] items){
        var row=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};
        foreach(var item in items)row.Children.Add(item);p.Children.Add(row);return row;
    }
    static CheckBox Toggle(Panel p,string name,bool value,Action<bool> apply=null){
        var b=new CheckBox{Content=name,FontSize=14,IsChecked=value,Margin=new Thickness(0,7,12,7),VerticalContentAlignment=VerticalAlignment.Center};
        b.Click+=(_,_)=>apply?.Invoke(b.IsChecked==true);p.Children.Add(b);return b;
    }
    static TextBox Entry(Panel p,string label,string value="",bool multi=false){
        p.Children.Add(Txt(label,13,true));
        var input=new TextBox{Text=value,AcceptsReturn=multi,TextWrapping=multi?TextWrapping.Wrap:TextWrapping.NoWrap,
            MinHeight=multi?76:36,MaxHeight=156,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Background=Brushes.AliceBlue,Margin=new Thickness(0,0,0,6)};
        p.Children.Add(input);return input;
    }
    static ComboBox Select(Panel p,string title,string[] items,int selected=0,Action<int> change=null){
        p.Children.Add(Txt(title,13,true));
        var field=new ComboBox{ItemsSource=items,SelectedIndex=selected,Padding=new Thickness(10,6,6,6),Margin=new Thickness(0,0,0,6)};
        field.SelectionChanged+=(_,_)=>change?.Invoke(field.SelectedIndex);p.Children.Add(field);return field;
    }
    static Window Sheet(Window owner,string title,int width=860,int height=680)=>new(){
        Owner=owner,Title=title,Width=Math.Min(width,SystemParameters.WorkArea.Width),Height=Math.Min(height,SystemParameters.WorkArea.Height),
        MinWidth=560,MinHeight=400,WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=new SolidColorBrush(Color.FromRgb(238,244,251)),FontSize=15};
    void Panel(int start){
        if(store==null)return;
        var w=Sheet(this,"ZephyrGram  ·  Windows");
        var root=new DockPanel();w.Content=root;
        var nav=new StackPanel{Width=206,Background=Brushes.White};
        root.Children.Add(nav);
        nav.Children.Add(new TextBlock{Text="ZephyrGram",FontSize=21,FontWeight=FontWeights.Bold,Foreground=Brushes.MidnightBlue,Margin=new Thickness(18,24,0,22)});
        var body=new StackPanel{Margin=new Thickness(22,16,22,18)};
        var scroll=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};root.Children.Add(scroll);
        string[] labels={"Оформление","Призрак","Магазин плагинов","История и фильтры","ИИ-ассистент","Автоответчик","Диагностика"};
        var buttons=new List<Button>();
        for(int i=0;i<labels.Length;i++){
            int n=i;var item=Act(labels[i],()=>Go(n));item.Margin=new Thickness(9,3,9,3);item.Padding=new Thickness(6,12,6,12);
            buttons.Add(item);nav.Children.Add(item);
        }
        var footer=Txt("Windows  ·  0.2.13",12);footer.HorizontalAlignment=HorizontalAlignment.Center;nav.Children.Add(footer);
        void Go(int index){
            body.Children.Clear();scroll.ScrollToTop();
            for(int i=0;i<labels.Length;i++){
                buttons[i].Background=i==index?(Brush)FindResource("Accent"):Brushes.Transparent;
                buttons[i].Foreground=i==index?Brushes.White:Brushes.DarkSlateGray;
            }
            var h=Txt(labels[index],24,true);h.Margin=new Thickness(2,0,0,16);body.Children.Add(h);
            void ShowError(string text)=>MessageBox.Show(w,text,"ZephyrGram");
            void Flag(Panel p,string label,bool value,Action<bool> set)=>Toggle(p,label,value,b=>{set(b);SaveOptions();ApplyStyle();});
            void Choice(Panel p,string label,string[] names,int value,Action<int> set)=>Select(p,label,names,value,n=>{set(n);SaveOptions();ApplyStyle();});
            void Update()=>Go(index);
            if(index==0){
                var p=Card(body,"Внешний вид");
                Choice(p,"Заголовок",new[]{"ZephyrGram","Моё имя","Telegram","Мой @username"},opts.TitleMode,x=>opts.TitleMode=x);
                Choice(p,"Вкладки папок",new[]{"Заливка","Подчёркивание","Только текст"},opts.FolderStyle,x=>opts.FolderStyle=x);
                Flag(p,"Счётчики непрочитанных чатов в папках",opts.FolderCounts,x=>opts.FolderCounts=x);
                Choice(p,"Праздничное оформление",new[]{"По календарю","Всегда","Никогда"},opts.Holiday,x=>opts.Holiday=x);
                Flag(p,"Снег в чате",opts.Snow,x=>opts.Snow=x);
                Choice(p,"Фон диалога",new[]{"Голубой","Мятный","Лавандовый"},opts.Bubble,x=>opts.Bubble=x);
                Choice(p,"Форма аватаров",new[]{"Круг","Скруглённый квадрат","Квадрат"},opts.Avatar==23?0:opts.Avatar==10?1:2,x=>opts.Avatar=new[]{23,10,0}[x]);
                Choice(p,"Размер сообщений",new[]{"13","15","17","19","21"},(opts.FontSize-13)/2,x=>opts.FontSize=13+2*x);
                Flag(p,"Скруглять сообщения",opts.Cards,x=>opts.Cards=x);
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
                    if(w.IsVisible)Go(2);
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
                var p=Card(body,"ZephyrGram · 0.2.13",Network.Text+" · TDLib 1.8.71 · "+chats.Count+" чатов");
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
