using System.Diagnostics;
using System.Media;
using System.Security.Cryptography;
using System.Threading;

namespace Zephyr;

public partial class Main {
    const string VoiceConversion = "zephyr-voice-v1:";
    static string VoicePending => Path.Combine(Config.Root, "voice-pending");
    readonly Dictionary<string, CancellationTokenSource> voiceGenerations = new();
    Window voiceWindow;
    SoundPlayer voicePlayer;
    MediaPlayer voiceMedia;
    CancellationTokenSource voicePlayback;
    (long Chat, long Message) playingVoice;
    bool RecordingVoice => voiceWindow != null;

    void RecordVoice(object sender, RoutedEventArgs e) {
        if (!ready || closing || !chats.TryGetValue(current, out var chat) || RecordingVoice || sending || !Composer.IsEnabled) return;
        if (editId != 0) { Say("Сначала завершите редактирование"); return; }
        if (InCall) { Say("Сначала завершите звонок"); return; }
        StopVoicePlayback();
        long reply = replyId;
        var dialog = new Window {
            Owner = this, Title = "Голосовое сообщение", WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Width = 480, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false, Background = Brushes.White
        };
        var content = new StackPanel { Margin = new Thickness(22) };
        var title = new TextBlock {
            Text = chat.DisplayTitle, FontSize = 17, FontWeight = FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis, Foreground = (Brush)FindResource("Ink")
        };
        var status = new TextBlock {
            Text = "Готово к записи", FontSize = 13, Margin = new Thickness(0, 7, 0, 0),
            Foreground = (Brush)FindResource("Muted")
        };
        var time = new TextBlock {
            Text = "00:00", FontSize = 32, FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 13, 0, 8), Foreground = (Brush)FindResource("Ink")
        };
        var meter = new ProgressBar { Height = 6, Maximum = 1, Margin = new Thickness(0, 0, 0, 10) };
        System.Windows.Automation.AutomationProperties.SetName(meter, "Уровень микрофона");
        var problem = new TextBlock { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
        var controls = new WrapPanel { Margin = new Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = new Button { Content = "Отмена", IsCancel = true, Margin = new Thickness(0, 0, 6, 6) };
        var preview = new Button { Content = "Прослушать", Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 6, 6) };
        var record = new Button { Content = "Начать запись", Margin = new Thickness(0, 0, 6, 6) };
        var send = new Button { Content = "Отправить", Style = (Style)FindResource("Primary"), Visibility = Visibility.Collapsed };
        controls.Children.Add(cancel);
        controls.Children.Add(preview);
        controls.Children.Add(record);
        controls.Children.Add(send);
        content.Children.Add(title);
        content.Children.Add(status);
        content.Children.Add(time);
        content.Children.Add(meter);
        content.Children.Add(problem);
        content.Children.Add(controls);
        dialog.Content = content;

        VoiceCapture capture = null;
        short[] audio = null;
        VoiceAudio.Note note = null;
        SoundPlayer reviewPlayer = null;
        var reviewClock = new Stopwatch();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        using var lifetime = new CancellationTokenSource();
        bool busy = false, submitting = false;

        void SetProblem(string value) {
            problem.Text = value;
            problem.Visibility = ShowIf(value.Length != 0);
        }
        void StopReview() {
            reviewClock.Reset();
            if (reviewPlayer != null) {
                var wave = reviewPlayer.Stream;
                reviewPlayer.Stop();
                reviewPlayer.Dispose();
                wave.Dispose();
                reviewPlayer = null;
            }
            preview.Content = "Прослушать";
        }
        void Render() {
            bool recorded = audio != null;
            status.Text = busy ? "Подготовка отправки…" : capture != null ? "Идёт запись" : recorded ? "Запись готова" : "Готово к записи";
            record.Content = capture != null ? "Остановить" : recorded ? "Записать заново" : "Начать запись";
            preview.Visibility = send.Visibility = ShowIf(recorded);
            send.IsEnabled = preview.IsEnabled = record.IsEnabled = !busy;
            cancel.IsEnabled = !submitting;
            time.Text = TimeSpan.FromSeconds((capture?.Samples ?? audio?.Length ?? 0) / VoiceAudio.SampleRate).ToString(@"mm\:ss");
            meter.Value = capture == null ? 0 : Math.Sqrt(capture.Level / 32768.0);
        }
        void FinishRecording() {
            try {
                var samples = capture.Finish();
                if (samples.Length >= VoiceAudio.SampleRate / 4) audio = samples;
                else SetProblem("Запись слишком короткая");
            } finally {
                capture.Dispose();
                capture = null;
            }
        }
        record.Click += (_, _) => {
            if (test) return;
            SetProblem("");
            StopReview();
            try {
                if (capture != null) FinishRecording();
                else {
                    if (InCall) throw new IOException("Сначала завершите звонок");
                    capture = new VoiceCapture();
                    audio = null;
                    note = null;
                }
            } catch (Exception ex) { SetProblem(ex.Message); }
            Render();
        };
        preview.Click += (_, _) => {
            if (reviewPlayer != null) { StopReview(); return; }
            SetProblem("");
            try {
                reviewPlayer = new SoundPlayer(VoiceAudio.MakeWave(audio));
                reviewPlayer.Play();
                reviewClock.Start();
                preview.Content = "Остановить";
            } catch (Exception ex) {
                StopReview();
                SetProblem(ex.Message);
            }
        };
        send.Click += async (_, _) => {
            if (test || busy || audio == null || closing || !ready || chat.Id != current || !Composer.IsEnabled) return;
            StopReview();
            SetProblem("");
            busy = true;
            Render();
            try {
                var token = lifetime.Token;
                note ??= await Task.Run(() => VoiceAudio.Encode(audio, token), token);
                token.ThrowIfCancellationRequested();
                submitting = true;
                Render();
                await SendVoice(chat.Id, reply, note);
                if (!closing) dialog.DialogResult = true;
            } catch (OperationCanceledException) when (lifetime.IsCancellationRequested || closing) {
            } catch (TimeoutException) {
                if (!closing) {
                    submitting = false;
                    Say("Telegram не подтвердил постановку сообщения в очередь");
                    dialog.Close();
                }
            } catch (Exception ex) {
                SetProblem(ex.Message);
            } finally {
                submitting = busy = false;
                if (!closing && dialog.IsVisible) Render();
            }
        };
        timer.Tick += (_, _) => {
            if (capture != null) {
                try {
                    capture.Poll();
                    if (capture.Samples == VoiceCapture.Limit) FinishRecording();
                } catch (Exception ex) {
                    capture?.Dispose();
                    capture = null;
                    SetProblem(ex.Message);
                }
                Render();
            }
            if (reviewClock.IsRunning && reviewClock.Elapsed.TotalSeconds >= (double)audio.Length / VoiceAudio.SampleRate)
                StopReview();
        };
        dialog.Closing += (_, e) => {
            if (submitting && !closing && dialog.DialogResult != true) e.Cancel = true;
        };
        dialog.Closed += (_, _) => {
            timer.Stop();
            lifetime.Cancel();
            capture?.Dispose();
            StopReview();
            voiceWindow = null;
        };
        voiceWindow = dialog;
        if(test){
            dialog.WindowStartupLocation=WindowStartupLocation.Manual;dialog.Left=dialog.Top=-30000;dialog.ShowActivated=false;
            dialog.Loaded+=async(_,_)=>{await Task.Delay(100);Capture("voice.png",dialog);dialog.Close();};
        }
        timer.Start();
        dialog.ShowDialog();
    }

    static JsonObject VoiceContent(string id, VoiceAudio.Note note) {
        var file = Obj("inputFileGenerated", new {
            original_path = "voice.ogg", conversion = VoiceConversion + id, expected_size = note.Ogg.Length
        });
        var voice = Obj("inputVoiceNote", new { voice_note = file, duration = note.Duration, waveform = note.Waveform });
        return Obj("inputMessageVoiceNote", new { voice_note = voice });
    }

    async Task SendVoice(long chat, long reply, VoiceAudio.Note note) {
        string id = Guid.NewGuid().ToString("N");
        string file = Path.Combine(VoicePending, id);
        byte[] key = config.Key;
        sending = true;
        bool keepSource = false;
        try {
            await Task.Run(() => {
                Directory.CreateDirectory(VoicePending);
                File.WriteAllBytes(file, ProtectedData.Protect(note.Ogg, key, DataProtectionScope.CurrentUser));
            });
            if (closing || !ready) throw new OperationCanceledException();
            CancelReply(chat);
            keepSource = true;
            JsonNode result;
            try {
                result = await td.Ask("sendMessage", new {
                    chat_id = chat,
                    reply_to = reply == 0 ? null : Obj("inputMessageReplyToMessage", new { message_id = reply }),
                    input_message_content = VoiceContent(id, note)
                });
            } catch (IOException) {
                keepSource = false;
                throw;
            }
            if (chat != current || closing) return;
            if (reply != 0 && replyId == reply && editId == 0) CancelContext(null, null);
            if (searching) EndSearch(null, null);
            else {
                messages.TryAdd(result.N("id"), result);
                Draw(true);
            }
        } finally {
            sending = false;
            if (!keepSource) DeleteVoiceSource(file);
        }
    }

    static void DeleteVoiceSource(string file) {
        try { File.Delete(file); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    async void VoiceUpdate(JsonNode update) {
        string generation = update.S("generation_id");
        if (update.Kind() == "updateFileGenerationStop") {
            if (voiceGenerations.TryGetValue(generation, out var active)) active.Cancel();
            return;
        }
        if (update.Kind() != "updateFileGenerationStart") return;
        string conversion = update.S("conversion");
        if (!conversion.StartsWith(VoiceConversion, StringComparison.Ordinal) ||
            !Guid.TryParseExact(conversion[VoiceConversion.Length..], "N", out var id)) return;
        string source = Path.Combine(VoicePending, id.ToString("N"));
        using var cancellation = new CancellationTokenSource();
        if (!voiceGenerations.TryAdd(generation, cancellation)) return;
        try {
            byte[] key = config.Key;
            byte[] ogg = await Task.Run(() => ProtectedData.Unprotect(File.ReadAllBytes(source), key, DataProtectionScope.CurrentUser));
            const int chunk = 128 * 1024;
            for (int offset = 0; offset < ogg.Length; offset += chunk) {
                cancellation.Token.ThrowIfCancellationRequested();
                await td.Ask("writeGeneratedFilePart", new {
                    generation_id = generation, offset,
                    data = Convert.ToBase64String(ogg, offset, Math.Min(chunk, ogg.Length - offset))
                });
            }
            cancellation.Token.ThrowIfCancellationRequested();
            await td.Ask("finishFileGeneration", new { generation_id = generation });
            DeleteVoiceSource(source);
        } catch (Exception) when (cancellation.IsCancellationRequested || closing) {
        } catch (Exception) {
            td.Fire("finishFileGeneration", new {
                generation_id = generation,
                error = Obj("error", new { code = 400, message = "Не удалось подготовить запись" })
            });
        } finally {
            voiceGenerations.Remove(generation);
        }
    }

    void StopVoice() {
        voiceWindow?.Close();
        StopVoicePlayback();
    }

    void StopVoicePlayback() {
        voicePlayback?.Cancel();
        voicePlayback = null;
        playingVoice = default;
        if (voicePlayer != null) {
            var wave = voicePlayer.Stream;
            voicePlayer.Stop();
            voicePlayer.Dispose();
            wave.Dispose();
            voicePlayer = null;
        }
        voiceMedia?.Close();
        voiceMedia = null;
    }

    async Task PlayVoice(JsonNode file, long chat, long message) {
        if (!ready || closing || test || file == null) return;
        if (InCall || RecordingVoice) throw new IOException("Сначала завершите звонок или запись");
        bool alreadyPlaying = playingVoice == (chat, message);
        StopVoicePlayback();
        if (alreadyPlaying) return;
        using var cancellation = new CancellationTokenSource();
        voicePlayback = cancellation;
        playingVoice = (chat, message);
        var token = cancellation.Token;
        try {
            string path = await Download(file);
            token.ThrowIfCancellationRequested();
            var audio = await Task.Run(() => {
                using var input = File.OpenRead(path);
                Span<byte> header = stackalloc byte[4];
                input.ReadExactly(header);
                if (!header.SequenceEqual("OggS"u8)) return null;
                input.Position = 0;
                return VoiceAudio.Decode(input, token);
            }, token);
            if (token.IsCancellationRequested) {
                audio?.Wave.Dispose();
                return;
            }
            if (audio != null) {
                voicePlayer = new SoundPlayer(audio.Wave);
                voicePlayer.Play();
                if (!NoViews) td.Fire("openMessageContent", new { chat_id = chat, message_id = message });
                await Task.Delay(audio.Duration, token);
            } else {
                var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                voiceMedia = new MediaPlayer();
                voiceMedia.MediaOpened += (_, _) => {
                    if (!NoViews) td.Fire("openMessageContent", new { chat_id = chat, message_id = message });
                };
                voiceMedia.MediaEnded += (_, _) => ended.TrySetResult();
                voiceMedia.MediaFailed += (_, _) => ended.TrySetException(new IOException("Не удалось воспроизвести запись"));
                voiceMedia.Open(new Uri(path, UriKind.Absolute));
                voiceMedia.Play();
                await ended.Task.WaitAsync(token);
            }
        } catch (Exception) when (token.IsCancellationRequested) {
        } finally {
            if (ReferenceEquals(voicePlayback, cancellation)) StopVoicePlayback();
        }
    }
}
