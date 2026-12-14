namespace Zephyr;
public partial class Main {
    void Inline(Chat chat){
        var w=Sheet(this,"Инлайн · "+chat.Title,620);
        var p=new StackPanel{Margin=new Thickness(18)};w.Content=new ScrollViewer{Content=p};
        var bot=Entry(p,"Имя бота","@gif");var query=Entry(p,"Запрос");
        bool own=Active("inline_as_own");
        var mode=Txt(own?"Поддерживаемые медиа будут отправлены как свои.":"Отправка с указанием бота.");
        p.Children.Add(mode);var results=new StackPanel();
        var find=Act("Найти",async()=>{
            results.Children.Clear();
            try{
                var id=(await td.Ask("searchPublicChat",new{username=bot.Text.Trim().TrimStart('@')}))["type"].N("user_id");
                var reply=await td.Ask("getInlineQueryResults",new{bot_user_id=id,chat_id=chat.Id,query=query.Text,offset=""});
                foreach(var result in reply.A("results").Take(30)){
                    var what=own?store.Invoke("inline_as_own",new{type=result.Kind()}):"";
                    var media=what==""?null:result[what];
                    var file=what=="photo"?media.A("sizes").LastOrDefault()?["photo"]:media?[what];
                    bool copy=own&&file.N("id")!=0&&file?["remote"].S("id")!="";
                    var card=Card(results,result.S("title").TakeText(50)+" · "+result.Kind().Replace("inlineQueryResult",""),result.S("description").TakeText(140));
                    var thumb=media?["thumbnail"]?["file"]??result["thumbnail"]?["file"]??media?["sizes"]?.AsArray().FirstOrDefault()?["photo"];
                    if(thumb!=null){
                        var image=new Image{MaxHeight=120,HorizontalAlignment=HorizontalAlignment.Left};card.Children.Add(image);
                        _=Run(()=>Preview(thumb,image));
                    }
                    var send=Act(copy?"Отправить как своё":"Отправить через бота",async()=>{
                        if(!w.IsVisible||chat.Id!=current)return;
                        if(MessageBox.Show(w,"Отправить результат в «"+chat.Title+"»?","ZephyrGram",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
                        try{
                            CancelReply(chat.Id);
                            if(copy){
                                var kind=char.ToUpperInvariant(what[0])+what[1..];
                                var input=Obj("input"+kind);input[what]=Obj("inputFileId",new{id=file.N("id")});
                                foreach(string key in new[]{"width","height","duration","title","performer"})if(media[key]!=null)input[key]=media[key].DeepClone();
                                var content=Obj("inputMessage"+kind);content[what]=input;
                                await td.Ask("sendMessage",new{chat_id=chat.Id,input_message_content=content});
                            }else await td.Ask("sendInlineQueryResultMessage",new{chat_id=chat.Id,query_id=reply.S("inline_query_id"),result_id=result.S("id")});
                            w.Close();
                        }catch(Exception e){MessageBox.Show(w,e.Message);}
                    });
                    card.Children.Add(send);
                }
                if(results.Children.Count==0)results.Children.Add(Txt("Ничего не найдено"));
            }catch(Exception ex){results.Children.Add(Txt(ex.Message));}
        },true);p.Children.Add(find);p.Children.Add(results);w.ShowDialog();
    }
}
