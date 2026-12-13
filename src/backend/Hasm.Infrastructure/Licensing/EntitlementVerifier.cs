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

    /// <param name="allowList">Lower-case hex SHA-256 of the EXACT canonical payload bytes of every legitimately issued entitlement of a key marked compromised (4.5; the central service knows every payload it issued). A pair like activationId:serial is NOT enough: the holder of a compromised key could sign any other fields for it (review round 2, High).</param>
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

            // Compromised key: never on a first import (no locally known activation), and only the exact payload bytes the service issued (this also binds installation id, key thumbprint, seats, majors and every other field).
            if (reg.Compromised && (expectation.ActivationId is null || allowList is null || !allowList.Contains(Convert.ToHexString(SHA256.HashData(payloadBytes)).ToLowerInvariant()))) return Refuse("license_key_revoked");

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
            return p.PermanentMajor is >= 1 and <= 99 && p.UpdatesUntil is not null && p.SupportUntil is not null && p.PaidThrough is null && p.ExpiryGraceDays is null && p.VerifyIntervalDays is null && p.OfflineGraceDays is null && p.RenewalNoticeDays is null;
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

/// <summary>What the installation may do. Never data-destroying: ReadOnly keeps sign-in, reading, export, backup, drafts and the licence screens (D-566 3.3 READ-ONLY set); TrialRules means the D-036 limits apply.</summary>
public enum Capability { TrialRules, Full, ReadOnly }

/// <summary>The subscription state table of D-566 section 3.3, evaluated in order (first match).</summary>
public enum SubscriptionState { ReadOnlyExpired, ReadOnlyUnverified, Suspended, ExpiryGrace, VerifyDue, RenewalNotice, Active }

/// <summary>The fields of an already VERIFIED status token (see <see cref="StatusTokenVerifier"/>). Status: good | suspended | cancelled; any other value fails closed to Suspended (read-only, design 3.3 as reconciled by D-569). The binding fields (licence, activation, installation key) are set by the verifier; a token without them (or with ones that differ from the verified entitlement) is IGNORED by <see cref="EntitlementEvaluator"/>, so a new entitlement can never inherit an old or foreign token.</summary>
public sealed record StatusTokenInfo(DateTimeOffset ServerTime, DateTimeOffset PaidThrough, DateTimeOffset CheckAfter, DateTimeOffset OfflineUntil, string Status,
    string? LicenceId = null, string? ActivationId = null, string? InstallationKey = null);

/// <summary>
/// Result of evaluating a file. <see cref="Capability"/> is the ONLY field a caller may use to grant rights: a subscription is Full only in the Active, RenewalNotice, VerifyDue and ExpiryGrace states and a perpetual entitlement only for an entitled build;
/// every other valid-but-restricted case is ReadOnly and every failure is TrialRules. <see cref="NewHighWater"/> is the t_eff the persistence slice must store (never lower than the input).
/// </summary>
public sealed record EntitlementEvaluation(EntitlementBasis Basis, string Code, EntitlementPayload? Entitlement, bool? BuildEntitled, DateTimeOffset NewHighWater, Capability Capability = Capability.TrialRules, SubscriptionState? State = null);

/// <summary>
/// Pure subscription state machine (docs/PHASE-4.2-LICENSING-ARCHITECTURE.md 3.3, slice L5). Total (S-2: exactly one state for every input), monotone in t_eff (S-1: the caller passes t_eff, which never decreases), and it never deletes or locks data (S-3: its only outputs are a state and a capability).
/// Timers: expiryEnd = paidThrough + expiryGraceDays; without a token, the last verification is the entitlement's issuedAt, checkAfter = that + verifyIntervalDays, offlineUntil = checkAfter + offlineGraceDays; a token supplies its own checkAfter/offlineUntil and a later paidThrough (renewal) wins.
/// </summary>
public static class SubscriptionStateMachine
{
    public static SubscriptionState Evaluate(EntitlementPayload e, StatusTokenInfo? token, DateTimeOffset tEff)
    {
        var paid = e.PaidThrough!.Value;
        if (token is not null && token.PaidThrough > paid) paid = token.PaidThrough;
        // saturating date arithmetic: a paidThrough near year 9999 must never make the evaluator throw (it would then fail open or crash); the date simply saturates and the state is still total
        var expiryEnd = SafeAddDays(paid, e.ExpiryGraceDays!.Value);
        var checkAfter = SafeAddDays(e.IssuedAt, e.VerifyIntervalDays!.Value);
        var offlineUntil = SafeAddDays(checkAfter, e.OfflineGraceDays!.Value);
        var status = "good";
        if (token is not null)
        {
            // a token that is internally inconsistent or older than the entitlement's own timers cannot extend anything beyond what it states; an unknown status fails closed
            checkAfter = token.CheckAfter; offlineUntil = token.OfflineUntil; status = token.Status;
            if (!(token.CheckAfter <= token.OfflineUntil)) status = "invalid";
        }
        // A CANCELLED token ends the subscription at ITS OWN paidThrough even when that is EARLIER than the entitlement's (refund or early cancellation; design 3.3): the later-date-wins rule applies to renewals only.
        if (tEff >= expiryEnd || (status == "cancelled" && token is not null && tEff >= token.PaidThrough)) return SubscriptionState.ReadOnlyExpired;
        if (tEff >= offlineUntil) return SubscriptionState.ReadOnlyUnverified;
        if (status != "good" && status != "cancelled") return SubscriptionState.Suspended; // "suspended" and every unknown value; a cancelled subscription keeps FULL until paidThrough
        if (tEff >= paid) return SubscriptionState.ExpiryGrace;
        if (tEff >= checkAfter) return SubscriptionState.VerifyDue;
        if (tEff >= SafeAddDays(paid, -e.RenewalNoticeDays!.Value)) return SubscriptionState.RenewalNotice;
        return SubscriptionState.Active;
    }

    private static DateTimeOffset SafeAddDays(DateTimeOffset t, int days)
    {
        try { return t.AddDays(days); }
        catch (ArgumentOutOfRangeException) { return days >= 0 ? DateTimeOffset.MaxValue : DateTimeOffset.MinValue; }
    }

    public static Capability CapabilityOf(SubscriptionState s) => s is SubscriptionState.ReadOnlyExpired or SubscriptionState.ReadOnlyUnverified or SubscriptionState.Suspended ? Capability.ReadOnly : Capability.Full;
}

/// <summary>Pure evaluation. Never throws; every failure (including a null argument) yields Trial rules with a stable code, never unlimited rights. NO consumer may grant rights from anything but <see cref="EntitlementEvaluation.Capability"/>.</summary>
public static class EntitlementEvaluator
{
    public static EntitlementEvaluation Evaluate(string? file, EntitlementExpectation expectation, BuildInfo build, IReadOnlyList<EntitlementPublicKey> keys, DateTimeOffset now,
        IReadOnlySet<string>? allowList = null, IReadOnlyCollection<string>? reservedKeyFingerprints = null, IEntitlementAuditSink? audit = null, StatusTokenInfo? token = null)
    {
        // EntitlementVerifier.Verify never throws (it catches everything and fails closed), so no second catch exists here (a catch that cannot be reached cannot be tested).
        var v = EntitlementVerifier.Verify(file, expectation, keys, now, allowList, reservedKeyFingerprints, audit);
        if (!v.Valid || v.Entitlement is null || build is null) return new(EntitlementBasis.Trial, v.Valid ? "license_verification_error" : v.Code, null, null, v.EffectiveTime);
        var e = v.Entitlement;
        if (token is not null && (token.LicenceId != e.LicenceId || token.ActivationId != e.ActivationId || token.InstallationKey != e.InstallationKey)) token = null; // unbound or foreign token: never applies (fail closed to the entitlement's own timers)
        if (e.Model == "perpetual")
        {
            var entitled = VersionRule.IsBuildEntitled(e, build) == true;
            return new(EntitlementBasis.Perpetual, entitled ? "license_valid" : "license_version_not_entitled", e, entitled, v.EffectiveTime, entitled ? Capability.Full : Capability.ReadOnly);
        }
        // design 3: t_eff also includes the latest SIGNED server time (the verified token's); only ever raises it
        var tEff = token is not null && token.ServerTime > v.EffectiveTime ? token.ServerTime : v.EffectiveTime;
        var state = SubscriptionStateMachine.Evaluate(e, token, tEff);
        var cap = SubscriptionStateMachine.CapabilityOf(state);
        return new(EntitlementBasis.Subscription, cap == Capability.Full ? "license_valid" : "license_subscription_read_only", e, null, tEff, cap, state);
    }
}
