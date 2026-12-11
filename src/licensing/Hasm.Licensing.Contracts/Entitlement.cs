using System.Globalization;
using System.Security.Cryptography;

namespace Hasm.Licensing.Contracts;

/// <summary>
/// HLIC2 entitlement payload (architecture 4.2): the CANONICAL implementation of the format. The application-side verifier must accept exactly what this issues; both are pinned by the shared golden vectors
/// (<c>tests/licensing/vectors/entitlement-v2.json</c>). All values are strings in the canonical JSON; typed rules are in <see cref="ConsistencyError"/>. Installation key binding = lower-case hex SHA-256 of the installation SPKI.
/// No customer or personal data.
/// </summary>
public sealed record EntitlementPayload(
    string Format, string Product, string LicenceId, string ActivationId, string Serial, string Model, string Deployment,
    string InstallationId, string InstallationKey, string Edition, string Features, string MaxCompanies, string SeatMode, string Seats,
    string ClientActivation, string PermanentMajor, string UpdatesUntil, string SupportUntil, string PaidThrough,
    string ExpiryGraceDays, string VerifyIntervalDays, string OfflineGraceDays, string RenewalNoticeDays, string IssuedAt, string NotBefore)
{
    public const string ProductName = "HASM";
    public const int LimitSeats = 100000, LimitCompanies = 10000, LimitDays = 3650, LimitMajor = 99;
    public static readonly TimeSpan NotBeforeSkew = TimeSpan.FromSeconds(60);

    public static readonly IReadOnlyList<string> FieldNames =
    [
        "format", "product", "licenceId", "activationId", "serial", "model", "deployment", "installationId", "installationKey", "edition", "features",
        "maxCompanies", "seatMode", "seats", "clientActivation", "permanentMajor", "updatesUntil", "supportUntil", "paidThrough",
        "expiryGraceDays", "verifyIntervalDays", "offlineGraceDays", "renewalNoticeDays", "issuedAt", "notBefore",
    ];

    public string[] Values() =>
    [
        Format, Product, LicenceId, ActivationId, Serial, Model, Deployment, InstallationId, InstallationKey, Edition, Features,
        MaxCompanies, SeatMode, Seats, ClientActivation, PermanentMajor, UpdatesUntil, SupportUntil, PaidThrough,
        ExpiryGraceDays, VerifyIntervalDays, OfflineGraceDays, RenewalNoticeDays, IssuedAt, NotBefore,
    ];

    public byte[] ToCanonicalBytes() => Canon.Build(FieldNames.Select((n, i) => (n, Values()[i])).ToArray());

    /// <summary>Strict decode: canonical bytes (re-encoding reproduces them) AND every numeric/time field in its strict form (no sign, no leading text, exact UTC second format).</summary>
    public static EntitlementPayload? TryParse(byte[] bytes)
    {
        var v = Canon.TryParse(bytes, FieldNames);
        if (v is null) return null;
        var p = new EntitlementPayload(v[0], v[1], v[2], v[3], v[4], v[5], v[6], v[7], v[8], v[9], v[10], v[11], v[12], v[13], v[14], v[15], v[16], v[17], v[18], v[19], v[20], v[21], v[22], v[23], v[24]);
        return p.Typed() is null || p.Format != "2" ? null : p;
    }

    internal sealed record TypedView(long Serial, int Companies, int Seats, int Major, DateTime? Updates, DateTime? Support, DateTime? Paid, int? Eg, int? Vi, int? Og, int? Rn, DateTime Issued, DateTime NotBeforeT);

    internal TypedView? Typed()
    {
        if (!long.TryParse(Serial, NumberStyles.None, CultureInfo.InvariantCulture, out var serial) || serial.ToString(CultureInfo.InvariantCulture) != Serial) return null;
        if (!Int(MaxCompanies, true, out var c) || !Int(Seats, true, out var s) || !Int(PermanentMajor, true, out var m)) return null;
        if (!OptTime(UpdatesUntil, out var u) || !OptTime(SupportUntil, out var su) || !OptTime(PaidThrough, out var pt)) return null;
        if (!Int(ExpiryGraceDays, false, out var eg) || !Int(VerifyIntervalDays, false, out var vi) || !Int(OfflineGraceDays, false, out var og) || !Int(RenewalNoticeDays, false, out var rn)) return null;
        if (!Time(IssuedAt, out var iss) || !Time(NotBefore, out var nb)) return null;
        return new TypedView(serial, c!.Value, s!.Value, m!.Value, u, su, pt, eg, vi, og, rn, iss, nb);
    }

    private static bool Int(string s, bool required, out int? v)
    {
        v = null;
        if (s.Length == 0) return !required;
        if (!int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out var x) || x.ToString(CultureInfo.InvariantCulture) != s) return false;   // no leading zeros, no sign
        v = x; return true;
    }

    private static bool OptTime(string s, out DateTime? t) { t = null; if (s.Length == 0) return true; if (!Time(s, out var x)) return false; t = x; return true; }

    private static bool Time(string s, out DateTime t)
    {
        t = default;
        if (s.Length != 20 || !DateTime.TryParseExact(s, "yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out t)) return false;
        return Canon.Utc(t) == s;
    }

    public static bool IsId(string s) => s.Length is >= 8 and <= 64 && s.All(c => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '_');
    public static bool IsThumbprintHex(string s) => s.Length == 64 && s.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    /// <summary>Sorted (ordinal), unique, comma-joined codes of [a-z0-9_] (1..32 each); empty = no optional feature.</summary>
    public static bool FeaturesOk(string f)
    {
        if (f.Length == 0) return true;
        if (f.Length > 1024) return false;
        var items = f.Split(',');
        if (items.Any(i => i.Length is 0 or > 32 || !i.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '_'))) return false;
        for (var i = 1; i < items.Length; i++) if (string.CompareOrdinal(items[i - 1], items[i]) >= 0) return false;
        return true;
    }

    /// <summary>The shape rules that follow authenticity and binding in the verifier (L1 "Shape" plus id/edition checks). Null when well formed.</summary>
    internal string? ShapeError()
    {
        if (Edition.Length is 0 or > 32 || !IsId(LicenceId) || !IsId(ActivationId)) return "ids";
        var t = Typed();
        if (t is null) return "typed";
        if (Model is not ("perpetual" or "subscription") || SeatMode is not ("named" or "concurrent") || ClientActivation is not ("none" or "required")) return "enum";
        if (t.Serial < 1 || t.Seats is < 1 or > LimitSeats || t.Companies is < 1 or > LimitCompanies) return "bounds";
        if (!FeaturesOk(Features)) return "features";
        if (Model == "perpetual")
            return t.Major is >= 1 and <= LimitMajor && t.Updates is not null && t.Support is not null && t.Paid is null && t.Eg is null && t.Vi is null && t.Og is null && t.Rn is null ? null : "perpetual_fields";
        return t.Major == 0 && t.Updates is null && t.Support is null && t.Paid is not null
            && t.Eg is >= 0 and <= LimitDays && t.Vi is >= 1 and <= LimitDays && t.Og is >= 0 and <= LimitDays && t.Rn is >= 0 and <= LimitDays ? null : "subscription_fields";
    }

    /// <summary>Window rules: issuedAt &lt;= notBefore; subscription notBefore &lt; paidThrough. Null when valid.</summary>
    internal string? WindowError()
    {
        var t = Typed()!;
        if (!(t.Issued <= t.NotBeforeT)) return "window";
        if (Model == "subscription" && !(t.NotBeforeT < t.Paid!.Value)) return "window";
        return null;
    }

    /// <summary>Everything an ISSUER must guarantee before signing (the verifier would refuse anything else). Null when consistent.</summary>
    public string? ConsistencyError()
    {
        if (Format != "2") return "format";
        if (Product != ProductName) return "product";
        if (InstallationId.Length == 0 || !IsId(InstallationId)) return "installationId";
        if (!IsThumbprintHex(InstallationKey)) return "installationKey";
        return ShapeError() ?? WindowError();
    }
}

/// <summary>HSTS2 status token payload (subscription only). <c>Status</c> is good | suspended | cancelled.</summary>
public sealed record StatusPayload(string Format, string LicenceId, string ActivationId, string InstallationKey, string Status, string ServerTime, string PaidThrough, string CheckAfter, string OfflineUntil)
{
    public static readonly IReadOnlyList<string> FieldNames = ["format", "licenceId", "activationId", "installationKey", "status", "serverTime", "paidThrough", "checkAfter", "offlineUntil"];
    public byte[] ToCanonicalBytes() => Canon.Build(FieldNames.Select((n, i) => (n, new[] { Format, LicenceId, ActivationId, InstallationKey, Status, ServerTime, PaidThrough, CheckAfter, OfflineUntil }[i])).ToArray());
    public static StatusPayload? TryParse(byte[] b) { var v = Canon.TryParse(b, FieldNames); return v is null ? null : new(v[0], v[1], v[2], v[3], v[4], v[5], v[6], v[7], v[8]); }
}

/// <summary>Release receipt payload.</summary>
public sealed record ReleaseReceiptPayload(string Format, string LicenceId, string ActivationId, string InstallationKey, string CaseId, string ReleasedAt)
{
    public static readonly IReadOnlyList<string> FieldNames = ["format", "licenceId", "activationId", "installationKey", "caseId", "releasedAt"];
    public byte[] ToCanonicalBytes() => Canon.Build(FieldNames.Select((n, i) => (n, new[] { Format, LicenceId, ActivationId, InstallationKey, CaseId, ReleasedAt }[i])).ToArray());
    public static ReleaseReceiptPayload? TryParse(byte[] b) { var v = Canon.TryParse(b, FieldNames); return v is null ? null : new(v[0], v[1], v[2], v[3], v[4], v[5]); }
}

public static class Envelopes
{
    public const string EntitlementPrefix = "HLIC2.";
    public const string StatusPrefix = "HSTS2.";
    public const string ReleasePrefix = "HREL1.";
    public const int MaxLength = 8192;

    public static string Encode(string prefix, byte[] payload, string keyId, byte[] signature) => $"{prefix}{Canon.B64(payload)}.{keyId}:{Canon.B64(signature)}";

    public static bool TryDecode(string prefix, string line, out byte[] payload, out string keyId, out byte[] signature)
    {
        payload = []; keyId = ""; signature = [];
        if (line is null || line.Length == 0 || line.Length > MaxLength || !line.StartsWith(prefix, StringComparison.Ordinal)) return false;
        var parts = line[prefix.Length..].Split('.');
        if (parts.Length != 2) return false;
        var colon = parts[1].IndexOf(':');
        if (colon <= 0) return false;
        var p = Canon.TryFromB64(parts[0]);
        var sig = Canon.TryFromB64(parts[1][(colon + 1)..]);
        keyId = parts[1][..colon];
        if (p is null || sig is not { Length: 64 } || !KeyIds.IsValid(keyId)) return false;
        payload = p; signature = sig;
        return true;
    }
}

public static class KeyIds
{
    public static bool IsValid(string id) => id.Length is >= 1 and <= 64 && id.All(c => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '_');
}

public enum KeyState { Active, Retired, Compromised }

public sealed record TrustedKey(string KeyId, byte[] Spki, KeyState State);

/// <summary>Public key set embedded in a client (or served by <c>GET /v1/keys</c>).</summary>
public interface IPublicKeySet
{
    TrustedKey? Find(string keyId);
}

public sealed class StaticKeySet(IEnumerable<TrustedKey> keys) : IPublicKeySet
{
    private readonly List<TrustedKey> list = keys.ToList();
    public IReadOnlyList<TrustedKey> Keys => list;
    public TrustedKey? Find(string keyId) => list.FirstOrDefault(k => k.KeyId == keyId);
}

/// <summary>What the running installation requires (every part mandatory except <c>ActivationId</c> on the first offline import). Mirrors the application-side expectation.</summary>
public sealed record EntitlementExpectation(string Product, string Edition, string Deployment, string InstallationId, string InstallationKeyThumbprint, string? ActivationId, long MinSerial, DateTime? HighWater);

public sealed record VerifyResult(string Code, EntitlementPayload? Payload, string? KeyId)
{
    public bool Ok => Code == "license_valid";
    /// <summary>Null when valid, otherwise the stable refusal code.</summary>
    public string? Error => Ok ? null : Code;
}

public static class EntitlementVerifier
{
    /// <summary>Authenticity + shape only (no installation bindings, no clock): for issuers, tests and tooling. Same checks and order as the full verifier up to the bindings.</summary>
    public static VerifyResult Verify(string line, IPublicKeySet keys, Func<string, bool>? compromisedAllowList = null) =>
        Run(line, null, keys, DateTime.UtcNow, compromisedAllowList);

    /// <summary>Full verification with the installation expectation, in the same order and with the same codes as the application-side verifier (vectors pin both).</summary>
    public static VerifyResult Verify(string? line, EntitlementExpectation expectation, IReadOnlyList<TrustedKey> keys, DateTime now, IReadOnlySet<string>? allowList = null) =>
        Run(line, expectation, new StaticKeySet(keys), now, allowList is null ? null : allowList.Contains, keys);

    /// <summary>The allow-list entry of an issued entitlement: lower-case hex SHA-256 of the exact canonical payload bytes.</summary>
    public static string PayloadHash(byte[] canonicalPayload) => Convert.ToHexString(SHA256.HashData(canonicalPayload)).ToLowerInvariant();

    private static VerifyResult R(string code, EntitlementPayload? p = null, string? keyId = null) => new(code, p, keyId);

    private static VerifyResult Run(string? file, EntitlementExpectation? e, IPublicKeySet keySet, DateTime now, Func<string, bool>? allow, IReadOnlyList<TrustedKey>? all = null)
    {
        try
        {
            var tEff = now;
            if (e is not null)
            {
                if (e.HighWater is { } hw && hw > tEff) tEff = hw;
                if (e.Product.Length == 0 || e.Edition.Length == 0 || e.Deployment.Length == 0 || e.InstallationId.Length == 0 || !EntitlementPayload.IsThumbprintHex(e.InstallationKeyThumbprint)
                    || (e.ActivationId is not null && e.ActivationId.Length == 0) || e.MinSerial < 0) return R("license_expectation_invalid");
            }
            if (file is null || file.Length == 0 || file.Length > Envelopes.MaxLength || !file.StartsWith(Envelopes.EntitlementPrefix, StringComparison.Ordinal)) return R("license_malformed");
            var parts = file[Envelopes.EntitlementPrefix.Length..].Split('.');
            if (parts.Length != 2) return R("license_malformed");
            var payloadBytes = Canon.TryFromB64(parts[0]);
            var c = parts[1].IndexOf(':');
            if (payloadBytes is null || c <= 0) return R("license_malformed");
            var id = parts[1][..c];
            var sig = Canon.TryFromB64(parts[1][(c + 1)..]);
            if (!KeyIds.IsValid(id) || sig is not { Length: 64 }) return R("license_malformed");
            var p = EntitlementPayload.TryParse(payloadBytes);
            if (p is null) return R("license_malformed");
            if (!P256.IsLowS(sig)) return R("license_signature_invalid");
            if (all is not null && (all.Any(k => !KeyIds.IsValid(k.KeyId)) || all.Select(k => k.KeyId).Distinct(StringComparer.Ordinal).Count() != all.Count)) return R("license_key_invalid");
            var reg = keySet.Find(id);
            if (reg is null) return R("license_unknown_key", null, id);
            using var key = P256.TryImportSpki(reg.Spki);
            if (key is null) return R("license_key_invalid", null, id);
            if (!key.VerifyData(Canon.Message(SigningDomains.Entitlement, payloadBytes), sig, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)) return R("license_signature_invalid", null, id);
            // A compromised key verifies ONLY the exact canonical payloads the service really issued (allow-list of payload SHA-256, lower-case hex): the hash covers activation id, serial, installation id and key and every right,
            // so a file forged with the stolen key cannot ride on an allow-listed (activation, serial) pair. Never on a first import (activation id not yet known locally): the file must be re-issued under a good key.
            if (reg.State == KeyState.Compromised && (allow is null || (e is not null && e.ActivationId is null) || !allow(PayloadHash(payloadBytes)))) return R("license_key_revoked", null, id);

            if (p.Product != EntitlementPayload.ProductName || (e is not null && p.Product != e.Product)) return R("license_wrong_product", null, id);
            if (p.Edition.Length is 0 or > 32 || (e is not null && p.Edition != e.Edition)) return R("license_wrong_edition", null, id);
            if (p.Deployment is not ("standalone" or "server") || (e is not null && p.Deployment != e.Deployment)) return R("license_wrong_deployment", null, id);
            if (e is not null && p.InstallationId != e.InstallationId) return R("license_wrong_installation", null, id);
            if (e is not null && p.InstallationKey != e.InstallationKeyThumbprint) return R("license_wrong_key_binding", null, id);
            if (!EntitlementPayload.IsId(p.LicenceId) || !EntitlementPayload.IsId(p.ActivationId)) return R("license_malformed", null, id);
            if (e?.ActivationId is not null && p.ActivationId != e.ActivationId) return R("license_wrong_activation", null, id);
            if (p.ShapeError() is not null) return R("license_malformed", null, id);
            if (p.WindowError() is not null) return R("license_window_invalid", null, id);
            var t = p.Typed()!;
            if (e is not null && t.Serial < e.MinSerial) return R("license_downgraded", null, id);
            if (e is not null && (t.Issued > tEff || t.NotBeforeT > tEff + EntitlementPayload.NotBeforeSkew)) return R("license_not_yet_valid", null, id);
            return R("license_valid", p, id);
        }
        catch (Exception) { return R("license_verification_error"); }
    }
}
