namespace Hasm.Infrastructure.Approvals;

/// <summary>Why an emergency-session request was decided as it was (stable codes; audit and alert text carry these, never a secret).</summary>
public enum EmergencyGateDecision { NotEmergency, Allowed, DeniedNoPermission, DeniedNeverAllowed, DeniedNotOnAllowList, DeniedWindowClosed }

/// <summary>
/// INERT, pure enforcement logic for the emergency session (T-IDN-002; docs/PHASE-4.1.md section 8 M5; docs/evidence/idn-002/REQUESTS.md R-3, R-4). Nothing in production calls it yet: it is not registered, no route uses it,
/// and the emergency account cannot be opened until the DR verifier exists (R-1). It fixes the fail-closed rules so the later wiring slice only maps routes to logical permission codes.
/// Rules: a session that is not flagged is not this gate's concern; a flagged session needs a non-empty logical permission that is on <see cref="EmergencyAccessPolicy.AllowedPermissions"/>, is not on
/// <see cref="EmergencyAccessPolicy.NeverAllowed"/>, and an activation window that is still open (fail closed on a missing, past or over-long window).
/// </summary>
public static class EmergencySessionGate
{
    public static EmergencyGateDecision Evaluate(bool sessionIsEmergency, string? logicalPermission, DateTimeOffset? windowEnd, DateTimeOffset now)
    {
        if (!sessionIsEmergency) return EmergencyGateDecision.NotEmergency;
        if (!EmergencyWindow.IsOpen(windowEnd, now)) return EmergencyGateDecision.DeniedWindowClosed;
        if (string.IsNullOrWhiteSpace(logicalPermission)) return EmergencyGateDecision.DeniedNoPermission;
        if (EmergencyAccessPolicy.NeverAllowed.Contains(logicalPermission, StringComparer.Ordinal)) return EmergencyGateDecision.DeniedNeverAllowed;
        return EmergencyAccessPolicy.IsAllowed(logicalPermission) ? EmergencyGateDecision.Allowed : EmergencyGateDecision.DeniedNotOnAllowList;
    }

    /// <summary>True only when the request may proceed (a non-emergency session is decided elsewhere, so it is not "allowed" by this gate).</summary>
    public static bool Permits(EmergencyGateDecision d) => d == EmergencyGateDecision.Allowed;
}

/// <summary>Pure window rule of the emergency account: open strictly before its recorded end, closed at the end instant and for a missing end (fail closed).</summary>
public static class EmergencyWindow
{
    public static bool IsOpen(DateTimeOffset? end, DateTimeOffset now) =>
        end is { } e && now < e && e - now <= TimeSpan.FromMinutes(EmergencyAccountService.MaxMinutes);

    /// <summary>The end of a window opened at <paramref name="start"/> for <paramref name="minutes"/>; null when the minutes are outside the 1..120 cap (no extension, no zero window).</summary>
    public static DateTimeOffset? EndFor(DateTimeOffset start, int minutes) =>
        minutes is >= EmergencyAccountService.MinMinutes and <= EmergencyAccountService.MaxMinutes && start <= DateTimeOffset.MaxValue.AddMinutes(-EmergencyAccountService.MaxMinutes) ? start.AddMinutes(minutes) : null;
}

public enum EmergencyLoginOutcome { Succeeded, WrongPassword, WrongSecondFactor, RefusedDisabled, RefusedWindowClosed }

/// <summary>An alert about one login attempt on the emergency account. Ids and stable codes only: no login text, password, code, token, address or secret.</summary>
public sealed record EmergencyLoginAlert(Guid UserId, EmergencyLoginOutcome Outcome, DateTimeOffset AtUtc);

/// <summary>Port: delivers the alert to administrators (in-app notice, later other channels). Implementations may throw; the monitor contains it.</summary>
public interface IEmergencyAlertSink
{
    Task DeliverAsync(EmergencyLoginAlert alert, CancellationToken ct);
}

/// <summary>
/// INERT hook (R-7a): every attempt on a flagged account raises an alert, success or failure. A sink failure never changes the login decision (the caller decides on credentials alone) and is reported by the return value so it is
/// never silent. A non-emergency account raises nothing. No audit code is allocated here: the audit write stays with the wiring slice.
/// </summary>
public sealed class EmergencyLoginMonitor(IEmergencyAlertSink sink, TimeProvider clock)
{
    private readonly IEmergencyAlertSink sink = sink ?? throw new ArgumentNullException(nameof(sink));
    private readonly TimeProvider clock = clock ?? throw new ArgumentNullException(nameof(clock));

    /// <summary>Returns true when no alert was needed or the alert was delivered; false when delivery failed.</summary>
    public async Task<bool> OnLoginAttemptAsync(Guid userId, bool accountIsEmergency, EmergencyLoginOutcome outcome, CancellationToken ct = default)
    {
        if (!accountIsEmergency) return true;
        try { await sink.DeliverAsync(new EmergencyLoginAlert(userId, outcome, clock.GetUtcNow()), ct); return true; }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception e) when (e is OperationCanceledException or InvalidOperationException or IOException or TimeoutException or HttpRequestException or Npgsql.NpgsqlException or System.Data.Common.DbException) { return false; }
    }
}
