namespace Zephyr;

public partial class Main {
    void CloudMemoryPanel(Window window, Panel body) {
        var card = Card(body, "Облачная память автоответчика", "Сводка помогает помнить темы и договорённости в личном чате. Память включается для каждого чата отдельно.");
        var ids = chats.Keys.Where(CanUseMemory).Concat(opts.CloudMemories.Keys).Distinct()
            .OrderByDescending(id => id == current).ThenByDescending(id => chats.GetValueOrDefault(id)?.Order ?? 0).ToArray();
        if (ids.Length == 0) {
            card.Children.Add(Txt("Откройте обычный личный чат, чтобы настроить память."));
            return;
        }

        string ChatLabel(long id) => chats.TryGetValue(id, out var item) ? item.Title + " · " + id : "Чат " + id;
        var list = Select(card, "Личный чат", ids.Select(ChatLabel).ToArray());
        list.IsTextSearchEnabled = true;
        var fields = new StackPanel();
        var status = Txt("");
        card.Children.Add(fields);
        card.Children.Add(status);
        bool busy = false;

        async Task RunMemoryAction(Func<Task<string>> action, bool update = true) {
            if (busy) return;
            busy = true;
            list.IsEnabled = fields.IsEnabled = false;
            status.Text = "Синхронизация…";
            try {
                string text = await action();
                if (update) Render();
                status.Text = text;
            } catch (MemoryConsentException error) {
                if (update) Render();
                status.Text = error.Message;
            } catch (Exception) {
                long id = ids[Math.Max(0, list.SelectedIndex)];
                var pending = opts.CloudMemories.GetValueOrDefault(id)?.Pending;
                if (update) Render();
                status.Text = pending is MemoryChange.Clear or MemoryChange.Revoke
                    ? "Память приостановлена на этом ПК. Облако не подтвердило удаление. Повторите операцию."
                    : "Операция не подтверждена. Проверьте подключение и настройки выбранного хранилища. Повторите попытку.";
            } finally {
                busy = false;
                list.IsEnabled = fields.IsEnabled = true;
            }
        }

        void Render() {
            if (list.SelectedIndex < 0) return;
            fields.Children.Clear();
            long id = ids[list.SelectedIndex], owner = me;
            var currentConsent = opts.CloudMemories.GetValueOrDefault(id);
            if (currentConsent == null) {
                if (!CanUseMemory(id)) {
                    fields.Children.Add(Txt("Память недоступна для этого чата."));
                    return;
                }
                var backend = Select(fields, "Хранилище", new[] { "Зашифрованные сводки в «Избранном»", "ИИ-сервер с Android /v1/memory" });
                var details = new StackPanel();
                fields.Children.Add(details);
                var passphrase = new PasswordBox { MaxLength = 128, Margin = new Thickness(0, 0, 0, 6), Padding = new Thickness(8) };
                var repeat = new PasswordBox { MaxLength = 128, Margin = new Thickness(0, 0, 0, 6), Padding = new Thickness(8) };
                var savedFields = new StackPanel();
                var serverFields = new StackPanel();
                savedFields.Children.Add(Txt("Клиент создаёт тихие сообщения в «Избранном» вашего аккаунта. Используйте отдельную парольную фразу из 16–128 символов. На другом ПК выберите тот же чат и введите ту же фразу."));
                savedFields.Children.Add(Txt("Парольная фраза", 13, true));
                savedFields.Children.Add(passphrase);
                savedFields.Children.Add(Txt("Повторите парольную фразу", 13, true));
                savedFields.Children.Add(repeat);
                var join = Toggle(savedFields, "Подключить память, уже включённую на другом ПК", false);
                var retention = Select(serverFields, "Срок хранения на ИИ-сервере", new[] { "7 дней", "30 дней", "90 дней" }, 1);
                serverFields.Children.Add(Txt("Тот же HTTPS-сервер и ключ, привязанный к аккаунту Telegram. Сервер получает читаемую сводку по HTTPS и может передать её совместимому Android-клиенту с включённой памятью этого чата."));
                details.Children.Add(savedFields);
                details.Children.Add(serverFields);
                serverFields.Visibility = Visibility.Collapsed;
                backend.SelectionChanged += (_, _) => {
                    savedFields.Visibility = ShowIf(backend.SelectedIndex == 0);
                    serverFields.Visibility = ShowIf(backend.SelectedIndex == 1);
                    passphrase.Clear();
                    repeat.Clear();
                };
                Row(fields, Act("Включить память", async () => {
                    if (busy || !CanUseMemory(id) || opts.CloudMemories.ContainsKey(id)) return;
                    var transport = (MemoryBackend)backend.SelectedIndex;
                    if (transport == MemoryBackend.SavedMessages && (passphrase.Password.Trim().Length < 16 || passphrase.Password != repeat.Password)) {
                        status.Text = "Введите дважды одинаковую парольную фразу из 16–128 символов.";
                        return;
                    }
                    string destination = transport == MemoryBackend.SavedMessages
                        ? "Зашифрованные сводки будут синхронизироваться в виде тихих сообщений в вашем «Избранном»."
                        : "Сводки будут храниться на настроенном ИИ-сервере, в том числе для Android.";
                    var recipient = opts.Host == "" ? "Подключение для построения сводок можно разрешить после настройки ИИ."
                        : "Для составления сводки новые подходящие сообщения будут передаваться на " + opts.Host + ".";
                    if (MessageBox.Show(window, $"Включить память для «{ChatLabel(id)}»? {destination} {recipient}",
                        "Согласие на облачную память", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                    await RunMemoryAction(async () => {
                        var password = passphrase.Password;
                        var changed = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                        string aiBinding = MemoryAiBinding(owner);
                        passphrase.Clear();
                        repeat.Clear();
                        string key = transport == MemoryBackend.SavedMessages
                            ? await Task.Run(() => MemoryCipher.Derive(password, owner, id))
                            : MemoryServerBinding(owner);
                        CheckMemorySession(owner, default);
                        if (!CanUseMemory(id) || opts.CloudMemories.ContainsKey(id)) throw new OperationCanceledException();
                        if (transport == MemoryBackend.SavedMessages && join.IsChecked == true) {
                            await memoryGate.WaitAsync();
                            try {
                                using var cipher = new MemoryCipher(key);
                                var ledger = await ReadSavedMemory(owner, cipher, default);
                                if (ledger.View == null)
                                    throw new MemoryConsentException("Действующая сводка не найдена. Проверьте аккаунт и парольную фразу с другого ПК.");
                                CheckMemorySession(owner, default);
                                if (!CanUseMemory(id) || opts.CloudMemories.ContainsKey(id)) throw new OperationCanceledException();
                                SetMemoryConsent(id, new(transport, key, ledger.View.Grant, changed, 30, AiBinding: aiBinding));
                                return "Память с другого ПК подключена.";
                            } finally { memoryGate.Release(); }
                        }
                        var consent = new MemoryConsent(transport, key, Guid.NewGuid(), changed, new[] { 7, 30, 90 }[retention.SelectedIndex],
                            MemoryChange.Enable, Guid.NewGuid(), changed, aiBinding);
                        SetMemoryConsent(id, consent);
                        await ApplyMemoryChange(owner, id, consent, default);
                        return "Память включена для этого чата.";
                    });
                }, true));
                return;
            }

            var backendName = currentConsent.Backend == MemoryBackend.SavedMessages ? "зашифрованные сводки в «Избранном»" : "ИИ-сервер с Android /v1/memory";
            fields.Children.Add(Txt(backendName));
            fields.Children.Add(Txt(currentConsent.Pending switch {
                MemoryChange.Clear => "Ожидает подтверждения очистки",
                MemoryChange.Revoke => "Ожидает подтверждения отзыва согласия",
                MemoryChange.Enable => "Ожидает подтверждения включения",
                _ => !CanUseMemory(id) ? "Память приостановлена для этого чата"
                    : ReplyMemoryBindingMatches(owner, currentConsent) ? "Включено на этом ПК"
                    : "Использование памяти в ответах приостановлено из-за настроек ИИ."
            }));

            async Task ChangeMemory(MemoryChange change) {
                if (busy || opts.CloudMemories.GetValueOrDefault(id) != currentConsent) return;
                bool retry = currentConsent.Pending == change;
                if (!retry) {
                    string question = change == MemoryChange.Revoke
                        ? "Отозвать согласие и удалить сводку из выбранного хранилища?"
                        : "Удалить облачную сводку? Память начнётся заново с будущих сообщений.";
                    if (currentConsent.Backend == MemoryBackend.AndroidServer)
                        question += " Операция также удалит сохранённые на ИИ-сервере тексты Android для этого чата.";
                    if (MessageBox.Show(window, question, "Облачная память", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                }
                await RunMemoryAction(async () => {
                    var consent = retry ? currentConsent : currentConsent with {
                        Pending = change, Operation = Guid.NewGuid(), ChangedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
                    };
                    SetMemoryConsent(id, consent);
                    await ApplyMemoryChange(owner, id, consent, default);
                    return change switch {
                        MemoryChange.Clear => "Облачная сводка удалена.",
                        MemoryChange.Revoke => "Согласие отозвано. Облачная сводка удалена.",
                        _ => "Память включена для этого чата."
                    };
                });
            }

            if (currentConsent.Pending != MemoryChange.None) {
                if (currentConsent.Pending != MemoryChange.Enable || CanUseMemory(id))
                    Row(fields, Act("Повторить операцию", async () => await ChangeMemory(currentConsent.Pending), true));
            } else if (CanUseMemory(id)) {
                if (!ReplyMemoryBindingMatches(owner, currentConsent)) {
                    if (currentConsent.Backend == MemoryBackend.AndroidServer) {
                        fields.Children.Add(Txt("Для управления памятью подключите HTTPS-сервер и ключ, с которыми она была включена."));
                    } else if (!string.IsNullOrWhiteSpace(opts.Host)) {
                        Row(fields, Act("Разрешить текущему ИИ-серверу", () => {
                            if (busy || !CurrentMemory(id, owner, currentConsent)) return;
                            string message = "Передавать сохранённую сводку и новые подходящие сообщения на " + opts.Host + "?";
                            if (MessageBox.Show(window, message, "Согласие на облачную память", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                            try {
                                SetMemoryConsent(id, currentConsent with {
                                    AiBinding = MemoryAiBinding(owner), StartedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
                                });
                                status.Text = "Согласие для текущего ИИ-сервера сохранено.";
                                Render();
                            } catch (IOException) { status.Text = "Согласие не удалось сохранить."; }
                        }));
                    }
                }
                var preview = new StackPanel { Visibility = Visibility.Collapsed };
                fields.Children.Add(preview);
                var view = Entry(preview, "Сохранённая сводка", "", true);
                view.IsReadOnly = true;
                Row(fields, Act("Посмотреть сводку", async () => {
                    await RunMemoryAction(async () => {
                        view.Clear();
                        preview.Visibility = Visibility.Collapsed;
                        await memoryGate.WaitAsync();
                        try {
                            if (!CurrentMemory(id, owner, currentConsent)) throw new OperationCanceledException();
                            var saved = await ReadMemoryView(owner, id, currentConsent, default);
                            if (!CurrentMemory(id, owner, currentConsent)) throw new OperationCanceledException();
                            view.Text = saved == null ? "" : SafeMemoryText(saved.Text, 740);
                            preview.Visibility = ShowIf(view.Text != "");
                            return saved == null ? "Облачное согласие недоступно. Его могли отозвать на другом устройстве."
                                : view.Text == "" ? "Облачная сводка пока пуста." : "";
                        } finally { memoryGate.Release(); }
                    }, false);
                }), Act("Очистить сводку", async () => await ChangeMemory(MemoryChange.Clear)));
            }
            if (currentConsent.Pending != MemoryChange.Revoke)
                Row(fields, Act("Отозвать согласие и удалить", async () => await ChangeMemory(MemoryChange.Revoke)));
        }

        list.SelectionChanged += (_, _) => { status.Text = ""; Render(); };
        Render();
    }
}
