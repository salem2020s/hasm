using Hasm.Infrastructure.Recurring.Alerts;

namespace Hasm.Infrastructure.Recurring;

/// <summary>Result of the derived alert projection. Exactly one of <see cref="RefusalCode"/> or the lists is meaningful.</summary>
public sealed record RecurringAlertProjectionResult(IReadOnlyList<RecurringAlert> Alerts, int TotalDerived, IReadOnlyList<string> NotDerivable, string? RefusalCode)
{
    public bool IsOk => RefusalCode is null;
}

/// <summary>
/// M2-REC-04R (owner decision D-673): READ-ONLY derivation of <see cref="RecurringAlert"/>s from the durable run-ledger facts, with the existing builder and dedup key. No write, no table, no delivery channel, no Inbox type and NO
/// durable once-per-key claim: the same facts always derive the same alerts (the Inbox mapping is Cloud/Codex, N-10a). Rules: a Failed row is <c>Failed</c>, or <c>RetryExhausted</c> once its <c>Attempt</c> reaches the policy <c>MaxAttempts</c>;
/// a Claimed row whose age reaches the policy stale-claim span is <c>StaleClaimExpired</c> (the engine's own rule); a Produced row gives none. Alerts that durable facts cannot prove (transient failures, awaiting approval)
/// are NOT claimed and are named in <see cref="RecurringAlertProjectionResult.NotDerivable"/>. INERT: nothing registers it.
/// </summary>
public sealed class Master2RecurringAlertProjection(IRecurringRunStore runs, RecurringRunPolicy policy, TimeProvider? clock = null)
{
    public const int MaxTemplatesPerRequest = 200;
    public const int MaxPageSize = 200;
    /// <summary>L-04 (full review): the alerts derived for ONE template are bounded, so the derived set is at most templates x this cap; a template above the cap is refused, never truncated.</summary>
    public const int MaxAlertsPerTemplate = 1000;
    public const string TooManyAlertsForTemplate = "recurring_alert_projection_too_many_alerts_for_template";
    public const string TooManyTemplates = "recurring_alert_projection_too_many_templates";
    public const string PageTooLarge = "recurring_alert_projection_page_too_large";
    public const string RequestInvalid = "recurring_alert_projection_request_invalid";
    public const string PolicyInvalid = "recurring_alert_projection_policy_invalid";
    public const string RunFactInvalid = "recurring_alert_projection_run_fact_invalid";
    public const string NotDerivableTransient = "transient_failure_not_durable";
    public const string NotDerivableAwaitingApproval = "awaiting_approval_not_durable";

    private static readonly string[] NotDerivableKinds = [NotDerivableTransient, NotDerivableAwaitingApproval];
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    /// <summary>Derives the alerts of the given templates of ONE company, ordered by (template, cycle, kind) and paged. A request above a cap is refused, never clamped.</summary>
    public async Task<RecurringAlertProjectionResult> ProjectAsync(Guid companyId, IReadOnlyList<Guid> templateIds, int offset, int limit, CancellationToken ct)
    {
        if (companyId == Guid.Empty || templateIds is null || templateIds.Count == 0 || templateIds.Any(t => t == Guid.Empty) || offset < 0 || limit < 1) return Refuse(RequestInvalid);
        if (templateIds.Count > MaxTemplatesPerRequest) return Refuse(TooManyTemplates);
        if (limit > MaxPageSize) return Refuse(PageTooLarge);
        if (!policy.IsValid) return Refuse(PolicyInvalid);

        var now = _clock.GetUtcNow();
        var derived = new List<RecurringAlert>();
        foreach (var templateId in templateIds.Distinct())
        {
            var rows = await runs.ListAsync(companyId, templateId, ct);
            var forTemplate = 0;
            foreach (var row in rows)
            {
                if (row.TemplateId != templateId || row.CycleIndex < 0) return Refuse(RunFactInvalid);   // a row of another template is never trusted
                if (KindOf(row, now) is not { } kind) continue;
                if (++forTemplate > MaxAlertsPerTemplate) return Refuse(TooManyAlertsForTemplate);
                derived.Add(RecurringAlertBuilder.Build(templateId, row.CycleIndex, kind));
            }
        }
        var ordered = derived.GroupBy(a => a.DedupKey).Select(g => g.First())
            .OrderBy(a => a.TemplateId).ThenBy(a => a.CycleIndex).ThenBy(a => (int)a.Kind).ToList();
        return new RecurringAlertProjectionResult(ordered.Skip(offset).Take(limit).ToList(), ordered.Count, NotDerivableKinds, null);
    }

    private RecurringAlertKind? KindOf(RecurringRunView row, DateTimeOffset now) => row.Status switch
    {
        RecurringRunStatus.Failed => row.Attempt >= policy.MaxAttempts ? RecurringAlertKind.RetryExhausted : RecurringAlertKind.Failed,
        RecurringRunStatus.Claimed => now - row.ClaimedAtUtc >= policy.StaleClaim ? RecurringAlertKind.StaleClaimExpired : null,
        _ => null,
    };

    private static RecurringAlertProjectionResult Refuse(string code) => new([], 0, [], code);
}
