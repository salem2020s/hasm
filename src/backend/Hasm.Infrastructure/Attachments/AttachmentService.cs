using SC = Hasm.Infrastructure.CompanyDatabase.CompanySchema.AttachmentScan;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;
using AT = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Attachment;

namespace Hasm.Infrastructure.Attachments;

/// <summary>Business audit events of attachments (company stream, 1600-1611). Persisted codes: never renumber.</summary>
public static class AttachmentAuditEvents
{
    public const short Uploaded = 1600;
    public const short Removed = 1601;
    public const short SensitiveDownloaded = 1602;
    public const short Rewrapped = 1603;
    public const short IntegrityFailure = 1604;
    public const short RewrapFailed = 1605;
    public const short OrphansSwept = 1606;
    public const short Verified = 1607;
    /// <summary>An upload raised the company's storage level (warning, critical) or was refused at the quota (D-223, D-412).</summary>
    public const short QuotaLevel = 1608;
    /// <summary>A file refused by the malware policy and held in quarantine (infected, or unscanned under the Quarantine policy).</summary>
    public const short Quarantined = 1609;
    /// <summary>A scan result was recorded for an attachment (enrolment, re-scan, release request, release, rejection, infection); the PostgreSQL scan-event table is the complete, append-only history, this event is the business audit pointer.</summary>
    public const short ScanRecorded = 1610;
    /// <summary>A stored quota limit was requested, approved, rejected, lowered, or a request was refused (permission, validation, same person).</summary>
    public const short QuotaLimitChanged = 1611;
    /// <summary>A download refused by the malware policy (<c>attachment_quarantined</c>, <c>scan_unavailable</c>); V-55. The detail carries the code only (no file name, no content).</summary>
    public const short DownloadRefused = 1612;
    /// <summary>A NON-sensitive download served explicitly as NOT scanned (owner decision option A, D-627); V-55. Sensitive downloads stay under 1602.</summary>
    public const short UnscannedDownloaded = 1613;
}

/// <summary>Where attachments live on the server and how large they may be (section <c>Hasm:Attachments</c>).</summary>
public sealed class AttachmentOptions
{
    public const string SectionName = "Hasm:Attachments";
    /// <summary>Absolute directory outside any web root (disk, SMB or NFS mount); a sub-directory per company is created owner-only. Required.</summary>
    public string? StorageDirectory { get; init; }
    public long MaxFileBytes { get; init; } = 25L * 1024 * 1024;
    /// <summary>The configurable ceiling of <see cref="MaxFileBytes"/>: a file is held in memory several times per request, so the hard cap is deliberately low (a larger configured value falls back to the default).</summary>
    public const long HardMaxFileBytes = 100L * 1024 * 1024;
    /// <summary>Uploads served at the same time by this process; further uploads are refused with 503 (<c>upload_busy</c>) instead of queueing memory. Bounds worst-case upload memory to about this many files.</summary>
    public int MaxConcurrentUploads { get; init; } = 4;
    /// <summary>Uploads one user may have in flight at once (so one user cannot take every slot).</summary>
    public int MaxConcurrentUploadsPerUser { get; init; } = 2;
    /// <summary>Overall deadline of one upload request in seconds (a slow or stalled sender frees its slot); the route also demands a minimum data rate.</summary>
    public int UploadTimeoutSeconds { get; init; } = 120;
    /// <summary>Per-company quota (D-223, D-412): the default in bytes, optional per-company overrides, and the usage levels in percent.</summary>
    public long QuotaDefaultBytes { get; init; } = 10L * 1024 * 1024 * 1024;
    public IReadOnlyDictionary<Guid, long> QuotaCompanies { get; init; } = new Dictionary<Guid, long>();
    public int QuotaWarnPercent { get; init; } = 80;
    public int QuotaCriticalPercent { get; init; } = 95;
    public AttachmentScannerOptions Scanner { get; init; } = new();
    /// <summary>Retention of quarantined content (owner decision Q4): null (the default) = retain until an explicit, authorized disposal; a configured number of days only marks files as ELIGIBLE for disposal in the usage view. Nothing is ever purged automatically and no legal period is assumed.</summary>
    public int? QuarantineRetentionDays { get; init; }
    public long QuotaFor(Guid companyId) => QuotaCompanies.TryGetValue(companyId, out var q) ? q : QuotaDefaultBytes;

    public static AttachmentOptions FromConfiguration(IConfiguration configuration)
    {
        string? Get(string key) => string.IsNullOrWhiteSpace(configuration[$"{SectionName}:{key}"]) ? null : configuration[$"{SectionName}:{key}"]!.Trim();
        var defaults = new AttachmentOptions();
        // a configured size above the hard cap is clamped to the cap; an unusable value (zero, negative, not a number) falls back to the default
        var max = long.TryParse(Get("MaxFileBytes"), out var m) && m > 0 ? Math.Min(m, HardMaxFileBytes) : defaults.MaxFileBytes;
        var concurrent = int.TryParse(Get("MaxConcurrentUploads"), out var c) && c is >= 1 and <= 32 ? c : defaults.MaxConcurrentUploads;
        var perUser = int.TryParse(Get("MaxConcurrentUploadsPerUser"), out var u) && u >= 1 ? Math.Min(u, concurrent) : Math.Min(defaults.MaxConcurrentUploadsPerUser, concurrent);
        var timeout = int.TryParse(Get("UploadTimeoutSeconds"), out var t) && t is >= 10 and <= 900 ? t : defaults.UploadTimeoutSeconds;
        // quota and scanner settings: a value that is PRESENT but unreadable stops the application with a clear message (a typo must never silently
        // enlarge a quota or switch scanning off); only an ABSENT value takes its default
        string Bad(string key) => $"{SectionName}:{key} is present but not usable; fix or remove it (the application does not start with an unreadable quota or scanner setting).";
        // PRESENT means the key exists, even with an empty or whitespace-only value (an empty environment variable or an empty JSON string is a typo, not "unset"): such a value is INVALID. Only an ABSENT key takes its default.
        string? Raw(string key) => configuration[$"{SectionName}:{key}"];
        long Long(string key, long fallback, long min, long maxV) { var v = Raw(key); if (v is null) return fallback; return long.TryParse(v.Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) && n >= min && n <= maxV ? n : throw new InvalidOperationException(Bad(key)); }
        // an enum setting accepts only its NAMES (case-insensitive): never a number or a comma-separated combination, which Enum.TryParse would accept
        T Named<T>(string key, T fallback) where T : struct, Enum { var v = Raw(key); if (v is null) return fallback; var name = Enum.GetNames<T>().FirstOrDefault(x => x.Equals(v.Trim(), StringComparison.OrdinalIgnoreCase)); return name is not null ? Enum.Parse<T>(name) : throw new InvalidOperationException($"{SectionName}:{key} must be one of: {string.Join(", ", Enum.GetNames<T>())}."); }
        var quotaDefault = Long("Quota:DefaultBytes", defaults.QuotaDefaultBytes, 1, long.MaxValue / 2);
        var overrides = new Dictionary<Guid, long>();
        foreach (var child in configuration.GetSection($"{SectionName}:Quota:Companies").GetChildren())
        {
            if (!Guid.TryParse(child.Key, out var cid) || !long.TryParse(child.Value?.Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var cq) || cq <= 0)
                throw new InvalidOperationException($"{SectionName}:Quota:Companies:{child.Key} must be a company id with a positive byte count.");
            overrides[cid] = cq;
        }
        var warn = (int)Long("Quota:WarnPercent", defaults.QuotaWarnPercent, 1, 99);
        var critical = (int)Long("Quota:CriticalPercent", Math.Max(defaults.QuotaCriticalPercent, warn + 1), 2, 100);
        if (critical <= warn) throw new InvalidOperationException($"{SectionName}:Quota:CriticalPercent must be above Quota:WarnPercent.");
        int? retention = Raw("Quarantine:RetentionDays") is null ? null : (int)Long("Quarantine:RetentionDays", 0, 1, 36500);
        var mode = Named("Scanner:Mode", ScannerMode.Off);
        var policy = Named("Scanner:OnUnavailable", ScannerUnavailablePolicy.Reject);
        var allowRemote = Raw("Scanner:AllowRemoteHost") is { } ar ? (bool.TryParse(ar.Trim(), out var arb) ? arb : throw new InvalidOperationException(Bad("Scanner:AllowRemoteHost"))) : false;
        var host = Raw("Scanner:Host") is { } hv ? (string.IsNullOrWhiteSpace(hv) ? throw new InvalidOperationException(Bad("Scanner:Host")) : hv.Trim()) : "127.0.0.1";
        var loopback = host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || (System.Net.IPAddress.TryParse(host, out var ip) && System.Net.IPAddress.IsLoopback(ip));
        if (!loopback && !allowRemote) throw new InvalidOperationException($"{SectionName}:Scanner:Host '{host}' is not a loopback address: files, sensitive ones in plaintext, would travel unencrypted over the network. Use a local scanner, or set {SectionName}:Scanner:AllowRemoteHost=true to accept that risk explicitly.");
        var scanner = new AttachmentScannerOptions
        {
            Mode = mode, OnUnavailable = policy, Host = host, AllowRemoteHost = allowRemote,
            Port = (int)Long("Scanner:Port", 3310, 1, 65535),
            TimeoutSeconds = (int)Long("Scanner:TimeoutSeconds", 30, 5, 300),
        };
        return new AttachmentOptions { StorageDirectory = Get("StorageDirectory"), MaxFileBytes = max, MaxConcurrentUploads = concurrent, MaxConcurrentUploadsPerUser = perUser, UploadTimeoutSeconds = timeout,
            QuotaDefaultBytes = quotaDefault, QuotaCompanies = overrides, QuotaWarnPercent = warn, QuotaCriticalPercent = critical, Scanner = scanner, QuarantineRetentionDays = retention };
    }
}

/// <summary>
/// Files on the server filesystem (company-isolated owner-only directories, never inside a web root, never served directly). File names are generated identifiers (<c>&lt;32 hex&gt;.att</c>),
/// validated on every call, so a path can never escape its company directory. Writes go to a temporary name created exclusively and are moved into place atomically.
/// </summary>
public sealed partial class AttachmentFileStore(AttachmentOptions options, EncryptionOptions encryption)
{
    [GeneratedRegex("^[0-9a-f]{32}\\.att$", RegexOptions.CultureInvariant)] private static partial Regex NamePattern();

    private string Directory(Guid companyId)
    {
        if (options.StorageDirectory is not { } root || !Path.IsPathFullyQualified(root))
            throw new EncryptionUnavailableException("attachment_storage_not_configured", $"{AttachmentOptions.SectionName}:StorageDirectory (an absolute path) is required.");
        var dir = Path.Combine(root, companyId.ToString("N"));
        AuditFilePermissions.CreateOwnerOnlyDirectory(root);
        RefuseLink(root);   // BEFORE anything is created below it, so nothing is written through a link
        AuditFilePermissions.CreateOwnerOnlyDirectory(dir);
        RefuseLink(dir);
        if (!encryption.AllowInsecureFilePermissions) AuditFilePermissions.EnsureNotWritableByOthers(dir);
        return dir;
    }

    /// <summary>Security audit 5.2 SA-12: the storage root and the company folder must be real directories; a symbolic link or junction there could redirect writes outside the storage (same rule as the backup code).</summary>
    internal static void RefuseLink(string path)
    {
        var info = new DirectoryInfo(path);
        if (info.LinkTarget is not null || (info.Exists && info.Attributes.HasFlag(FileAttributes.ReparsePoint)))
            throw new EncryptionUnavailableException("attachment_storage_link_refused", "The attachment storage folder must not be a symbolic link or junction.");
    }

    private string PathOf(Guid companyId, string name)
    {
        if (!NamePattern().IsMatch(name)) throw new ArgumentException("Invalid stored file name.", nameof(name));
        return Path.Combine(Directory(companyId), name);
    }

    public static string NewName() => Guid.NewGuid().ToString("N") + ".att";

    public void Create(Guid companyId, string name, byte[] bytes) => Write(companyId, name, bytes, overwrite: false);
    public void Replace(Guid companyId, string name, byte[] bytes) => Write(companyId, name, bytes, overwrite: true);

    private void Write(Guid companyId, string name, byte[] bytes, bool overwrite)
    {
        var path = PathOf(companyId, name);
        var temp = path + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            AuditFilePermissions.CreateOwnerOnlyFile(temp, bytes);
            File.Move(temp, path, overwrite);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    public byte[]? Read(Guid companyId, string name) { var p = PathOf(companyId, name); return File.Exists(p) ? File.ReadAllBytes(p) : null; }
    /// <summary>
    /// The stored bytes for the READ-ONLY key-usage scan (D-180, D-181), or null when the file does not exist. Unlike every other member it never creates a directory and changes no permission
    /// (review L2 of PR 182). A company folder that does not exist is NOT "no file": the storage may be unmounted or misconfigured, so it throws and the scan counts the item as unknown.
    /// </summary>
    public byte[]? ReadWithoutCreating(Guid companyId, string name)
    {
        if (!NamePattern().IsMatch(name)) throw new ArgumentException("Invalid stored file name.", nameof(name));
        if (options.StorageDirectory is not { } root || !Path.IsPathFullyQualified(root))
            throw new EncryptionUnavailableException("attachment_storage_not_configured", $"{AttachmentOptions.SectionName}:StorageDirectory (an absolute path) is required.");
        var dir = Path.Combine(root, companyId.ToString("N"));
        if (!System.IO.Directory.Exists(dir)) throw new DirectoryNotFoundException("The company storage folder does not exist.");
        RefuseLink(root); RefuseLink(dir);
        var path = Path.Combine(dir, name);
        return File.Exists(path) ? File.ReadAllBytes(path) : null;
    }

    public bool Exists(Guid companyId, string name) => File.Exists(PathOf(companyId, name));
    public bool Delete(Guid companyId, string name) { var p = PathOf(companyId, name); if (!File.Exists(p)) return false; File.Delete(p); return true; }

    [GeneratedRegex("^[0-9a-f]{32}\\.att\\.tmp-[0-9a-f]{32}$", RegexOptions.CultureInvariant)] private static partial Regex TempNamePattern();

    /// <summary>Removes stale temporary write files (<c>&lt;name&gt;.att.tmp-&lt;guid&gt;</c>) last written before <paramref name="cutoffUtc"/>: a crash between creating the temporary file and moving it leaves one. Returns the number removed.</summary>
    public int SweepTemporaryFiles(Guid companyId, DateTime cutoffUtc)
    {
        var removed = 0;
        foreach (var f in new DirectoryInfo(Directory(companyId)).EnumerateFiles("*.att.tmp-*").Where(f => TempNamePattern().IsMatch(f.Name) && f.LastWriteTimeUtc <= cutoffUtc))
        {
            try { f.Delete(); removed++; }
            catch (IOException) { }                      // in use right now (a live write): left for the next sweep
            catch (UnauthorizedAccessException) { }
        }
        return removed;
    }

    /// <summary>The stored files of a company with their last write time (UTC), for the orphan sweep. Only well-formed names are listed.</summary>
    public IReadOnlyList<(string Name, DateTime LastWriteUtc)> List(Guid companyId) =>
        [.. new DirectoryInfo(Directory(companyId)).EnumerateFiles("*.att").Where(f => NamePattern().IsMatch(f.Name)).Select(f => (f.Name, f.LastWriteTimeUtc))];
}

/// <summary>The record kinds an attachment may belong to. A new kind is registered here when its module exists; the polymorphic reference is validated by the service (the only writer).</summary>
public static class AttachmentSubjects
{
    public static readonly IReadOnlyDictionary<string, (string Table, string IdColumn)> Kinds = new Dictionary<string, (string, string)>
    {
        ["local_party"] = (CompanySchema.LocalParty.Table, CompanySchema.LocalParty.Id),
        ["inventory_item"] = (CompanySchema.Item.Table, CompanySchema.Item.Id),
    };
}

public sealed record AttachmentView(Guid Id, string SubjectKind, Guid SubjectId, string FileName, string ContentType, long SizeBytes, string Sha256, bool IsSensitive, bool IsRemoved, string? RemovalReason, long Revision, DateTimeOffset CreatedAtUtc);
/// <summary>
/// <see cref="Unscanned"/>: the bytes were served WITHOUT any malware scan (scanning switched off, owner decision option A); never presented as clean. <see cref="Released"/>: served under an administrator's approved
/// release (scan state 6, after an unavailable result and a successful re-scan), not as an ordinary clean result. Neither: positive clean scan evidence (state 2).
/// </summary>
public sealed record AttachmentContent(AttachmentView Attachment, byte[] Bytes, bool Unscanned = false, bool Released = false)
{
    /// <summary>The value of the download header <c>X-Hasm-Malware-Scan</c>: <c>not-scanned</c>, <c>released</c> (review L-4: an approved release is not reported as an ordinary pass) or <c>scanned</c>.</summary>
    public string ScanMarker => Unscanned ? "not-scanned" : Released ? "released" : "scanned";
}
public sealed record AttachmentCapabilities(bool View, bool Upload, bool Delete, bool SensitiveView, bool SensitiveUpload);
/// <summary><see cref="RetainedUnderOtherKeys"/>: sensitive attachments that were REMOVED (their bytes are retained, and a removed row never changes again) whose envelope is still under a master key other than the active one. Such a key must NOT be retired: the retained files could never be decrypted again.</summary>
public sealed record RewrapOutcome(int Rewrapped, int Skipped, int Failed, int RetainedUnderOtherKeys = 0)
{
    /// <summary>True only when nothing is left under a non-active key: every active file was rewrapped (or already current), none failed and no retained removed file needs another key.</summary>
    public bool OldKeysMayBeRetired => Failed == 0 && RetainedUnderOtherKeys == 0;
}

/// <summary>
/// The result of verifying a company's attachment set against its stored files (the proof after a restore or before a backup is relied on). Lists carry attachment ids only (never names or paths).
/// <see cref="KeyIdsInUse"/> are the master keys that the sensitive files need: they must be in the key backup. A file is OK only when it exists, is readable with an available key and its plaintext hash matches.
/// </summary>
public sealed record AttachmentVerification(int Checked, int Ok, int TotalSensitive, long TotalBytes, IReadOnlyList<Guid> Missing, IReadOnlyList<Guid> HashMismatch, IReadOnlyList<Guid> KeyUnavailable,
    IReadOnlyList<Guid> Unreadable, int OrphanFiles, IReadOnlyList<string> KeyIdsInUse)
{
    public bool IsClean => Missing.Count == 0 && HashMismatch.Count == 0 && KeyUnavailable.Count == 0 && Unreadable.Count == 0;
}

/// <summary>
/// The audited company-side store of attachments (Phase 3.12, SRS 14.3/14.4/17.1/17.2). <b>No authorization here by design:</b> <see cref="AttachmentManagementService"/> wraps it. Metadata in the company
/// database, bytes on the server filesystem; a normal file is stored as is, a SENSITIVE file is envelope-encrypted (AES-256-GCM, a fresh data key wrapped under the versioned master key, the context binds it
/// to its company and attachment so it cannot be swapped). The SHA-256 of the plaintext is stored and verified on EVERY read (a mismatch is an integrity failure, audited, and nothing is returned).
/// A removal keeps the metadata row and the stored bytes (retention policy is an owner decision): the file is simply no longer readable through the application.
/// </summary>
public sealed partial class AttachmentService(CompanyDatabaseResolver resolver, CompanyAuditedTransactions transactions, AttachmentFileStore store, EnvelopeEncryptor encryptor, AttachmentOptions options, TimeProvider clock, IMalwareScanner? scanner = null, Microsoft.Extensions.Logging.ILogger<AttachmentService>? logger = null)
{
    private readonly RefusalAuditBound refusalAudit = new(clock, logger);
    private sealed class Abort(ConfigStatus status, string code, IReadOnlyList<FieldError>? fields = null, long? currentRevision = null) : Exception(code)
    {
        public ConfigResult<T> To<T>() => status == ConfigStatus.Invalid && fields is not null ? ConfigResult<T>.Invalid(fields) : ConfigResult<T>.Fail(status, code, currentRevision);
    }
    private static Abort Invalid(string field, string code) => new(ConfigStatus.Invalid, code, [new FieldError(field, code)]);
    private DateTime Now => clock.GetUtcNow().UtcDateTime;
    internal static string Context(Guid companyId, Guid id) => $"hasm-attachment:{companyId:N}:{id:N}";

    /// <summary>Declared type -> allowed, with the signature the content must start with (null = text, validated as UTF-8 without NUL bytes).</summary>
    private static readonly IReadOnlyDictionary<string, byte[]?[]> Types = new Dictionary<string, byte[]?[]>
    {
        ["application/pdf"] = [Encoding.ASCII.GetBytes("%PDF-")],
        ["image/png"] = [[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]],
        ["image/jpeg"] = [[0xFF, 0xD8, 0xFF]],
        ["text/plain"] = [null],
        ["text/csv"] = [null],
        ["application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"] = [[0x50, 0x4B, 0x03, 0x04]],
        ["application/vnd.openxmlformats-officedocument.wordprocessingml.document"] = [[0x50, 0x4B, 0x03, 0x04]],
    };
    public static IReadOnlyCollection<string> AllowedContentTypes => [.. Types.Keys];

    [GeneratedRegex("[\"<>|:*?\\\\/]")] private static partial Regex Unsafe();

    /// <summary>
    /// The display name, only ever a label (never a path): any directory part removed; control characters replaced; format characters (bidirectional overrides such as RLO, zero-width and joiners),
    /// line and paragraph separators, private-use, unassigned and lone surrogate characters removed; path-significant characters replaced; trimmed; at most 200 UTF-16 units without splitting a
    /// surrogate pair. Null when nothing usable remains.
    /// </summary>
    public static string? SanitizeFileName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        var n = name.Replace('\\', '/'); n = n[(n.LastIndexOf('/') + 1)..];
        var sb = new StringBuilder(n.Length);
        foreach (var rune in n.EnumerateRunes())
        {
            var cat = Rune.GetUnicodeCategory(rune);
            if (rune == Rune.ReplacementChar || cat is System.Globalization.UnicodeCategory.Format or System.Globalization.UnicodeCategory.LineSeparator or System.Globalization.UnicodeCategory.ParagraphSeparator
                or System.Globalization.UnicodeCategory.PrivateUse or System.Globalization.UnicodeCategory.OtherNotAssigned or System.Globalization.UnicodeCategory.Surrogate) continue;
            if (cat == System.Globalization.UnicodeCategory.Control) sb.Append('_'); else sb.Append(rune.ToString());
        }
        n = Unsafe().Replace(sb.ToString(), "_").Trim().Trim('.');
        if (n.Length == 0) return null;
        if (n.Length > 200) n = char.IsHighSurrogate(n[199]) ? n[..199] : n[..200];
        return n.Trim();
    }

    /// <summary>The declared type without parameters (a charset is accepted and dropped); Windows labels a .csv as application/vnd.ms-excel, which is read as text/csv for that extension only.</summary>
    private static string? NormalizeType(string? declared, string? fileName)
    {
        var t = declared?.Split(';')[0].Trim().ToLowerInvariant();
        if (t == "application/vnd.ms-excel" && fileName is not null && fileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)) return "text/csv";
        return t;
    }

    private static bool LooksLike(string contentType, byte[] bytes)
    {
        foreach (var sig in Types[contentType])
        {
            if (sig is null)
            {
                if (Array.IndexOf(bytes, (byte)0) >= 0) return false;
                try { new UTF8Encoding(false, true).GetString(bytes); return true; } catch (DecoderFallbackException) { return false; }
            }
            if (bytes.Length >= sig.Length && bytes.AsSpan(0, sig.Length).SequenceEqual(sig)) return true;
        }
        return false;
    }

    private static AttachmentView Map(NpgsqlDataReader r) => new(r.GetGuid(0), r.GetString(1), r.GetGuid(2), r.GetString(3), r.GetString(4), r.GetInt64(5), r.GetString(6), r.GetInt16(7) == 2, r.GetInt16(8) == 2,
        r.IsDBNull(9) ? null : r.GetString(9), r.GetInt64(10), r.GetFieldValue<DateTimeOffset>(11));
    private const string Cols = $"{AT.Id}, {AT.SubjectKind}, {AT.SubjectId}, {AT.FileName}, {AT.ContentType}, {AT.SizeBytes}, {AT.Sha256}, {AT.Sensitivity}, {AT.State}, {AT.RemovalReason}, {AT.Revision}, {AT.CreatedAtUtc}";

    private static async Task<List<(AttachmentView View, string StorageName, string? KeyId)>> Load(NpgsqlConnection conn, NpgsqlTransaction? tx, string where, Action<NpgsqlCommand> bind, bool forUpdate, CancellationToken ct)
    {
        var rows = new List<(AttachmentView, string, string?)>();
        await using var q = new NpgsqlCommand($"SELECT {Cols}, {AT.StorageName}, {AT.KeyId} FROM {AT.Table} WHERE {where} ORDER BY {AT.CreatedAtUtc}, {AT.Id}{(forUpdate ? " FOR UPDATE" : "")}", conn, tx);
        bind(q);
        await using var r = await q.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) rows.Add((Map(r), r.GetString(12), r.IsDBNull(13) ? null : r.GetString(13)));
        return rows;
    }

    public async Task<IReadOnlyList<AttachmentView>> ListAsync(Guid companyId, string subjectKind, Guid subjectId, bool includeSensitive, bool includeRemoved, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        var rows = await Load(conn, null, $"{AT.SubjectKind} = @k AND {AT.SubjectId} = @s", c => { c.Parameters.AddWithValue("k", subjectKind); c.Parameters.AddWithValue("s", subjectId); }, false, ct);
        return [.. rows.Select(x => x.View).Where(v => (includeSensitive || !v.IsSensitive) && (includeRemoved || !v.IsRemoved))];
    }

    public async Task<AttachmentView?> GetAsync(Guid companyId, Guid id, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        return (await Load(conn, null, $"{AT.Id} = @id", c => c.Parameters.AddWithValue("id", id), false, ct)).Select(x => x.View).SingleOrDefault();
    }

    public async Task<ConfigResult<AttachmentView>> UploadAsync(Guid actor, Guid companyId, string? subjectKind, Guid? subjectId, string? fileName, string? contentType, byte[]? content, bool sensitive, CancellationToken ct = default)
    {
        var errors = new List<FieldError>();
        if (subjectKind is null || !AttachmentSubjects.Kinds.ContainsKey(subjectKind)) errors.Add(new FieldError("subjectKind", "subject_kind_invalid"));
        if (subjectId is null) errors.Add(new FieldError("subjectId", "required"));
        var name = SanitizeFileName(fileName);
        if (name is null) errors.Add(new FieldError("fileName", "file_name_invalid"));
        var type = NormalizeType(contentType, name);
        if (type is null || !Types.ContainsKey(type)) errors.Add(new FieldError("contentType", "content_type_not_allowed"));
        if (content is null || content.Length == 0) errors.Add(new FieldError("file", "file_empty"));
        else if (content.LongLength > options.MaxFileBytes) errors.Add(new FieldError("file", "file_too_large"));
        else if (type is not null && Types.ContainsKey(type) && !LooksLike(type, content)) errors.Add(new FieldError("file", "content_type_mismatch"));
        if (errors.Count > 0) return ConfigResult<AttachmentView>.Invalid(errors);

        var id = Guid.NewGuid();
        var storageName = AttachmentFileStore.NewName();
        var hash = Convert.ToHexStringLower(SHA256.HashData(content!));
        var (table, idCol) = AttachmentSubjects.Kinds[subjectKind!];
        // cheap, non-locking check first: nothing is encrypted or written for a record that does not exist
        await using (var conn = await resolver.OpenAsync(companyId, ct))
        await using (var pre = new NpgsqlCommand($"SELECT 1 FROM {table} WHERE {idCol} = @s", conn))
        {
            pre.Parameters.AddWithValue("s", subjectId!.Value);
            if (await pre.ExecuteScalarAsync(ct) is null) return ConfigResult<AttachmentView>.Invalid([new FieldError("subjectId", "subject_not_found")]);
        }
        // quota (cheap pre-check, repeated under a lock in the transaction) and malware scan, both BEFORE anything is stored
        if (await UsageBytesAsync(companyId, ct) + content!.Length > (await EffectiveQuotaAsync(companyId, ct)).Bytes) return await QuotaRefusedAsync(actor, companyId, ct);
        if (await IsKnownInfectedAsync(companyId, hash, ct)) return await KnownInfectedRefusedAsync(actor, companyId, id, subjectKind!, content!.Length, hash, sensitive, ct);
        var scanTag = await ScanAsync(actor, companyId, id, subjectKind!, content!, hash, sensitive, ct);
        if (scanTag.Refusal is { } refusal) return refusal;
        // the file is encrypted and written BEFORE the transaction, so no row lock is held during file I/O; a failed or ambiguous commit removes it only when no row exists (an orphan left by a crash is removed by the sweep)
        string? keyId = null; byte[] stored = content!;
        try { if (sensitive) { stored = encryptor.Encrypt(content!, Context(companyId, id)); keyId = EnvelopeEncryptor.KeyIdOf(stored); } store.Create(companyId, storageName, stored); }
        catch (EncryptionUnavailableException ex) { return ConfigResult<AttachmentView>.Fail(ConfigStatus.Conflict, ex.Code); }
        try
        {
            var r = await Mutate<bool>(companyId, async work =>
            {
                await using (var sq = new NpgsqlCommand($"SELECT 1 FROM {table} WHERE {idCol} = @s FOR SHARE", work.Connection, work.Transaction))
                {
                    sq.Parameters.AddWithValue("s", subjectId!.Value);
                    if (await sq.ExecuteScalarAsync(ct) is null) throw Invalid("subjectId", "subject_not_found");
                }
                await EnforceQuotaAsync(work, companyId, content!.LongLength, ct);
                var now = Now;
                await using (var ins = new NpgsqlCommand($"INSERT INTO {AT.Table} ({AT.Id}, {AT.SubjectKind}, {AT.SubjectId}, {AT.FileName}, {AT.ContentType}, {AT.SizeBytes}, {AT.Sha256}, {AT.Sensitivity}, {AT.StorageName}, {AT.KeyId}, {AT.State}, {AT.Revision}, {AT.CreatedBy}, {AT.CreatedAtUtc}, {AT.UpdatedAtUtc}) " +
                    "VALUES (@id, @k, @s, @n, @t, @z, @h, @v, @sn, @key, 1, 1, @by, @now, @now)", work.Connection, work.Transaction))
                {
                    ins.Parameters.AddWithValue("id", id); ins.Parameters.AddWithValue("k", subjectKind!); ins.Parameters.AddWithValue("s", subjectId!.Value); ins.Parameters.AddWithValue("n", name!); ins.Parameters.AddWithValue("t", type!);
                    ins.Parameters.AddWithValue("z", (long)content!.Length); ins.Parameters.AddWithValue("h", hash); ins.Parameters.AddWithValue("v", (short)(sensitive ? 2 : 1)); ins.Parameters.AddWithValue("sn", storageName);
                    ins.Parameters.AddWithValue("key", (object?)keyId ?? DBNull.Value); ins.Parameters.AddWithValue("by", actor); ins.Parameters.AddWithValue("now", now);
                    await ins.ExecuteNonQueryAsync(ct);
                }
                // V-54: a file scanned CLEAN at upload leaves the same evidence as a download-time scan: a clean (state 2) scan row in the same transaction as the attachment (the scan trigger writes its event), so a later
                // scanner outage never refuses its download. Scanner off ("off") writes no row (option A: nothing is labelled clean).
                if (scanTag.Tag == "clean")
                    await ExecAsync(work, $"INSERT INTO {SC.Table} ({SC.AttachmentId}, {SC.State}, {SC.ScannerName}, {SC.ScannedAtUtc}, {SC.CreatedBy}, {SC.CreatedAtUtc}, {SC.UpdatedBy}, {SC.UpdatedAtUtc}) VALUES (@id, 2, @n, @t, @u, @t, @u, @t)",
                        p => { p.AddWithValue("n", ScannerLabel); p.AddWithValue("t", now); p.AddWithValue("u", actor); p.AddWithValue("id", id); }, ct);
                // the plaintext digest of a SENSITIVE file is not copied into the audit trail (for a low-entropy document it would be a confirmation oracle)
                await work.AppendAuditAsync(new AuditEventData(AttachmentAuditEvents.Uploaded, ActorUserId: actor, SubjectId: id, Detail: UploadAuditDetail(subjectKind!, subjectId!.Value, content.Length, sensitive ? "withheld" : hash[..16], sensitive, scanTag.Tag)), ct);
                await AppendQuotaLevelAsync(work, companyId, content.LongLength, ct);
                return true;
            }, ct);
            if (!r.IsOk)
            {
                await CleanupIfNoRow(companyId, id, storageName);
                if (r.Status == ConfigStatus.Conflict && r.Code == "quota_exceeded") return await QuotaRefusedAsync(actor, companyId, ct);   // a race lost inside the transaction is audited like the pre-check refusal
                return ConfigResult<AttachmentView>.Fail(r.Status, r.Code!) with { Fields = r.Fields };
            }
        }
        catch { await CleanupIfNoRow(companyId, id, storageName); throw; }
        return ConfigResult<AttachmentView>.Ok((await GetAsync(companyId, id, ct))!);
    }

    private async Task CleanupIfNoRow(Guid companyId, Guid id, string storageName)
    {
        try
        {
            await using var conn = await resolver.OpenAsync(companyId, CancellationToken.None);
            await using var q = new NpgsqlCommand($"SELECT count(*) FROM {AT.Table} WHERE {AT.Id} = @id", conn);
            q.Parameters.AddWithValue("id", id);
            if ((long)(await q.ExecuteScalarAsync())! == 0) store.Delete(companyId, storageName);           // an ambiguous commit that DID commit keeps its file
        }
        catch (Exception ex) when (ex is NpgsqlException or IOException or InvalidOperationException) { /* the orphan sweep removes it later */ }
    }

    /// <summary>
    /// Removes stored files that no row names and that are older than <paramref name="minAge"/> (a crash between writing a file and committing its row leaves one; the age keeps a file that is being uploaded right now).
    /// Returns the number removed; audited. Rows and their files are never touched.
    /// </summary>
    public static readonly TimeSpan MinSweepAge = TimeSpan.FromMinutes(5);

    public async Task<int> SweepOrphansAsync(Guid actor, Guid companyId, TimeSpan minAge, CancellationToken ct = default)
    {
        HashSet<string> known;
        await using (var conn = await resolver.OpenAsync(companyId, ct))
        await using (var q = new NpgsqlCommand($"SELECT {AT.StorageName} FROM {AT.Table}", conn))
        {
            known = [];
            await using var rd = await q.ExecuteReaderAsync(ct);
            while (await rd.ReadAsync(ct)) known.Add(rd.GetString(0));
        }
        if (minAge < MinSweepAge) minAge = MinSweepAge;                  // never a zero or negative age: a file being uploaded right now must survive
        var cutoff = DateTime.UtcNow - minAge;
        var removed = store.SweepTemporaryFiles(companyId, cutoff);      // stale *.att.tmp-* leftovers of a crashed write (never a live one: the age keeps it)
        foreach (var (name, written) in store.List(companyId))
        {
            if (known.Contains(name) || written > cutoff) continue;
            // re-check right before deleting: a row may have been committed since the listing
            await using var conn = await resolver.OpenAsync(companyId, ct);
            await using var q = new NpgsqlCommand($"SELECT count(*) FROM {AT.Table} WHERE {AT.StorageName} = @n", conn);
            q.Parameters.AddWithValue("n", name);
            if ((long)(await q.ExecuteScalarAsync(ct))! == 0 && store.Delete(companyId, name)) removed++;
        }
        if (removed > 0) await transactions.ExecuteAsync(companyId, async work => { await work.AppendAuditAsync(new AuditEventData(AttachmentAuditEvents.OrphansSwept, ActorUserId: actor, Detail: $"orphan attachment files removed count={removed}"), ct); return true; }, ct);
        return removed;
    }

    /// <summary>Reads the file. The hash of the plaintext is verified; a mismatch or a missing file is an integrity failure (audited) and nothing is returned. A sensitive download is audited.</summary>
    public async Task<ConfigResult<AttachmentContent>> OpenAsync(Guid actor, Guid companyId, Guid id, bool allowSensitive, CancellationToken ct = default)
    {
        (AttachmentView View, string StorageName, string? KeyId) row;
        await using (var conn = await resolver.OpenAsync(companyId, ct))
            row = (await Load(conn, null, $"{AT.Id} = @id", c => c.Parameters.AddWithValue("id", id), false, ct)).SingleOrDefault();
        if (row.View is null || row.View.IsRemoved) return ConfigResult<AttachmentContent>.Fail(ConfigStatus.NotFound, "attachment_not_found");
        if (row.View.IsSensitive && !allowSensitive) return ConfigResult<AttachmentContent>.Fail(ConfigStatus.Forbidden, "forbidden");
        // Phase 3.12 remainder: an attachment enrolled for scanning that is not clean or released (pending, infected, scan unavailable, release requested) is never served, scanner on or off; a row without scan evidence is
        // decided after the read (owner decision Q3=B for legacy files, owner decision option A for files stored under the scan policy while scanning is switched off, see DownloadGateAsync)
        // a PENDING row (never scanned, for example re-enrolled after a restore) is scanned below when scanning is enabled; every other blocked state is final here
        if (await IsBlockedAsync(companyId, id, ct) && !(options.Scanner.Enabled && await ScanStateAsync(companyId, id, ct) == 1)) return await RefuseDownloadAsync(actor, companyId, row.View, ConfigResult<AttachmentContent>.Fail(ConfigStatus.Conflict, "attachment_quarantined"), ct);
        byte[] plain;
        try
        {
            byte[]? raw;
            try { raw = store.Read(companyId, row.StorageName); }
            catch (IOException) { return ConfigResult<AttachmentContent>.Fail(ConfigStatus.Conflict, "file_unavailable"); }       // transient (for example a concurrent re-wrap): not an integrity accusation
            if (raw is null) return await Failure(actor, companyId, row.View, "file_missing", ct);
            try { plain = row.View.IsSensitive ? encryptor.Decrypt(raw, Context(companyId, id)) : raw; }
            catch (EncryptionUnavailableException ex) when (ex.Code is not ("encryption_key_unavailable" or "encryption_key_invalid" or "encryption_not_configured")) { return await Failure(actor, companyId, row.View, "decryption_failed", ct); }   // tampered, swapped or truncated ciphertext
            catch (EncryptionUnavailableException ex) { return ConfigResult<AttachmentContent>.Fail(ConfigStatus.Conflict, ex.Code); }
            catch (CryptographicException) { return await Failure(actor, companyId, row.View, "decryption_failed", ct); }
        }
        catch (EncryptionUnavailableException ex) { return ConfigResult<AttachmentContent>.Fail(ConfigStatus.Conflict, ex.Code); }
        if (!string.Equals(Convert.ToHexStringLower(SHA256.HashData(plain)), row.View.Sha256, StringComparison.Ordinal)) return await Failure(actor, companyId, row.View, "hash_mismatch", ct);
        // owner decision Q3: a row WITHOUT scan evidence (legacy, or re-enrolled after a restore) is scanned now when scanning is enabled and is served only after a successful result; with scanning switched OFF only a file
        // stored under the scan policy (owner decision option A, 2026-12-13) is served, explicitly as NOT scanned
        var gate = await DownloadGateAsync(actor, companyId, row.View, plain, ct);
        if (gate.Refusal is { } notScanned) return await RefuseDownloadAsync(actor, companyId, row.View, notScanned, ct);
        // second check AFTER the read (review L-3): a later scan can move a clean or released file to infected (2 -> 3, 6 -> 3), so the state is read again just before the bytes are handed out. A check-then-serve window of
        // milliseconds remains by nature (a result committed after this read); it cannot be closed without holding a row lock across the response, and the file is refused from the next request on
        // Q3=B: the decision to serve needs POSITIVE evidence (clean or released) at this instant, not merely "not blocked" (pending, infected, unavailable or release-requested are all refused). The only exception is option A:
        // an unscanned file admitted by the gate is served only while it STILL has no scan row (any row that appeared meanwhile, pending or infected, refuses it)
        var stateNow = await ScanStateAsync(companyId, id, ct);
        if (!(stateNow is 2 or 6 || (gate.Unscanned && stateNow is null))) return await RefuseDownloadAsync(actor, companyId, row.View, ConfigResult<AttachmentContent>.Fail(ConfigStatus.Conflict, "attachment_quarantined"), ct);
        if (row.View.IsSensitive)
            await transactions.ExecuteAsync(companyId, async work => { await work.AppendAuditAsync(new AuditEventData(AttachmentAuditEvents.SensitiveDownloaded, ActorUserId: actor, SubjectId: id, Detail: $"sensitive attachment downloaded kind={row.View.SubjectKind} record={row.View.SubjectId:N}"), ct); return true; }, ct);
        var unscannedServed = gate.Unscanned && stateNow is null;
        if (unscannedServed && !row.View.IsSensitive)       // V-55: a sensitive download is already audited above (1602)
            await transactions.ExecuteAsync(companyId, async work => { await work.AppendAuditAsync(new AuditEventData(AttachmentAuditEvents.UnscannedDownloaded, ActorUserId: actor, SubjectId: id, Detail: $"attachment downloaded not scanned kind={row.View.SubjectKind} record={row.View.SubjectId:N}"), ct); return true; }, ct);
        return ConfigResult<AttachmentContent>.Ok(new AttachmentContent(row.View, plain, Unscanned: unscannedServed, Released: stateNow == 6));
    }

    /// <summary>V-55: a download refused by the scan policy is a business audit event (code only). The refusal itself never depends on the audit write: a failing audit store still returns the refusal (fail closed for the file).</summary>
    private async Task<ConfigResult<AttachmentContent>> RefuseDownloadAsync(Guid actor, Guid companyId, AttachmentView view, ConfigResult<AttachmentContent> refusal, CancellationToken ct)
    {
        await refusalAudit.RecordAsync(companyId, actor, view.Id, () => transactions.ExecuteAsync(companyId, async work => { await work.AppendAuditAsync(new AuditEventData(AttachmentAuditEvents.DownloadRefused, ActorUserId: actor, SubjectId: view.Id, Detail: $"attachment download refused code={refusal.Code ?? "refused"} kind={view.SubjectKind} record={view.SubjectId:N}"), ct); return true; }, ct), ct);
        return refusal;
    }

    private async Task<bool> IsBlockedAsync(Guid companyId, Guid id, CancellationToken ct)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var q = new NpgsqlCommand($"SELECT {CompanySchema.AttachmentScan.FnIsBlocked}(@id)", conn);
        q.Parameters.AddWithValue("id", id);
        return (bool)(await q.ExecuteScalarAsync(ct))!;
    }

    private async Task<ConfigResult<AttachmentContent>> Failure(Guid actor, Guid companyId, AttachmentView v, string reason, CancellationToken ct)
    {
        await transactions.ExecuteAsync(companyId, async work => { await work.AppendAuditAsync(new AuditEventData(AttachmentAuditEvents.IntegrityFailure, ActorUserId: actor, SubjectId: v.Id, Detail: $"attachment integrity failure reason={reason} kind={v.SubjectKind} record={v.SubjectId:N}"), ct); return true; }, ct);
        return ConfigResult<AttachmentContent>.Fail(ConfigStatus.Conflict, "integrity_failure");
    }

    /// <summary>Removes an attachment from use (revision-fenced, a reason is required). The metadata row and the stored bytes are kept; the file is no longer readable through the application.</summary>
    public async Task<ConfigResult<AttachmentView>> RemoveAsync(Guid actor, Guid companyId, Guid id, long? expectedRevision, string? reason, bool allowSensitive, CancellationToken ct = default)
    {
        if (expectedRevision is null) return ConfigResult<AttachmentView>.Fail(ConfigStatus.PreconditionRequired, "precondition_required");
        var why = reason?.Trim();
        if (string.IsNullOrEmpty(why)) return ConfigResult<AttachmentView>.Invalid([new FieldError("reason", "required")]);
        if (why.Length > 500) return ConfigResult<AttachmentView>.Invalid([new FieldError("reason", "too_long")]);
        var r = await Mutate<bool>(companyId, async work =>
        {
            var cur = (await Load(work.Connection, work.Transaction, $"{AT.Id} = @id", c => c.Parameters.AddWithValue("id", id), true, ct)).SingleOrDefault();
            if (cur.View is null) throw new Abort(ConfigStatus.NotFound, "attachment_not_found");
            if (cur.View.IsSensitive && !allowSensitive) throw new Abort(ConfigStatus.Forbidden, "forbidden");
            if (cur.View.IsRemoved) throw new Abort(ConfigStatus.Conflict, "already_removed");
            if (cur.View.Revision != expectedRevision) throw new Abort(ConfigStatus.PreconditionFailed, "revision_conflict", null, cur.View.Revision);
            await using (var upd = new NpgsqlCommand($"UPDATE {AT.Table} SET {AT.State} = 2, {AT.RemovedBy} = @by, {AT.RemovedAtUtc} = @now, {AT.RemovalReason} = @why, {AT.Revision} = {AT.Revision} + 1, {AT.UpdatedAtUtc} = @now WHERE {AT.Id} = @id", work.Connection, work.Transaction))
            {
                upd.Parameters.AddWithValue("id", id); upd.Parameters.AddWithValue("by", actor); upd.Parameters.AddWithValue("now", Now); upd.Parameters.AddWithValue("why", why);
                await upd.ExecuteNonQueryAsync(ct);
            }
            await work.AppendAuditAsync(new AuditEventData(AttachmentAuditEvents.Removed, ActorUserId: actor, SubjectId: id, Detail: $"attachment removed kind={cur.View.SubjectKind} record={cur.View.SubjectId:N} sensitive={cur.View.IsSensitive}"), ct);
            return true;
        }, ct);
        if (!r.IsOk) return ConfigResult<AttachmentView>.Fail(r.Status, r.Code!, r.CurrentRevision) with { Fields = r.Fields };
        return ConfigResult<AttachmentView>.Ok((await GetAsync(companyId, id, ct))!);
    }

    /// <summary>
    /// Key rotation: re-wraps the data key of every ACTIVE sensitive attachment whose envelope is not under the active master key (the file bytes are replaced atomically, the key id recorded and audited).
    /// The envelope itself names its key, so a crash between the file replacement and the database update leaves a readable file. Nothing is decrypted to disk and no plaintext is retained.
    /// Removed attachments keep their bytes and key id and are only COUNTED (<see cref="RewrapOutcome.RetainedUnderOtherKeys"/>, a point-in-time count taken after the loop), so a key they still need is never reported as retirable.
    /// </summary>
    public async Task<RewrapOutcome> RewrapAsync(Guid actor, Guid companyId, CancellationToken ct = default)
    {
        string active = encryptor.ActiveKeyId;
        List<(AttachmentView View, string StorageName, string? KeyId)> rows;
        await using (var conn = await resolver.OpenAsync(companyId, ct))
            rows = await Load(conn, null, $"{AT.Sensitivity} = 2 AND {AT.State} = 1", _ => { }, false, ct);
        int done = 0, skipped = 0, failed = 0;
        foreach (var row in rows)
        {
            try
            {
                var raw = store.Read(companyId, row.StorageName);
                if (raw is null) { failed++; await RewrapFailure(actor, companyId, row.View.Id, "file_missing"); continue; }
                if (EnvelopeEncryptor.KeyIdOf(raw) == active && row.KeyId == active) { skipped++; continue; }
                var rewrapped = encryptor.Rewrap(raw, Context(companyId, row.View.Id));
                store.Replace(companyId, row.StorageName, rewrapped);
                var r = await Mutate<bool>(companyId, async work =>
                {
                    await using var upd = new NpgsqlCommand($"UPDATE {AT.Table} SET {AT.KeyId} = @k, {AT.Revision} = {AT.Revision} + 1, {AT.UpdatedAtUtc} = @now WHERE {AT.Id} = @id AND {AT.State} = 1", work.Connection, work.Transaction);
                    upd.Parameters.AddWithValue("k", active); upd.Parameters.AddWithValue("now", Now); upd.Parameters.AddWithValue("id", row.View.Id);
                    if (await upd.ExecuteNonQueryAsync(ct) == 0) return false;
                    await work.AppendAuditAsync(new AuditEventData(AttachmentAuditEvents.Rewrapped, ActorUserId: actor, SubjectId: row.View.Id, Detail: $"attachment key rewrapped from={row.KeyId ?? "none"} to={active}"), ct);
                    return true;
                }, ct);
                if (r.IsOk && r.Value) done++; else { failed++; await RewrapFailure(actor, companyId, row.View.Id, r.IsOk ? "row_changed" : (r.Code ?? "failed")); }
            }
            catch (Exception ex) when (ex is CryptographicException or EncryptionUnavailableException or IOException) { failed++; await RewrapFailure(actor, companyId, row.View.Id, ex is EncryptionUnavailableException eu ? eu.Code : ex.GetType().Name); }
        }
        int retained;
        await using (var conn = await resolver.OpenAsync(companyId, ct))
            retained = (await Load(conn, null, $"{AT.Sensitivity} = 2 AND {AT.State} <> 1", _ => { }, false, ct)).Count(r => r.KeyId is null || r.KeyId != active);
        return new RewrapOutcome(done, skipped, failed, retained);
    }

    private async Task RewrapFailure(Guid actor, Guid companyId, Guid id, string reason)
    {
        try { await transactions.ExecuteAsync(companyId, async work => { await work.AppendAuditAsync(new AuditEventData(AttachmentAuditEvents.RewrapFailed, ActorUserId: actor, SubjectId: id, Detail: $"attachment key rewrap failed reason={reason}"), CancellationToken.None); return true; }, CancellationToken.None); }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException) { /* the failure count of the outcome still reports it */ }
    }

    /// <summary>
    /// Verifies EVERY attachment row (active and removed: removed bytes are retained) against the stored bytes: existence, decryption with an available key, plaintext hash. One file is held in memory at a time.
    /// Orphan files (named by no row) are counted, never touched. Read-only apart from one audit event with the counts.
    /// </summary>
    /// <summary>
    /// The encryption keys the sensitive attachments of one company need (D-180, for the key-retirement report D-181): every sensitive row, active, removed (bytes retained) or purged (the row's key
    /// still counts, D-114), by the key id of the row AND of its envelope header on disk. Strictly read-only (it creates no folder and changes no permission); decrypts nothing.
    /// </summary>
    public static async Task<EncryptionKeyUsage> KeyUsageAsync(NpgsqlConnection conn, AttachmentFileStore store, Guid companyId, string? activeKeyId, CancellationToken ct)
    {
        var rows = new List<(string Storage, string? KeyId)>();
        await using (var q = new NpgsqlCommand($"SELECT {AT.StorageName}, {AT.KeyId} FROM {AT.Table} WHERE {AT.Sensitivity} = 2 ORDER BY {AT.Id}", conn))
        {
            await using var r = await q.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) rows.Add((r.GetString(0), r.IsDBNull(1) ? null : r.GetString(1)));
        }
        var usage = new EncryptionKeyUsageBuilder(activeKeyId);
        foreach (var (storage, keyId) in rows)
        {
            ct.ThrowIfCancellationRequested();
            usage.Add(keyId, () => store.ReadWithoutCreating(companyId, storage));
        }
        return usage.Build();
    }

    public async Task<AttachmentVerification> VerifyAsync(Guid actor, Guid companyId, CancellationToken ct = default)
    {
        List<(AttachmentView View, string StorageName, string? KeyId)> rows;
        await using (var conn = await resolver.OpenAsync(companyId, ct)) rows = await Load(conn, null, "true", _ => { }, false, ct);
        var missing = new List<Guid>(); var mismatch = new List<Guid>(); var keys = new List<Guid>(); var unreadable = new List<Guid>();
        var keyIds = new SortedSet<string>(StringComparer.Ordinal); int ok = 0, sensitive = 0; long bytes = 0;
        foreach (var row in rows)
        {
            ct.ThrowIfCancellationRequested();
            bytes += row.View.SizeBytes;
            if (row.View.IsSensitive) { sensitive++; if (row.KeyId is not null) keyIds.Add(row.KeyId); }
            byte[]? raw;
            try { raw = store.Read(companyId, row.StorageName); }
            catch (IOException) { unreadable.Add(row.View.Id); continue; }
            if (raw is null) { missing.Add(row.View.Id); continue; }
            byte[] plain;
            if (row.View.IsSensitive)
            {
                try { keyIds.Add(EnvelopeEncryptor.KeyIdOf(raw)); plain = encryptor.Decrypt(raw, Context(companyId, row.View.Id)); }
                catch (EncryptionUnavailableException ex) when (ex.Code is "encryption_key_unavailable" or "encryption_key_invalid" or "encryption_not_configured") { keys.Add(row.View.Id); continue; }
                catch (Exception ex) when (ex is EncryptionUnavailableException or CryptographicException or FormatException or ArgumentException) { mismatch.Add(row.View.Id); continue; }
            }
            else plain = raw;
            if (string.Equals(Convert.ToHexStringLower(SHA256.HashData(plain)), row.View.Sha256, StringComparison.Ordinal)) ok++; else mismatch.Add(row.View.Id);
        }
        var known = rows.Select(r => r.StorageName).ToHashSet();
        var orphans = store.List(companyId).Count(f => !known.Contains(f.Name));
        var result = new AttachmentVerification(rows.Count, ok, sensitive, bytes, missing, mismatch, keys, unreadable, orphans, [.. keyIds]);
        await transactions.ExecuteAsync(companyId, async work => { await work.AppendAuditAsync(new AuditEventData(AttachmentAuditEvents.Verified, ActorUserId: actor,
            Detail: $"attachments verified checked={result.Checked} ok={result.Ok} missing={missing.Count} hash_mismatch={mismatch.Count} key_unavailable={keys.Count} unreadable={unreadable.Count} orphans={orphans}"), ct); return true; }, ct);
        return result;
    }

    private async Task<ConfigResult<T>> Mutate<T>(Guid companyId, Func<CompanyAuditedWork, Task<T>> work, CancellationToken ct)
    {
        try { return ConfigResult<T>.Ok(await transactions.ExecuteAsync(companyId, work, ct)); }
        catch (Abort a) { return a.To<T>(); }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.RaiseException) { return ConfigResult<T>.Fail(ConfigStatus.Conflict, "invariant_violation"); }
        catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.DeadlockDetected or PostgresErrorCodes.SerializationFailure) { return ConfigResult<T>.Fail(ConfigStatus.Conflict, "concurrent_change"); }
    }
}

/// <summary>Permission-checked entry: <c>company.attachments.view|upload|delete</c>; sensitive files additionally need <c>company.attachmentssensitive.view|upload</c> (company-wide). A user without the sensitive permission neither sees nor opens nor removes a sensitive attachment.</summary>
public sealed class AttachmentManagementService(AccessService access, AttachmentService attachments)
{
    private static ConfigResult<T> Denied<T>() => ConfigResult<T>.Fail(ConfigStatus.Forbidden, "forbidden");
    private Task<bool> Can(Guid user, Guid company, string code, CancellationToken ct) => access.IsAllowedAsync(user, company, code, ScopeTarget.Company, ct);

    /// <summary>The view permission of the module that owns the record kind: an attachment is never reachable by someone who may not see the record it belongs to.</summary>
    private static string? OwnerView(string? kind) => kind switch { "local_party" => PermissionCatalog.Codes.PartiesView, "inventory_item" => PermissionCatalog.Codes.ItemsView, _ => null };
    private async Task<bool> CanSeeOwner(Guid user, Guid company, string? kind, CancellationToken ct) => OwnerView(kind) is { } code ? await Can(user, company, code, ct) : true;   // an unknown kind is refused by validation

    public async Task<AttachmentCapabilities> CapabilitiesAsync(Guid user, Guid company, CancellationToken ct = default)
    {
        var e = await access.GetEffectivePermissionsAsync(user, company, ct);
        var c = PermissionCatalog.Codes.AttachmentsView;
        return new AttachmentCapabilities(e.HasCompanyWide(c), e.HasCompanyWide(PermissionCatalog.Codes.AttachmentsUpload), e.HasCompanyWide(PermissionCatalog.Codes.AttachmentsDelete),
            e.HasCompanyWide(PermissionCatalog.Codes.AttachmentsSensitiveView), e.HasCompanyWide(PermissionCatalog.Codes.AttachmentsSensitiveUpload));
    }

    public async Task<ConfigResult<IReadOnlyList<AttachmentView>>> ListAsync(Guid user, Guid company, string subjectKind, Guid subjectId, CancellationToken ct = default)
    {
        if (!await Can(user, company, PermissionCatalog.Codes.AttachmentsView, ct) || !await CanSeeOwner(user, company, subjectKind, ct)) return Denied<IReadOnlyList<AttachmentView>>();
        var sensitive = await Can(user, company, PermissionCatalog.Codes.AttachmentsSensitiveView, ct);
        return ConfigResult<IReadOnlyList<AttachmentView>>.Ok(await attachments.ListAsync(company, subjectKind, subjectId, sensitive, includeRemoved: false, ct));
    }

    public async Task<ConfigResult<AttachmentView>> UploadAsync(Guid user, Guid company, string? subjectKind, Guid? subjectId, string? fileName, string? contentType, byte[]? content, bool sensitive, CancellationToken ct = default)
    {
        if (!await Can(user, company, PermissionCatalog.Codes.AttachmentsUpload, ct) || !await CanSeeOwner(user, company, subjectKind, ct)) return Denied<AttachmentView>();
        if (sensitive && !await Can(user, company, PermissionCatalog.Codes.AttachmentsSensitiveUpload, ct)) return Denied<AttachmentView>();
        return await attachments.UploadAsync(user, company, subjectKind, subjectId, fileName, contentType, content, sensitive, ct);
    }

    public async Task<ConfigResult<AttachmentContent>> OpenAsync(Guid user, Guid company, Guid id, CancellationToken ct = default)
    {
        if (!await Can(user, company, PermissionCatalog.Codes.AttachmentsView, ct)) return Denied<AttachmentContent>();
        // a record the caller may not see looks exactly like a missing one (404, never 403): no existence oracle by id
        if (await attachments.GetAsync(company, id, ct) is { } meta && !await CanSeeOwner(user, company, meta.SubjectKind, ct)) return ConfigResult<AttachmentContent>.Fail(ConfigStatus.NotFound, "attachment_not_found");
        var sensitive = await Can(user, company, PermissionCatalog.Codes.AttachmentsSensitiveView, ct);
        var r = await attachments.OpenAsync(user, company, id, sensitive, ct);
        // a sensitive file the caller may not read looks exactly like a missing one (no existence probing)
        return r.Status == ConfigStatus.Forbidden ? ConfigResult<AttachmentContent>.Fail(ConfigStatus.NotFound, "attachment_not_found") : r;
    }

    /// <summary>Key rotation (re-wraps sensitive files under the active master key). Needs the sensitive-upload permission: it handles the keys of sensitive files.</summary>
    public async Task<ConfigResult<RewrapOutcome>> RewrapAsync(Guid user, Guid company, CancellationToken ct = default)
    {
        if (!await Can(user, company, PermissionCatalog.Codes.AttachmentsSensitiveUpload, ct)) return Denied<RewrapOutcome>();
        return ConfigResult<RewrapOutcome>.Ok(await attachments.RewrapAsync(user, company, ct));
    }

    /// <summary>Verifies the whole attachment set against the stored files (restore proof; also lists the master keys the sensitive files need). Same permission as the key rotation.</summary>
    public async Task<ConfigResult<AttachmentVerification>> VerifyAsync(Guid user, Guid company, CancellationToken ct = default)
    {
        if (!await Can(user, company, PermissionCatalog.Codes.AttachmentsSensitiveUpload, ct)) return Denied<AttachmentVerification>();
        return ConfigResult<AttachmentVerification>.Ok(await attachments.VerifyAsync(user, company, ct));
    }

    /// <summary>Administrator view of the company's attachment storage against its quota and the scanner status (D-223). Same permission as the key rotation.</summary>
    public async Task<ConfigResult<AttachmentUsage>> UsageAsync(Guid user, Guid company, bool probeScanner = false, CancellationToken ct = default)
    {
        if (!await Can(user, company, PermissionCatalog.Codes.AttachmentsSensitiveUpload, ct)) return Denied<AttachmentUsage>();
        return ConfigResult<AttachmentUsage>.Ok(await attachments.UsageAsync(company, probeScanner, ct));
    }

    /// <summary>Removes stored files no row names (left by a crash between the file write and the commit). Same permission as the key rotation.</summary>
    public async Task<ConfigResult<int>> SweepOrphansAsync(Guid user, Guid company, CancellationToken ct = default)
    {
        if (!await Can(user, company, PermissionCatalog.Codes.AttachmentsSensitiveUpload, ct)) return Denied<int>();
        return ConfigResult<int>.Ok(await attachments.SweepOrphansAsync(user, company, TimeSpan.FromHours(1), ct));
    }

    public async Task<ConfigResult<AttachmentView>> RemoveAsync(Guid user, Guid company, Guid id, long? revision, string? reason, CancellationToken ct = default)
    {
        if (!await Can(user, company, PermissionCatalog.Codes.AttachmentsDelete, ct)) return Denied<AttachmentView>();
        if (await attachments.GetAsync(company, id, ct) is { } meta && !await CanSeeOwner(user, company, meta.SubjectKind, ct)) return ConfigResult<AttachmentView>.Fail(ConfigStatus.NotFound, "attachment_not_found");
        var sensitive = await Can(user, company, PermissionCatalog.Codes.AttachmentsSensitiveView, ct);
        var r = await attachments.RemoveAsync(user, company, id, revision, reason, sensitive, ct);
        return r.Status == ConfigStatus.Forbidden ? ConfigResult<AttachmentView>.Fail(ConfigStatus.NotFound, "attachment_not_found") : r;
    }

    // ---- scan workflow and stored quota (owner security direction and decisions of 2026-12-11)
    public async Task<ConfigResult<RescanOutcome>> RescanAsync(Guid user, Guid company, Guid id, CancellationToken ct = default) =>
        !await Can(user, company, PermissionCatalog.Codes.AttachmentsSensitiveUpload, ct) ? Denied<RescanOutcome>() : await attachments.RescanAsync(user, company, id, ct);

    public async Task<ConfigResult<RescanOutcome>> ApproveReleaseAsync(Guid user, Guid company, Guid id, string? reason, CancellationToken ct = default) =>
        !await Can(user, company, PermissionCatalog.Codes.AttachmentsSensitiveUpload, ct) ? Denied<RescanOutcome>() : await attachments.ApproveReleaseAsync(user, company, id, reason, ct);

    public async Task<ConfigResult<RescanOutcome>> RejectReleaseAsync(Guid user, Guid company, Guid id, CancellationToken ct = default) =>
        !await Can(user, company, PermissionCatalog.Codes.AttachmentsSensitiveUpload, ct) ? Denied<RescanOutcome>() : await attachments.RejectReleaseAsync(user, company, id, ct);

    private async Task<bool> CanConfigureQuota(Guid user, Guid company, string what, CancellationToken ct)
    {
        if (await Can(user, company, PermissionCatalog.Codes.AttachmentQuotaConfigure, ct)) return true;
        await attachments.AuditQuotaRefusalAsync(user, company, what, "forbidden", ct);   // refusal code and audit (owner decision Q1)
        return false;
    }

    /// <summary>Only an administrator holding the DEDICATED permission may request an increase; the requester can never approve it.</summary>
    public async Task<ConfigResult<QuotaLimitView>> RequestQuotaAsync(Guid user, Guid company, long bytes, int warnPercent, int criticalPercent, string? reason, CancellationToken ct = default) =>
        !await CanConfigureQuota(user, company, "request", ct) ? Denied<QuotaLimitView>() : await attachments.RequestQuotaAsync(user, company, bytes, warnPercent, criticalPercent, reason, ct);

    public async Task<ConfigResult<QuotaLimitView>> DecideQuotaAsync(Guid user, Guid company, Guid requestId, bool approve, string? reason, CancellationToken ct = default) =>
        !await CanConfigureQuota(user, company, approve ? "approval" : "rejection", ct) ? Denied<QuotaLimitView>() : await attachments.DecideQuotaAsync(user, company, requestId, approve, reason, ct);

    public async Task<ConfigResult<QuotaLimitView>> LowerQuotaAsync(Guid user, Guid company, long bytes, int warnPercent, int criticalPercent, string? reason, CancellationToken ct = default) =>
        !await CanConfigureQuota(user, company, "lowering", ct) ? Denied<QuotaLimitView>() : await attachments.LowerQuotaAsync(user, company, bytes, warnPercent, criticalPercent, reason, ct);
}


/// <summary>
/// V-55 / M-1 bound: at most one refused-download audit event (1612) per company + actor + attachment per window (in memory, per process, no SQL; hard cap of 10000 tracked keys, a full sweep at most once per window, new keys beyond the cap are not audited and are counted and logged), so a caller looping on a quarantined or unscannable file cannot grow the hash-chained audit stream or hold the audit-stream lock repeatedly.
/// A failing audit write is swallowed (the refusal is returned regardless, the file is never served) and logged at warning level without any detail.
/// </summary>
internal sealed class RefusalAuditBound(TimeProvider clock, Microsoft.Extensions.Logging.ILogger? logger)
{
    internal static readonly TimeSpan Window = TimeSpan.FromMinutes(1);
    internal const int MaxEntries = 10_000;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<(Guid Company, Guid Actor, Guid Attachment), DateTimeOffset> last = new();
    private long lastSweepTicks = long.MinValue;
    private long droppedAtCap;
    private long sweeps;

    /// <summary>Number of full-dictionary sweeps performed (test and diagnostics).</summary>
    internal long SweepCount => Interlocked.Read(ref sweeps);
    /// <summary>Number of refusal audit events dropped because the hard cap was reached.</summary>
    internal long DroppedAtCap => Interlocked.Read(ref droppedAtCap);
    internal int TrackedKeys => last.Count;

    internal bool TryAcquire(Guid companyId, Guid actor, Guid attachment)
    {
        var now = clock.GetUtcNow();
        var key = (companyId, actor, attachment);
        if (last.Count >= MaxEntries) SweepOncePerWindow(now);
        while (true)
        {
            if (last.TryGetValue(key, out var prev))
            {
                if (now - prev < Window) return false;
                if (last.TryUpdate(key, now, prev)) return true;
                continue;
            }
            // Hard cap: a new key is neither tracked nor audited (refusal still returned by the caller).
            if (last.Count >= MaxEntries)
            {
                if (Interlocked.Increment(ref droppedAtCap) == 1 || droppedAtCap % 1000 == 0)
                    logger?.LogWarning("Refused-download audit bound is at its hard cap; audit events for new keys are dropped until entries expire (dropped so far: {Dropped})", Interlocked.Read(ref droppedAtCap));
                return false;
            }
            if (last.TryAdd(key, now)) return true;
        }
    }

    private void SweepOncePerWindow(DateTimeOffset now)
    {
        var ticks = now.UtcTicks;
        var prev = Interlocked.Read(ref lastSweepTicks);
        if (prev != long.MinValue && ticks - prev < Window.Ticks) return;
        if (Interlocked.CompareExchange(ref lastSweepTicks, ticks, prev) != prev) return;
        Interlocked.Increment(ref sweeps);
        foreach (var kv in last) if (now - kv.Value >= Window) last.TryRemove(kv.Key, out _);
    }

    internal async Task RecordAsync(Guid companyId, Guid actor, Guid attachment, Func<Task> write, CancellationToken ct)
    {
        if (!TryAcquire(companyId, actor, attachment)) return;
        try { await write(); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger?.LogWarning("Refused-download audit write failed; the refusal is still returned ({ExceptionType})", ex.GetType().Name);
        }
    }
}
