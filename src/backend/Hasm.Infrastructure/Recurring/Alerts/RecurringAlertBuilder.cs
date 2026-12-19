namespace Hasm.Infrastructure.Recurring.Alerts;

public enum RecurringAlertKind { Failed = 1, RetryExhausted = 2, StaleClaimExpired = 3, AwaitingApproval = 4 }
public enum RecurringAlertSeverity { Info = 1, Warning = 2, Critical = 3 }

/// <summary>An alert record: stable code and message KEY only (the bilingual catalogue is UI). No delivery channel exists here.</summary>
public sealed record RecurringAlert(string Code, string MessageKey, Guid TemplateId, int CycleIndex, RecurringAlertKind Kind, RecurringAlertSeverity Severity, string DedupKey);

/// <summary>An observed run outcome (no free text; failure detail, if any, is an exception TYPE name via <see cref="RecurringAlertBuilder.SafeDetail"/>).</summary>
public sealed record RecurringRunOutcomeFact(Guid TemplateId, int CycleIndex, RecurringAlertKind Kind);

/// <summary>B2-REC-3: pure builder of failure and approval alerts. One alert per (template, cycle, kind) however often built.</summary>
public static class RecurringAlertBuilder
{
    public static RecurringAlertSeverity SeverityOf(RecurringAlertKind kind) => kind switch
    {
        RecurringAlertKind.Failed => RecurringAlertSeverity.Warning,
        RecurringAlertKind.RetryExhausted => RecurringAlertSeverity.Critical,
        RecurringAlertKind.StaleClaimExpired => RecurringAlertSeverity.Warning,
        RecurringAlertKind.AwaitingApproval => RecurringAlertSeverity.Info,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    public static string CodeOf(RecurringAlertKind kind) => kind switch
    {
        RecurringAlertKind.Failed => "recurring_cycle_failed",
        RecurringAlertKind.RetryExhausted => "recurring_retry_exhausted",
        RecurringAlertKind.StaleClaimExpired => "recurring_stale_claim_expired",
        RecurringAlertKind.AwaitingApproval => "recurring_awaiting_approval",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    public static string DedupKey(Guid templateId, int cycleIndex, RecurringAlertKind kind) => $"{templateId:N}:{cycleIndex}:{CodeOf(kind)}";

    /// <summary>Maps an engine event to an alert kind; null for events that raise no alert.</summary>
    public static RecurringAlertKind? KindOf(RecurringCycleEvent evt) => evt switch
    {
        RecurringCycleEvent.Failed => RecurringAlertKind.Failed,
        RecurringCycleEvent.RetryExhausted => RecurringAlertKind.RetryExhausted,
        RecurringCycleEvent.StaleClaimExpired => RecurringAlertKind.StaleClaimExpired,
        _ => null,
    };

    public static RecurringAlert Build(Guid templateId, int cycleIndex, RecurringAlertKind kind)
    {
        if (templateId == Guid.Empty) throw new ArgumentException("recurring_alert_template_invalid", nameof(templateId));
        if (cycleIndex < 0) throw new ArgumentException("recurring_alert_cycle_invalid", nameof(cycleIndex));
        var code = CodeOf(kind);
        return new RecurringAlert(code, "alerts." + code, templateId, cycleIndex, kind, SeverityOf(kind), DedupKey(templateId, cycleIndex, kind));
    }

    /// <summary>Alerts for a batch of facts; duplicates by dedup key collapse to one, order is (template, cycle, kind).</summary>
    public static IReadOnlyList<RecurringAlert> BuildAll(IEnumerable<RecurringRunOutcomeFact> facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        return facts.Select(f => Build(f.TemplateId, f.CycleIndex, f.Kind))
            .GroupBy(a => a.DedupKey).Select(g => g.First())
            .OrderBy(a => a.TemplateId).ThenBy(a => a.CycleIndex).ThenBy(a => a.Kind).ToList();
    }

    /// <summary>The only detail ever carried from a failure: the exception type name (as the scheduler does), never its message.</summary>
    public static string SafeDetail(Exception ex) { ArgumentNullException.ThrowIfNull(ex); return ex.GetType().Name; }
}
