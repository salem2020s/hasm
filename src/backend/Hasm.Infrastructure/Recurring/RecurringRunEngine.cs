using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Infrastructure.Recurring;

/// <summary>The ledger operations the engine needs. <see cref="RecurringRunLedgerStore"/> adapts the PostgreSQL ledger service; tests use an in-memory store with the same unique (template, cycle) semantics.</summary>
public interface IRecurringRunStore
{
    Task<IReadOnlyList<RecurringRunView>> ListAsync(Guid companyId, Guid templateId, CancellationToken ct);
    Task<ConfigResult<RecurringRunClaim>> ClaimAsync(Guid actor, Guid companyId, Guid templateId, RecurrenceRule rule, int cycleIndex, DateOnly today, CancellationToken ct);
    Task<ConfigResult<RecurringRunView>> CompleteAsync(Guid actor, Guid companyId, Guid runId, long expectedRevision, string documentType, Guid documentId, CancellationToken ct);
    Task<ConfigResult<RecurringRunView>> FailAsync(Guid actor, Guid companyId, Guid runId, long expectedRevision, string reason, CancellationToken ct);
    Task<ConfigResult<RecurringRunView>> RetryAsync(Guid actor, Guid companyId, Guid runId, long expectedRevision, CancellationToken ct);
}

/// <summary>What the factory is asked to create for one claimed cycle. <see cref="IdempotencyKey"/> is stable per (template, cycle) and must be used by the factory to make its own creation duplicate-safe.</summary>
public sealed record RecurringDocumentRequest(Guid CompanyId, Guid TemplateId, int CycleIndex, DateOnly CycleDate, int Attempt, string IdempotencyKey);

/// <summary>A factory outcome. A success must carry a document type and id; anything else is treated as a failure (fail closed).</summary>
public sealed record RecurringDocumentOutcome(bool Succeeded, string? DocumentType, Guid? DocumentId, string? FailureReason)
{
    public static RecurringDocumentOutcome Success(string documentType, Guid documentId) => new(true, documentType, documentId, null);
    public static RecurringDocumentOutcome Failure(string reason) => new(false, null, null, reason);
}

/// <summary>The document-factory seam. Production registers NONE: <see cref="UnregisteredRecurringDocumentFactory"/> is the default and the engine then claims nothing.</summary>
public interface IRecurringDocumentFactory
{
    bool IsRegistered { get; }
    Task<RecurringDocumentOutcome> CreateAsync(RecurringDocumentRequest request, CancellationToken ct);
}

public sealed class UnregisteredRecurringDocumentFactory : IRecurringDocumentFactory
{
    public bool IsRegistered => false;
    public Task<RecurringDocumentOutcome> CreateAsync(RecurringDocumentRequest request, CancellationToken ct) =>
        Task.FromResult(RecurringDocumentOutcome.Failure("recurring_factory_not_registered"));
}

public enum RecurringCycleEvent { Claimed, Produced, Failed, Retried, SkippedBeyondWindow, RetryExhausted, StaleClaimExpired }

/// <summary>Observer hook for audit/metrics beyond the ledger's own transactional audit events. Must not throw; exceptions from it are swallowed so an observer can never change a run outcome.</summary>
public interface IRecurringRunObserver
{
    void Observe(RecurringCycleEvent evt, Guid companyId, Guid templateId, int cycleIndex, string? detail);
}

public sealed class NullRecurringRunObserver : IRecurringRunObserver
{
    public static readonly NullRecurringRunObserver Instance = new();
    public void Observe(RecurringCycleEvent evt, Guid companyId, Guid templateId, int cycleIndex, string? detail) { }
}

/// <summary>Engine limits. Defaults are conservative: no back-fill beyond the cycle date's own day (window 0), 3 attempts, 31 cycles per pass.</summary>
public sealed record RecurringRunPolicy(int CatchUpWindowDays = 0, int MaxCyclesPerPass = 31, int MaxAttempts = 3, TimeSpan? StaleClaimAfter = null, int MaxScan = 100_000)
{
    public TimeSpan StaleClaim => StaleClaimAfter ?? TimeSpan.FromMinutes(30);
    public bool IsValid => CatchUpWindowDays is >= 0 and <= 3660 && MaxCyclesPerPass is >= 1 and <= 1000 && MaxAttempts is >= 1 and <= 20 && StaleClaim > TimeSpan.Zero && MaxScan is >= 1 and <= 1_000_000;
}

/// <summary>One template as the engine sees it. Pause state is a value here (schema 0073 has no template table): <see cref="Pause"/> and <see cref="Resume"/> return new values and never lose cycles; on resume the policy window bounds what is back-filled.</summary>
public sealed record RecurringTemplateState(Guid TemplateId, RecurrenceRule Rule, string TimeZoneId, bool Paused = false)
{
    public RecurringTemplateState Pause() => this with { Paused = true };
    public RecurringTemplateState Resume() => this with { Paused = false };
}

public enum RecurringPassStatus { Completed, Paused, FactoryNotRegistered, InvalidInput, InvalidTimeZone, ScanLimitExceeded }

public enum RecurringCycleResult { Produced, Failed, AlreadyClaimed, InFlight, SkippedBeyondWindow, RetryExhausted, DeferredByPassCap }

public sealed record RecurringCycleOutcome(int CycleIndex, DateOnly CycleDate, RecurringCycleResult Result, string? Detail = null);

public sealed record RecurringPassResult(RecurringPassStatus Status, DateOnly? Today, IReadOnlyList<RecurringCycleOutcome> Cycles)
{
    public static RecurringPassResult Stop(RecurringPassStatus status, DateOnly? today = null) => new(status, today, []);
}

/// <summary>
/// Phase 3.21: the run engine over the ledger. INERT and UNWIRED: no host, no scheduler, no document type is registered, nothing is created, posted or approved. It computes the due cycles from the schedule in the company's
/// time zone, claims each cycle through the ledger (PostgreSQL's unique (template, cycle) makes the claim duplicate-safe across workers), asks the injected factory for the document of the cycles this worker won,
/// and records the result. Catch-up is bounded twice: by a window (cycles older than today minus the window are reported as skipped, never silently) and by a per-pass cap. Failures keep their reason and retry a bounded
/// number of times. Fail closed everywhere: an unknown time zone, an invalid rule/policy or an unregistered factory writes nothing.
/// </summary>
public sealed class RecurringRunEngine(IRecurringRunStore store, IRecurringDocumentFactory factory, TimeProvider clock, RecurringRunPolicy? policy = null, IRecurringRunObserver? observer = null)
{
    private readonly RecurringRunPolicy _policy = policy ?? new RecurringRunPolicy();
    private readonly IRecurringRunObserver _observer = observer ?? NullRecurringRunObserver.Instance;

    /// <summary>The company-local calendar date of an instant. Null for an unknown time zone id. DST changes and the date line are handled by the platform rules; a non-existent local hour never occurs because the conversion starts from UTC.</summary>
    public static DateOnly? CompanyLocalDate(DateTimeOffset utcNow, string timeZoneId)
    {
        if (string.IsNullOrWhiteSpace(timeZoneId)) return null;
        try { return CompanyLocalDate(utcNow, TimeZoneInfo.FindSystemTimeZoneById(timeZoneId)); }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException or ArgumentException) { return null; }
    }

    public static DateOnly CompanyLocalDate(DateTimeOffset utcNow, TimeZoneInfo zone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utcNow.ToUniversalTime(), zone).DateTime);

    public Task<RecurringPassResult> RunDueAsync(Guid actor, Guid companyId, RecurringTemplateState template, CancellationToken ct = default) =>
        RunDueAsync(actor, companyId, template, null, ct);

    /// <summary>One pass. <paramref name="zone"/> overrides the id lookup (tests and hosts that own their zone provider); null resolves <see cref="RecurringTemplateState.TimeZoneId"/>.</summary>
    public async Task<RecurringPassResult> RunDueAsync(Guid actor, Guid companyId, RecurringTemplateState template, TimeZoneInfo? zone, CancellationToken ct = default)
    {
        if (actor == Guid.Empty || companyId == Guid.Empty || template is null || template.TemplateId == Guid.Empty || template.Rule is null || !template.Rule.IsValid || !_policy.IsValid)
            return RecurringPassResult.Stop(RecurringPassStatus.InvalidInput);
        if (!factory.IsRegistered) return RecurringPassResult.Stop(RecurringPassStatus.FactoryNotRegistered);
        if (template.Paused) return RecurringPassResult.Stop(RecurringPassStatus.Paused);
        var now = clock.GetUtcNow();
        var todayOrNull = zone is not null ? CompanyLocalDate(now, zone) : CompanyLocalDate(now, template.TimeZoneId);
        if (todayOrNull is not { } today) return RecurringPassResult.Stop(RecurringPassStatus.InvalidTimeZone);

        var runs = (await store.ListAsync(companyId, template.TemplateId, ct)).ToDictionary(r => r.CycleIndex);
        var outcomes = new List<RecurringCycleOutcome>();
        var budget = _policy.MaxCyclesPerPass;
        var windowStart = today.AddDays(-_policy.CatchUpWindowDays);

        // Scan first (pure): a scan that exceeds the limit fails closed BEFORE anything is written.
        var due = new List<(int Index, DateOnly Date)>();
        for (var i = 0; ; i++)
        {
            if (i >= _policy.MaxScan) return RecurringPassResult.Stop(RecurringPassStatus.ScanLimitExceeded, today);
            if (RecurrenceSchedule.CycleDate(template.Rule, i) is not { } date || date > today) break;
            due.Add((i, date));
        }

        // Existing runs first (oldest cycle first): expire stale claims, retry failures within the bound.
        foreach (var run in runs.Values.OrderBy(r => r.CycleIndex))
        {
            ct.ThrowIfCancellationRequested();
            var current = run;
            if (current.Status == RecurringRunStatus.Claimed)
            {
                if (now - current.ClaimedAtUtc < _policy.StaleClaim) { outcomes.Add(new(current.CycleIndex, current.CycleDate, RecurringCycleResult.InFlight)); continue; }
                var expired = await store.FailAsync(actor, companyId, current.Id, current.Revision, "claim_expired", ct);
                if (!expired.IsOk || expired.Value is null) { outcomes.Add(new(current.CycleIndex, current.CycleDate, RecurringCycleResult.InFlight, expired.Code)); continue; }   // another worker moved it: not ours
                Notify(RecurringCycleEvent.StaleClaimExpired, companyId, template.TemplateId, current.CycleIndex, "claim_expired");
                current = expired.Value;
            }
            if (current.Status != RecurringRunStatus.Failed) continue;
            if (current.Attempt >= _policy.MaxAttempts)
            {
                outcomes.Add(new(current.CycleIndex, current.CycleDate, RecurringCycleResult.RetryExhausted, current.FailureReason));
                Notify(RecurringCycleEvent.RetryExhausted, companyId, template.TemplateId, current.CycleIndex, current.FailureReason);
                continue;
            }
            if (budget == 0) { outcomes.Add(new(current.CycleIndex, current.CycleDate, RecurringCycleResult.DeferredByPassCap)); continue; }
            var retried = await store.RetryAsync(actor, companyId, current.Id, current.Revision, ct);
            if (!retried.IsOk || retried.Value is null) { outcomes.Add(new(current.CycleIndex, current.CycleDate, RecurringCycleResult.AlreadyClaimed, retried.Code)); continue; }   // lost the race
            budget--;
            Notify(RecurringCycleEvent.Retried, companyId, template.TemplateId, current.CycleIndex, $"attempt={retried.Value.Attempt}");
            outcomes.Add(await ProduceAsync(actor, companyId, template, retried.Value, ct));
        }

        // New cycles: oldest first, window and cap bounded.
        foreach (var (i, date) in due)
        {
            ct.ThrowIfCancellationRequested();
            if (runs.ContainsKey(i)) continue;
            if (date < windowStart)
            {
                outcomes.Add(new(i, date, RecurringCycleResult.SkippedBeyondWindow));
                Notify(RecurringCycleEvent.SkippedBeyondWindow, companyId, template.TemplateId, i, date.ToString("yyyy-MM-dd"));
                continue;
            }
            if (budget == 0) { outcomes.Add(new(i, date, RecurringCycleResult.DeferredByPassCap)); continue; }
            var claim = await store.ClaimAsync(actor, companyId, template.TemplateId, template.Rule, i, today, ct);
            if (!claim.IsOk || claim.Value is null) { outcomes.Add(new(i, date, RecurringCycleResult.AlreadyClaimed, claim.Code)); continue; }
            if (!claim.Value.Created) { outcomes.Add(new(i, date, RecurringCycleResult.AlreadyClaimed)); continue; }
            budget--;
            Notify(RecurringCycleEvent.Claimed, companyId, template.TemplateId, i, null);
            outcomes.Add(await ProduceAsync(actor, companyId, template, claim.Value.Run, ct));
        }
        return new RecurringPassResult(RecurringPassStatus.Completed, today, outcomes);
    }

    /// <summary>
    /// Manual requeue of ONE Failed run (T-PRT-002 remainder, D-663). Refuses (nothing written) for invalid input, an unregistered factory, a paused template, an unknown run, a stale revision, a run that is not Failed, or a run at
    /// <see cref="RecurringRunPolicy.MaxAttempts"/>. Otherwise it moves the run back through the store's <c>RetryAsync</c> (one attempt consumed, revision-checked, so of two parallel requeues exactly one wins and the loser gets the store's
    /// refusal code) and runs the same <c>ProduceAsync</c> path as a pass: the factory is asked once with the stable (template, cycle) idempotency key; no second document per cycle can arise.
    /// </summary>
    public async Task<RecurringRequeueResult> RequeueAsync(Guid actor, Guid companyId, Template.IRecurringTemplateStore templates, Guid templateId, Guid runId, long expectedRevision, CancellationToken ct = default)
    {
        // M-3: the pause flag and rule always come from the store, never from caller-supplied state.
        if (actor == Guid.Empty || companyId == Guid.Empty || templates is null || templateId == Guid.Empty || runId == Guid.Empty)
            return RecurringRequeueResult.Refused(ConfigStatus.Invalid, "recurring_run_invalid");
        var stored = await templates.GetAsync(templateId, ct);
        if (stored is null) return RecurringRequeueResult.Refused(ConfigStatus.NotFound, "recurring_run_not_found");
        return await RequeueAsync(actor, companyId, stored.ToState(), runId, expectedRevision, ct);
    }

    /// <summary>Internal on purpose (M-3): the state is caller-supplied and therefore trusted; production callers use the overload that loads the template from the store.</summary>
    internal async Task<RecurringRequeueResult> RequeueAsync(Guid actor, Guid companyId, RecurringTemplateState template, Guid runId, long expectedRevision, CancellationToken ct = default)
    {
        if (actor == Guid.Empty || companyId == Guid.Empty || runId == Guid.Empty || template is null || template.TemplateId == Guid.Empty || !_policy.IsValid)
            return RecurringRequeueResult.Refused(ConfigStatus.Invalid, "recurring_run_invalid");
        if (!factory.IsRegistered) return RecurringRequeueResult.Refused(ConfigStatus.Conflict, "recurring_factory_not_registered");
        if (template.Paused) return RecurringRequeueResult.Refused(ConfigStatus.Conflict, "recurring_template_paused");
        var run = (await store.ListAsync(companyId, template.TemplateId, ct)).FirstOrDefault(r => r.Id == runId);
        if (RecurringRunRequeue.Refusal(run, expectedRevision, _policy) is { } refusal) return refusal;
        var retried = await store.RetryAsync(actor, companyId, runId, expectedRevision, ct);
        if (!retried.IsOk || retried.Value is null) return RecurringRequeueResult.Refused(retried.Status, retried.Code ?? "recurring_run_state_conflict");
        Notify(RecurringCycleEvent.Retried, companyId, template.TemplateId, retried.Value.CycleIndex, $"attempt={retried.Value.Attempt}");
        return new RecurringRequeueResult(true, ConfigStatus.Ok, null, await ProduceAsync(actor, companyId, template, retried.Value, ct));
    }

    private async Task<RecurringCycleOutcome> ProduceAsync(Guid actor, Guid companyId, RecurringTemplateState template, RecurringRunView run, CancellationToken ct)
    {
        RecurringDocumentOutcome outcome;
        try
        {
            outcome = await factory.CreateAsync(new RecurringDocumentRequest(companyId, template.TemplateId, run.CycleIndex, run.CycleDate, run.Attempt, RecurrenceSchedule.IdempotencyKey(template.TemplateId, run.CycleIndex)), ct);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception) { outcome = RecurringDocumentOutcome.Failure("factory_exception"); }   // the exception text is never stored or echoed

        if (outcome is { Succeeded: true, DocumentType: { Length: > 0 } type, DocumentId: { } docId } && docId != Guid.Empty)
        {
            var done = await store.CompleteAsync(actor, companyId, run.Id, run.Revision, type, docId, ct);
            if (done.IsOk) { Notify(RecurringCycleEvent.Produced, companyId, template.TemplateId, run.CycleIndex, type); return new(run.CycleIndex, run.CycleDate, RecurringCycleResult.Produced); }
            return await FailRunAsync(actor, companyId, template, run, "complete_refused_" + done.Code, ct);
        }
        return await FailRunAsync(actor, companyId, template, run, SafeReason(outcome.FailureReason ?? "factory_invalid_outcome"), ct);
    }

    private async Task<RecurringCycleOutcome> FailRunAsync(Guid actor, Guid companyId, RecurringTemplateState template, RecurringRunView run, string reason, CancellationToken ct)
    {
        reason = SafeReason(reason);
        var failed = await store.FailAsync(actor, companyId, run.Id, run.Revision, reason, ct);
        if (!failed.IsOk) return new(run.CycleIndex, run.CycleDate, RecurringCycleResult.Failed, "fail_not_recorded_" + failed.Code);
        Notify(RecurringCycleEvent.Failed, companyId, template.TemplateId, run.CycleIndex, reason);
        return new(run.CycleIndex, run.CycleDate, RecurringCycleResult.Failed, reason);
    }

    private static string SafeReason(string reason)
    {
        var t = (reason ?? string.Empty).Trim();
        if (t.Length == 0) t = "factory_invalid_outcome";
        return t.Length > 200 ? t[..200] : t;
    }

    private void Notify(RecurringCycleEvent evt, Guid companyId, Guid templateId, int cycle, string? detail)
    {
        try { _observer.Observe(evt, companyId, templateId, cycle, detail); } catch { /* an observer never changes an outcome */ }
    }
}
