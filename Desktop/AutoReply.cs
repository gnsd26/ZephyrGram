using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Threading;
namespace Zephyr;
public partial class Main {
    readonly Dictionary<long,CancellationTokenSource> running=new();
    readonly Dictionary<long,long> handled=new();
    readonly Dictionary<long,DateTime> lastReply=new();
    readonly Dictionary<long,string> proposals=new();
    readonly Queue<string> activity=new();
    static readonly HttpClient aiClient=new(new HttpClientHandler{AllowAutoRedirect=false}){Timeout=TimeSpan.FromSeconds(80),MaxResponseContentBufferSize=4*1024*1024};
    static string BaseUrl(string value){
        if(!Uri.TryCreate(value.Trim(),UriKind.Absolute,out var uri)||!string.IsNullOrEmpty(uri.UserInfo)||uri.Query!=""||uri.Fragment!=""||
            !(uri.Scheme=="https"||uri.Scheme=="http"&&uri.IsLoopback))throw new IOException("Нужен адрес HTTPS или локальный HTTP без параметров.");
        var host=uri.AbsoluteUri.TrimEnd('/');
        return host.EndsWith("/v1",StringComparison.Ordinal)?host:host+"/v1";
    }
    async Task<JsonNode> CallAi(string resource,HttpContent body,CancellationToken token){
        using var request=new HttpRequestMessage(body==null?HttpMethod.Get:HttpMethod.Post,BaseUrl(opts.Host)+resource){Content=body};
        if(test){
            var payload=JsonNode.Parse(await body.ReadAsStringAsync(token));
            if(resource!="/chat/completions"||payload.A("messages").Last().S("content") is not ("Привет" or "Подготовь приветствие." or "Подготовь реплику для продолжения разговора."))throw new InvalidDataException("Test request");
            return JsonNode.Parse("""{"choices":[{"message":{"content":"Привет!"}}]}""");
        }
        if(opts.Token.Length!=0)request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",opts.Token);
        using var response=await aiClient.SendAsync(request,token);
        if(!response.IsSuccessStatusCode)throw new IOException("Ошибка ИИ-сервера · HTTP "+(int)response.StatusCode);
        return JsonNode.Parse(await response.Content.ReadAsStringAsync(token));
    }
    async Task<string> Complete(List<Line> lines,CancellationToken token,string photo=null,string model=null,double temperature=0.7){
        if(string.IsNullOrWhiteSpace(model)&&opts.Model.Trim()=="")throw new IOException("Выберите модель в настройках ИИ.");
        var data=JsonSerializer.SerializeToNode(lines).AsArray();
        if(photo!=null)data.Last()["content"]=JsonSerializer.SerializeToNode(new object[]{new {type="text",text=lines.Last().content},new {type="image_url",image_url=new {url=photo}}});
        var result=await CallAi("/chat/completions",JsonContent.Create(new {model=string.IsNullOrWhiteSpace(model)?opts.Model:model,messages=data,stream=false,temperature}),token);
        string text=result.A("choices").FirstOrDefault()?["message"].S("content")?.Trim();
        if(string.IsNullOrWhiteSpace(text))throw new IOException("Модель вернула пустой ответ.");
        return text;
    }
    void Record(long chat,string info){
        activity.Enqueue(DateTime.Now.ToString("HH:mm:ss")+"   "+(chats.TryGetValue(chat,out var c)?c.Title:chat)+" · "+info);
        while(activity.Count>50)activity.Dequeue();
    }
    void CancelReply(long chat,bool cancelMemory=true){
        CancelAiConversation(chat);
        if(running.Remove(chat,out var item))item.Cancel();
        if(cancelMemory)CancelMemoryUpdate(chat);
    }
    void InvalidateReply(long chat,long message){
        if(handled.GetValueOrDefault(chat)!=message)return;
        CancelReply(chat);proposals.Remove(chat);ShowDraft();
    }
    void CancelAll(){
        foreach(var chat in conversationJobs.Keys.ToArray())CancelAiConversation(chat);
        foreach(var id in running.Keys.ToArray())CancelReply(id);
        foreach(var id in memoryUpdating.Keys.ToArray())CancelMemoryUpdate(id);
    }
    void ShowDraft(){
        AiBar.Visibility=ShowIf(proposals.TryGetValue(current,out string value));
        AiResult.Text="ИИ · "+value;AiResult.ToolTip=value;
    }
    void AcceptDraft(object s,RoutedEventArgs e){
        if(!proposals.Remove(current,out var value))return;
        if(!chats.TryGetValue(current,out var chat)||!CanUseAi(chat)){ShowDraft();return;}
        if(editId!=0){proposals[current]=value;Say("Завершите редактирование");return;}
        if(Compose.Text.Length>0)Compose.AppendText(Environment.NewLine);
        Compose.AppendText(value);Compose.CaretIndex=Compose.Text.Length;Compose.Focus();ShowDraft();
    }
    void RejectDraft(object s,RoutedEventArgs e){proposals.Remove(current);ShowDraft();}
    readonly long startedAt=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    static bool Sensitive(string text)=>System.Text.RegularExpressions.Regex.IsMatch(text,
        @"(?i)\b(?:пароль|код\s+(?:подтверждения|входа|для входа)|otp|password|verification code|login code|api[_ -]?key)\b|(?<!\d)(?:\d[ -]?){13,19}(?!\d)");
    bool Eligible(JsonNode m,long chat,Mode mode){
        if(!ready||closing||!opts.Running||!Active("ai_autoreply")||me==0||mode.Kind<1||mode.Kind>2)return false;
        if(!chats.TryGetValue(chat,out var c)||!CanUseAi(c)||chat==me||chat==777000||!CanSendToAi(m,chat)||m["content"].B("has_spoiler")||Hidden(m))return false;
        if(m.B("is_outgoing")||m.N("date")<Math.Max(startedAt,DateTimeOffset.UtcNow.ToUnixTimeSeconds()-120)||handled.GetValueOrDefault(chat)>=m.N("id"))return false;
        long from=m["sender_id"].N("user_id");
        if(from==0||from==me||from==777000||!users.ContainsKey(from)||bots.Contains(from)||m.N("via_bot_user_id")!=0)return false;
        if(c.Type=="Группа"&&!m.B("contains_unread_mention"))return false;
        return m["content"].Kind() switch{"messageText"=>true,"messagePhoto"=>mode.Photos,"messageVoiceNote"=>mode.Voices,"messageVideo" or "messageVideoNote"=>c.Ttl==0&&AiChatSetting(chat).Video,_=>false};
    }
    void OnIncoming(JsonNode m){
        long chat=m.N("chat_id");
        if(!chats.TryGetValue(chat,out var c)||!CanUseAi(c)){CancelReply(chat);proposals.Remove(chat);return;}
        if(m.B("is_outgoing")){CancelReply(chat,false);proposals.Remove(chat);ShowDraft();return;}
        if(!opts.Replies.TryGetValue(chat,out var mode)||!Eligible(m,chat,mode))return;
        handled[chat]=m.N("id");
        CancelReply(chat,false);proposals.Remove(chat);ShowDraft();
        if(Sensitive(Summary(m["content"]))){Record(chat,"возможные конфиденциальные данные");return;}
        var job=running[chat]=new CancellationTokenSource();
        _=Auto(m,mode,job);
    }
    async Task Auto(JsonNode m,Mode mode,CancellationTokenSource job){
        var token=job.Token;long chat=m.N("chat_id"),owner=me; var aiSettings=AiChatSetting(chat);
        bool Continuing()=>ready&&!closing&&me==owner&&opts.Running&&Active("ai_autoreply")
            &&opts.Replies.GetValueOrDefault(chat)==mode&&AiChatSetting(chat)==aiSettings&&chats.TryGetValue(chat,out var currentChat)&&CanUseAi(currentChat)&&(!(m["content"].Kind() is "messageVideo" or "messageVideoNote")||currentChat.Ttl==0);
        try{
            await Task.Delay(test?TimeSpan.FromMilliseconds(50):TimeSpan.FromSeconds(Math.Clamp(mode.Delay,2,120)),token);
            if(!Continuing())return;
            var body=m["content"];
            string text=Summary(body),photo=null;
            if(body.Kind() is "messagePhoto" or "messageVoiceNote" or "messageVideo" or "messageVideoNote"){
                var file=Media(body);
                if(file==null||file.N("size")>5_000_000)throw new IOException("Размер медиа превышает 5 МБ");
                string path=await Download(file);token.ThrowIfCancellationRequested();
                if(!Continuing())return;
                if(new FileInfo(path).Length>5_000_000)throw new IOException("Размер медиа превышает 5 МБ");
                var bytes=body.Kind() is "messageVideo" or "messageVideoNote"?await AiVideoFrame(path,token):await File.ReadAllBytesAsync(path,token);
                if(!Continuing())return;
                if(body.Kind() is "messagePhoto" or "messageVideo" or "messageVideoNote")photo="data:image/jpeg;base64,"+Convert.ToBase64String(bytes);
                else{
                    using var form=new MultipartFormDataContent();
                    form.Add(new StringContent("whisper-1"),"model");
                    form.Add(new ByteArrayContent(bytes),"file","voice.ogg");
                    text=(await CallAi("/audio/transcriptions",form,token)).S("text");
                }
            }
            token.ThrowIfCancellationRequested();
            if(!Continuing())return;
            if(Sensitive(text)){Record(chat,"пропуск защищённого текста");return;}
            string prompt=store.Invoke("ai_autoreply",new {text,prompt=opts.SystemPrompt+"\n"+mode.Prompt,tone=mode.Tone,skipLinks=mode.SkipLinks,skipShort=mode.Short});
            if(prompt==""){Record(chat,"пропуск по фильтру");return;}
            string instruction=AiTemporaryInstruction(chat);
            if(instruction.Length>0)prompt+="\n"+instruction;
            if(mode.Language!="")prompt+="\nЯзык ответа: "+mode.Language;
            if(mode.Gender!=0)prompt+="\nРод собеседника: "+(mode.Gender==1?"мужской":"женский");
            if(!string.IsNullOrWhiteSpace(mode.About))prompt+="\nО собеседнике: "+mode.About;
            if(!string.IsNullOrWhiteSpace(mode.Notes))prompt+="\nЗаметки владельца: "+mode.Notes;
            bool reactions=mode.Kind==2&&mode.Reactions;
            string[] emoji={"👍","❤️","🔥","👏","😁","😢"};
            if(reactions)prompt+="\nКогда достаточно реакции без ответа, верни только один символ из списка "+string.Join(" ",emoji);
            if(aiSettings.MaxLength>0)prompt+=$"\nОтветь законченным предложением длиной до {aiSettings.MaxLength} символов.";
            var lines=new List<Line>{new("system",prompt)};
            var style=chats[chat].Ttl==0?AiStylePrompt(chat):"";
            if(style.Length>0)lines.Add(new("system",style));
            if(mode.Context>0){
                var history=await td.Ask("getChatHistory",new {chat_id=chat,from_message_id=m.N("id"),limit=Math.Min(mode.Context,30)+1});
                token.ThrowIfCancellationRequested();
                if(!Continuing())return;
                foreach(var item in history.A("messages").Where(x=>x.N("id")<m.N("id")).Take(mode.Context).Reverse()){
                    if(item["content"].Kind()!="messageText"||!CanSendToAi(item,chat)||Hidden(item)||Sensitive(Summary(item["content"])))continue;
                    lines.Add(new(item.B("is_outgoing")?"assistant":"user",Summary(item["content"]).TakeText(800)));
                }
            }
            var memory=m["topic_id"]==null?await FindReplyMemory(owner,chat,token):null;
            if(memory!=null){
                string context=MemoryPrompt(memory.View);
                if(context.Length>0)lines.Insert(1,new("system",context));
            }
            lines.Add(new("user",text.TakeText(3500)));
            token.ThrowIfCancellationRequested();
            if(!Continuing()||memory!=null&&!CurrentReplyMemory(chat,owner,memory.Consent))return;
            var answer=await Complete(lines,token,photo,aiSettings.Model,Math.Clamp(aiSettings.Temperature,0,10)/10d);
            token.ThrowIfCancellationRequested();
            if(!Continuing())return;
            var latest=chats[chat].Last;
            if(latest!=null&&latest.N("id")>m.N("id")){Record(chat,"появилось новое сообщение");return;}
            QueueReplyMemory(owner,chat,mode,m,memory);
            if(mode.Kind==1||aiSettings.MaxLength>0&&answer.Length>aiSettings.MaxLength||answer.Length>4000||DateTime.UtcNow-lastReply.GetValueOrDefault(chat)<TimeSpan.FromSeconds(25)||
                chats[chat].ServerDraft||chat==current&&Compose.Text.Length>0||drafts.GetValueOrDefault(chat,"").Length>0){
                proposals[chat]=answer;ShowDraft();Record(chat,"черновик готов");
                Say("Черновик ИИ · "+chats[chat].Title);return;
            }
            lastReply[chat]=DateTime.UtcNow;
            if(reactions&&emoji.Contains(answer)){
                if(!test)await React(chat,m.N("id"),answer,false);
                Record(chat,"реакция передана Telegram");return;
            }
            if(!test){
                var sent=await td.Ask("sendMessage",new {chat_id=chat,reply_to=Obj("inputMessageReplyToMessage",new {message_id=m.N("id")}),input_message_content=TextContent(answer)});
                if(sent["sending_state"].Kind()!="messageSendingStateFailed"&&aiSettings.Gifs&&CanUseMemory(chat)&&Random.Shared.Next(10)==0){
                    var saved=(await td.Ask("getSavedAnimations")).A("animations");
                    if(saved.Count>0&&Continuing()&&CanUseMemory(chat)&&handled.GetValueOrDefault(chat)==m.N("id")){
                        var asset=saved[Random.Shared.Next(saved.Count)];
                        var animation=Obj("inputAnimation",new{animation=Obj("inputFileId",new{id=asset["animation"].N("id")}),
                            width=asset.N("width"),height=asset.N("height"),duration=asset.N("duration")});
                        await td.Ask("sendMessage",new{chat_id=chat,input_message_content=Obj("inputMessageAnimation",new{animation})});
                    }
                }
            }
            Record(chat,"ответ передан Telegram");
        }catch(OperationCanceledException){Record(chat,token.IsCancellationRequested?"отменено":"тайм-аут");}
        catch(Exception ex){Record(chat,ex is IOException?ex.Message.TakeText(100):"ошибка подключения к ИИ");Say("Автоответчик · см. журнал в настройках ИИ");}
        finally{if(running.GetValueOrDefault(chat)==job)running.Remove(chat);job.Dispose();}
    }
}
