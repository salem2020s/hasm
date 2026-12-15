using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Hasm.Infrastructure.Licensing;

// Phase 4.2 slice L1 (docs/PHASE-4.2-LICENSING-ARCHITECTURE.md section 4.2, 4.4, 4.5; D-566): signed entitlement v2 format, key set, version rule. It REPLACES the never-shipped HLIC1 format of D-560.
// INERT: pure, DB-less, no I/O, nothing registered or called in production (pinned by a strong wiring scan). Migration-free. Fail closed.
//
// Line format (ASCII, no whitespace): "HLIC2." + b64url(payload) + "." + keyId + ":" + b64url(signature)   (exactly one signature; max 8192 chars; key ids never contain '.').
// payload   = canonical UTF-8 JSON (EntitlementCodec.Encode: fixed property order, ALL values strings, no whitespace, UTC second-precision times); decode must re-encode to identical bytes.
// signature = ECDSA P-256 over SHA-256 of ("HASM-ENTITLEMENT-v2" 0x00 payload), IEEE P1363 fixed 64 bytes, LOW-S only (the issuer normalises s > n/2 to n-s).
// A perpetual entitlement has NO expiry field and the verifier refuses a perpetual payload that carries any subscription field (invariant P-1).

/// <summary>All signed fields. Optional values are null and are encoded as "" (perpetual: paidThrough and the four subscription day counts MUST be null; subscription: PermanentMajor MUST be 0 and updatesUntil/supportUntil null).</summary>
public sealed record EntitlementPayload(string Product, string LicenceId, string ActivationId, long Serial, string Model, string Deployment, string InstallationId, string InstallationKey,
    string Edition, string Features, int MaxCompanies, string SeatMode, int Seats, string ClientActivation, int PermanentMajor, DateTimeOffset? UpdatesUntil, DateTimeOffset? SupportUntil,
    DateTimeOffset? PaidThrough, int? ExpiryGraceDays, int? VerifyIntervalDays, int? OfflineGraceDays, int? RenewalNoticeDays, DateTimeOffset IssuedAt, DateTimeOffset NotBefore);

/// <summary>An embedded public verification key (SPKI DER, ECDSA P-256). Never log the bytes. Compromised keys verify only entitlements whose exact canonical payload hash (lower-case hex SHA-256) is in the signed allow-list, and never on a first import (4.5 as reconciled by D-569).</summary>
public sealed record EntitlementPublicKey(string KeyId, byte[] SubjectPublicKeyInfo, bool Compromised = false);

/// <summary>
/// What the running installation requires. EVERY part is mandatory and bound to a signed field (an empty value refuses): Product, Edition, Deployment, InstallationId, InstallationKeyThumbprint (SHA-256 hex of the installation SPKI) by equality;
/// ActivationId by equality, or null ONLY for the first import of an offline response (the activation id is not yet known locally); MinSerial (highest serial accepted for this activation) as anti-downgrade; HighWater (persisted t_eff) for time.
/// </summary>
public sealed record EntitlementExpectation(string Product, string Edition, string Deployment, string InstallationId, string InstallationKeyThumbprint, string? ActivationId, long MinSerial, DateTimeOffset? HighWater);

/// <summary>The running build's signed release metadata (4.4 release manifest): major and the first general-availability date of that major.</summary>
public sealed record BuildInfo(int Major, DateTimeOffset MajorGaDate);

public interface IEntitlementAuditSink
{
    /// <summary>Codes, a sanitised serial and key id only; never the file, payload text, identifiers or key material. A throwing sink never changes a verdict.</summary>
    void Record(string outcomeCode, string? serial, string? keyId);
}

public sealed record EntitlementVerdict(bool Valid, string Code, EntitlementPayload? Entitlement, DateTimeOffset EffectiveTime)
{
    public static EntitlementVerdict Refused(string code, DateTimeOffset tEff) => new(false, code, null, tEff);
}

public static class EntitlementCodec
{
    public const string Prefix = "HLIC2.";
    public const int MaxFileLength = 8192;
    public const int SignatureLength = 64;
    public const int MaxSeats = 100000, MaxCompanies = 10000, MaxDays = 3650;
    public const string ProductName = "HASM";
    private static readonly byte[] Domain = Encoding.ASCII.GetBytes("HASM-ENTITLEMENT-v2\0");
    private static readonly byte[] HalfOrder = Convert.FromHexString("7FFFFFFF800000007FFFFFFFFFFFFFFFDE737D56D38BCF4279DCE5617E3192A8");
    public static readonly string[] Models = ["perpetual", "subscription"];
    public static readonly string[] Deployments = ["standalone", "server"];
    public static readonly string[] SeatModes = ["named", "concurrent"];
    public static readonly string[] ClientActivations = ["none", "required"];
    internal static readonly string[] Names = ["format", "product", "licenceId", "activationId", "serial", "model", "deployment", "installationId", "installationKey", "edition", "features", "maxCompanies", "seatMode", "seats", "clientActivation",
        "permanentMajor", "updatesUntil", "supportUntil", "paidThrough", "expiryGraceDays", "verifyIntervalDays", "offlineGraceDays", "renewalNoticeDays", "issuedAt", "notBefore"];

    public static byte[] SigningInput(byte[] payload) { var b = new byte[Domain.Length + payload.Length]; Domain.CopyTo(b, 0); payload.CopyTo(b, Domain.Length); return b; }

    /// <summary>Audit-safe rendering: at most 32 characters of [A-Za-z0-9._-], everything else '?'.</summary>
    public static string AuditSafe(string? s) => s is null ? "" : new string(s.Take(32).Select(c => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '.' or '_' or '-' ? c : '?').ToArray());

    public static string FormatTime(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
    private static string T(DateTimeOffset? t) => t is { } v ? FormatTime(v) : "";
    private static string I(int? v) => v is { } x ? x.ToString(CultureInfo.InvariantCulture) : "";

    public static byte[] Encode(EntitlementPayload p)
    {
        string[] v = ["2", p.Product, p.LicenceId, p.ActivationId, p.Serial.ToString(CultureInfo.InvariantCulture), p.Model, p.Deployment, p.InstallationId, p.InstallationKey, p.Edition, p.Features, I(p.MaxCompanies), p.SeatMode, I(p.Seats), p.ClientActivation,
            I(p.PermanentMajor), T(p.UpdatesUntil), T(p.SupportUntil), T(p.PaidThrough), I(p.ExpiryGraceDays), I(p.VerifyIntervalDays), I(p.OfflineGraceDays), I(p.RenewalNoticeDays), FormatTime(p.IssuedAt), FormatTime(p.NotBefore)];
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms, new JsonWriterOptions { Encoder = JavaScriptEncoder.Default, Indented = false }))
        {
            w.WriteStartObject();
            for (var i = 0; i < Names.Length; i++) w.WriteString(Names[i], v[i]);
            w.WriteEndObject();
        }
        return ms.ToArray();
    }

    /// <summary>Strict parse: exactly the 25 string properties in canonical order and re-encoding must reproduce the bytes (duplicates, whitespace, escapes, reordering, leading zeros, plus signs and odd times are refused).</summary>
    public static bool TryDecode(byte[] bytes, out EntitlementPayload payload)
    {
        payload = null!;
        try
        {
            using var doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 2 });
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return false;
            var v = new string[Names.Length]; var i = 0;
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (i >= Names.Length || prop.Name != Names[i] || prop.Value.ValueKind != JsonValueKind.String) return false;
                v[i++] = prop.Value.GetString()!;
            }
            if (i != Names.Length || v[0] != "2") return false;
            if (!long.TryParse(v[4], NumberStyles.None, CultureInfo.InvariantCulture, out var serial)) return false;
            if (!TryInt(v[11], out var companies) || companies is null || !TryInt(v[13], out var seats) || seats is null || !TryInt(v[15], out var major) || major is null) return false;
            if (!TryOptTime(v[16], out var upd) || !TryOptTime(v[17], out var sup) || !TryOptTime(v[18], out var paid)) return false;
            if (!TryInt(v[19], out var eg) || !TryInt(v[20], out var vi) || !TryInt(v[21], out var og) || !TryInt(v[22], out var rn)) return false;
            if (!TryTime(v[23], out var iss) || !TryTime(v[24], out var nb)) return false;
            var p = new EntitlementPayload(v[1], v[2], v[3], serial, v[5], v[6], v[7], v[8], v[9], v[10], companies.Value, v[12], seats.Value, v[14], major.Value, upd, sup, paid, eg, vi, og, rn, iss, nb);
            if (!Encode(p).AsSpan().SequenceEqual(bytes)) return false;
            payload = p; return true;
        }
        catch (JsonException) { return false; }
        catch (InvalidOperationException) { return false; }
    }

    private static bool TryInt(string s, out int? v)
    {
        v = null;
        if (s.Length == 0) return true;
        if (!int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out var x)) return false;
        v = x; return true;
    }

    private static bool TryOptTime(string s, out DateTimeOffset? t)
    {
        t = null;
        if (s.Length == 0) return true;
        if (!TryTime(s, out var x)) return false;
        t = x; return true;
    }

    internal static bool TryTime(string s, out DateTimeOffset t)
    {
        t = default;
        if (s.Length != 20 || !DateTimeOffset.TryParseExact(s, "yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out t)) return false;
        return FormatTime(t) == s;
    }

    public static string Base64UrlEncode(ReadOnlySpan<byte> b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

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

    /// <summary>Key ids: 1..64 of [A-Za-z0-9_-]. A '.' is NOT allowed (the file is split on '.'), so such an id is rejected deterministically at the key set, never silently unverifiable.</summary>
    public static bool IsKeyId(string s) => s.Length is >= 1 and <= 64 && s.All(c => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '_');

    public static bool IsLowS(ReadOnlySpan<byte> signature) => signature.Length == SignatureLength && signature[32..].SequenceCompareTo(HalfOrder) <= 0;

    public static string Assemble(byte[] payload, string keyId, byte[] signature) => Prefix + Base64UrlEncode(payload) + "." + keyId + ":" + Base64UrlEncode(signature);

    /// <summary>D-569 key-set rule (T-LIC-001): a trusted key set is usable only if every id is valid and unique AND no two entries carry the same public key (compared by SPKI bytes and, for parseable P-256 keys, by canonical fingerprint). Otherwise a holder of a key marked compromised under id B could sign with the same key registered as a good id A and bypass the compromised flag. The whole set fails closed.</summary>
    public static bool KeySetIsValid(IReadOnlyList<EntitlementPublicKey> keys)
    {
        if (keys is null || keys.Any(k => k is null || !IsKeyId(k.KeyId ?? "") || k.SubjectPublicKeyInfo is null)) return false;
        if (keys.Select(k => k.KeyId).Distinct(StringComparer.Ordinal).Count() != keys.Count) return false;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var k in keys)
        {
            var id = Convert.ToHexString(SHA256.HashData(k.SubjectPublicKeyInfo));
            try { using var e = ECDsa.Create(); e.ImportSubjectPublicKeyInfo(k.SubjectPublicKeyInfo, out _); id = "P" + PublicKeyFingerprint(e); }
            catch (Exception ex) when (ex is CryptographicException or ArgumentException) { /* unparseable: compared by raw bytes only */ }
            if (!seen.Add(id)) return false;
        }
        return true;
    }

    public static string PublicKeyFingerprint(ECDsa k) => Convert.ToHexString(SHA256.HashData(k.ExportSubjectPublicKeyInfo())).ToLowerInvariant();

    /// <summary>Import-side helper (NOT used by the verifier): removes ONE trailing LF or CRLF a file editor or download may add. The verifier itself accepts no whitespace anywhere.</summary>
    public static string TrimFileEnding(string s) => s.EndsWith("\r\n", StringComparison.Ordinal) ? s[..^2] : s.EndsWith('\n') ? s[..^1] : s;
}

/// <summary>The effective time of D-566 section 3: t_eff = max(system clock, persisted high-water, latest signed server time). A moved-back clock gains nothing and never by itself downgrades anything.</summary>
public static class EffectiveTime
{
    public static DateTimeOffset Compute(DateTimeOffset now, DateTimeOffset? highWater, DateTimeOffset? latestSignedServerTime = null)
    {
        var t = now;
        if (highWater is { } h && h > t) t = h;
        if (latestSignedServerTime is { } s && s > t) t = s;
        return t;
    }
}

/// <summary>D-233 / D-566 section 4.4 version rule. No clock is involved: signed DATES of the build are compared with signed dates of the entitlement.</summary>
public static class VersionRule
{
    /// <summary>
    /// Perpetual: the build is entitled iff major &lt;= permanentMajor OR majorGaDate &lt;= updatesUntil. Every patch of an owned major is entitled forever; a major released while updates were active stays entitled after maintenance lapses (this closes review M1:
    /// installing major 2 inside the update window needs NO re-issue and survives maintenance expiry). On renewal the central service raises permanentMajor in a re-issued entitlement. A newer unentitled major yields false (read-only per 3.2, decided by the state machine, never Trial).
    /// Subscription: returns null; entitlement follows the subscription state (FULL), decided by the state machine slice.
    /// </summary>
    public static bool? IsBuildEntitled(EntitlementPayload e, BuildInfo build)
    {
        if (e.Model == "subscription") return null;
        if (build.Major < 1) return false; // release metadata is signed, but a non-positive major is never entitled
        if (build.Major <= e.PermanentMajor) return true;
        return e.UpdatesUntil is { } u && build.MajorGaDate <= u;
    }
}

/// <summary>D-036 Trial limits. The only place the numbers live in this folder.</summary>
public static class TrialLimits
{
    public const int Companies = 1, Users = 2, Branches = 1, Warehouses = 1, PostedBusinessTransactions = 100;
}

/// <summary>Supported-version window: 36 months of security/defect support per supported major (SRS 15). A vendor promise, not a runtime gate (D-566 4.4).</summary>
public static class SupportWindow
{
    public const int Months = 36;
    public static DateTimeOffset EndOf(DateTimeOffset majorReleasedAt) => majorReleasedAt.AddMonths(Months);
    public static bool IsSupported(DateTimeOffset majorReleasedAt, DateTimeOffset now) => now < EndOf(majorReleasedAt);
}
