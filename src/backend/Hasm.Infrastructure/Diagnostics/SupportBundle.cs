using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Hasm.Infrastructure.Diagnostics;

/// <summary>One allow-listed bundle entry: a fixed-pattern name and plain text that is redacted before it is stored.</summary>
public sealed record SupportBundleEntry(string Name, string Content);

/// <summary>Raised with a stable code only (never a path or a value).</summary>
public sealed class SupportBundleException(string code) : Exception(code) { public string Code { get; } = code; }

/// <summary>
/// Phase 4.6 S5 (docs/PHASE-4.6.md, D-048 defaults): the support bundle. Contents are an ALLOW-LIST of kinds (versions/environment facts, health, redacted log tails, configuration with secrets removed); company data rows are never an input.
/// Every entry passes through <see cref="LogRedactor"/> again at build time (defence in depth: even a caller that forgot to redact cannot leak a recognised secret), names are restricted to [A-Za-z0-9._-],
/// counts and sizes are bounded, and the result is encrypted (AES-256-GCM, key from a passphrase by PBKDF2-SHA256) so a bundle at rest is not readable without the recipient's passphrase.
/// The writer creates a generated file name in an existing, non-link, absolute directory with CreateNew (never overwrites). LIMIT: free prose secrets with no key or pattern cannot be recognised (see LogRedactor).
/// </summary>
public static class SupportBundle
{
    public const int MaxEntries = 64;
    public const int MaxEntryChars = 256 * 1024;
    public const int MaxTotalChars = 4 * 1024 * 1024;
    public const int MinPassphraseLength = 12;
    public const int Pbkdf2Iterations = 210_000;
    private static readonly byte[] Magic = "HSB1"u8.ToArray();

    /// <summary>Entry-name rule: letters, digits, dot, dash, underscore, at most 64 chars, no leading dot, no ".." (no path separators possible).</summary>
    public static bool IsSafeName(string? name)
    {
        if (string.IsNullOrEmpty(name) || name.Length > 64 || name[0] == '.' || name.Contains("..", StringComparison.Ordinal)) return false;
        foreach (var c in name) if (!(c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '.' or '-' or '_')) return false;
        return true;
    }

    /// <summary>Config pairs: sensitive names have their value replaced, others are scanned. Rendered as "name=value" lines.</summary>
    public static string RenderConfiguration(IEnumerable<KeyValuePair<string, string?>> pairs)
    {
        var sb = new StringBuilder();
        foreach (var (k, v) in pairs.OrderBy(p => p.Key, StringComparer.Ordinal).Take(512))
        {
            var name = LogRedactor.Neutralise(k);
            sb.Append(name).Append('=').Append(LogRedactor.IsSensitiveName(k) ? LogRedactor.Redacted : LogRedactor.RedactText(v)).Append('\n');
        }
        return sb.ToString();
    }

    /// <summary>Builds the plain (unencrypted) document. Names are validated, text is redacted and bounded; excess is dropped with a truncation marker, never stored raw.</summary>
    public static byte[] BuildPlain(IEnumerable<SupportBundleEntry> entries, DateTimeOffset createdUtc)
    {
        var list = new List<object>();
        var total = 0; var truncated = false; var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var e in entries)
        {
            if (!IsSafeName(e.Name) || !seen.Add(e.Name)) throw new SupportBundleException("bundle_entry_name_invalid");
            if (list.Count >= MaxEntries) { truncated = true; break; }
            var text = e.Content ?? "";
            if (text.Length > MaxEntryChars) { text = text[^MaxEntryChars..]; truncated = true; }   // keep the tail (newest log lines)
            text = StripMultiLineBlocks(text);   // multi-line secrets (PEM) cannot be recognised line by line
            var lines = text.Split('\n').Select(l => LogRedactor.RedactText(l.TrimEnd('\r')));
            var redacted = string.Join("\n", lines);
            if (total + redacted.Length > MaxTotalChars) { truncated = true; break; }
            total += redacted.Length;
            list.Add(new { name = e.Name, content = redacted });
        }
        var doc = new { format = "hasm-support-bundle-1", createdUtc = createdUtc.UtcDateTime.ToString("O"), containsCompanyData = false, truncated, entries = list };
        return JsonSerializer.SerializeToUtf8Bytes(doc);
    }

    private static readonly System.Text.RegularExpressions.Regex PemBlock = new(@"-----BEGIN [A-Z0-9 ]+-----.*?(-----END [A-Z0-9 ]+-----|\z)", System.Text.RegularExpressions.RegexOptions.Singleline | System.Text.RegularExpressions.RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    /// <summary>Replaces PEM blocks (terminated or not, to the end of the text) before the per-line scan; on timeout the whole text is dropped.</summary>
    internal static string StripMultiLineBlocks(string text)
    {
        try { return PemBlock.Replace(text, LogRedactor.Redacted); }
        catch (System.Text.RegularExpressions.RegexMatchTimeoutException) { return LogRedactor.Unsafe; }
    }

    public static byte[] Encrypt(byte[] plain, string passphrase)
    {
        if (passphrase is null || passphrase.Length < MinPassphraseLength) throw new SupportBundleException("bundle_passphrase_too_short");
        var salt = RandomNumberGenerator.GetBytes(16); var nonce = RandomNumberGenerator.GetBytes(12);
        var key = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(passphrase), salt, Pbkdf2Iterations, HashAlgorithmName.SHA256, 32);
        var cipher = new byte[plain.Length]; var tag = new byte[16];
        using (var gcm = new AesGcm(key, 16)) gcm.Encrypt(nonce, plain, cipher, tag, Magic);
        CryptographicOperations.ZeroMemory(key);
        return [.. Magic, .. salt, .. nonce, .. tag, .. cipher];
    }

    /// <summary>Decrypts (used by the recipient tooling and the tests). Wrong passphrase or any alteration fails with a stable code.</summary>
    public static byte[] Decrypt(byte[] bundle, string passphrase)
    {
        if (bundle.Length < 4 + 16 + 12 + 16 || !bundle.AsSpan(0, 4).SequenceEqual(Magic)) throw new SupportBundleException("bundle_malformed");
        var salt = bundle.AsSpan(4, 16).ToArray(); var nonce = bundle.AsSpan(20, 12).ToArray(); var tag = bundle.AsSpan(32, 16).ToArray(); var cipher = bundle.AsSpan(48).ToArray();
        var key = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(passphrase ?? ""), salt, Pbkdf2Iterations, HashAlgorithmName.SHA256, 32);
        try { var plain = new byte[cipher.Length]; using var gcm = new AesGcm(key, 16); gcm.Decrypt(nonce, cipher, tag, plain, Magic); return plain; }
        catch (CryptographicException) { throw new SupportBundleException("bundle_decrypt_failed"); }
        finally { CryptographicOperations.ZeroMemory(key); }
    }

    /// <summary>Writes the encrypted bundle to a GENERATED file name inside an existing absolute directory (no ".." segment, not a link). Returns the file name only.</summary>
    public static string WriteToDirectory(string directory, byte[] encrypted, DateTimeOffset nowUtc)
    {
        if (string.IsNullOrWhiteSpace(directory) || !Path.IsPathFullyQualified(directory) || directory.Split('/', '\\').Contains("..")) throw new SupportBundleException("bundle_destination_invalid");
        var dir = new DirectoryInfo(directory);
        if (!dir.Exists || dir.Attributes.HasFlag(FileAttributes.ReparsePoint) || dir.LinkTarget is not null) throw new SupportBundleException("bundle_destination_invalid");
        var name = $"hasm-support-bundle-{nowUtc.UtcDateTime:yyyyMMddTHHmmssZ}.hsb";
        var full = Path.Combine(dir.FullName, name);
        try { using var fs = new FileStream(full, FileMode.CreateNew, FileAccess.Write, FileShare.None); fs.Write(encrypted); fs.Flush(true); }
        catch (IOException) { throw new SupportBundleException("bundle_write_failed"); }
        catch (UnauthorizedAccessException) { throw new SupportBundleException("bundle_write_failed"); }
        return name;
    }

    /// <summary>Reads the NEWEST day logs "hasm-yyyyMMdd.log" (exact pattern, no links, bounded tail) from a log directory as entries. Other files are ignored.</summary>
    public static IReadOnlyList<SupportBundleEntry> ReadLogTails(string logDirectory, int maxFiles = 3)
    {
        var result = new List<SupportBundleEntry>();
        if (string.IsNullOrWhiteSpace(logDirectory) || !Path.IsPathFullyQualified(logDirectory) || !Directory.Exists(logDirectory)) return result;
        var files = new DirectoryInfo(logDirectory).EnumerateFiles("hasm-????????.log").Where(f => f.LinkTarget is null && !f.Attributes.HasFlag(FileAttributes.ReparsePoint) && IsSafeName(f.Name)
            && f.Name.Length == 17 && f.Name[5..13].All(char.IsAsciiDigit)).OrderByDescending(f => f.Name, StringComparer.Ordinal).Take(maxFiles);
        foreach (var f in files)
        {
            try
            {
                using var fs = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                var take = (int)Math.Min(fs.Length, MaxEntryChars);
                fs.Seek(-take, SeekOrigin.End);
                var buf = new byte[take]; var read = fs.Read(buf, 0, take);
                result.Add(new SupportBundleEntry("log-" + f.Name[5..13] + ".txt", Encoding.UTF8.GetString(buf, 0, read)));
            }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        return result;
    }
}
