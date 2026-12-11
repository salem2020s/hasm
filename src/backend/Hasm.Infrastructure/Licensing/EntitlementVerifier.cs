using System.Globalization;
using System.Security.Cryptography;

namespace Hasm.Infrastructure.Licensing;

/// <summary>
/// Pure verifier of a signed entitlement v2 file (docs/PHASE-4.2-LICENSING-ARCHITECTURE.md 4.2, 4.3 steps 1, 2 and 4; D-566). Proof of possession of the installation key (step 3) belongs to the installation-identity slice (L2) and the caller.
/// Fail closed: any malformed element, invalid key set, unknown or compromised key, bad signature, failed binding or inconsistent field refuses the file; the caller then applies Trial rules. No state, no I/O, no exception text or key material in any result.
/// Time uses t_eff = max(clock, persisted high-water) (3): there is NO clock-regression refusal (a moved-back clock gains nothing); issuedAt gets no skew, notBefore 60 s.
/// </summary>
public static class EntitlementVerifier
{
    public static readonly TimeSpan NotBeforeSkew = TimeSpan.FromSeconds(60);
    private const string P256Oid = "1.2.840.10045.3.1.7";

    /// <param name="allowList">Signed (activationId + ":" + serial) pairs accepted from a key marked compromised (4.5).</param>
    /// <param name="reservedKeyFingerprints">Lower-case hex SHA-256 SPKI fingerprints of keys of OTHER purposes (e.g. DR custodian keys); a verification key equal to one of them is refused.</param>
    public static EntitlementVerdict Verify(string? file, EntitlementExpectation expectation, IReadOnlyList<EntitlementPublicKey> keys, DateTimeOffset now,
        IReadOnlySet<string>? allowList = null, IReadOnlyCollection<string>? reservedKeyFingerprints = null, IEntitlementAuditSink? audit = null)
    {
        string? serial = null, keyId = null;
        var tEff = now;
        EntitlementVerdict Done(EntitlementVerdict v)
        {
            try { audit?.Record(v.Code, serial, keyId); } catch (Exception) { /* a failing sink never changes or breaks a verdict */ }
            return v;
        }
        EntitlementVerdict Refuse(string code) => Done(EntitlementVerdict.Refused(code, tEff));
        try
        {
            if (expectation is null || keys is null) return Refuse("license_verification_error");
            tEff = EffectiveTime.Compute(now, expectation.HighWater);
            if (!ExpectationComplete(expectation)) return Refuse("license_expectation_invalid");
            if (file is null || file.Length == 0 || file.Length > EntitlementCodec.MaxFileLength || !file.StartsWith(EntitlementCodec.Prefix, StringComparison.Ordinal)) return Refuse("license_malformed");
            var parts = file[EntitlementCodec.Prefix.Length..].Split('.');
            if (parts.Length != 2) return Refuse("license_malformed");
            if (!EntitlementCodec.TryBase64UrlDecode(parts[0], out var payloadBytes) || !EntitlementCodec.TryDecode(payloadBytes, out var p)) return Refuse("license_malformed");
            var c = parts[1].IndexOf(':');
            if (c <= 0 || !EntitlementCodec.IsKeyId(parts[1][..c]) || !EntitlementCodec.TryBase64UrlDecode(parts[1][(c + 1)..], out var sig) || sig.Length != EntitlementCodec.SignatureLength) return Refuse("license_malformed");
            var id = parts[1][..c];
            if (!EntitlementCodec.IsLowS(sig)) return Refuse("license_signature_invalid");

            // The embedded key set is validated as a whole, deterministically: an invalid id (for example one containing '.') or a duplicate id makes the set unusable (fail closed), never silently skipped.
            if (keys.Any(k => k is null || !EntitlementCodec.IsKeyId(k.KeyId ?? "")) || keys.Select(k => k.KeyId).Distinct(StringComparer.Ordinal).Count() != keys.Count) return Refuse("license_key_invalid");
            var reg = keys.FirstOrDefault(k => string.Equals(k.KeyId, id, StringComparison.Ordinal));
            if (reg is null) return Refuse("license_unknown_key");
            using var ecdsa = ImportP256(reg.SubjectPublicKeyInfo);
            if (ecdsa is null) return Refuse("license_key_invalid");
            if (reservedKeyFingerprints is not null && reservedKeyFingerprints.Contains(EntitlementCodec.PublicKeyFingerprint(ecdsa), StringComparer.OrdinalIgnoreCase)) return Refuse("license_key_invalid");
            if (!ecdsa.VerifyData(EntitlementCodec.SigningInput(payloadBytes), sig, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)) return Refuse("license_signature_invalid");
            keyId = id; serial = EntitlementCodec.AuditSafe(p.Serial.ToString(CultureInfo.InvariantCulture)); // authenticated from here on

            if (reg.Compromised && (allowList is null || !allowList.Contains(p.ActivationId + ":" + p.Serial.ToString(CultureInfo.InvariantCulture)))) return Refuse("license_key_revoked");

            // Semantic checks, only after authenticity. Every expectation part is compared with a SIGNED field.
            if (p.Product != EntitlementCodec.ProductName || p.Product != expectation.Product) return Refuse("license_wrong_product");
            if (p.Edition.Length is 0 or > 32 || p.Edition != expectation.Edition) return Refuse("license_wrong_edition");
            if (!EntitlementCodec.Deployments.Contains(p.Deployment) || p.Deployment != expectation.Deployment) return Refuse("license_wrong_deployment");
            if (p.InstallationId != expectation.InstallationId) return Refuse("license_wrong_installation");
            if (p.InstallationKey != expectation.InstallationKeyThumbprint) return Refuse("license_wrong_key_binding");
            if (!IsId(p.LicenceId) || !IsId(p.ActivationId)) return Refuse("license_malformed");
            if (expectation.ActivationId is not null && p.ActivationId != expectation.ActivationId) return Refuse("license_wrong_activation");
            if (!Shape(p)) return Refuse("license_malformed");
            if (!(p.IssuedAt <= p.NotBefore)) return Refuse("license_window_invalid");
            if (p.Model == "subscription" && !(p.NotBefore < p.PaidThrough!.Value)) return Refuse("license_window_invalid");
            if (p.Serial < expectation.MinSerial) return Refuse("license_downgraded");
            if (p.IssuedAt > tEff || p.NotBefore > tEff + NotBeforeSkew) return Refuse("license_not_yet_valid");
            return Done(new EntitlementVerdict(true, "license_valid", p, tEff));
        }
        catch (Exception) { return Refuse("license_verification_error"); }
    }

    private static bool ExpectationComplete(EntitlementExpectation e) =>
        e.Product.Length > 0 && e.Edition.Length > 0 && e.Deployment.Length > 0 && e.InstallationId.Length > 0 && IsThumbprint(e.InstallationKeyThumbprint) && (e.ActivationId is null || e.ActivationId.Length > 0) && e.MinSerial >= 0;

    private static bool IsThumbprint(string s) => s.Length == 64 && s.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
    private static bool IsId(string s) => s.Length is >= 8 and <= 64 && s.All(c => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '_');

    private static bool Shape(EntitlementPayload p)
    {
        if (!EntitlementCodec.Models.Contains(p.Model) || !EntitlementCodec.SeatModes.Contains(p.SeatMode) || !EntitlementCodec.ClientActivations.Contains(p.ClientActivation)) return false;
        if (p.Serial < 1 || p.Seats is < 1 or > EntitlementCodec.MaxSeats || p.MaxCompanies is < 1 or > EntitlementCodec.MaxCompanies) return false;
        if (!FeaturesOk(p.Features)) return false;
        if (p.Model == "perpetual")
            return p.PermanentMajor is >= 1 and <= 99 && p.PaidThrough is null && p.ExpiryGraceDays is null && p.VerifyIntervalDays is null && p.OfflineGraceDays is null && p.RenewalNoticeDays is null;
        return p.PermanentMajor == 0 && p.UpdatesUntil is null && p.SupportUntil is null && p.PaidThrough is not null
            && p.ExpiryGraceDays is >= 0 and <= EntitlementCodec.MaxDays && p.VerifyIntervalDays is >= 1 and <= EntitlementCodec.MaxDays
            && p.OfflineGraceDays is >= 0 and <= EntitlementCodec.MaxDays && p.RenewalNoticeDays is >= 0 and <= EntitlementCodec.MaxDays;
    }

    /// <summary>Sorted (ordinal), unique, comma-joined codes of [a-z0-9_] (1..32 each); the empty string means no optional feature.</summary>
    private static bool FeaturesOk(string f)
    {
        if (f.Length == 0) return true;
        if (f.Length > 1024) return false;
        var items = f.Split(',');
        if (items.Any(i => i.Length is 0 or > 32 || !i.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '_'))) return false;
        for (var i = 1; i < items.Length; i++) if (string.CompareOrdinal(items[i - 1], items[i]) >= 0) return false;
        return true;
    }

    private static ECDsa? ImportP256(byte[] spki)
    {
        ECDsa? e = null;
        try
        {
            e = ECDsa.Create();
            e.ImportSubjectPublicKeyInfo(spki, out var read);
            if (read != spki.Length || e.ExportParameters(false).Curve.Oid?.Value != P256Oid) { e.Dispose(); return null; }
            return e;
        }
        catch (CryptographicException) { e?.Dispose(); return null; }
        catch (ArgumentException) { e?.Dispose(); return null; }
    }
}

public enum EntitlementBasis
{
    /// <summary>No valid entitlement: Trial rules (D-036). Whether an over-limit installation is read-only is the enforcement slice's decision (D-566 3.1).</summary>
    Trial,
    Perpetual,
    Subscription
}

/// <summary>Result of evaluating a file: the basis, the stable code, the verified entitlement, the version verdict (perpetual only; null for subscription, decided by the state machine) and the high-water the persistence slice must store (never lower than the input).</summary>
public sealed record EntitlementEvaluation(EntitlementBasis Basis, string Code, EntitlementPayload? Entitlement, bool? BuildEntitled, DateTimeOffset NewHighWater);

/// <summary>Pure evaluation. Never throws; every failure (including a null argument) yields Trial rules with a stable code, never unlimited rights.</summary>
public static class EntitlementEvaluator
{
    public static EntitlementEvaluation Evaluate(string? file, EntitlementExpectation expectation, BuildInfo build, IReadOnlyList<EntitlementPublicKey> keys, DateTimeOffset now,
        IReadOnlySet<string>? allowList = null, IReadOnlyCollection<string>? reservedKeyFingerprints = null, IEntitlementAuditSink? audit = null)
    {
        // EntitlementVerifier.Verify never throws (it catches everything and fails closed), VersionRule has no failure path, so no second catch exists here (a catch that cannot be reached cannot be tested).
        var v = EntitlementVerifier.Verify(file, expectation, keys, now, allowList, reservedKeyFingerprints, audit);
        if (!v.Valid || v.Entitlement is null || build is null) return new(EntitlementBasis.Trial, v.Valid ? "license_verification_error" : v.Code, null, null, v.EffectiveTime);
        var e = v.Entitlement;
        return new(e.Model == "perpetual" ? EntitlementBasis.Perpetual : EntitlementBasis.Subscription, "license_valid", e, VersionRule.IsBuildEntitled(e, build), v.EffectiveTime);
    }
}
