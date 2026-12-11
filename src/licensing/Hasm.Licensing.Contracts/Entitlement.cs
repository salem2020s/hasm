using System.Security.Cryptography;

namespace Hasm.Licensing.Contracts;

/// <summary>HLIC2 entitlement payload (architecture 4.2). All values are strings; empty where a model does not use a field. No customer or personal data.</summary>
public sealed record EntitlementPayload(
    string Format, string Product, string LicenceId, string ActivationId, string Serial, string Model, string Deployment,
    string InstallationId, string InstallationKey, string Edition, string Features, string MaxCompanies, string SeatMode, string Seats,
    string ClientActivation, string PermanentMajor, string UpdatesUntil, string SupportUntil, string PaidThrough,
    string ExpiryGraceDays, string VerifyIntervalDays, string OfflineGraceDays, string RenewalNoticeDays, string IssuedAt, string NotBefore)
{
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

    public static EntitlementPayload? TryParse(byte[] bytes)
    {
        var v = Canon.TryParse(bytes, FieldNames);
        if (v is null) return null;
        return new EntitlementPayload(v[0], v[1], v[2], v[3], v[4], v[5], v[6], v[7], v[8], v[9], v[10], v[11], v[12], v[13], v[14], v[15], v[16], v[17], v[18], v[19], v[20], v[21], v[22], v[23], v[24]);
    }

    /// <summary>Field/model consistency (S7 finding 9: signed enums must be checked). Null when consistent.</summary>
    public string? ConsistencyError()
    {
        if (Format != "2") return "format";
        if (Model is not ("perpetual" or "subscription")) return "model";
        if (Deployment is not ("standalone" or "server")) return "deployment";
        if (SeatMode is not ("named" or "concurrent")) return "seatMode";
        if (ClientActivation is not ("none" or "required")) return "clientActivation";
        if (string.IsNullOrEmpty(Product) || string.IsNullOrEmpty(LicenceId) || string.IsNullOrEmpty(ActivationId) || string.IsNullOrEmpty(InstallationId) || string.IsNullOrEmpty(InstallationKey)) return "binding";
        if (!int.TryParse(Serial, out var s) || s < 1) return "serial";
        var subFields = new[] { PaidThrough, ExpiryGraceDays, VerifyIntervalDays, OfflineGraceDays, RenewalNoticeDays };
        if (Model == "perpetual")
        {
            if (subFields.Any(f => f.Length != 0)) return "perpetual_with_subscription_fields";
            if (!int.TryParse(PermanentMajor, out var m) || m < 1) return "permanentMajor";
            if (UpdatesUntil.Length == 0 || SupportUntil.Length == 0) return "perpetual_dates";
        }
        else
        {
            if (PermanentMajor != "0") return "permanentMajor";
            if (PaidThrough.Length == 0 || subFields.Skip(1).Any(f => !int.TryParse(f, out var d) || d < 0)) return "subscription_fields";
        }
        return null;
    }
}

/// <summary>HSTS2 status token payload (subscription only).</summary>
public sealed record StatusPayload(string Format, string LicenceId, string ActivationId, string InstallationKey, string Status, string ServerTime, string PaidThrough, string CheckAfter, string OfflineUntil)
{
    public static readonly IReadOnlyList<string> FieldNames = ["format", "licenceId", "activationId", "installationKey", "status", "serverTime", "paidThrough", "checkAfter", "offlineUntil"];
    public byte[] ToCanonicalBytes() => Canon.Build(FieldNames.Select((n, i) => (n, new[] { Format, LicenceId, ActivationId, InstallationKey, Status, ServerTime, PaidThrough, CheckAfter, OfflineUntil }[i])).ToArray());
}

/// <summary>Release receipt payload.</summary>
public sealed record ReleaseReceiptPayload(string Format, string LicenceId, string ActivationId, string InstallationKey, string CaseId, string ReleasedAt)
{
    public static readonly IReadOnlyList<string> FieldNames = ["format", "licenceId", "activationId", "installationKey", "caseId", "releasedAt"];
    public byte[] ToCanonicalBytes() => Canon.Build(FieldNames.Select((n, i) => (n, new[] { Format, LicenceId, ActivationId, InstallationKey, CaseId, ReleasedAt }[i])).ToArray());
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
        if (line.Length > MaxLength || !line.StartsWith(prefix, StringComparison.Ordinal)) return false;
        var rest = line[prefix.Length..];
        var dot = rest.IndexOf('.');
        if (dot <= 0) return false;
        var tail = rest[(dot + 1)..];
        var colon = tail.IndexOf(':');
        if (colon <= 0) return false;
        var p = Canon.TryFromB64(rest[..dot]);
        var sig = Canon.TryFromB64(tail[(colon + 1)..]);
        keyId = tail[..colon];
        if (p is null || sig is null || !KeyIds.IsValid(keyId)) return false;
        payload = p; signature = sig;
        return true;
    }
}

public static class KeyIds
{
    public static bool IsValid(string id) => id.Length is >= 1 and <= 32 && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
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
    private readonly Dictionary<string, TrustedKey> map = keys.ToDictionary(k => k.KeyId, StringComparer.Ordinal);
    public TrustedKey? Find(string keyId) => map.GetValueOrDefault(keyId);
}

public sealed record VerifyResult(string? Error, EntitlementPayload? Payload, string? KeyId)
{
    public bool Ok => Error is null;
}

public static class EntitlementVerifier
{
    /// <summary>Verifies an HLIC2 line. A compromised key is accepted only for (activationId, serial) pairs the allow-list admits (architecture 4.5).</summary>
    public static VerifyResult Verify(string line, IPublicKeySet keys, Func<string, int, bool>? compromisedAllowList = null)
    {
        if (!Envelopes.TryDecode(Envelopes.EntitlementPrefix, line, out var payload, out var keyId, out var sig)) return new("license_malformed", null, null);
        var key = keys.Find(keyId);
        if (key is null) return new("license_unknown_key", null, keyId);
        if (!P256.Verify(key.Spki, Canon.Message(SigningDomains.Entitlement, payload), sig)) return new("license_signature_invalid", null, keyId);
        var p = EntitlementPayload.TryParse(payload);
        if (p is null) return new("license_malformed", null, keyId);
        if (p.ConsistencyError() is { } e) return new("license_inconsistent:" + e, null, keyId);
        if (key.State == KeyState.Compromised && !(compromisedAllowList?.Invoke(p.ActivationId, int.Parse(p.Serial)) ?? false)) return new("license_key_compromised", null, keyId);
        return new(null, p, keyId);
    }
}
