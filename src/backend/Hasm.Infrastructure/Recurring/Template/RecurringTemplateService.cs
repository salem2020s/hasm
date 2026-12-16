using System.Collections.Concurrent;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Recurring.Policy;

namespace Hasm.Infrastructure.Recurring.Template;

/// <summary>Feature gate; default OFF (inert).</summary>
public sealed record RecurringTemplateGate(bool Enabled = false);

/// <summary>
/// Template lifecycle over <see cref="IRecurringTemplateStore"/>: create, change the mutable columns, pause, resume, skip a cycle, claim a cycle, retry a failed cycle. INERT: no route, no registration, no document type, no SQL store.
/// Authorization (permission codes) is Cloud's wiring (REQUEST); actor ids come from the authenticated principal and all stamps from the store's clock, never from a client.
/// Claim and skip of one template are serialised by the template lock and mirror the 0079 triggers: a paused template is not claimed (new cycle or retry), a skipped cycle is not claimed, a cycle that has a run cannot be skipped.
/// </summary>
public sealed class RecurringTemplateService
{
    private readonly IRecurringTemplateStore _templates;
    private readonly IRecurringRunStore _runs;
    private readonly RecurringTemplateGate _gate;
    private readonly TimeProvider _clock;

    /// <summary>M-REC-05: the edit would change what a claimed (open) cycle is generated from.</summary>
    public const string EditBlockedByClaimedCycle = "recurring_template_edit_blocked_by_claimed_cycle";

    private readonly RecurringDraftPolicy? _draftPolicy;

    /// <param name="draftPolicy">M-REC-03: when given, a template whose document type the policy refuses (unregistered, payment/transfer) is not created. Null keeps the earlier behaviour (type shape check only).</param>
    public RecurringTemplateService(IRecurringTemplateStore templates, IRecurringRunStore runs, RecurringTemplateGate gate, TimeProvider? clock = null, RecurringDraftPolicy? draftPolicy = null)
    {
        _draftPolicy = draftPolicy;
        _templates = templates ?? throw new ArgumentNullException(nameof(templates));
        _runs = runs ?? throw new ArgumentNullException(nameof(runs));
        _gate = gate ?? throw new ArgumentNullException(nameof(gate));
        _clock = clock ?? TimeProvider.System;
        GuardedRunStore = new TemplateGuardedRunStore(this);
    }

    /// <summary>The run store the engine must use so that claims and retries obey pause and skip exactly like the 0079 triggers on the run table.</summary>
    public IRecurringRunStore GuardedRunStore { get; }

    private static ConfigResult<T> Conflict<T>(string code) => ConfigResult<T>.Fail(ConfigStatus.Conflict, code);
    private static ConfigResult<T> NotFound<T>(string code) => ConfigResult<T>.Fail(ConfigStatus.NotFound, code);
    private ConfigResult<T>? Off<T>() => _gate.Enabled ? null : Conflict<T>(RecurringTemplateCodes.NotEnabled);

    public async Task<ConfigResult<RecurringTemplate>> CreateAsync(Guid actor, RecurringTemplateRequest? req, CancellationToken ct = default)
    {
        if (Off<RecurringTemplate>() is { } off) return off;
        if (actor == Guid.Empty) return ConfigResult<RecurringTemplate>.Fail(ConfigStatus.Forbidden, "forbidden");
        var errors = RecurringTemplateValidator.Validate(req);
        if (errors.Count > 0) return ConfigResult<RecurringTemplate>.Invalid(errors);
        if (_draftPolicy is not null && _draftPolicy.Evaluate(req!.DocumentType) is { Allowed: false } refused)
            return ConfigResult<RecurringTemplate>.Fail(ConfigStatus.Conflict, refused.Code ?? RecurringDocumentEligibility.TypeNotRegistered);
        var now = _clock.GetUtcNow();
        var t = new RecurringTemplate(Guid.NewGuid(), req!.DocumentType!, req.PayloadRef!, req.Unit, req.Every, req.Start, req.End, req.TimeZoneId!, false, null, null, 1, actor, now, actor, now);
        return await _templates.InsertAsync(t, ct) ? ConfigResult<RecurringTemplate>.Ok(t) : Conflict<RecurringTemplate>(RecurringTemplateCodes.DuplicateTemplate);
    }

    public async Task<ConfigResult<RecurringTemplate>> GetAsync(Guid id, CancellationToken ct = default)
    {
        if (Off<RecurringTemplate>() is { } off) return off;
        return await _templates.GetAsync(id, ct) is { } t ? ConfigResult<RecurringTemplate>.Ok(t) : NotFound<RecurringTemplate>(RecurringTemplateCodes.NotFound);
    }

    /// <summary>Changes the MUTABLE columns only (end date, payload reference); a null member keeps the value; ClearEnd removes the end date. Frozen columns have no input.</summary>
    public Task<ConfigResult<RecurringTemplate>> UpdateAsync(Guid actor, Guid id, long expectedRevision, RecurringTemplateChange? change, CancellationToken ct = default) =>
        UpdateCoreAsync(actor, null, id, expectedRevision, change, ct);

    /// <summary>
    /// M-REC-05: the update path that enforces the claimed-cycle boundary. The run ledger is company-scoped, so the company is required; the overload without a company cannot read the ledger and does NOT enforce the boundary
    /// (it is kept for the callers that existed before; call sites must use this one).
    /// </summary>
    public Task<ConfigResult<RecurringTemplate>> UpdateAsync(Guid actor, Guid companyId, Guid id, long expectedRevision, RecurringTemplateChange? change, CancellationToken ct = default) =>
        companyId == Guid.Empty ? Task.FromResult(ConfigResult<RecurringTemplate>.Fail(ConfigStatus.Forbidden, "forbidden")) : UpdateCoreAsync(actor, companyId, id, expectedRevision, change, ct);

    private async Task<ConfigResult<RecurringTemplate>> UpdateCoreAsync(Guid actor, Guid? companyId, Guid id, long expectedRevision, RecurringTemplateChange? change, CancellationToken ct)
    {
        if (Off<RecurringTemplate>() is { } off) return off;
        if (companyId is not { } company)
        {
            // legacy overload: no company, so the ledger cannot be read and the boundary is not enforced
            var cur = await _templates.GetAsync(id, ct);
            if (cur is null) return NotFound<RecurringTemplate>(RecurringTemplateCodes.NotFound);
            var errors = RecurringTemplateValidator.ValidateChange(cur, change);
            if (errors.Count > 0) return ConfigResult<RecurringTemplate>.Invalid(errors);
            return await _templates.ReplaceAsync(Apply(cur, actor, change!), expectedRevision, ct);
        }
        // N-3: the boundary check and the replace run under ONE template lock (same transaction in SQL), so a claim cannot land in between
        return await _templates.WithTemplateLockAsync(id, async unit =>
        {
            var cur = await unit.GetAsync(ct);
            if (cur is null) return NotFound<RecurringTemplate>(RecurringTemplateCodes.NotFound);
            var errors = RecurringTemplateValidator.ValidateChange(cur, change);
            if (errors.Count > 0) return ConfigResult<RecurringTemplate>.Invalid(errors);
            var boundary = await PlanLockedAsync(cur, company, id, change!, ct);
            if (!boundary.IsOk) return ConfigResult<RecurringTemplate>.Fail(boundary.Status, boundary.Code ?? EditBlockedByClaimedCycle);
            return await unit.ReplaceAsync(Apply(cur, actor, change!), expectedRevision, ct);
        }, ct);
    }

    private RecurringTemplate Apply(RecurringTemplate cur, Guid actor, RecurringTemplateChange change) =>
        cur with { End = change.ClearEnd ? null : change.End ?? cur.End, PayloadRef = change.PayloadRef ?? cur.PayloadRef, Revision = cur.Revision + 1, UpdatedBy = actor, UpdatedAtUtc = _clock.GetUtcNow() };

    /// <summary>
    /// M-REC-05: plans a mutable edit with the B2 <see cref="RecurringTemplateChangePlanner"/> while holding the template lock. Claimed cycles are immutable:
    /// (1) a payload change is refused while any cycle of the template is Claimed or Failed (it would be retried from the edited content: a later snapshot), (2) an end date earlier than the date of the highest claimed cycle is refused.
    /// An accepted plan applies from the next unclaimed cycle (<see cref="RecurringTemplateChangePlan.AppliesFromCycle"/>).
    /// N-3 closed: the company-scoped <c>UpdateAsync</c> checks the boundary and replaces through <see cref="IRecurringTemplateUnit.ReplaceAsync"/> under this same lock, so a claim cannot land in between.
    /// The draft factory's snapshot-hash comparison remains as defence in depth.
    /// </summary>
    public async Task<ConfigResult<RecurringTemplateChangePlan>> PlanEditAsync(Guid companyId, Guid id, RecurringTemplateChange change, CancellationToken ct = default)
    {
        if (Off<RecurringTemplateChangePlan>() is { } off) return off;
        ArgumentNullException.ThrowIfNull(change);
        if (companyId == Guid.Empty) return ConfigResult<RecurringTemplateChangePlan>.Fail(ConfigStatus.Forbidden, "forbidden");
        return await _templates.WithTemplateLockAsync(id, async unit =>
        {
            var t = await unit.GetAsync(ct);
            if (t is null) return NotFound<RecurringTemplateChangePlan>(RecurringTemplateCodes.NotFound);
            return await PlanLockedAsync(t, companyId, id, change, ct);
        }, ct);
    }

    private async Task<ConfigResult<RecurringTemplateChangePlan>> PlanLockedAsync(RecurringTemplate t, Guid companyId, Guid id, RecurringTemplateChange change, CancellationToken ct)
    {
        var runs = await _runs.ListAsync(companyId, id, ct);
        int? highest = runs.Count == 0 ? null : runs.Max(r => r.CycleIndex);
        var plan = RecurringTemplateChangePlanner.Plan(highest, new RecurringTemplateEditProposal(End: change.End, EditsEnd: change.ClearEnd || change.End is not null, PayloadRef: change.PayloadRef));
        if (!plan.Allowed) return Conflict<RecurringTemplateChangePlan>(RecurringTemplateCodes.FrozenColumn);
        if (change.PayloadRef is not null && change.PayloadRef != t.PayloadRef && runs.Any(r => r.Status != RecurringRunStatus.Produced))
            return Conflict<RecurringTemplateChangePlan>(EditBlockedByClaimedCycle);
        if (change.End is { } end && highest is { } h && RecurrenceSchedule.CycleDate(t.Rule, h) is { } last && end < last)
            return Conflict<RecurringTemplateChangePlan>(EditBlockedByClaimedCycle);
        return ConfigResult<RecurringTemplateChangePlan>.Ok(plan);
    }

    public Task<ConfigResult<RecurringTemplate>> PauseAsync(Guid actor, Guid id, long expectedRevision, CancellationToken ct = default) => SetPausedAsync(actor, id, expectedRevision, true, ct);
    public Task<ConfigResult<RecurringTemplate>> ResumeAsync(Guid actor, Guid id, long expectedRevision, CancellationToken ct = default) => SetPausedAsync(actor, id, expectedRevision, false, ct);

    private async Task<ConfigResult<RecurringTemplate>> SetPausedAsync(Guid actor, Guid id, long expectedRevision, bool pause, CancellationToken ct)
    {
        if (Off<RecurringTemplate>() is { } off) return off;
        var cur = await _templates.GetAsync(id, ct);
        if (cur is null) return NotFound<RecurringTemplate>(RecurringTemplateCodes.NotFound);
        if (cur.Revision != expectedRevision) return ConfigResult<RecurringTemplate>.Fail(ConfigStatus.PreconditionFailed, RecurringTemplateCodes.RevisionMismatch, cur.Revision);
        if (cur.Paused == pause) return Conflict<RecurringTemplate>(pause ? RecurringTemplateCodes.AlreadyPaused : RecurringTemplateCodes.NotPaused);
        var now = _clock.GetUtcNow();
        // resume never loses cycles: the engine's catch-up window bounds what is back-filled
        var next = pause ? cur with { Paused = true, PausedAtUtc = now, PausedBy = actor, Revision = cur.Revision + 1, UpdatedBy = actor, UpdatedAtUtc = now }
                         : cur with { Paused = false, PausedAtUtc = null, PausedBy = null, Revision = cur.Revision + 1, UpdatedBy = actor, UpdatedAtUtc = now };
        return await _templates.ReplaceAsync(next, expectedRevision, ct);
    }

    /// <summary>Skips one cycle (allowed while paused). Refused when the cycle has a run (0079 f_9c9bd4a9), is out of range, or is already skipped.</summary>
    public async Task<ConfigResult<RecurringSkip>> SkipAsync(Guid actor, Guid companyId, Guid templateId, int cycleIndex, string? reason, CancellationToken ct = default)
    {
        if (Off<RecurringSkip>() is { } off) return off;
        var errors = RecurringTemplateValidator.ValidateSkip(cycleIndex, reason);
        if (errors.Count > 0) return ConfigResult<RecurringSkip>.Invalid(errors);
        return await _templates.WithTemplateLockAsync(templateId, async unit =>
        {
            var t = await unit.GetAsync(ct);
            if (t is null) return NotFound<RecurringSkip>(RecurringTemplateCodes.NotFound);
            if (RecurrenceSchedule.CycleDate(t.Rule, cycleIndex) is not { } date) return ConfigResult<RecurringSkip>.Fail(ConfigStatus.Invalid, RecurringTemplateCodes.CycleOutOfRange);
            if ((await _runs.ListAsync(companyId, templateId, ct)).Any(r => r.CycleIndex == cycleIndex)) return Conflict<RecurringSkip>(RecurringTemplateCodes.CycleHasRun);
            var skip = new RecurringSkip(templateId, cycleIndex, date, reason!, actor, unit.NowUtc);
            return await unit.AddSkipAsync(skip, ct) ? ConfigResult<RecurringSkip>.Ok(skip) : Conflict<RecurringSkip>(RecurringTemplateCodes.CycleAlreadySkipped);
        }, ct);
    }

    /// <summary>Claims one cycle of a stored template (not paused, not skipped, due) through the run ledger; the returned claim says whether THIS caller won (<see cref="RecurringRunClaim.Created"/>).</summary>
    public async Task<ConfigResult<RecurringRunClaim>> ClaimAsync(Guid actor, Guid companyId, Guid templateId, int cycleIndex, DateOnly today, CancellationToken ct = default)
    {
        if (Off<RecurringRunClaim>() is { } off) return off;
        return await ClaimCoreAsync(actor, companyId, templateId, null, cycleIndex, today, false, ct);
    }

    private Task<ConfigResult<RecurringRunClaim>> ClaimCoreAsync(Guid actor, Guid companyId, Guid templateId, RecurrenceRule? passedRule, int cycleIndex, DateOnly today, bool allowMissingTemplate, CancellationToken ct) =>
        _templates.WithTemplateLockAsync(templateId, async unit =>
        {
            var t = await unit.GetAsync(ct);
            if (t is null)
            {
                // 0079: a run whose template row does not exist is accepted as before (the run table stays usable by the existing engine)
                if (!allowMissingTemplate || passedRule is null) return NotFound<RecurringRunClaim>(RecurringTemplateCodes.NotFound);
                return await _runs.ClaimAsync(actor, companyId, templateId, passedRule, cycleIndex, today, ct);
            }
            if (t.Paused) return Conflict<RecurringRunClaim>(RecurringTemplateCodes.Paused);
            if (await unit.IsSkippedAsync(cycleIndex, ct)) return Conflict<RecurringRunClaim>(RecurringTemplateCodes.CycleSkipped);
            return await _runs.ClaimAsync(actor, companyId, templateId, t.Rule, cycleIndex, today, ct);
        }, ct);

    /// <summary>Re-claims a Failed run of a cycle (status Failed to Claimed). Refused while the template is paused (0079 f_cec5ebd1). Skipped cycles have no run, so there is nothing to retry there.</summary>
    public async Task<ConfigResult<RecurringRunView>> RetryAsync(Guid actor, Guid companyId, Guid templateId, int cycleIndex, CancellationToken ct = default)
    {
        if (Off<RecurringRunView>() is { } off) return off;
        return await _templates.WithTemplateLockAsync(templateId, async unit =>
        {
            var t = await unit.GetAsync(ct);
            if (t is null) return NotFound<RecurringRunView>(RecurringTemplateCodes.NotFound);
            if (t.Paused) return Conflict<RecurringRunView>(RecurringTemplateCodes.Paused);
            var run = (await _runs.ListAsync(companyId, templateId, ct)).FirstOrDefault(r => r.CycleIndex == cycleIndex);
            if (run is null) return NotFound<RecurringRunView>(RecurringTemplateCodes.RunNotFound);
            if (run.Status != RecurringRunStatus.Failed) return Conflict<RecurringRunView>(RecurringTemplateCodes.RunNotFailed);
            return await _runs.RetryAsync(actor, companyId, run.Id, run.Revision, ct);
        }, ct);
    }

    /// <summary>The decorator that gives the engine the 0079 trigger behaviour. The engine always lists a template's runs before it retries one, so the run-to-template mapping is learnt from the list; an unknown run id is refused (fail closed).</summary>
    private sealed class TemplateGuardedRunStore(RecurringTemplateService svc) : IRecurringRunStore
    {
        private readonly ConcurrentDictionary<Guid, (Guid Company, Guid Template)> _owner = new();

        public async Task<IReadOnlyList<RecurringRunView>> ListAsync(Guid companyId, Guid templateId, CancellationToken ct)
        {
            var runs = await svc._runs.ListAsync(companyId, templateId, ct);
            foreach (var r in runs) _owner[r.Id] = (companyId, r.TemplateId);
            return runs;
        }

        public async Task<ConfigResult<RecurringRunClaim>> ClaimAsync(Guid actor, Guid companyId, Guid templateId, RecurrenceRule rule, int cycleIndex, DateOnly today, CancellationToken ct)
        {
            var res = await svc.ClaimCoreAsync(actor, companyId, templateId, rule, cycleIndex, today, true, ct);
            if (res.IsOk && res.Value is { } c) _owner[c.Run.Id] = (companyId, templateId);
            return res;
        }

        public Task<ConfigResult<RecurringRunView>> CompleteAsync(Guid actor, Guid companyId, Guid runId, long expectedRevision, string documentType, Guid documentId, CancellationToken ct) =>
            svc._runs.CompleteAsync(actor, companyId, runId, expectedRevision, documentType, documentId, ct);

        public Task<ConfigResult<RecurringRunView>> FailAsync(Guid actor, Guid companyId, Guid runId, long expectedRevision, string reason, CancellationToken ct) =>
            svc._runs.FailAsync(actor, companyId, runId, expectedRevision, reason, ct);

        public async Task<ConfigResult<RecurringRunView>> RetryAsync(Guid actor, Guid companyId, Guid runId, long expectedRevision, CancellationToken ct)
        {
            if (!_owner.TryGetValue(runId, out var o) || o.Company != companyId) return NotFound<RecurringRunView>(RecurringTemplateCodes.RunNotFound);
            return await svc._templates.WithTemplateLockAsync(o.Template, async unit =>
            {
                // a template row that does not exist is accepted as before (0079 comment); a paused one is not retried
                if (await unit.GetAsync(ct) is { Paused: true }) return Conflict<RecurringRunView>(RecurringTemplateCodes.Paused);
                return await svc._runs.RetryAsync(actor, companyId, runId, expectedRevision, ct);
            }, ct);
        }
    }
}
