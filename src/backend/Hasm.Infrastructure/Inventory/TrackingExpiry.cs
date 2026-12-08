namespace Hasm.Infrastructure.Inventory;

/// <summary>Derived expiry state of a lot or serial (Phase 3.8C S3a, CQ-3/CQ-5); never stored.</summary>
internal enum TrackingExpiryState { Valid = 0, ExpiringSoon = 1, Expired = 2 }

/// <summary>
/// Phase 3.8C S3a expiry rules as approved (CQ-3, CQ-5, CQ-6). Expired means: the LATER of the effective date of the operation and the posting date is on or after the expiry date. No override exists. A date without an expiry never expires.
/// The posting date is the UTC date of the posting instant (the application clock; the company has no separate calendar zone setting in the approved text).
/// </summary>
internal static class TrackingExpiry
{
    internal static DateOnly OperativeDate(DateOnly effective, DateTime postedAtUtc)
    {
        var posting = DateOnly.FromDateTime(postedAtUtc);
        return effective > posting ? effective : posting;
    }

    internal static bool IsExpired(DateOnly? expiresOn, DateOnly operativeDate) => expiresOn is { } e && operativeDate >= e;

    /// <summary>Valid, expiring within <paramref name="windowDays"/> days (the expiry date is after the operative date but not later than operative + window), or expired.</summary>
    internal static TrackingExpiryState StateOf(DateOnly? expiresOn, DateOnly operativeDate, int windowDays)
    {
        if (expiresOn is not { } e) return TrackingExpiryState.Valid;
        if (operativeDate >= e) return TrackingExpiryState.Expired;
        return windowDays > 0 && e <= operativeDate.AddDays(windowDays) ? TrackingExpiryState.ExpiringSoon : TrackingExpiryState.Valid;
    }
}
