using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Zephyr;
public partial class Main {
    static JsonObject ScheduledOptions(DateTimeOffset? date, bool quiet)=>Obj("messageSendOptions",new {disable_notification=quiet,scheduling_state=date==null?null:Obj("messageSchedulingStateSendAtDate",new {send_date=date.Value.ToUnixTimeSeconds(),repeat_period=0})});
    static void ScheduledTest(){
        var date=DateTimeOffset.FromUnixTimeSeconds(2000000000);
        var scheduled=ScheduledOptions(date,false);
        if(scheduled.Kind()!="messageSendOptions"||scheduled.B("disable_notification")||scheduled["scheduling_state"].Kind()!="messageSchedulingStateSendAtDate"||scheduled["scheduling_state"].N("send_date")!=2000000000||scheduled["scheduling_state"].N("repeat_period")!=0)throw new InvalidDataException("Scheduled message options");
        var quiet=ScheduledOptions(null,true);
        if(!quiet.B("disable_notification")||quiet["scheduling_state"]!=null)throw new InvalidDataException("Quiet message options");
    }
    DateTimeOffset? ScheduleDate(Window owner, DateTime? initial = null) {
        var w=Sheet(owner,"Дата отправки",360,280);
        var panel=new StackPanel{Margin=new Thickness(20)}; w.Content=panel;
        var date=new DatePicker{SelectedDate=(initial??DateTime.Now.AddHours(1)).Date,Margin=new Thickness(0,8,0,8)};
        var time=new TextBox{Text=(initial??DateTime.Now.AddHours(1)).ToString("HH:mm"),Margin=new Thickness(0,0,0,12)};
        panel.Children.Add(Txt("Выберите дату и время")); panel.Children.Add(date); panel.Children.Add(time);
        DateTimeOffset? result=null;
        panel.Children.Add(Act("Готово",()=>{
            if(date.SelectedDate==null||!TimeSpan.TryParseExact(time.Text.Trim(),@"hh\:mm",System.Globalization.CultureInfo.InvariantCulture,out var t)||t<TimeSpan.Zero||t>=TimeSpan.FromDays(1)){MessageBox.Show(w,"Укажите дату и время в формате ЧЧ:ММ.");return;}
            var local=DateTime.SpecifyKind(date.SelectedDate.Value.Date.Add(t),DateTimeKind.Local);
            if(TimeZoneInfo.Local.IsInvalidTime(local)||local<=DateTime.Now){MessageBox.Show(w,"Выберите существующее время в будущем.");return;}
            result=new DateTimeOffset(local); w.Close();
        },true)); w.ShowDialog(); return result;
    }
    async void SendQuiet(object sender,RoutedEventArgs e)=>await SendWithOptions(false);
    async void SendScheduled(object sender,RoutedEventArgs e)=>await SendWithOptions(true);
    async Task SendWithOptions(bool scheduled){
        if(current==0||sending||!Composer.IsEnabled||string.IsNullOrWhiteSpace(Compose.Text))return;
        if(editId!=0){Say("Сначала завершите редактирование");return;}
        if(scheduled&&chats.GetValueOrDefault(current)?.SecretId!=0){Say("В секретных чатах нет отложенной отправки");return;}
        var chat=current; var original=Compose.Text;
        DateTimeOffset? date=scheduled?ScheduleDate(this):null;
        if(scheduled&&date==null)return;
        if(chat!=current||Compose.Text!=original)return;
        await Run(()=>Transmit(TextContent(chats.GetValueOrDefault(chat)?.SecretId==0?SignedText(original.Trim()):original.Trim()),ScheduledOptions(date,!scheduled)));
    }
    void ShowScheduled(object sender,RoutedEventArgs e){
        if(current==0)return;
        if(chats.GetValueOrDefault(current)?.SecretId!=0){Say("В секретных чатах нет отложенной отправки");return;}
        long chat=current;
        var w=Sheet(this,"Запланированные сообщения",560,600);
        var body=new StackPanel{Margin=new Thickness(20)};w.Content=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        async Task Refresh(){
            body.Children.Clear();
            try{
                var list=await td.Ask("getChatScheduledMessages",new {chat_id=chat});
                if(list.A("messages").Count==0)body.Children.Add(Txt("Нет запланированных сообщений"));
                foreach(var m in list.A("messages")){
                    long id=m.N("id"); var state=m["scheduling_state"]; long at=state.N("send_date");
                    var box=Card(body,at>0?DateTimeOffset.FromUnixTimeSeconds(at).LocalDateTime.ToString("g"):"Запланировано",Summary(m["content"]));
                    Row(box,Act("Отправить сейчас",async()=>{try{await td.Ask("editMessageSchedulingState",new {chat_id=chat,message_id=id,scheduling_state=(object)null});await Refresh();}catch(Exception ex){Error(ex);}}),
                        Act("Изменить время",async()=>{var d=ScheduleDate(w,at>0?DateTimeOffset.FromUnixTimeSeconds(at).LocalDateTime:null);if(d==null)return;try{await td.Ask("editMessageSchedulingState",new {chat_id=chat,message_id=id,scheduling_state=Obj("messageSchedulingStateSendAtDate",new {send_date=d.Value.ToUnixTimeSeconds(),repeat_period=0})});await Refresh();}catch(Exception ex){Error(ex);}}),
                        Act("Удалить",async()=>{if(MessageBox.Show(w,"Удалить запланированное сообщение?","ZephyrGram",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;try{await td.Ask("deleteMessages",new {chat_id=chat,message_ids=new[]{id},revoke=true});await Refresh();}catch(Exception ex){Error(ex);}}));
                }
            }catch(Exception ex){body.Children.Add(Txt("Не удалось получить список. "+ex.Message));}
        }
        w.Loaded+=async(_,_)=>await Refresh();w.ShowDialog();
    }
}
