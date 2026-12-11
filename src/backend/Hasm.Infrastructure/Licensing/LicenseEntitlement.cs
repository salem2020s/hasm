namespace Hasm.Infrastructure.Licensing;

public enum EntitlementMode
{
    /// <summary>Trial limits (D-036): the fail-closed state for a missing, unknown, expired-and-refused, tampered or unentitled licence.</summary>
    Trial,
    /// <summary>A valid licence in force: licensed seats, full edition.</summary>
    Licensed,
    /// <summary>Subscription expired: read and export only, drafts kept (SRS 15, 19.6); post/approve refused by the later enforcement slice.</summary>
    ReadOnly
}

/// <summary>D-036 Trial limits. The only place the numbers live.</summary>
public static class TrialLimits
{
    public const int Companies = 1, Users = 2, Branches = 1, Warehouses = 1, PostedBusinessTransactions = 100;
}

/// <summary>
/// The result of evaluating a licence file. <paramref name="Seats"/> is the Trial user limit in Trial mode. <paramref name="NewHighWater"/> is the value the (future) persistence slice must store: never moves backwards,
/// and is only advanced from a licence that verified. <paramref name="Code"/> is a stable reason code (never free text).
/// </summary>
public sealed record Entitlement(EntitlementMode Mode, string Code, int Seats, string? SeatMode, long Serial, bool MaintenanceActive, DateTimeOffset? SubscriptionEnd, DateTimeOffset? MaintenanceEnd, DateTimeOffset NewHighWater)
{
    public bool IsTrial => Mode == EntitlementMode.Trial;
    public bool PostingAllowed => Mode != EntitlementMode.ReadOnly;
}

/// <summary>Supported-version window: 36 months of security/defect support per supported major (SRS 15); the notice period is a later slice.</summary>
public static class SupportWindow
{
    public const int Months = 36;
    public static DateTimeOffset EndOf(DateTimeOffset majorReleasedAt) => majorReleasedAt.AddMonths(Months);
    public static bool IsSupported(DateTimeOffset majorReleasedAt, DateTimeOffset now) => now < EndOf(majorReleasedAt);
}

/// <summary>
/// Pure entitlement evaluation (annual/perpetual, maintenance, D-233) that FAILS CLOSED to Trial. Unknown/tampered/foreign/downgraded/regressed-clock file -> Trial with the verifier's code, never unlimited.
/// Subscription: valid until SubscriptionEnd, then ReadOnly (never posting). Perpetual: never read-only; the app major is entitled when it is an owned major (AppMajor &lt;= OwnedMajor) or maintenance is active (now &lt; MaintenanceEnd);
/// an expired maintenance never disables an owned version (D-233), while a newer unentitled major falls to Trial with <c>license_version_not_entitled</c>.
/// </summary>
public static class LicenseEvaluator
{
    public static Entitlement Evaluate(string? file, LicenseExpectation expectation, IReadOnlyList<LicensePublicKey> keys, DateTimeOffset now, IReadOnlyCollection<string>? reservedKeyFingerprints = null, ILicenseAuditSink? audit = null)
    {
        var hw = Max(expectation.HighWater, null, now);
        Entitlement Trial(string code) => new(EntitlementMode.Trial, code, TrialLimits.Users, null, 0, false, null, null, hw);
        LicenseVerdict v;
        try { v = LicenseVerifier.Verify(file, expectation, keys, now, reservedKeyFingerprints, audit); }
        catch (Exception) { return Trial("license_verification_error"); }
        if (!v.Valid || v.License is null)
            // A regressed clock never lowers the stored high-water mark.
            return Trial(string.IsNullOrEmpty(v.Code) ? "license_verification_error" : v.Code);
        var l = v.License;
        hw = Max(expectation.HighWater, l.IssuedAt, now);
        if (l.Kind == "subscription")
        {
            var end = l.SubscriptionEnd!.Value;
            return now < end
                ? new(EntitlementMode.Licensed, "license_active", l.Seats, l.SeatMode, l.Serial, true, end, null, hw)
                : new(EntitlementMode.ReadOnly, "license_subscription_expired", l.Seats, l.SeatMode, l.Serial, false, end, null, hw);
        }
        var mEnd = l.MaintenanceEnd!.Value;
        var maint = now < mEnd;
        if (expectation.AppMajor > l.OwnedMajor && !maint) return Trial("license_version_not_entitled");
        return new(EntitlementMode.Licensed, maint ? "license_active" : "license_maintenance_expired", l.Seats, l.SeatMode, l.Serial, maint, null, mEnd, hw);
    }

    private static DateTimeOffset Max(DateTimeOffset? stored, DateTimeOffset? licenceIssued, DateTimeOffset now)
    {
        var m = now;
        if (stored is { } s && s > m) m = s;
        if (licenceIssued is { } i && i > m) m = i;
        return m;
    }
}
