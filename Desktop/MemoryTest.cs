namespace Zephyr;

public partial class Main {
    async Task MemoryTest(string root) {
        static void Check(bool success, string name) {
            if (!success) throw new InvalidDataException("Память · " + name);
        }

        const long id = 321;
        const string sample = "В пятницу обсуждали поездку.";
        long owner = me;
        var host = opts.Host;
        var token = opts.Token;
        var previous = opts.CloudMemories;
        var chat = new Chat { Id = id, User = id, Type = "Личный чат", Title = "Проверка памяти" };
        var oldChat = chats.GetValueOrDefault(id);
        opts.CloudMemories = new();
        chats[id] = chat;
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        string key = MemoryCipher.Derive("Причал Свет Опушка Облако Орех", owner, id);
        using var cipher = new MemoryCipher(key);
        using var different = new MemoryCipher(MemoryCipher.Derive("Причал Свет Опушка Облако Орех", owner, id + 1));
        var grant = Guid.NewGuid();
        var first = new MemoryEvent(MemoryEventKind.Grant, grant, grant, Guid.Empty, now);
        var summary = new MemoryEvent(MemoryEventKind.Summary, grant, Guid.NewGuid(), grant, now, 12L << 20, sample);
        string encoded = cipher.Seal(summary);
        Check(!encoded.Contains(sample) && encoded != cipher.Seal(summary) && cipher.Open(encoded) == summary, "AES-GCM");
        Check(different.Open(encoded) == null && different.Locator != cipher.Locator, "разделение чатов");
        var changed = Convert.FromBase64String(encoded[(cipher.Locator.Length + 1)..]);
        changed[13] ^= 0x80;
        Check(cipher.Open(cipher.Locator + "\n" + Convert.ToBase64String(changed)) == null, "проверка целостности");
        Check(SafeMemoryText("код входа 12345", 740) == "" && SafeMemoryText("Почта user@example.org", 740) == "Почта [скрыто]"
            && SafeMemoryText("Ссылка https://example.org/a", 740) == "Ссылка [скрыто]", "фильтр сводки");
        Check(CanUseMemory(id), "обычный чат");
        chat.SecretId = 1;
        Check(!CanUseAi(chat) && !CanUseMemory(id), "секретный идентификатор");
        chat.SecretId = 0;
        chat.Type = "Секретный чат";
        Check(!CanUseAi(chat) && !CanUseMemory(id), "секретный тип чата");
        chat.Type = "Личный чат";
        chat.Protected = true;
        Check(!CanUseAi(chat) && !CanUseMemory(id), "защита чата");
        chat.Protected = false;

        var saved = new Dictionary<long, string> { [1] = cipher.Seal(first), [2] = encoded };
        var sent = 0;
        var failDelete = false;
        JsonNode Message(long message, string text) => Obj("message", new {
            id = message, chat_id = owner, is_outgoing = true,
            sender_id = Obj("messageSenderUser", new { user_id = owner }),
            content = Obj("messageText", new { text = Obj("formattedText", new { text }) })
        });
        memoryTestRequest = (method, fields) => {
            var args = JsonSerializer.SerializeToNode(fields);
            JsonNode result;
            switch (method) {
                case "createPrivateChat":
                    Check(args.N("user_id") == owner, "свой аккаунт");
                    result = Obj("chat", new { id = owner, type = Obj("chatTypePrivate", new { user_id = owner }) });
                    break;
                case "searchChatMessages":
                    Check(args.N("chat_id") == owner && args.S("query") == cipher.Locator, "поиск по зашифрованному идентификатору");
                    result = Obj("foundChatMessages", new { messages = saved.Select(p => Message(p.Key, p.Value)).ToArray(), next_from_message_id = 0 });
                    break;
                case "sendMessage":
                    Check(args.N("chat_id") == owner && args["options"].B("disable_notification"), "тихая запись в Избранном");
                    sent++;
                    long next = saved.Keys.DefaultIfEmpty(0L).Max() + 1;
                    var text = args["input_message_content"]?["text"].S("text");
                    Check(cipher.Open(text) != null && !text.Contains(sample), "на сервер отправлен шифротекст");
                    saved.Add(next, text);
                    result = Message(next, text);
                    break;
                case "deleteMessages":
                    Check(args.N("chat_id") == owner && args.B("revoke"), "удаление из облака");
                    if (failDelete) throw new IOException("Синтетический сбой удаления");
                    foreach (var target in args.A("message_ids")) saved.Remove(target.GetValue<long>());
                    result = Obj("ok");
                    break;
                default: throw new InvalidDataException(method);
            }
            return Task.FromResult(result);
        };
        try {
            opts.Host = "https://memory.example.invalid/v1";
            opts.Token = "memory-test-key";
            var enabling = new MemoryConsent(MemoryBackend.SavedMessages, key, Guid.NewGuid(), now, 30, MemoryChange.Enable, Guid.NewGuid(), now, MemoryAiBinding(owner));
            SetMemoryConsent(id, enabling);
            await ApplyMemoryChange(owner, id, enabling, default);
            var consent = opts.CloudMemories[id];
            Check(consent.Grant == grant && sent == 0, "присоединение другого устройства");
            Check((await ReadMemoryView(owner, id, consent, default)).Text == sample, "синхронизированная сводка");
            Check(CurrentReplyMemory(id, owner, consent), "согласие для выбранного сервера");
            opts.Token += "-new";
            Check(!CurrentReplyMemory(id, owner, consent) && CurrentMemory(id, owner, consent), "смена ключа блокирует передачу сводки модели");
            opts.Token = "memory-test-key";
            var cleared = consent with { Pending = MemoryChange.Clear, Operation = Guid.NewGuid(), ChangedAt = now + 1 };
            SetMemoryConsent(id, cleared);
            failDelete = true;
            try { await ApplyMemoryChange(owner, id, cleared, default); } catch (IOException) { }
            Check(opts.CloudMemories[id].Pending == MemoryChange.Clear && sent == 1, "неподтверждённая очистка");
            Check(Restore("preferences", new Options()).CloudMemories[id] == cleared, "защищённое локальное согласие");
            var preferences = File.ReadAllBytes(Path.Combine(root, "preferences.bin"));
            Check(preferences.Length > 0 && !System.Text.Encoding.UTF8.GetString(preferences).Contains(key), "ключ шифрования отсутствует в открытом виде");
            failDelete = false;
            await ApplyMemoryChange(owner, id, cleared, default);
            consent = opts.CloudMemories[id];
            Check(sent == 1 && saved.Count == 1 && (await ReadMemoryView(owner, id, consent, default)).Text == "", "повтор без дубля");
            saved[50] = encoded;
            Check((await ReadMemoryView(owner, id, consent, default)).Text == "", "устаревший клиент не восстановил сводку");
            var revoked = consent with { Pending = MemoryChange.Revoke, Operation = Guid.NewGuid(), ChangedAt = now + 2 };
            SetMemoryConsent(id, revoked);
            await ApplyMemoryChange(owner, id, revoked, default);
            Check(!opts.CloudMemories.ContainsKey(id) && saved.Count == 1 && (await ReadSavedMemory(owner, cipher, default)).View == null, "отзыв на всех клиентах");

            var status = JsonSerializer.SerializeToNode(new {
                protocolVersion = 1, ownerId = owner.ToString(), storage = new { configured = true, ready = true },
                collectionEnabled = true, features = new { legacyImport = true }, limits = new { maxLegacySummaryChars = 8000 }
            });
            Check(ValidateAndroidMemoryStatus(status, owner, true) == 8000, "статус Android");
            var response = JsonSerializer.SerializeToNode(new {
                kind = "untrusted_chat_history", instructions = false, dialogId = id.ToString(), topicId = 0,
                notes = new[] { new {
                    kind = "untrusted_legacy_summary", source = "local_autoreply_summary", speakers = "mixed_unknown",
                    text = sample, throughId = 12, revision = 2, updatedAt = "2026-12-14T08:00:00Z"
                } }
            });
            var note = ParseAndroidMemory(response, id, consent);
            Check(note.Text == sample && note.Through == 12L << 20 && note.Revision == 2, "совместимость идентификаторов Android");
            response["dialogId"] = "999";
            bool rejected = false;
            try { ParseAndroidMemory(response, id, consent); } catch (IOException) { rejected = true; }
            Check(rejected, "изоляция ответа Android по чату");
        } finally {
            memoryTestRequest = null;
            memorySavedOwner = memorySavedChat = 0;
            opts.Host = host;
            opts.Token = token;
            opts.CloudMemories = previous;
            if (oldChat == null) chats.Remove(id);
            else chats[id] = oldChat;
            SaveOptions();
        }
    }
}
