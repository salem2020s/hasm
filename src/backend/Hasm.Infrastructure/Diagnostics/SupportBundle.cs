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
    /// <summary>OWASP figure for PBKDF2-HMAC-SHA256 (review L-1). The count is stored in the authenticated header of format HSB2.</summary>
    public const int Pbkdf2Iterations = 600_000;
    private const int MinAcceptedIterations = 100_000, MaxAcceptedIterations = 10_000_000;
    private const int MinDistinctPassphraseChars = 4;
    private static readonly byte[] Magic = "HSB2"u8.ToArray();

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
            if (text.Length > MaxEntryChars) { text = DropPartialFirstLine(text[^MaxEntryChars..]); truncated = true; }   // keep the tail (newest log lines); the cut line is dropped (review M-1)
            text = StripMultiLineBlocks(text);   // multi-line secrets (PEM) cannot be recognised line by line
            var redacted = string.Join("\n", RedactLines(text.Split('\n').Select(l => l.TrimEnd('\r')).ToList()));
            if (total + redacted.Length > MaxTotalChars) { truncated = true; break; }
            total += redacted.Length;
            list.Add(new { name = e.Name, content = redacted });
        }
        var doc = new { format = "hasm-support-bundle-1", createdUtc = createdUtc.UtcDateTime.ToString("O"), containsCompanyData = false, truncated, entries = list };
        return JsonSerializer.SerializeToUtf8Bytes(doc);
    }

    /// <summary>Line-by-line redaction (unchanged result for ordinary lines). S1 revision: when two consecutive lines joined expose a credential pair that is split over the line break (for example "pass" / "word=value"), the two lines are redacted together as one line, so a split key name cannot hide a value from the per-line scan. LIMIT: a name split over three or more lines.</summary>
    private static IEnumerable<string> RedactLines(List<string> lines)
    {
        for (var i = 0; i < lines.Count; i++)
        {
            if (i + 1 < lines.Count && LogRedactor.JoinedLinesExposePair(lines[i], lines[i + 1])) { yield return LogRedactor.RedactText(lines[i] + lines[i + 1]); i++; }
            else yield return LogRedactor.RedactText(lines[i]);
        }
    }

    /// <summary>OPTIONAL extension (TR-4.6-BUNDLE-CONTENTS): the same document and format with extra named sections (health, schema levels) after the normal entries. The extras pass the same name rule, redaction and bounds. For no extras the output equals <see cref="BuildPlain"/>; that path is byte-identical to the earlier writer for ordinary input (two adjacent lines that split a key name are now emitted redacted as one line).</summary>
    public static byte[] BuildPlainWithSections(IEnumerable<SupportBundleEntry> entries, IEnumerable<SupportBundleEntry>? extraSections, DateTimeOffset createdUtc) =>
        BuildPlain(extraSections is null ? entries : entries.Concat(extraSections), createdUtc);

    /// <summary>After a tail cut the first line may have lost its key name (so its value would no longer be recognised): drop everything up to and including the first newline; no newline left means nothing is kept.</summary>
    internal static string DropPartialFirstLine(string text)
    {
        var i = text.IndexOf('\n');
        return i < 0 ? "" : text[(i + 1)..];
    }

    private static readonly System.Text.RegularExpressions.Regex PemBlock = new(@"-----BEGIN [A-Z0-9 ]+-----.*?(-----END [A-Z0-9 ]+-----|\z)", System.Text.RegularExpressions.RegexOptions.Singleline | System.Text.RegularExpressions.RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    /// <summary>Replaces PEM blocks (terminated or not, to the end of the text) before the per-line scan; on timeout the whole text is dropped.</summary>
    internal static string StripMultiLineBlocks(string text)
    {
        try { return PemBlock.Replace(text, LogRedactor.Redacted); }
        catch (System.Text.RegularExpressions.RegexMatchTimeoutException) { return LogRedactor.Unsafe; }
    }

    private const int HeaderV2 = 4 + 4 + 16 + 12 + 16;

    private static byte[] DeriveKey(string passphrase, byte[] salt, int iterations)
    {
        var pb = Encoding.UTF8.GetBytes(passphrase);
        try { return Rfc2898DeriveBytes.Pbkdf2(pb, salt, iterations, HashAlgorithmName.SHA256, 32); }
        finally { CryptographicOperations.ZeroMemory(pb); }   // best effort; the managed string itself cannot be zeroed
    }

    public static byte[] Encrypt(byte[] plain, string passphrase)
    {
        if (passphrase is null || passphrase.Length < MinPassphraseLength) throw new SupportBundleException("bundle_passphrase_too_short");
        if (passphrase.Distinct().Count() < MinDistinctPassphraseChars) throw new SupportBundleException("bundle_passphrase_weak");
        var salt = RandomNumberGenerator.GetBytes(16); var nonce = RandomNumberGenerator.GetBytes(12);
        var head = new byte[8]; Magic.CopyTo(head, 0); System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(head.AsSpan(4), Pbkdf2Iterations);
        var key = DeriveKey(passphrase, salt, Pbkdf2Iterations);
        var cipher = new byte[plain.Length]; var tag = new byte[16];
        try { using var gcm = new AesGcm(key, 16); gcm.Encrypt(nonce, plain, cipher, tag, head); }
        finally { CryptographicOperations.ZeroMemory(key); }
        return [.. head, .. salt, .. nonce, .. tag, .. cipher];
    }

    /// <summary>Decrypts (used by the recipient tooling and the tests). Wrong passphrase or any alteration fails with a stable code. HSB2 carries the iteration count in the authenticated header (HSB1 never shipped and is not accepted).</summary>
    public static byte[] Decrypt(byte[] bundle, string passphrase)
    {
        byte[] aad; int iterations, off;
        if (bundle.Length >= HeaderV2 && bundle.AsSpan(0, 4).SequenceEqual(Magic))
        {
            iterations = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bundle.AsSpan(4, 4));
            if (iterations < MinAcceptedIterations || iterations > MaxAcceptedIterations) throw new SupportBundleException("bundle_malformed");
            aad = bundle.AsSpan(0, 8).ToArray(); off = 8;
        }
        else throw new SupportBundleException("bundle_malformed");
        var salt = bundle.AsSpan(off, 16).ToArray(); var nonce = bundle.AsSpan(off + 16, 12).ToArray(); var tag = bundle.AsSpan(off + 28, 16).ToArray(); var cipher = bundle.AsSpan(off + 44).ToArray();
        var key = DeriveKey(passphrase ?? "", salt, iterations);
        try { var plain = new byte[cipher.Length]; using var gcm = new AesGcm(key, 16); gcm.Decrypt(nonce, cipher, tag, plain, aad); return plain; }
        catch (CryptographicException) { throw new SupportBundleException("bundle_decrypt_failed"); }
        finally { CryptographicOperations.ZeroMemory(key); }
    }

    private static bool HasLinkInPath(DirectoryInfo dir)
    {
        for (var d = dir; d is not null; d = d.Parent)
            if (d.Exists && (d.Attributes.HasFlag(FileAttributes.ReparsePoint) || d.LinkTarget is not null)) return true;
        return false;
    }

    /// <summary>Writes the encrypted bundle to a GENERATED file name inside an existing absolute directory (no ".." segment, not a link). The directory and every parent must not be a link. The file is created owner-only (0600) where the OS supports it and a partial file is deleted on failure. Returns the file name only.</summary>
    public static string WriteToDirectory(string directory, byte[] encrypted, DateTimeOffset nowUtc) => WriteToDirectory(directory, encrypted, nowUtc, !OperatingSystem.IsWindows());

    /// <summary>Builds the create options; UnixCreateMode is set only where supported (it throws PlatformNotSupportedException on Windows, review H-1).</summary>
    internal static FileStreamOptions CreateOptions(bool unixMode)
    {
        var o = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
        if (unixMode) o.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        return o;
    }

    /// <summary>Test seam: <paramref name="unixMode"/> false forces the Windows branch (no UnixCreateMode).</summary>
    internal static string WriteToDirectory(string directory, byte[] encrypted, DateTimeOffset nowUtc, bool unixMode)
    {
        if (string.IsNullOrWhiteSpace(directory) || !Path.IsPathFullyQualified(directory) || directory.Split('/', '\\').Contains("..")) throw new SupportBundleException("bundle_destination_invalid");
        var dir = new DirectoryInfo(directory);
        if (!dir.Exists || HasLinkInPath(dir)) throw new SupportBundleException("bundle_destination_invalid");
        var name = $"hasm-support-bundle-{nowUtc.UtcDateTime:yyyyMMddTHHmmssZ}.hsb";
        var full = Path.Combine(dir.FullName, name);
        var created = false;
        try
        {
            using var fs = new FileStream(full, CreateOptions(unixMode));
            created = true; fs.Write(encrypted); fs.Flush(true);
        }
        catch (Exception ex) when (ex is not SupportBundleException)   // any failure (incl. unsupported platform feature) maps to the controlled refusal; no detail leaks
        {
            if (created) { try { File.Delete(full); } catch (Exception) { } }   // never leave a partial bundle; a pre-existing file (CreateNew refused) is not ours and is not deleted
            throw new SupportBundleException("bundle_write_failed");
        }
        return name;
    }

    /// <summary>Reads the NEWEST day logs "hasm-yyyyMMdd.log" (exact pattern, no links, bounded tail) from a log directory as entries. Other files are ignored. A missing, relative or linked log directory (or a linked parent) is an error, not an empty result; a cut tail loses its partial first line.</summary>
    public static IReadOnlyList<SupportBundleEntry> ReadLogTails(string logDirectory, int maxFiles = 3)
    {
        var result = new List<SupportBundleEntry>();
        if (string.IsNullOrWhiteSpace(logDirectory) || !Path.IsPathFullyQualified(logDirectory) || logDirectory.Split('/', '\\').Contains("..")) throw new SupportBundleException("bundle_log_dir_invalid");
        var logDir = new DirectoryInfo(logDirectory);
        if (!logDir.Exists || HasLinkInPath(logDir)) throw new SupportBundleException("bundle_log_dir_invalid");
        var files = logDir.EnumerateFiles("hasm-????????.log").Where(f => f.LinkTarget is null && !f.Attributes.HasFlag(FileAttributes.ReparsePoint) && IsSafeName(f.Name)
            && f.Name.Length == 17 && f.Name[5..13].All(char.IsAsciiDigit)).OrderByDescending(f => f.Name, StringComparer.Ordinal).Take(maxFiles);
        foreach (var f in files)
        {
            try
            {
                using var fs = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                var take = (int)Math.Min(fs.Length, MaxEntryChars);
                fs.Seek(-take, SeekOrigin.End);
                var buf = new byte[take]; var read = fs.Read(buf, 0, take);
                var text = Encoding.UTF8.GetString(buf, 0, read);
                if (take < fs.Length) text = DropPartialFirstLine(text);   // the cut may sit between a key and its value (review M-1)
                result.Add(new SupportBundleEntry("log-" + f.Name[5..13] + ".txt", text));
            }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        return result;
    }
}
