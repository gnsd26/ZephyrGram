using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace Zephyr;

public partial class Main {
    long memorySavedOwner, memorySavedChat;
    Func<string, object, Task<JsonNode>> memoryTestRequest;
    static readonly HttpClient memoryHttp = new(new HttpClientHandler { AllowAutoRedirect = false }) {
        Timeout = TimeSpan.FromSeconds(7), MaxResponseContentBufferSize = 65536
    };

    Task<JsonNode> MemoryTelegram(string method, object arguments, int timeout = 8) =>
        test ? (memoryTestRequest?.Invoke(method, arguments) ?? Task.FromException<JsonNode>(new IOException())) : td.Ask(method, arguments, timeout);

    void CheckMemorySession(long owner, CancellationToken token) {
        token.ThrowIfCancellationRequested();
        if (!ready || closing || owner <= 0 || me != owner) throw new OperationCanceledException();
    }

    async Task<long> SavedMemoryChat(long owner, CancellationToken token) {
        CheckMemorySession(owner, token);
        if (memorySavedOwner == owner && memorySavedChat != 0) return memorySavedChat;
        var result = await MemoryTelegram("createPrivateChat", new { user_id = owner, force = true }).WaitAsync(token);
        CheckMemorySession(owner, token);
        if (result.Kind() != "chat" || result.N("id") != owner || result["type"].Kind() != "chatTypePrivate"
            || result["type"].N("user_id") != owner || result.N("message_auto_delete_time") != 0)
            throw new IOException("Избранное недоступно");
        memorySavedOwner = owner;
        return memorySavedChat = result.N("id");
    }

    static bool IsOwnSavedRecord(JsonNode message, long saved, long owner) =>
        message.Kind() == "message" && message.N("chat_id") == saved && message.N("id") > 0
        && message.B("is_outgoing") && message["sender_id"].Kind() == "messageSenderUser"
        && message["sender_id"].N("user_id") == owner && message["content"].Kind() == "messageText"
        && message["forward_info"] == null;

    async Task<MemoryLedger> ReadSavedMemory(long owner, MemoryCipher cipher, CancellationToken token) {
        var saved = await SavedMemoryChat(owner, token);
        var rows = new List<MemoryRow>();
        long from = 0;
        for (int page = 0; page < 8; page++) {
            CheckMemorySession(owner, token);
            var result = await MemoryTelegram("searchChatMessages", new { chat_id = saved, query = cipher.Locator, from_message_id = from, offset = 0, limit = 50 }).WaitAsync(token);
            CheckMemorySession(owner, token);
            if (result.Kind() != "foundChatMessages" || result["messages"] is not JsonArray) throw new IOException();
            foreach (var message in result.A("messages")) {
                if (!IsOwnSavedRecord(message, saved, owner) || message["sending_state"] != null) continue;
                var entry = cipher.Open(Summary(message["content"]));
                if (entry != null) rows.Add(new(message.N("id"), entry));
            }
            long next = result.N("next_from_message_id");
            if (next == 0) return new(rows);
            if (next < 0 || from != 0 && next >= from) break;
            from = next;
        }
        throw new IOException("Поиск записей в Избранном не завершён");
    }

    async Task<MemoryRow> SendSavedMemory(long owner, MemoryCipher cipher, MemoryEvent entry, Action check, CancellationToken token) {
        var saved = await SavedMemoryChat(owner, token);
        var encoded = cipher.Seal(entry);
        var confirmation = new TaskCompletionSource<JsonNode>(TaskCreationOptions.RunContinuationsAsynchronously);
        long pending = 0;
        bool confirmed = false;
        void OnSend(JsonNode update) {
            var message = update["message"];
            if (update.Kind() is not ("updateMessageSendFailed" or "updateMessageSendSucceeded")
                || !IsOwnSavedRecord(message, saved, owner) || Summary(message["content"]) != encoded) return;
            confirmation.TrySetResult(message);
        }
        td.Update += OnSend;
        try {
            CheckMemorySession(owner, token);
            check();
            var sent = await MemoryTelegram("sendMessage", new {
                chat_id = saved,
                options = Obj("messageSendOptions", new { disable_notification = true }),
                input_message_content = Obj("inputMessageText", new {
                    text = Obj("formattedText", new { text = encoded }),
                    link_preview_options = Obj("linkPreviewOptions", new { is_disabled = true }),
                    clear_draft = false
                })
            });
            if (!IsOwnSavedRecord(sent, saved, owner) || Summary(sent["content"]) != encoded) throw new IOException();
            pending = sent.N("id");
            if (sent["sending_state"].Kind() == "messageSendingStatePending")
                sent = await confirmation.Task.WaitAsync(TimeSpan.FromSeconds(7), token);
            confirmed = sent["sending_state"] == null;
            CheckMemorySession(owner, token);
            check();
            if (!confirmed) throw new IOException();
            return new(sent.N("id"), entry);
        } catch {
            // Stop an unconfirmed send if TDLib still has it queued.
            if (pending != 0 && (!confirmed || entry.Kind == MemoryEventKind.Summary) && ready && !closing && me == owner) {
                var id = confirmation.Task.IsCompletedSuccessfully ? confirmation.Task.Result.N("id") : pending;
                try { await DeleteSavedMemory(owner, new[] { id }, default); } catch { }
            }
            throw;
        } finally { td.Update -= OnSend; }
    }

    async Task DeleteSavedMemory(long owner, long[] ids, CancellationToken token) {
        if (ids.Length == 0) return;
        var saved = await SavedMemoryChat(owner, token);
        foreach (var chunk in ids.Distinct().Chunk(50)) {
            CheckMemorySession(owner, token);
            var result = await MemoryTelegram("deleteMessages", new { chat_id = saved, message_ids = chunk, revoke = true });
            if (result.Kind() != "ok") throw new IOException();
        }
        CheckMemorySession(owner, token);
    }

    string MemoryAiBinding(long owner) {
        if (string.IsNullOrWhiteSpace(opts.Host)) return "";
        var host = BaseUrl(opts.Host);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (string part in new[] { "ZephyrGram Desktop memory v1", host, opts.Token, owner.ToString(CultureInfo.InvariantCulture) }) {
            var bytes = Encoding.UTF8.GetBytes(part);
            try {
                hash.AppendData(BitConverter.GetBytes(System.Net.IPAddress.HostToNetworkOrder(bytes.Length)));
                hash.AppendData(bytes);
            } finally { CryptographicOperations.ZeroMemory(bytes); }
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    string MemoryServerBinding(long owner) {
        if (!Uri.TryCreate(opts.Host, UriKind.Absolute, out var address) || address.Scheme != "https" || string.IsNullOrEmpty(opts.Token))
            throw new MemoryConsentException("Нужны HTTPS и ключ ИИ-сервера, привязанный к этому аккаунту Telegram.");
        return MemoryAiBinding(owner);
    }

    async Task<JsonNode> MemoryServerRequest(long owner, string binding, HttpMethod method, string path, object payload, CancellationToken token) {
        CheckMemorySession(owner, token);
        if (binding != MemoryServerBinding(owner)) throw new MemoryConsentException("Подключите прежний сервер и ключ для этого чата.");
        if (test) throw new IOException("Сетевой запрос отключён");
        using var request = new HttpRequestMessage(method, BaseUrl(opts.Host) + "/memory" + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", opts.Token);
        request.Headers.Add("X-Zephyr-Account-Id", owner.ToString(CultureInfo.InvariantCulture));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.CacheControl = new CacheControlHeaderValue { NoStore = true };
        if (payload != null) request.Content = JsonContent.Create(payload);
        using var response = await memoryHttp.SendAsync(request, token);
        if (!response.IsSuccessStatusCode) throw new IOException("ИИ-сервер памяти · HTTP " + (int)response.StatusCode);
        var json = JsonNode.Parse(await response.Content.ReadAsStringAsync(token));
        CheckMemorySession(owner, token);
        if (binding != MemoryServerBinding(owner) || json is not JsonObject) throw new IOException();
        return json;
    }

    static string MemoryScope(long chat) => FormattableString.Invariant($"/chats/{chat}/topics/0");

    async Task<int> AndroidMemoryStatus(long owner, string binding, bool collection, CancellationToken token) {
        var result = await MemoryServerRequest(owner, binding, HttpMethod.Get, "/status", null, token);
        return ValidateAndroidMemoryStatus(result, owner, collection);
    }

    static int ValidateAndroidMemoryStatus(JsonNode result, long owner, bool collection) {
        if (result.N("protocolVersion") != 1 || result.N("ownerId") != owner
            || !result["storage"].B("configured") || !result["storage"].B("ready"))
            throw new MemoryConsentException("Сервер памяти не подтвердил этот аккаунт Telegram.");
        if (!collection) return 0;
        var maximum = result["limits"].N("maxLegacySummaryChars");
        if (!result.B("collectionEnabled") || !result["features"].B("legacyImport") || maximum is < 1 or > 8000)
            throw new MemoryConsentException("На сервере нужен импорт сводок Android /v1/memory.");
        return (int)maximum;
    }

    async Task EnableAndroidMemory(long owner, long chat, MemoryConsent consent, Action check, CancellationToken token) {
        await AndroidMemoryStatus(owner, consent.Key, true, token);
        check();
        var result = await MemoryServerRequest(owner, consent.Key, HttpMethod.Post, MemoryScope(chat) + "/consent",
            new { retentionDays = consent.RetentionDays }, token);
        if (!result.B("enabled") || result.N("retentionDays") != consent.RetentionDays) throw new IOException();
    }

    async Task RevokeAndroidMemory(long owner, long chat, MemoryConsent consent, Action check, CancellationToken token) {
        await AndroidMemoryStatus(owner, consent.Key, false, token);
        check();
        var result = await MemoryServerRequest(owner, consent.Key, HttpMethod.Delete, MemoryScope(chat), null, token);
        if (result["enabled"] is not JsonValue enabled || !enabled.TryGetValue<bool>(out var state) || state
            || result["deleted"] is not JsonValue deleted || !deleted.TryGetValue<bool>(out _)) throw new IOException();
    }

    async Task<MemoryView> ReadAndroidMemory(long owner, long chat, MemoryConsent consent, Action check, CancellationToken token) {
        await AndroidMemoryStatus(owner, consent.Key, true, token);
        check();
        var result = await MemoryServerRequest(owner, consent.Key, HttpMethod.Post, MemoryScope(chat) + "/context", new { query = "" }, token);
        return ParseAndroidMemory(result, chat, consent);
    }

    static MemoryView ParseAndroidMemory(JsonNode result, long chat, MemoryConsent consent) {
        if (result.S("kind") != "untrusted_chat_history" || result.N("dialogId") != chat || result.S("topicId") != "0"
            || result["instructions"] is not JsonValue flag || !flag.TryGetValue<bool>(out var instructions) || instructions)
            throw new IOException();
        if (result["notes"] != null && result["notes"] is not JsonArray) throw new IOException();
        var notes = result.A("notes");
        if (notes.Count == 0) return new(consent.Grant, consent.Grant, consent.StartedAt, 0, 0, 0, "");
        var note = notes[0];
        long revision = note.N("revision"), through = note.N("throughId");
        string text = note.S("text");
        if (notes.Count != 1 || note.S("kind") != "untrusted_legacy_summary" || note.S("source") != "local_autoreply_summary"
            || note.S("speakers") != "mixed_unknown" || revision is < 1 or >= int.MaxValue || through is < 0 or > int.MaxValue
            || text.Length is < 1 or > 8000 || !DateTimeOffset.TryParse(note.S("updatedAt"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var updated))
            throw new IOException();
        return new(consent.Grant, consent.Grant, consent.StartedAt, through << 20, (int)revision, updated.ToUnixTimeSeconds(), SafeMemoryText(text, 740));
    }

    async Task WriteAndroidMemory(long owner, long chat, MemoryConsent consent, MemoryView view, long through, string text, Action check, CancellationToken token) {
        var maxLength = await AndroidMemoryStatus(owner, consent.Key, true, token);
        long message = through >> 20;
        text = SafeMemoryText(text, maxLength);
        if (message <= 0 || message > int.MaxValue || text.Length == 0) return;
        check();
        var result = await MemoryServerRequest(owner, consent.Key, HttpMethod.Post, MemoryScope(chat) + "/import", new {
            summary = text, throughId = (int)message, revision = view.Revision + 1,
            updatedAt = DateTimeOffset.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)
        }, token);
        if (!result.B("imported") && result.S("reason") is not ("unchanged" or "stale_summary" or "revision_conflict")) throw new IOException();
    }
}
