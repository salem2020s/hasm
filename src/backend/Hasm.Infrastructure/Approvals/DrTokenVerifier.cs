using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Hasm.Infrastructure.Approvals;

// Phase 4.1 slice S7 (migration-free part; owner decision P9, D-557): the disaster-recovery token format and verifier.
// INERT: nothing registers or wires this verifier. UnavailableDrTokenVerifier stays the only verifier used in production
// until the owner-gated persistent parts (installation id, key registry, nonce store, restore epoch tables) are approved.
//
// Wire format (one line, ASCII): "HDR1." + b64url(payload) + { "." + keyId + ":" + b64url(signature) }  (1..MaxSignatures signature entries).
// payload   = canonical UTF-8 JSON produced by DrTokenCodec.Encode (fixed property order, no whitespace, UTC second-precision times).
// signature = ECDSA P-256 over SHA-256 of ("HASM-DR-TOKEN-v1" 0x00 payload bytes), IEEE P1363 fixed 64-byte r||s encoding, LOW-S only.

/// <summary>
/// The signed fields of a DR token (docs/PHASE-4.1.md section 9). <c>TargetKind</c> is one of <see cref="DrTokenCodec.TargetKinds"/> and fixes which of <c>UserId</c>/<c>CompanyId</c> are bound (the others are empty);
/// <c>RestoreEpoch</c> is the latest restore epoch the custodians saw. EVERY part of the expectation must be covered by a signed field.
/// </summary>
public sealed record DrTokenPayload(string Operation, string InstallationId, string TargetKind, string UserId, string CompanyId, string RestoreEpoch, DateTimeOffset IssuedAt, DateTimeOffset NotBefore, DateTimeOffset ExpiresAt, string Nonce, string Reason);

/// <summary>One registered custodian public key: SubjectPublicKeyInfo DER of an ECDSA P-256 key. Never log the bytes.</summary>
public sealed record DrPublicKey(string KeyId, byte[] SubjectPublicKeyInfo);

/// <summary>The registered key set, installation id and latest restore epoch (the persistent store is owner-gated, see docs/PHASE-4.1.md S7 design note).</summary>
public sealed record DrKeySet(string InstallationId, DateTimeOffset LatestRestoreEpoch, IReadOnlyList<DrPublicKey> Keys);

public interface IDrKeyRegistry
{
    Task<DrKeySet> GetAsync(CancellationToken ct);
}

/// <summary>Atomic used-nonce store. <see cref="TryConsumeAsync"/> returns true exactly once per nonce (insert-if-absent semantics).</summary>
public interface IDrNonceStore
{
    Task<bool> TryConsumeAsync(string nonce, DateTimeOffset expiresAt, CancellationToken ct);
}

/// <summary>Audit sink for every verification attempt. Carries codes and key ids only, never the token or key material.</summary>
public interface IDrTokenAuditSink
{
    void Record(string outcomeCode, string? operation, string? nonce, IReadOnlyList<string> signerKeyIds);
}

public static class DrTokenCodec
{
    public const string Prefix = "HDR1.";
    public const int MaxTokenLength = 8192;
    public const int MaxSignatures = 8;
    public const int MaxReasonLength = 500;
    public const int SignatureLength = 64;
    public static readonly TimeSpan MaxLifetime = TimeSpan.FromHours(24);
    private static readonly byte[] Domain = Encoding.ASCII.GetBytes("HASM-DR-TOKEN-v1\0");

    /// <summary>Operations a token can ever authorize (section 9). Nothing else.</summary>
    public static readonly IReadOnlySet<string> AllowedOperations = new HashSet<string>(StringComparer.Ordinal)
    { "mfa.dr.reset", "emergency.activate", "role.grant.first", "emergency.rotate", "emergency.create", "dr.keys.change" };

    // P-256 group order n; used for the low-S rule.
    private static readonly byte[] HalfOrder = Convert.FromHexString("7FFFFFFF800000007FFFFFFFFFFFFFFFDE737D56D38BCF4279DCE5617E3192A8");

    /// <summary>"user" binds UserId; "user-in-company" binds UserId and CompanyId; "company" binds CompanyId; "installation" binds neither (the installation id itself is always bound).</summary>
    public static readonly IReadOnlyList<string> TargetKinds = ["user", "user-in-company", "company", "installation"];

    public static byte[] SigningInput(byte[] payload) { var b = new byte[Domain.Length + payload.Length]; Domain.CopyTo(b, 0); payload.CopyTo(b, Domain.Length); return b; }

    /// <summary>Audit-safe rendering of an (authenticated) string: at most 64 characters of [A-Za-z0-9._-], everything else replaced by '?'.</summary>
    public static string? AuditSafe(string? s) => s is null ? null : new string(s.Take(64).Select(c => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '.' or '_' or '-' ? c : '?').ToArray());

    public static string FormatTime(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    public static byte[] Encode(DrTokenPayload p)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms, new JsonWriterOptions { Encoder = JavaScriptEncoder.Default, Indented = false }))
        {
            w.WriteStartObject();
            w.WriteString("operation", p.Operation);
            w.WriteString("installationId", p.InstallationId);
            w.WriteString("targetKind", p.TargetKind);
            w.WriteString("userId", p.UserId);
            w.WriteString("companyId", p.CompanyId);
            w.WriteString("restoreEpoch", p.RestoreEpoch);
            w.WriteString("issuedAt", FormatTime(p.IssuedAt));
            w.WriteString("notBefore", FormatTime(p.NotBefore));
            w.WriteString("expiresAt", FormatTime(p.ExpiresAt));
            w.WriteString("nonce", p.Nonce);
            w.WriteString("reason", p.Reason);
            w.WriteEndObject();
        }
        return ms.ToArray();
    }

    /// <summary>Strict parse: exactly the eight string properties in canonical order, and re-encoding must reproduce the input bytes (so duplicates, whitespace, escapes or reordering are all refused).</summary>
    public static bool TryDecode(byte[] bytes, out DrTokenPayload payload)
    {
        payload = null!;
        try
        {
            using var doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 2 });
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return false;
            string[] names = ["operation", "installationId", "targetKind", "userId", "companyId", "restoreEpoch", "issuedAt", "notBefore", "expiresAt", "nonce", "reason"];
            var vals = new string[names.Length];
            var i = 0;
            foreach (var prop in root.EnumerateObject())
            {
                if (i >= names.Length || prop.Name != names[i] || prop.Value.ValueKind != JsonValueKind.String) return false;
                vals[i++] = prop.Value.GetString()!;
            }
            if (i != names.Length) return false;
            if (!TryTime(vals[5], out _) || !TryTime(vals[6], out var iss) || !TryTime(vals[7], out var nb) || !TryTime(vals[8], out var exp)) return false;
            var p = new DrTokenPayload(vals[0], vals[1], vals[2], vals[3], vals[4], vals[5], iss, nb, exp, vals[9], vals[10]);
            if (!Encode(p).AsSpan().SequenceEqual(bytes)) return false;
            payload = p;
            return true;
        }
        catch (JsonException) { return false; }
        catch (InvalidOperationException) { return false; }
    }

    private static bool TryTime(string s, out DateTimeOffset t)
    {
        t = default;
        if (s.Length != 20 || !DateTimeOffset.TryParseExact(s, "yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out t)) return false;
        return FormatTime(t) == s;
    }

    public static string Base64UrlEncode(ReadOnlySpan<byte> b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>Strict unpadded base64url (alphabet only, canonical re-encoding must match, so no trailing-bit malleability).</summary>
    public static bool TryBase64UrlDecode(string s, out byte[] bytes)
    {
        bytes = [];
        if (s.Length == 0 || s.Length % 4 == 1) return false;
        foreach (var c in s) if (!(c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '_')) return false;
        var padded = s.Replace('-', '+').Replace('_', '/');
        padded = padded.PadRight(padded.Length + (4 - padded.Length % 4) % 4, '=');
        try { bytes = Convert.FromBase64String(padded); } catch (FormatException) { return false; }
        return Base64UrlEncode(bytes) == s;
    }

    public static bool IsKeyId(string s) => s.Length is >= 1 and <= 64 && s.All(c => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '_' or '.');

    /// <summary>True when s (big-endian second half of r||s) is in the lower half of the group order, which makes the signature unique (no (r, n-s) twin).</summary>
    public static bool IsLowS(ReadOnlySpan<byte> signature)
    {
        if (signature.Length != SignatureLength) return false;
        return signature[32..].SequenceCompareTo(HalfOrder) <= 0;
    }

    public static string Assemble(byte[] payload, IEnumerable<(string KeyId, byte[] Signature)> signatures)
        => Prefix + Base64UrlEncode(payload) + string.Concat(signatures.Select(s => "." + s.KeyId + ":" + Base64UrlEncode(s.Signature)));
}

/// <summary>
/// Verifies a DR custodian-quorum token. Fail closed: ANY malformed element, unknown or duplicated key, invalid signature or failed binding refuses the whole token. Produces a verdict only (never a session).
/// Every part of the expectation (operation, installation, user, company, target kind, restore epoch) must be bound by the signed payload. The nonce is consumed LAST, only after every other check passed, so a refused token never burns a nonce. Not registered anywhere (S7 is inert until the owner approves the persistent parts).
/// </summary>
public sealed class DrTokenVerifier : IDrTokenVerifier
{
    public const int Threshold = 2;
    public static readonly TimeSpan ClockSkew = TimeSpan.FromSeconds(60);
    private const string P256Oid = "1.2.840.10045.3.1.7";

    private readonly IDrKeyRegistry registry;
    private readonly IDrNonceStore nonces;
    private readonly TimeProvider clock;
    private readonly IDrTokenAuditSink? audit;

    public DrTokenVerifier(IDrKeyRegistry registry, IDrNonceStore nonces, TimeProvider clock, IDrTokenAuditSink? audit = null)
    { this.registry = registry; this.nonces = nonces; this.clock = clock; this.audit = audit; }

    public async Task<DrTokenVerdict> VerifyAsync(string token, DrTokenExpectation expectation, CancellationToken ct)
    {
        string? op = null, nonce = null;
        IReadOnlyList<string> signers = [];
        // op and nonce are set ONLY after every signature verified (authenticated), and are sanitised and length-limited anyway; unauthenticated attacker text never reaches the sink.
        DrTokenVerdict Done(DrTokenVerdict v) { audit?.Record(v.Code, DrTokenCodec.AuditSafe(op), DrTokenCodec.AuditSafe(nonce), v.Accepted ? v.SignerKeyIds : signers); return v; }
        DrTokenVerdict Refuse(string code) => Done(DrTokenVerdict.Refused(code));
        try
        {
            if (token is null || token.Length == 0 || token.Length > DrTokenCodec.MaxTokenLength || !token.StartsWith(DrTokenCodec.Prefix, StringComparison.Ordinal)) return Refuse("dr_token_malformed");
            var parts = token[DrTokenCodec.Prefix.Length..].Split('.');
            if (parts.Length < 2 || parts.Length - 1 > DrTokenCodec.MaxSignatures) return Refuse("dr_token_malformed");
            if (!DrTokenCodec.TryBase64UrlDecode(parts[0], out var payloadBytes) || !DrTokenCodec.TryDecode(payloadBytes, out var p)) return Refuse("dr_token_malformed");

            var sigs = new List<(string KeyId, byte[] Sig)>();
            foreach (var part in parts.Skip(1))
            {
                var c = part.IndexOf(':');
                if (c <= 0 || !DrTokenCodec.IsKeyId(part[..c]) || !DrTokenCodec.TryBase64UrlDecode(part[(c + 1)..], out var sig) || sig.Length != DrTokenCodec.SignatureLength) return Refuse("dr_token_malformed");
                sigs.Add((part[..c], sig));
            }
            if (sigs.Select(s => s.KeyId).Distinct(StringComparer.Ordinal).Count() != sigs.Count) return Refuse("dr_token_duplicate_signer");
            if (sigs.Any(s => !DrTokenCodec.IsLowS(s.Sig))) return Refuse("dr_token_signature_invalid");

            var set = await registry.GetAsync(ct);
            var input = DrTokenCodec.SigningInput(payloadBytes);
            var seenPublic = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (keyId, sig) in sigs)
            {
                var reg = set.Keys.FirstOrDefault(k => string.Equals(k.KeyId, keyId, StringComparison.Ordinal));
                if (reg is null) return Refuse("dr_token_unknown_key");
                using var ecdsa = ImportP256(reg.SubjectPublicKeyInfo);
                if (ecdsa is null) return Refuse("dr_token_key_invalid");
                // DISTINCT KEYS, not distinct labels: two ids registered with the same public key count once.
                if (!seenPublic.Add(Convert.ToHexString(SHA256.HashData(ecdsa.ExportSubjectPublicKeyInfo())))) return Refuse("dr_token_duplicate_signer");
                if (!ecdsa.VerifyData(input, sig, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)) return Refuse("dr_token_signature_invalid");
            }
            signers = sigs.Select(s => s.KeyId).ToList();
            op = p.Operation; nonce = p.Nonce; // authenticated from here on
            if (sigs.Count < Threshold) return Refuse("dr_token_threshold_not_met");

            // Semantic checks (after authenticity, so unauthenticated input never reaches the policy branches).
            if (!DrTokenCodec.AllowedOperations.Contains(p.Operation)) return Refuse("dr_token_operation_not_allowed");
            if (p.Operation != expectation.Operation) return Refuse("dr_token_wrong_operation");
            if (p.InstallationId != set.InstallationId) return Refuse("dr_token_wrong_installation");
            // EVERY non-null part of the expectation must be bound by the signed payload, and the kind itself is signed.
            var wantUser = expectation.TargetUserId?.ToString("D") ?? "";
            var wantCompany = expectation.CompanyId?.ToString("D") ?? "";
            var wantKind = (wantUser.Length > 0, wantCompany.Length > 0) switch { (true, true) => "user-in-company", (true, false) => "user", (false, true) => "company", _ => "installation" };
            if (p.TargetKind != wantKind || p.UserId != wantUser || p.CompanyId != wantCompany) return Refuse("dr_token_wrong_target");
            if (p.RestoreEpoch != DrTokenCodec.FormatTime(set.LatestRestoreEpoch)) return Refuse("dr_token_wrong_restore_epoch");
            if (p.Reason.Length == 0 || p.Reason.Length > DrTokenCodec.MaxReasonLength) return Refuse("dr_token_malformed");
            if (!DrTokenCodec.TryBase64UrlDecode(p.Nonce, out var nb) || nb.Length < 16 || nb.Length > 64) return Refuse("dr_token_malformed");
            if (!(p.IssuedAt <= p.NotBefore && p.NotBefore < p.ExpiresAt) || p.ExpiresAt - p.IssuedAt > DrTokenCodec.MaxLifetime) return Refuse("dr_token_window_invalid");
            var now = clock.GetUtcNow();
            // issuedAt gets NO skew: a token "issued in the future" could straddle a restore epoch (review L-5). notBefore keeps the skew.
            if (p.IssuedAt > now || p.NotBefore > now + ClockSkew) return Refuse("dr_token_not_yet_valid");
            if (now >= p.ExpiresAt) return Refuse("dr_token_expired");
            if (p.IssuedAt < set.LatestRestoreEpoch) return Refuse("dr_token_before_restore_epoch");

            if (!await nonces.TryConsumeAsync(p.Nonce, p.ExpiresAt, ct)) return Refuse("dr_token_replayed");
            return Done(new DrTokenVerdict(true, "dr_token_accepted", signers, p.Nonce));
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception) { return Refuse("dr_token_verification_error"); } // fail closed; the exception text is never surfaced (could echo key material)
    }

    private static ECDsa? ImportP256(byte[] spki)
    {
        ECDsa? e = null;
        try
        {
            e = ECDsa.Create();
            e.ImportSubjectPublicKeyInfo(spki, out var read);
            if (read != spki.Length) { e.Dispose(); return null; }
            var curve = e.ExportParameters(false).Curve;
            if (curve.Oid?.Value != P256Oid) { e.Dispose(); return null; }
            return e;
        }
        catch (CryptographicException) { e?.Dispose(); return null; }
        catch (ArgumentException) { e?.Dispose(); return null; }
    }
}

/// <summary>Test/rehearsal-only in-memory nonce store; the persistent one needs a system migration (owner-gated).</summary>
public sealed class InMemoryDrNonceStore : IDrNonceStore
{
    private readonly HashSet<string> used = new(StringComparer.Ordinal);
    public Task<bool> TryConsumeAsync(string nonce, DateTimeOffset expiresAt, CancellationToken ct) { lock (used) return Task.FromResult(used.Add(nonce)); }
}
