using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.RegularExpressions;

namespace Zephyr;

enum MemoryBackend { SavedMessages, AndroidServer }
enum MemoryChange { None, Clear, Revoke, Enable }

sealed class MemoryConsentException(string message) : IOException(message);

sealed record MemoryConsent(MemoryBackend Backend, string Key, Guid Grant, long StartedAt, int RetentionDays,
    MemoryChange Pending = MemoryChange.None, Guid Operation = default, long ChangedAt = 0, string AiBinding = "");

enum MemoryEventKind { Grant, Clear, Revoke, Summary }

sealed record MemoryEvent(MemoryEventKind Kind, Guid Grant, Guid Operation, Guid Epoch, long At, long Through = 0, string Text = "");
sealed record MemoryRow(long Id, MemoryEvent Event);
sealed record MemoryView(Guid Grant, Guid Epoch, long StartedAt, long Through, int Revision, long UpdatedAt, string Text);

sealed class MemoryCipher : IDisposable {
    const string Version = "ZGM1";
    static readonly JsonSerializerOptions EncodingOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    readonly byte[] key;
    readonly byte[] authenticatedData;
    public string Locator { get; }

    public static string Derive(string passphrase, long owner, long chat) {
        var salt = Encoding.UTF8.GetBytes(FormattableString.Invariant($"ZephyrGram saved memory v1/{owner}/{chat}"));
        var bytes = Rfc2898DeriveBytes.Pbkdf2(passphrase, salt, 600_000, HashAlgorithmName.SHA256, 32);
        try { return Convert.ToBase64String(bytes); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    public MemoryCipher(string material) {
        var secret = Convert.FromBase64String(material);
        try {
            if (secret.Length != 32) throw new CryptographicException();
            Locator = Version + Convert.ToHexString(HMACSHA256.HashData(secret, "locator"u8).AsSpan(0, 16));
            key = HMACSHA256.HashData(secret, "encryption"u8);
            authenticatedData = Encoding.ASCII.GetBytes(Locator);
        } finally { CryptographicOperations.ZeroMemory(secret); }
    }

    public string Seal(MemoryEvent entry) {
        var clear = JsonSerializer.SerializeToUtf8Bytes(entry, EncodingOptions);
        try {
            if (clear.Length > 2700) throw new InvalidDataException();
            var envelope = new byte[28 + clear.Length];
            RandomNumberGenerator.Fill(envelope.AsSpan(0, 12));
            using var cipher = new AesGcm(key, 16);
            cipher.Encrypt(envelope.AsSpan(0, 12), clear, envelope.AsSpan(28), envelope.AsSpan(12, 16), authenticatedData);
            return Locator + "\n" + Convert.ToBase64String(envelope);
        } finally { CryptographicOperations.ZeroMemory(clear); }
    }

    public MemoryEvent Open(string text) {
        if (text.Length > 4000 || !text.StartsWith(Locator + "\n", StringComparison.Ordinal)) return null;
        try {
            var envelope = Convert.FromBase64String(text[(Locator.Length + 1)..]);
            if (envelope.Length < 29 || envelope.Length > 2728) return null;
            var clear = new byte[envelope.Length - 28];
            try {
                using var cipher = new AesGcm(key, 16);
                cipher.Decrypt(envelope.AsSpan(0, 12), envelope.AsSpan(28), envelope.AsSpan(12, 16), clear, authenticatedData);
                var entry = JsonSerializer.Deserialize<MemoryEvent>(clear);
                if (entry == null || !Enum.IsDefined(entry.Kind) || entry.Grant == Guid.Empty || entry.Operation == Guid.Empty
                    || entry.At <= 0 || entry.Through < 0 || entry.Text == null || entry.Text.Length > 900) return null;
                if (entry.Kind == MemoryEventKind.Summary)
                    return entry.Epoch != Guid.Empty && entry.Through > 0 && !string.IsNullOrWhiteSpace(entry.Text) ? entry : null;
                return entry.Through == 0 && entry.Text.Length == 0 && entry.Epoch == Guid.Empty ? entry : null;
            } finally { CryptographicOperations.ZeroMemory(clear); }
        } catch (Exception error) when (error is CryptographicException or JsonException or FormatException) { return null; }
    }

    public void Dispose() => CryptographicOperations.ZeroMemory(key);
}

sealed class MemoryLedger {
    readonly IReadOnlyList<MemoryRow> rows;
    public MemoryRow Control { get; }
    public MemoryRow Summary { get; }
    public MemoryView View { get; }

    public MemoryLedger(IReadOnlyList<MemoryRow> rows) {
        this.rows = rows;
        Control = rows.Where(x => x.Event.Kind != MemoryEventKind.Summary).MaxBy(x => x.Id);
        if (Control == null || Control.Event.Kind == MemoryEventKind.Revoke) return;
        var control = Control.Event;
        Summary = rows.Where(x => x.Id > Control.Id && x.Event.Kind == MemoryEventKind.Summary
                && x.Event.Grant == control.Grant && x.Event.Epoch == control.Operation)
            .OrderByDescending(x => x.Event.Through).ThenByDescending(x => x.Id).FirstOrDefault();
        View = new(control.Grant, control.Operation, control.At, Summary?.Event.Through ?? 0, 0,
            Summary?.Event.At ?? 0, Summary?.Event.Text ?? "");
    }

    public MemoryRow Find(Guid operation) => rows.Where(x => x.Event.Operation == operation).MaxBy(x => x.Id);

    // Keep the latest grant or revocation and one current summary. A stale writer's epoch can never restore older text.
    public long[] Obsolete() => rows.Where(x => x.Id != Control?.Id && x.Id != Summary?.Id).Select(x => x.Id).Distinct().ToArray();
}

public partial class Main {
    static readonly Regex MemoryPrivateText = new(
        @"(?ix)https?://\S+|\b[\w.%+!-]+@[\w.-]+\.[a-z]{2,}\b|(?<!\w)\+?\d(?:[(). -]?\d){6,}(?!\w)|\b[a-z0-9_=-]{24,}\b",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    static string SafeMemoryText(string text, int limit) {
        if (string.IsNullOrWhiteSpace(text)) return "";
        if (text.Length > limit + 512) text = text[..(limit + 512)];
        if (Sensitive(text)) return "";
        var clean = MemoryPrivateText.Replace(text, "[скрыто]").Replace("\0", "").Trim();
        var bounded = clean.Length > limit ? clean[..limit].TrimEnd() : clean;
        return bounded.Length > 0 && char.IsHighSurrogate(bounded[^1]) ? bounded[..^1] : bounded;
    }
}
