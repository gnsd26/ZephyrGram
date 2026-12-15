using System.Diagnostics;
using System.Threading;

namespace Zephyr;
public partial class Main {
    record AiChatOptions(bool Video=false,string Model="",bool Gifs=false,int Temperature=7,int MaxLength=0);
    Dictionary<long,AiChatOptions> AiChatSettings()=>Restore("ai-chat-settings",new Dictionary<long,AiChatOptions>());
    AiChatOptions AiChatSetting(long id)=>AiChatSettings().GetValueOrDefault(id,new());
    void AiChatSettingsPage(System.Windows.Window owner,long chat){
        var settings=AiChatSetting(chat);var w=Sheet(owner,"Модель и медиа",580,620);var p=new StackPanel{Margin=new Thickness(14)};
        w.Content=new ScrollViewer{Content=p,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        var model=Entry(p,"Модель для чата · пусто для общей",settings.Model);
        var temperatures=Enumerable.Range(0,11).Select(t=>(t/10d).ToString("F1")).ToArray();
        var temp=Select(p,"Температура ответа",temperatures,Math.Clamp(settings.Temperature,0,10));
        var length=Entry(p,"Максимум символов · 0 — без ограничения",settings.MaxLength.ToString());
        var gif=Toggle(p,"Иногда отправлять сохранённую GIF после автоответа",settings.Gifs);
        gif.Visibility=ShowIf(CanUseMemory(chat));
        var video=Toggle(p,"Передавать кадр видео и видеосообщений",settings.Video);
        p.Children.Add(Txt("Кадр отправляется настроенному ИИ-серверу. Для работы нужен FFmpeg.",13));
        p.Children.Add(Act("Сохранить",()=>{
            if(!int.TryParse(length.Text,out int max)||max is <0 or >4000||max is >0 and <40){
                MessageBox.Show(w,"Укажите 0 или от 40 до 4000 символов.");return;
            }
            if(gif.IsChecked==true&&!settings.Gifs&&MessageBox.Show(w,"Разрешить автоматически отправлять случайную GIF из сохранённых в этот личный чат после некоторых ответов?","Сохранённые GIF",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            if(video.IsChecked==true&&!settings.Video&&MessageBox.Show(w,"Разрешить отправку кадра обычных видео и видеосообщений из этого чата на настроенный ИИ-сервер?","Доступ к видео",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            if(!chats.TryGetValue(chat,out var c)||!CanUseAi(c)||c.Ttl!=0)return;
            var all=AiChatSettings();all[chat]=new(video.IsChecked==true,model.Text.Trim(),gif.IsChecked==true&&CanUseMemory(chat),temp.SelectedIndex,max);Protect("ai-chat-settings",all);CancelReply(chat);w.Close();
        },true));w.ShowDialog();
    }
    static async Task<byte[]> AiVideoFrame(string input,CancellationToken token){
        token.ThrowIfCancellationRequested();
        if(new FileInfo(input).Length>5_000_000)throw new IOException("Размер видео превышает 5 МБ");
        var exe=FindRoundEncoder()??throw new IOException("Для видео требуется FFmpeg");
        var start=new ProcessStartInfo(exe){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
        foreach(var arg in new[]{"-nostdin","-v","error","-protocol_whitelist","file","-format_whitelist","mov,matroska,webm","-i",input,"-frames:v","1","-vf","scale=640:640:force_original_aspect_ratio=decrease","-f","image2pipe","-vcodec","mjpeg","pipe:1"})start.ArgumentList.Add(arg);
        using var process=Process.Start(start)??throw new IOException("Не удалось запустить FFmpeg");
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);deadline.CancelAfter(TimeSpan.FromSeconds(15));
        using var kill=deadline.Token.Register(()=>{try{if(!process.HasExited)process.Kill(true);}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}});
        var errors=process.StandardError.ReadToEndAsync();
        using var buffer=new MemoryStream();var chunk=new byte[16384];int n;
        while((n=await process.StandardOutput.BaseStream.ReadAsync(chunk,deadline.Token))>0){if(buffer.Length+n>2_000_000){try{process.Kill(true);}catch{}throw new IOException("Кадр слишком большой");}buffer.Write(chunk,0,n);}
        await process.WaitForExitAsync(deadline.Token);await errors;deadline.Token.ThrowIfCancellationRequested();
        if(process.ExitCode!=0||buffer.Length==0)throw new IOException("Не удалось извлечь кадр видео");
        return buffer.ToArray();
    }
    static async Task AiVideoTest(){
        var path=Path.Combine(Path.GetTempPath(),"zephyr-video-test-"+Guid.NewGuid().ToString("N")+".mp4");
        try{
            var exe=FindRoundEncoder()??throw new IOException("Для видео требуется FFmpeg");
            var start=new ProcessStartInfo(exe){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true};
            foreach(var arg in new[]{"-nostdin","-v","error","-f","lavfi","-i","color=c=blue:s=64x64:d=1","-frames:v","1","-y",path})start.ArgumentList.Add(arg);
            using var process=Process.Start(start)??throw new IOException("FFmpeg unavailable");var errors=process.StandardError.ReadToEndAsync();await process.WaitForExitAsync();await errors;
            if(process.ExitCode!=0)throw new InvalidDataException("Synthetic video creation");
            var frame=await AiVideoFrame(path,CancellationToken.None);
            if(frame.Length<4||frame[0]!=0xff||frame[1]!=0xd8)throw new InvalidDataException("Video frame extraction");
            using var canceled=new CancellationTokenSource();canceled.Cancel();
            try{await AiVideoFrame(path,canceled.Token);throw new InvalidDataException("Video cancellation");}catch(OperationCanceledException){}
        }finally{if(File.Exists(path))File.Delete(path);}
    }
}
