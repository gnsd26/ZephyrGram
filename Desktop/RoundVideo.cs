using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Zephyr;

public partial class Main {
    const int RoundSize=384;
    const int RoundLimit=60;
    const int RoundMaxBytes=32*1024*1024;
    const string RoundFilter="crop='min(iw,ih)':'min(iw,ih)',scale=384:384,setsar=1,format=yuv420p,"+
        "geq=lum='if(lte(hypot(X-W/2,Y-H/2),W/2-1),lum(X,Y),16)':"+
        "cb='if(lte(hypot(X-W/2,Y-H/2),W/2-1),cb(X,Y),128)':"+
        "cr='if(lte(hypot(X-W/2,Y-H/2),W/2-1),cr(X,Y),128)'";
    sealed record RoundDevice(string Name,string Input,bool Video);
    Window roundWindow;
    bool roundTestCaptured;
    static string RoundDraftDirectory=>Path.Combine(Config.Root,"round-drafts");

    static string FindRoundEncoder(){
        var directories=new[]{AppContext.BaseDirectory,@"C:\ffmpeg\bin"}.Concat((Environment.GetEnvironmentVariable("PATH")??"")
            .Split(Path.PathSeparator,StringSplitOptions.RemoveEmptyEntries));
        foreach(var entry in directories){
            var directory=entry.Trim().Trim('"');
            if(!Path.IsPathFullyQualified(directory))continue;
            var executable=Path.Combine(directory,"ffmpeg.exe");
            if(File.Exists(executable))return executable;
        }
        return null;
    }

    static Process RoundProcess(string executable,params string[] arguments){
        var process=new Process{StartInfo=new ProcessStartInfo(executable){
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,
            RedirectStandardOutput=true,RedirectStandardError=true,StandardErrorEncoding=Encoding.UTF8
        }};
        foreach(var argument in arguments)process.StartInfo.ArgumentList.Add(argument);
        return process;
    }

    static Process RoundEncoder(string executable,string path,string seconds,string[] input,string audioStream){
        string[] output={"-map","0:v:0","-map",audioStream,"-vf",RoundFilter,"-r","30","-fps_mode","cfr",
            "-c:v","libx264","-threads","2","-preset","ultrafast","-crf","25","-maxrate","2200k","-bufsize","4400k",
            "-c:a","aac","-ac","1","-ar","48000","-b:a","64k","-t",seconds,"-movflags","+faststart",path};
        return RoundProcess(executable,["-hide_banner","-loglevel","error","-nostats","-progress","pipe:1",..input,..output]);
    }

    static void KillRoundProcess(Process process){
        try{if(!process.HasExited)process.Kill();}
        catch(InvalidOperationException){}
        catch(System.ComponentModel.Win32Exception){}
    }

    static async Task<RoundDevice[]> ListRoundDevices(string executable,CancellationToken cancel){
        using var process=RoundProcess(executable,"-hide_banner","-list_devices","true","-f","dshow","-i","dummy");
        process.Start();
        using var registration=cancel.Register(()=>KillRoundProcess(process));
        var output=process.StandardOutput.ReadToEndAsync();
        var errors=process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        await output;
        string log=await errors;
        cancel.ThrowIfCancellationRequested();
        var devices=new List<RoundDevice>();
        foreach(var line in log.Split('\n')){
            var device=Regex.Match(line,"""\]\s+"(?<name>.+)"\s+\((?<kind>video|audio)\)\s*$""");
            if(device.Success){
                string name=device.Groups["name"].Value;
                devices.Add(new RoundDevice(name,name,device.Groups["kind"].Value=="video"));
                continue;
            }
            var alternative=Regex.Match(line,"""Alternative name "(?<name>.+)"\s*$""");
            if(alternative.Success&&devices.Count>0)devices[^1]=devices[^1] with{Input=alternative.Groups["name"].Value};
        }
        return devices.ToArray();
    }

    static async Task<bool> RemoveRoundDraft(string path){
        if(path==null)return true;
        for(int attempt=0;attempt<10;attempt++){
            try{File.Delete(path);return true;}
            catch(IOException){}
            catch(UnauthorizedAccessException){}
            await Task.Delay(150);
        }
        return false;
    }

    static void ClearStaleRoundDrafts(){
        if(!Directory.Exists(RoundDraftDirectory))return;
        try{
            foreach(var path in Directory.EnumerateFiles(RoundDraftDirectory,"*.mp4")){
                if(Guid.TryParseExact(Path.GetFileNameWithoutExtension(path),"N",out _)&&
                    File.GetLastWriteTimeUtc(path)<DateTime.UtcNow.AddDays(-1))DeleteVoiceSource(path);
            }
        }catch(IOException){}
        catch(UnauthorizedAccessException){}
    }

    void StopRoundVideo()=>roundWindow?.Close();

    void RecordRound(object sender,RoutedEventArgs e){
        if(!ready||closing||!chats.TryGetValue(current,out var chat)||roundWindow!=null||RecordingVoice||sending||!Composer.IsEnabled)return;
        if(editId!=0){Say("Сначала завершите редактирование");return;}
        if(InCall){Say("Сначала завершите звонок");return;}
        StopVoicePlayback();
        long reply=replyId;
        var dialog=Sheet(this,"Видеосообщение",480,620);
        dialog.MinWidth=420;
        dialog.ShowInTaskbar=false;
        var body=new StackPanel{Margin=new Thickness(20)};
        dialog.Content=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        body.Children.Add(Txt(chat.DisplayTitle,18,true));
        var camera=new ComboBox{DisplayMemberPath=nameof(RoundDevice.Name),MinHeight=34};
        var microphone=new ComboBox{DisplayMemberPath=nameof(RoundDevice.Name),MinHeight=34};
        body.Children.Add(Txt("Камера",13,true));
        body.Children.Add(camera);
        body.Children.Add(Txt("Микрофон",13,true));
        body.Children.Add(microphone);
        System.Windows.Automation.AutomationProperties.SetName(camera,"Камера");
        System.Windows.Automation.AutomationProperties.SetName(microphone,"Микрофон");

        var player=new MediaElement{LoadedBehavior=MediaState.Manual,UnloadedBehavior=MediaState.Close,
            Width=224,Height=224,Stretch=Stretch.UniformToFill,Volume=.8,
            Clip=new EllipseGeometry(new Point(112,112),112,112)};
        var circle=new Border{Child=player,Width=224,Height=224,CornerRadius=new CornerRadius(112),
            Background=Brushes.Black,Margin=new Thickness(0,14,0,6),Visibility=Visibility.Collapsed};
        body.Children.Add(circle);
        var clock=Txt("00:00",24,true);
        var status=Txt("Поиск камеры и микрофона…",13);
        body.Children.Add(clock);
        body.Children.Add(status);

        string executable=FindRoundEncoder();
        string draft=null;
        int duration=0;
        long elapsedUs=0;
        int frames=0;
        bool listing=true,finishing=false,submitting=false,uncertain=false,playing=false;
        bool shuttingDown=false,closeReady=false;
        Process capture=null;
        var lifetime=new CancellationTokenSource();
        Task recording=Task.CompletedTask,deletion=Task.CompletedTask;
        var recordingClock=new Stopwatch();
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(200)};
        var record=new Button{Content="Начать запись",Margin=new Thickness(0,5,7,5)};
        var preview=new Button{Content="Просмотреть",Margin=new Thickness(0,5,7,5)};
        var send=new Button{Content="Отправить",Margin=new Thickness(0,5,7,5),Style=(Style)FindResource("Primary")};
        var discard=new Button{Content="Удалить запись",Margin=new Thickness(0,5,7,5)};
        var cancel=Act("Закрыть",dialog.Close);
        cancel.IsCancel=true;
        Row(body,record,preview,send,discard,cancel);

        void Render(){
            bool devicesReady=camera.SelectedItem!=null&&microphone.SelectedItem!=null;
            bool running=capture!=null;
            bool hasDraft=draft!=null&&duration>0;
            camera.IsEnabled=microphone.IsEnabled=!listing&&!running&&!finishing&&!submitting;
            record.Content=running?"Остановить":hasDraft?"Записать заново":"Начать запись";
            record.IsEnabled=!listing&&!finishing&&!submitting&&(running||devicesReady);
            preview.Visibility=send.Visibility=discard.Visibility=circle.Visibility=ShowIf(hasDraft);
            preview.IsEnabled=discard.IsEnabled=hasDraft&&!submitting&&!running;
            send.IsEnabled=hasDraft&&!submitting&&!running&&!uncertain;
            cancel.IsEnabled=!submitting;
            long seconds=running?Interlocked.Read(ref elapsedUs)/1_000_000:duration;
            clock.Text=TimeSpan.FromSeconds(Math.Clamp(seconds,0,RoundLimit)).ToString(@"mm\:ss");
        }
        void ClosePlayer(){
            player.Close();
            player.Source=null;
            playing=false;
            preview.Content="Просмотреть";
        }
        void PlayDraft(){
            if(draft==null)return;
            if(playing){ClosePlayer();return;}
            player.Source=new Uri(draft);
            player.Play();
            playing=true;
            preview.Content="Остановить просмотр";
        }
        player.MediaEnded+=(_,_)=>ClosePlayer();
        player.MediaFailed+=(_,_)=>{
            ClosePlayer();
            if(dialog.IsVisible)status.Text="Не удалось воспроизвести запись. Проверьте поддержку MP4 в Windows.";
        };
        async Task Discard(){
            ClosePlayer();
            string path=draft;
            draft=null;
            duration=0;
            uncertain=false;
            status.Text="Готово к записи";
            Render();
            if(!await RemoveRoundDraft(path)&&!shuttingDown)status.Text="Не удалось сразу удалить временное видео.";
        }
        async Task StopRecording(Process process){
            if(finishing)return;
            finishing=true;
            status.Text="Завершение записи…";
            Render();
            try{
                if(process.HasExited)return;
                await process.StandardInput.WriteLineAsync("q");
                await process.StandardInput.FlushAsync();
                await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(6));
            }catch(TimeoutException){
                KillRoundProcess(process);
            }catch(IOException){
                KillRoundProcess(process);
            }catch(InvalidOperationException){}
        }
        async Task RecordOrStop(){
            if(submitting||finishing||shuttingDown)return;
            if(capture!=null){await StopRecording(capture);return;}
            if(camera.SelectedItem is not RoundDevice video||microphone.SelectedItem is not RoundDevice audio)return;
            if(InCall){status.Text="Сначала завершите звонок";return;}
            string path=Path.Combine(RoundDraftDirectory,Guid.NewGuid().ToString("N")+".mp4");
            var token=lifetime.Token;
            finishing=true;
            Render();
            await deletion;
            if(draft!=null)await Discard();
            if(token.IsCancellationRequested)return;
            Interlocked.Exchange(ref elapsedUs,0);
            Interlocked.Exchange(ref frames,0);
            using var process=RoundEncoder(executable,path,RoundLimit.ToString(CultureInfo.InvariantCulture),
                ["-n","-thread_queue_size","64","-f","dshow","-rtbufsize","96M","-i",$"video={video.Input}:audio={audio.Input}"],"0:a:0");
            process.OutputDataReceived+=(_,eventArgs)=>{
                const string prefix="out_time_us=";
                const string framePrefix="frame=";
                string line=eventArgs.Data;
                if(line!=null&&line.StartsWith(prefix,StringComparison.Ordinal)&&
                    long.TryParse(line.AsSpan(prefix.Length),NumberStyles.Integer,CultureInfo.InvariantCulture,out long elapsed))
                    Interlocked.Exchange(ref elapsedUs,Math.Max(0,elapsed));
                if(line!=null&&line.StartsWith(framePrefix,StringComparison.Ordinal)&&
                    int.TryParse(line.AsSpan(framePrefix.Length),NumberStyles.Integer,CultureInfo.InvariantCulture,out int rendered))
                    Interlocked.Exchange(ref frames,Math.Max(0,rendered));
            };
            try{
                Directory.CreateDirectory(RoundDraftDirectory);
                process.Start();
                capture=process;
                using var registration=token.Register(()=>KillRoundProcess(process));
                var errors=process.StandardError.ReadToEndAsync();
                process.BeginOutputReadLine();
                finishing=false;
                recordingClock.Restart();
                status.Text="Идёт запись";
                Render();
                await process.WaitForExitAsync();
                string log=await errors;
                token.ThrowIfCancellationRequested();
                long elapsed=Interlocked.Read(ref elapsedUs);
                if(process.ExitCode!=0)throw new IOException(log.Contains("Unknown encoder",StringComparison.OrdinalIgnoreCase)?
                    "В выбранной версии FFmpeg нет нужного кодека.":"Проверьте доступ Windows к камере и микрофону.");
                var exported=new FileInfo(path);
                if(elapsed<1_000_000||Interlocked.CompareExchange(ref frames,0,0)<15||
                    !exported.Exists||exported.Length<4_096||exported.Length>RoundMaxBytes)
                    throw new IOException("Запишите видео длительностью от одной секунды.");
                draft=path;
                duration=(int)Math.Clamp((elapsed+999_999)/1_000_000,1,RoundLimit);
                status.Text="Запись готова к просмотру";
            }catch(OperationCanceledException) when(token.IsCancellationRequested){}
            catch(Exception exception){
                if(dialog.IsVisible)status.Text="Не удалось записать видеосообщение. "+exception.Message;
            }finally{
                KillRoundProcess(process);
                capture=null;
                finishing=false;
                recordingClock.Reset();
                if(path!=draft)await RemoveRoundDraft(path);
                if(dialog.IsVisible)Render();
            }
        }
        async Task Submit(){
            if(draft==null||submitting||uncertain||shuttingDown||closing||current!=chat.Id||!Composer.IsEnabled||sending)return;
            if(MessageBox.Show(dialog,"Отправить видеосообщение в чат «"+chat.DisplayTitle+"»?","ZephyrGram",
                MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            string path=draft;
            ClosePlayer();
            submitting=true;
            status.Text="Отправка видеосообщения…";
            Render();
            try{
                await SendRoundVideo(chat.Id,reply,path,duration);
                submitting=false;
                dialog.Close();
            }catch(TimeoutException){
                uncertain=true;
                status.Text="Telegram не подтвердил отправку. Проверьте чат.";
            }catch(Exception exception){
                status.Text="Не удалось отправить видеосообщение. "+exception.Message;
            }finally{
                submitting=false;
                if(dialog.IsVisible)Render();
            }
        }
        record.Click+=(_,_)=>{
            if(capture!=null){_ = StopRecording(capture);return;}
            if(recording.IsCompleted)recording=RecordOrStop();
        };
        preview.Click+=(_,_)=>PlayDraft();
        send.Click+=(_,_)=>_ = Submit();
        discard.Click+=(_,_)=>deletion=Discard();
        camera.SelectionChanged+=(_,_)=>Render();
        microphone.SelectionChanged+=(_,_)=>Render();
        timer.Tick+=(_,_)=>{
            if(capture==null)return;
            Render();
            if(recordingClock.Elapsed.TotalSeconds>RoundLimit+15)_=StopRecording(capture);
        };
        dialog.Closing+=async(_,args)=>{
            if(closeReady)return;
            args.Cancel=true;
            if(shuttingDown||submitting&&ready&&!closing)return;
            shuttingDown=true;
            dialog.IsEnabled=false;
            timer.Stop();
            lifetime.Cancel();
            ClosePlayer();
            try{
                await Task.WhenAll(recording,deletion);
            }finally{
                await RemoveRoundDraft(draft);
                draft=null;
                closeReady=true;
                await System.Windows.Threading.Dispatcher.Yield(DispatcherPriority.Background);
                if(dialog.IsVisible)dialog.Close();
            }
        };
        dialog.Closed+=(_,_)=>{
            lifetime.Cancel();
            lifetime.Dispose();
            roundWindow=null;
        };
        dialog.Loaded+=async(_,_)=>{
            if(test){
                status.Text="Камера и микрофон отключены для проверки интерфейса.";
                await Task.Delay(100);
                Capture("round-video.png",dialog);
                roundTestCaptured=true;
                dialog.Close();
                return;
            }
            if(executable==null){
                status.Text="Для записи нужен FFmpeg с DirectShow и libx264. Поместите ffmpeg.exe рядом с ZephyrGram или добавьте его в PATH.";
                listing=false;
                Render();
                return;
            }
            var token=lifetime.Token;
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(12));
            try{
                await Task.Run(ClearStaleRoundDrafts,token);
                var devices=await ListRoundDevices(executable,timeout.Token);
                if(token.IsCancellationRequested)return;
                var video=devices.Where(device=>device.Video).ToArray();
                var audio=devices.Where(device=>!device.Video).ToArray();
                camera.ItemsSource=video;
                microphone.ItemsSource=audio;
                if(video.Length>0)camera.SelectedIndex=0;
                if(audio.Length>0)microphone.SelectedIndex=0;
                status.Text=video.Length>0&&audio.Length>0?"Готово к записи. Длительность до 60 секунд.":
                    "Не найдена камера или микрофон. Проверьте подключение и разрешения Windows.";
            }catch(OperationCanceledException) when(token.IsCancellationRequested){}
            catch(Exception exception){
                status.Text=exception is OperationCanceledException?"Не удалось получить список устройств. Откройте запись снова.":
                    "Не удалось получить список устройств. "+exception.Message;
            }finally{
                listing=false;
                if(dialog.IsVisible)Render();
            }
        };
        if(test){
            dialog.WindowStartupLocation=WindowStartupLocation.Manual;
            dialog.Left=dialog.Top=-30000;
            dialog.ShowActivated=false;
        }
        roundWindow=dialog;
        Render();
        timer.Start();
        dialog.ShowDialog();
    }

    async Task RoundTest(){
        if(!test)throw new InvalidOperationException("The round video test requires --self-test.");
        roundTestCaptured=false;
        RecordRound(null,null);
        if(!roundTestCaptured||roundWindow!=null)throw new InvalidDataException("Round video dialog or screenshot failed.");
        string executable=FindRoundEncoder()??throw new InvalidOperationException("FFmpeg is missing for the round video test.");
        Directory.CreateDirectory(RoundDraftDirectory);
        string path=Path.Combine(RoundDraftDirectory,Guid.NewGuid().ToString("N")+".mp4");
        try{
            using(var encode=RoundEncoder(executable,path,"1",
                ["-n","-f","lavfi","-i","testsrc2=size=640x480:rate=30","-f","lavfi","-i","sine=sample_rate=48000"],"1:a:0")){
                var (progress,_)=await RunRoundTestProcess(encode);
                if(!progress.Contains("progress=end",StringComparison.Ordinal)||!File.Exists(path)||new FileInfo(path).Length<4_096)
                    throw new InvalidDataException("Synthetic round video was not finalized.");
            }
            using var decode=RoundProcess(executable,"-hide_banner","-nostdin","-i",path,
                "-map","0:v:0","-map","0:a:0","-f","null","-");
            var (_,metadata)=await RunRoundTestProcess(decode);
            if(!metadata.Contains("Video: h264",StringComparison.OrdinalIgnoreCase)||
                !metadata.Contains($"{RoundSize}x{RoundSize}",StringComparison.Ordinal)||
                !metadata.Contains("Audio: aac",StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Unexpected codec or dimensions in the synthetic round video.");
        }finally{
            if(!await RemoveRoundDraft(path))throw new IOException("Could not remove the synthetic round video.");
        }
    }

    static async Task<(string Output,string Errors)> RunRoundTestProcess(Process process){
        process.Start();
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(15));
        using var registration=timeout.Token.Register(()=>KillRoundProcess(process));
        var output=process.StandardOutput.ReadToEndAsync();
        var errors=process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        string log=await errors;
        timeout.Token.ThrowIfCancellationRequested();
        if(process.ExitCode!=0)throw new InvalidDataException("FFmpeg round video test failed: "+log);
        return (await output,log);
    }

    async Task SendRoundVideo(long chat,long reply,string path,int duration){
        string id=Guid.NewGuid().ToString("N");
        string directory=VoicePending;
        string source=Path.Combine(directory,id);
        byte[] key=config.Key;
        int size=0;
        bool handedToTdlib=false;
        sending=true;
        try{
            await Task.Run(()=>{
                var bytes=File.ReadAllBytes(path);
                try{
                    if(bytes.Length==0||bytes.Length>RoundMaxBytes)throw new IOException("Недопустимый размер записи.");
                    Directory.CreateDirectory(directory);
                    DesktopStore.Atomic(source,ProtectedData.Protect(bytes,key,DataProtectionScope.CurrentUser));
                    size=bytes.Length;
                }finally{
                    CryptographicOperations.ZeroMemory(bytes);
                }
            });
            if(closing||!ready)throw new OperationCanceledException();
            CancelReply(chat);
            var file=Obj("inputFileGenerated",new{
                original_path="video-note.mp4",conversion=VoiceConversion+id,expected_size=size
            });
            var note=Obj("inputVideoNote",new{video_note=file,duration,length=RoundSize});
            handedToTdlib=true;
            JsonNode result;
            try{
                result=await td.Ask("sendMessage",new{
                    chat_id=chat,reply_to=reply==0?null:Obj("inputMessageReplyToMessage",new{message_id=reply}),
                    input_message_content=Obj("inputMessageVideoNote",new{video_note=note})
                });
            }catch(IOException){
                handedToTdlib=false;
                throw;
            }
            if(chat!=current||closing)return;
            if(reply!=0&&replyId==reply&&editId==0)CancelContext(null,null);
            if(searching)EndSearch(null,null);
            else{
                messages.TryAdd(result.N("id"),result);
                Draw(true);
            }
        }finally{
            sending=false;
            if(!handedToTdlib){
                DeleteVoiceSource(source);
                DeleteVoiceSource(source+".new");
            }
        }
    }
}
