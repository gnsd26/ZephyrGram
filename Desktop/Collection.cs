namespace Zephyr;
public partial class Main {
    readonly HashSet<long> badThumbs=new();
    async void StickerPreview(Panel panel,JsonNode thumb,int size){
        var id=thumb.N("id");
        if(badThumbs.Contains(id))return;
        var image=new Image{MaxHeight=size,MaxWidth=size,Stretch=Stretch.Uniform};
        panel.Children.Add(image);
        try{await Preview(thumb,image);}
        catch{badThumbs.Add(id);image.Visibility=Visibility.Collapsed;}
    }
    void Collection(Chat chat){
        var w=Sheet(this,"Стикеры и GIF  ·  "+chat.Title,720,590);
        var root=new DockPanel{Margin=new Thickness(18)};w.Content=root;
        var header=new StackPanel();DockPanel.SetDock(header,Dock.Top);root.Children.Add(header);
        var results=new WrapPanel();
        var scroll=new ScrollViewer{Content=results,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};root.Children.Add(scroll);
        var query=Entry(header,"Поиск стикеров по эмодзи");
        var status=Txt("");int request=0;
        async void Find(int mode){
            int stamp=++request;
            results.Children.Clear();status.Text="Загрузка…";
            try{
                var result=mode switch{
                    0=>await td.Ask("getRecentStickers",new{is_attached=false}),
                    1=>await td.Ask("getFavoriteStickers"),
                    2=>await td.Ask("getSavedAnimations"),
                    _=>await td.Ask("getStickers",new{sticker_type=Obj("stickerTypeRegular"),query=query.Text.Trim(),limit=60,chat_id=chat.Id})
                };
                if(!w.IsVisible||request!=stamp)return;
                bool gif=mode==2;
                var items=result.A(gif?"animations":"stickers");
                status.Text=items.Count==0?"Здесь пока пусто":"Выберите вложение  ·  "+items.Count;
                int count=0;
                foreach(var asset in items){
                    var file=asset[gif?"animation":"sticker"];
                    if(file.N("id")==0)continue;
                    var button=Act("",async()=>{
                        if(chat.Id!=current||!w.IsVisible)return;
                        if(MessageBox.Show(w,"Отправить "+(gif?"GIF":"стикер")+" в «"+chat.Title+"»?","ZephyrGram",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
                        try{
                            var input=Obj("inputFileId",new{id=file.N("id")});
                            var width=asset.N("width");var height=asset.N("height");
                            var content=gif?Obj("inputMessageAnimation",new{animation=Obj("inputAnimation",new{animation=input,width,height,duration=asset.N("duration")})}):
                                Obj("inputMessageSticker",new{sticker=Obj("inputSticker",new{sticker=input,width,height}),emoji=asset.S("emoji")});
                            CancelReply(chat.Id);
                            await td.Ask("sendMessage",new{chat_id=chat.Id,input_message_content=content});w.Close();
                        }catch(Exception e){status.Text=e.Message;}
                    });
                    var tile=new StackPanel{Width=106};button.Content=tile;
                    if(asset["thumbnail"]?["file"] is JsonNode thumb)StickerPreview(tile,thumb,94);
                    var label=Txt(gif?"GIF · "+asset.N("duration")+" с":asset.S("emoji"),18);
                    label.TextAlignment=TextAlignment.Center;tile.Children.Add(label);
                    results.Children.Add(button);
                    if(++count%30==0){await Task.Delay(150);if(!w.IsVisible||request!=stamp)return;}
                }
            }catch(Exception e){if(request==stamp)status.Text=e.Message;}
        }
        Row(header,Act("Недавние",()=>Find(0)),Act("Избранные",()=>Find(1)),Act("Сохранённые GIF",()=>Find(2)),Act("Искать",()=>Find(3),true));
        query.KeyDown+=(_,e)=>{if(e.Key==Key.Enter)Find(3);};
        header.Children.Add(status);w.Loaded+=(_,_)=>Find(0);w.ShowDialog();
    }
}
