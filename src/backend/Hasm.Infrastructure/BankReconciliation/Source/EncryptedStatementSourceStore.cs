using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Imports;
using Hasm.Infrastructure.Security;

namespace Hasm.Infrastructure.BankReconciliation.Source;

/// <summary>A stable refusal of the statement source store (V-36 condition 2). The code is the only text ever shown: never a path, a key or content.</summary>
public sealed class StatementSourceException(string code) : Exception("The statement source could not be stored or read.")
{
    public string Code { get; } = code;
}

public enum StatementSourceStatus { Ok, Missing, Tampered, KeyUnavailable, Unreadable }

/// <summary>What a retrieval proved: the SHA-256 was recomputed over the decrypted original bytes and equals the requested one.</summary>
public sealed record StatementSourceRecord(Guid CompanyId, string Sha256, short SourceFormat, string ParserVersion, byte[] Bytes, string KeyId);

public sealed record StatementSourceVerification(StatementSourceStatus Status, string? KeyId);

/// <summary>Retrieval and verification of a retained original (read side of the store). There is NO delete, replace, purge or overwrite member anywhere in this type family (D-637, Q-SEC-003: retained evidence is never destroyed by code).</summary>
public interface IStatementSourceReader
{
    /// <summary>The retained original of <paramref name="sha256"/> of this company, hash recomputed; throws <see cref="StatementSourceException"/> (<c>source_not_found</c>, <c>source_tampered</c>, <c>source_key_unavailable</c>, <c>source_unreadable</c>).</summary>
    Task<StatementSourceRecord> RetrieveAsync(Guid companyId, string sha256, CancellationToken ct);
    /// <summary>The same checks without returning the bytes; never throws for a damaged file (it is the verdict).</summary>
    Task<StatementSourceVerification> VerifyAsync(Guid companyId, string sha256, CancellationToken ct);
}

/// <summary>
/// LB-2: the production <see cref="IStatementSourceStore"/> (V-36 condition 2: durable retention of the ORIGINAL bytes under their SHA-256). The original is framed with its format and parser version and encrypted with the envelope encryptor
/// (context = company, hash and format, so a file moved to another company or renamed fails authentication), then stored as a new owner-only file <c>&lt;sha256[..32]&gt;.enc</c> in the company directory of the existing <see cref="EncryptedFileStore"/>.
/// The SHA-256 is recomputed over the caller's bytes on store and over the decrypted bytes on every retrieval and verification. An existing file is NEVER overwritten: the same original is accepted idempotently only after it decrypts, verifies and equals the new bytes;
/// anything else is <c>source_conflict</c>. The key ring keeps old keys: a retired key still opens its files; a key that is gone is reported as <c>source_key_unavailable</c> (not as tampering). A path component is always a generated name; the root, the company folder and the
/// file must not be links. No plaintext is ever written: the only file IO is the ciphertext. Adapter registration is Cloud's (REQUEST).
/// </summary>
public sealed partial class EncryptedStatementSourceStore : IStatementSourceStore, IStatementSourceReader
{
    public const long MaxSourceBytes = ReconciliationSessionManager.MaxSourceBytes;
    private const string Magic = "HSS1";
    private readonly EncryptedFileStore files;
    private readonly EnvelopeEncryptor encryptor;
    private readonly string root;

    [GeneratedRegex("^[0-9a-f]{64}$", RegexOptions.CultureInvariant)] private static partial Regex HashPattern();
    [GeneratedRegex("^[A-Za-z0-9._-]{1,64}$", RegexOptions.CultureInvariant)] private static partial Regex VersionPattern();

    /// <param name="storageRoot">Absolute directory dedicated to statement sources (never the web root, never the import folder).</param>
    public EncryptedStatementSourceStore(string storageRoot, EnvelopeEncryptor encryptor, EncryptionOptions encryption)
    {
        if (string.IsNullOrWhiteSpace(storageRoot) || !Path.IsPathFullyQualified(storageRoot) || storageRoot.Contains('\0') || storageRoot.Split('/', '\\').Any(p => p == ".."))
            throw new StatementSourceException("source_storage_not_configured");
        root = Path.GetFullPath(storageRoot);
        this.encryptor = encryptor ?? throw new ArgumentNullException(nameof(encryptor));
        files = new EncryptedFileStore(new ImportOptions { StorageDirectory = root }, encryption ?? throw new ArgumentNullException(nameof(encryption)));
    }

    public static string FileNameOf(string sha256) => sha256[..32] + ".enc";
    private static string Context(Guid companyId, string sha256, short format) => $"stmt-source|{companyId:N}|{sha256}|{format}";

    private static void RequireInputs(Guid companyId, string sha256)
    {
        if (companyId == Guid.Empty) throw new StatementSourceException("source_company_invalid");
        if (sha256 is null || !HashPattern().IsMatch(sha256)) throw new StatementSourceException("source_hash_invalid");
    }

    private void RequireNoLinks(Guid companyId, string name)
    {
        var dir = Path.Combine(root, companyId.ToString("N"));
        foreach (var p in new[] { root, dir, Path.Combine(dir, name) })
        {
            var info = new FileInfo(p);
            if (!info.Exists && !Directory.Exists(p)) continue;
            if (info.LinkTarget is not null || info.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new StatementSourceException("source_path_unsafe");
        }
    }

    private static byte[] Frame(byte[] source, short format, string parserVersion)
    {
        var version = Encoding.ASCII.GetBytes(parserVersion);
        using var ms = new MemoryStream(source.Length + 16 + version.Length);
        ms.Write(Encoding.ASCII.GetBytes(Magic)); ms.WriteByte((byte)format); ms.WriteByte((byte)version.Length); ms.Write(version); ms.Write(source);
        return ms.ToArray();
    }

    private static (short Format, string ParserVersion, byte[] Source) Unframe(byte[] plain)
    {
        if (plain.Length < 7 || Encoding.ASCII.GetString(plain, 0, 4) != Magic) throw new StatementSourceException("source_tampered");
        var format = (short)plain[4]; int vlen = plain[5];
        if (vlen is 0 or > 64 || plain.Length < 6 + vlen) throw new StatementSourceException("source_tampered");
        return (format, Encoding.ASCII.GetString(plain, 6, vlen), plain.AsSpan(6 + vlen).ToArray());
    }

    public Task<string> RetainAsync(Guid companyId, string sha256, byte[] source, short sourceFormat, string parserVersion, CancellationToken ct) => Faulted(() => Retain(companyId, sha256, source, sourceFormat, parserVersion, ct));

    private static Task<T> Faulted<T>(Func<T> f)
    {
        try { return Task.FromResult(f()); } catch (Exception ex) { return Task.FromException<T>(ex); }     // a refusal is a faulted task, never a synchronous throw
    }

    private string Retain(Guid companyId, string sha256, byte[] source, short sourceFormat, string parserVersion, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        RequireInputs(companyId, sha256);
        if (source is null || source.Length == 0 || source.Length > MaxSourceBytes) throw new StatementSourceException("source_size_invalid");
        if (sourceFormat is < SourceFormats.Csv or > SourceFormats.Camt053) throw new StatementSourceException("source_format_invalid");
        if (parserVersion is null || !VersionPattern().IsMatch(parserVersion)) throw new StatementSourceException("source_parser_version_invalid");
        var actual = BankReconciliationService.FileHash(source);
        if (!string.Equals(actual, sha256, StringComparison.Ordinal)) throw new StatementSourceException("source_hash_mismatch");   // the caller's hash is only a claim
        var name = FileNameOf(sha256);
        try
        {
            RequireNoLinks(companyId, name);
            if (files.Exists(companyId, name))
            {
                var existing = ReadVerified(companyId, sha256);
                if (existing.Bytes.AsSpan().SequenceEqual(source) && existing.SourceFormat == sourceFormat && existing.ParserVersion == parserVersion) return sha256;   // idempotent, proven
                throw new StatementSourceException("source_conflict");
            }
            var envelope = encryptor.Encrypt(Frame(source, sourceFormat, parserVersion), Context(companyId, sha256, sourceFormat));
            try { files.Create(companyId, name, envelope); }
            catch (IOException)   // source_conflict only when the name exists after the failed create (lost a race, never replaced); any other I/O failure (disk full, ...) is unreadable storage
            {
                throw new StatementSourceException(files.Exists(companyId, name) ? "source_conflict" : "source_unreadable");
            }
            RequireNoLinks(companyId, name);
            var back = ReadVerified(companyId, sha256);                                         // proves what was KEPT, from disk
            return BankReconciliationService.FileHash(back.Bytes);
        }
        catch (EncryptionUnavailableException ex) { throw new StatementSourceException(ex.Code == "encryption_key_unavailable" ? "source_key_unavailable" : "source_encryption_unavailable"); }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException) { throw new StatementSourceException("source_unreadable"); }   // an IOException message may contain a path: only the code leaves
        catch (AuditUnavailableException) { throw new StatementSourceException("source_path_unsafe"); }                                           // a directory the permission check refuses (writable by others), never its message
    }

    private StatementSourceRecord ReadVerified(Guid companyId, string sha256)
    {
        var name = FileNameOf(sha256);
        RequireNoLinks(companyId, name);
        byte[]? envelope;
        try { envelope = files.Read(companyId, name); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { throw new StatementSourceException("source_unreadable"); }
        catch (AuditUnavailableException) { throw new StatementSourceException("source_path_unsafe"); }
        if (envelope is null) throw new StatementSourceException("source_not_found");
        string keyId;
        try { keyId = EnvelopeEncryptor.KeyIdOf(envelope); }
        catch (EncryptionUnavailableException) { throw new StatementSourceException("source_tampered"); }
        // the format is part of the authenticated context but unknown before decryption: try each defined format (bounded: four)
        foreach (var format in new[] { SourceFormats.Csv, SourceFormats.Xlsx, SourceFormats.Mt940, SourceFormats.Camt053 })
        {
            byte[] plain;
            try { plain = encryptor.Decrypt(envelope, Context(companyId, sha256, format)); }
            catch (EncryptionUnavailableException ex)
            {
                if (ex.Code == "encryption_key_unavailable") throw new StatementSourceException("source_key_unavailable");
                continue;                                                                                        // authentication failed for this format guess
            }
            catch (CryptographicException) { continue; }
            var (f, version, source) = Unframe(plain);
            if (f != format || !string.Equals(BankReconciliationService.FileHash(source), sha256, StringComparison.Ordinal)) throw new StatementSourceException("source_tampered");
            return new StatementSourceRecord(companyId, sha256, f, version, source, keyId);
        }
        throw new StatementSourceException("source_tampered");
    }

    public Task<StatementSourceRecord> RetrieveAsync(Guid companyId, string sha256, CancellationToken ct) => Faulted(() => Retrieve(companyId, sha256, ct));

    private StatementSourceRecord Retrieve(Guid companyId, string sha256, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        RequireInputs(companyId, sha256);
        try { return ReadVerified(companyId, sha256); }
        catch (EncryptionUnavailableException ex) { throw new StatementSourceException(ex.Code == "encryption_key_unavailable" ? "source_key_unavailable" : "source_encryption_unavailable"); }
    }

    public Task<StatementSourceVerification> VerifyAsync(Guid companyId, string sha256, CancellationToken ct) => Faulted(() => Verify(companyId, sha256, ct));

    private StatementSourceVerification Verify(Guid companyId, string sha256, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        RequireInputs(companyId, sha256);
        try
        {
            var r = ReadVerified(companyId, sha256);
            return new StatementSourceVerification(StatementSourceStatus.Ok, r.KeyId);
        }
        catch (StatementSourceException ex)
        {
            var status = ex.Code switch
            {
                "source_not_found" => StatementSourceStatus.Missing, "source_key_unavailable" => StatementSourceStatus.KeyUnavailable, "source_tampered" => StatementSourceStatus.Tampered, _ => StatementSourceStatus.Unreadable,
            };
            return new StatementSourceVerification(status, null);
        }
        catch (EncryptionUnavailableException) { return new StatementSourceVerification(StatementSourceStatus.KeyUnavailable, null); }
    }
}
