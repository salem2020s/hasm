using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Infrastructure.Recurring;

/// <summary>
/// Result of <see cref="RecurringRunEngine.RequeueAsync"/>. <see cref="Requeued"/> is true when the failed run was moved back through the ledger's retry (one attempt consumed) and the document factory was asked once;
/// <see cref="Outcome"/> then carries the cycle result (Produced or Failed). A refusal carries only an EXISTING stable code and writes nothing.
/// </summary>
public sealed record RecurringRequeueResult(bool Requeued, ConfigStatus Status, string? Code, RecurringCycleOutcome? Outcome)
{
    public static RecurringRequeueResult Refused(ConfigStatus status, string code) => new(false, status, code, null);
}

/// <summary>
/// T-PRT-002 remainder (D-663, bounded idempotent retry): the pure decision of a manual requeue of a Failed run. Refusal codes are the existing ones only
/// (<c>recurring_run_invalid</c>, <c>recurring_factory_not_registered</c>, <c>recurring_template_paused</c>, <c>recurring_run_not_found</c>, <c>revision_mismatch</c>, <c>recurring_run_not_failed</c>, <c>recurring_retry_exhausted</c>).
/// A Claimed run (even a stale one) is never requeued here: the engine's pass expires stale claims, so the real failure reason is kept. Nothing here creates, posts or approves a document.
/// </summary>
public static class RecurringRunRequeue
{
    /// <summary>The refusal for <paramref name="run"/> or null when it may be requeued. Attempts never exceed <see cref="RecurringRunPolicy.MaxAttempts"/>: a run at the bound is refused.</summary>
    public static RecurringRequeueResult? Refusal(RecurringRunView? run, long expectedRevision, RecurringRunPolicy policy)
    {
        if (run is null) return RecurringRequeueResult.Refused(ConfigStatus.NotFound, "recurring_run_not_found");
        if (run.Revision != expectedRevision) return RecurringRequeueResult.Refused(ConfigStatus.PreconditionFailed, "revision_mismatch");
        if (run.Status != RecurringRunStatus.Failed) return RecurringRequeueResult.Refused(ConfigStatus.Conflict, "recurring_run_not_failed");
        if (run.Attempt >= policy.MaxAttempts) return RecurringRequeueResult.Refused(ConfigStatus.Conflict, "recurring_retry_exhausted");
        return null;
    }
}
