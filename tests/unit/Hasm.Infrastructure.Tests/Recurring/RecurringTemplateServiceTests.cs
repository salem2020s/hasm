using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Recurring;
using Hasm.Infrastructure.Recurring.Template;

namespace Hasm.Infrastructure.Tests.Recurring;

internal sealed class TplClock(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;
    public override DateTimeOffset GetUtcNow() => Now;
}

/// <summary>In-memory run ledger with the 0073 semantics (unique (template, cycle), revision checks, Claimed/Produced/Failed).</summary>
internal sealed class TplRunStore(TimeProvider clock) : IRecurringRunStore
{
    private readonly object _gate = new();
    private readonly Dictionary<(Guid, int), RecurringRunView> _rows = new();
    public int ClaimCalls, RetryCalls;
    public IReadOnlyList<RecurringRunView> All { get { lock (_gate) return _rows.Values.OrderBy(r => r.CycleIndex).ToList(); } }
    public void Seed(RecurringRunView v) { lock (_gate) _rows[(v.TemplateId, v.CycleIndex)] = v; }

    public Task<IReadOnlyList<RecurringRunView>> ListAsync(Guid companyId, Guid templateId, CancellationToken ct)
    { lock (_gate) return Task.FromResult<IReadOnlyList<RecurringRunView>>(_rows.Values.Where(r => r.TemplateId == templateId).OrderBy(r => r.CycleIndex).ToList()); }

    public Task<ConfigResult<RecurringRunClaim>> ClaimAsync(Guid actor, Guid companyId, Guid templateId, RecurrenceRule rule, int cycleIndex, DateOnly today, CancellationToken ct)
    {
        Interlocked.Increment(ref ClaimCalls);
        var date = RecurrenceSchedule.CycleDate(rule, cycleIndex);
        if (date is null) return Task.FromResult(ConfigResult<RecurringRunClaim>.Fail(ConfigStatus.Invalid, "recurring_cycle_out_of_range"));
        if (date > today) return Task.FromResult(ConfigResult<RecurringRunClaim>.Fail(ConfigStatus.PreconditionFailed, "recurring_cycle_not_due"));
        lock (_gate)
        {
            if (_rows.TryGetValue((templateId, cycleIndex), out var existing)) return Task.FromResult(ConfigResult<RecurringRunClaim>.Ok(new(false, existing)));
            var v = new RecurringRunView(Guid.NewGuid(), templateId, cycleIndex, date.Value, RecurringRunStatus.Claimed, null, null, null, 1, actor, clock.GetUtcNow(), null, 1);
            _rows[(templateId, cycleIndex)] = v;
            return Task.FromResult(ConfigResult<RecurringRunClaim>.Ok(new(true, v)));
        }
    }

    private Task<ConfigResult<RecurringRunView>> Move(Guid runId, long rev, RecurringRunStatus from, Func<RecurringRunView, RecurringRunView> f)
    {
        lock (_gate)
        {
            var cur = _rows.Values.FirstOrDefault(r => r.Id == runId);
            if (cur is null) return Task.FromResult(ConfigResult<RecurringRunView>.Fail(ConfigStatus.NotFound, "recurring_run_not_found"));
            if (cur.Revision != rev) return Task.FromResult(ConfigResult<RecurringRunView>.Fail(ConfigStatus.PreconditionFailed, "revision_mismatch"));
            if (cur.Status != from) return Task.FromResult(ConfigResult<RecurringRunView>.Fail(ConfigStatus.Conflict, "recurring_run_state_conflict"));
            var n = f(cur) with { Revision = cur.Revision + 1 };
            _rows[(cur.TemplateId, cur.CycleIndex)] = n; return Task.FromResult(ConfigResult<RecurringRunView>.Ok(n));
        }
    }

    public Task<ConfigResult<RecurringRunView>> CompleteAsync(Guid actor, Guid companyId, Guid runId, long rev, string documentType, Guid documentId, CancellationToken ct) =>
        Move(runId, rev, RecurringRunStatus.Claimed, c => c with { Status = RecurringRunStatus.Produced, DocumentType = documentType, DocumentId = documentId, CompletedAtUtc = clock.GetUtcNow() });
    public Task<ConfigResult<RecurringRunView>> FailAsync(Guid actor, Guid companyId, Guid runId, long rev, string reason, CancellationToken ct) =>
        Move(runId, rev, RecurringRunStatus.Claimed, c => c with { Status = RecurringRunStatus.Failed, FailureReason = reason, CompletedAtUtc = clock.GetUtcNow() });
    public Task<ConfigResult<RecurringRunView>> RetryAsync(Guid actor, Guid companyId, Guid runId, long rev, CancellationToken ct)
    {
        Interlocked.Increment(ref RetryCalls);
        return Move(runId, rev, RecurringRunStatus.Failed, c => c with { Status = RecurringRunStatus.Claimed, FailureReason = null, CompletedAtUtc = null, Attempt = c.Attempt + 1, ClaimedBy = actor, ClaimedAtUtc = clock.GetUtcNow() });
    }
}

internal sealed class TplFactory : IRecurringDocumentFactory
{
    public bool IsRegistered => true;
    public List<RecurringDocumentRequest> Calls { get; } = [];
    public Func<RecurringDocumentRequest, RecurringDocumentOutcome> Behaviour { get; set; } = _ => RecurringDocumentOutcome.Success("test_doc", Guid.NewGuid());
    public Task<RecurringDocumentOutcome> CreateAsync(RecurringDocumentRequest request, CancellationToken ct) { lock (Calls) Calls.Add(request); return Task.FromResult(Behaviour(request)); }
}

public class RecurringTemplateServiceTests
{
    internal static readonly DateTimeOffset T0 = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
    private readonly Guid _actor = Guid.NewGuid(), _other = Guid.NewGuid(), _company = Guid.NewGuid();
    private readonly TplClock _clock = new(T0);
    private readonly InMemoryRecurringTemplateStore _store;
    private readonly TplRunStore _runs;
    private readonly RecurringTemplateService _svc;

    public RecurringTemplateServiceTests()
    {
        _store = new InMemoryRecurringTemplateStore(_clock); _runs = new TplRunStore(_clock);
        _svc = new RecurringTemplateService(_store, _runs, new RecurringTemplateGate(true), _clock);
    }

    internal static RecurringTemplateRequest Req(DateOnly? start = null) => new("sales_invoice", "payload-1", RecurrenceUnit.Month, 1, start ?? new DateOnly(2026, 10, 1), null, "UTC");
    private async Task<RecurringTemplate> Create() => (await _svc.CreateAsync(_actor, Req())).Value!;

    [Fact] public async Task Gate_defaults_off_and_refuses_everything()
    {
        var off = new RecurringTemplateService(_store, _runs, new RecurringTemplateGate(), _clock);
        Assert.False(new RecurringTemplateGate().Enabled);
        Assert.Equal(RecurringTemplateCodes.NotEnabled, (await off.CreateAsync(_actor, Req())).Code);
        Assert.Equal(RecurringTemplateCodes.NotEnabled, (await off.ClaimAsync(_actor, _company, Guid.NewGuid(), 0, new DateOnly(2026, 12, 15))).Code);
        Assert.Equal(RecurringTemplateCodes.NotEnabled, (await off.SkipAsync(_actor, _company, Guid.NewGuid(), 0, "x")).Code);
        Assert.Empty(await _store.ListAsync(default));
    }

    [Fact] public void Missing_dependencies_throw()
    {
        Assert.Throws<ArgumentNullException>(() => new RecurringTemplateService(null!, _runs, new(true)));
        Assert.Throws<ArgumentNullException>(() => new RecurringTemplateService(_store, null!, new(true)));
        Assert.Throws<ArgumentNullException>(() => new RecurringTemplateService(_store, _runs, null!));
    }

    [Fact] public async Task Create_sets_revision_one_unpaused_and_stamps_from_the_clock()
    {
        var t = await Create();
        Assert.Equal(1, t.Revision); Assert.False(t.Paused); Assert.Null(t.PausedBy); Assert.Equal(_actor, t.CreatedBy); Assert.Equal(T0, t.CreatedAtUtc); Assert.Equal(t, await _store.GetAsync(t.Id, default));
    }

    [Fact] public async Task Update_can_clear_an_end_date_only_through_the_explicit_flag()
    {
        var t = await Create();
        var set = (await _svc.UpdateAsync(_actor, _company, t.Id, 1, new RecurringTemplateChange(new DateOnly(2027, 1, 1), null))).Value!;
        var kept = (await _svc.UpdateAsync(_actor, _company, t.Id, 2, new RecurringTemplateChange(null, "p3"))).Value!;
        Assert.Equal(new DateOnly(2027, 1, 1), kept.End);   // null still means keep
        var cleared = (await _svc.UpdateAsync(_actor, _company, t.Id, 3, new RecurringTemplateChange(null, null, ClearEnd: true))).Value!;
        Assert.Null(cleared.End); Assert.Equal(4, cleared.Revision); Assert.Equal("p3", cleared.PayloadRef);
        Assert.Equal(ConfigStatus.Invalid, (await _svc.UpdateAsync(_actor, _company, t.Id, 4, new RecurringTemplateChange(new DateOnly(2027, 1, 1), null, ClearEnd: true))).Status);
    }

    [Fact] public async Task Create_invalid_or_anonymous_is_refused_and_stores_nothing()
    {
        Assert.Equal(ConfigStatus.Invalid, (await _svc.CreateAsync(_actor, Req() with { Every = 0 })).Status);
        Assert.Equal(ConfigStatus.Invalid, (await _svc.CreateAsync(_actor, null)).Status);
        Assert.Equal(ConfigStatus.Forbidden, (await _svc.CreateAsync(Guid.Empty, Req())).Status);
        Assert.Empty(await _store.ListAsync(default));
    }

    [Fact] public async Task Update_changes_only_mutable_columns_and_advances_revision()
    {
        var t = await Create(); _clock.Now = T0.AddHours(1);
        var u = (await _svc.UpdateAsync(_other, _company, t.Id, 1, new RecurringTemplateChange(new DateOnly(2027, 1, 1), "payload-2"))).Value!;
        Assert.Equal(2, u.Revision); Assert.Equal(new DateOnly(2027, 1, 1), u.End); Assert.Equal("payload-2", u.PayloadRef);
        Assert.True(t.FrozenColumnsEqual(u)); Assert.Equal(_other, u.UpdatedBy); Assert.Equal(T0.AddHours(1), u.UpdatedAtUtc);
        Assert.Equal(RecurringTemplateCodes.RevisionMismatch, (await _svc.UpdateAsync(_actor, _company, t.Id, 1, new RecurringTemplateChange(null, "x"))).Code);
        Assert.Equal(ConfigStatus.Invalid, (await _svc.UpdateAsync(_actor, _company, t.Id, 2, new RecurringTemplateChange(new DateOnly(2020, 1, 1), null))).Status);   // end before start
        Assert.Equal(RecurringTemplateCodes.NotFound, (await _svc.UpdateAsync(_actor, _company, Guid.NewGuid(), 1, new RecurringTemplateChange(null, "x"))).Code);
    }

    [Fact] public async Task Pause_and_resume_set_and_clear_the_pause_triple_and_stale_revision_is_refused()
    {
        var t = await Create();
        var p = (await _svc.PauseAsync(_other, t.Id, 1)).Value!;
        Assert.True(p.Paused); Assert.Equal(_other, p.PausedBy); Assert.Equal(T0, p.PausedAtUtc); Assert.Equal(2, p.Revision);
        Assert.Equal(RecurringTemplateCodes.AlreadyPaused, (await _svc.PauseAsync(_actor, t.Id, 2)).Code);
        Assert.Equal(RecurringTemplateCodes.RevisionMismatch, (await _svc.ResumeAsync(_actor, t.Id, 1)).Code);
        var r = (await _svc.ResumeAsync(_actor, t.Id, 2)).Value!;
        Assert.False(r.Paused); Assert.Null(r.PausedBy); Assert.Null(r.PausedAtUtc); Assert.Equal(3, r.Revision);
        Assert.Equal(RecurringTemplateCodes.NotPaused, (await _svc.ResumeAsync(_actor, t.Id, 3)).Code);
    }

    [Fact] public async Task Claim_wins_once_and_a_second_claimant_gets_the_existing_run()
    {
        var t = await Create(); var today = new DateOnly(2026, 12, 15);
        var a = (await _svc.ClaimAsync(_actor, _company, t.Id, 0, today)).Value!; var b = (await _svc.ClaimAsync(_other, _company, t.Id, 0, today)).Value!;
        Assert.True(a.Created); Assert.False(b.Created); Assert.Equal(a.Run.Id, b.Run.Id); Assert.Single(_runs.All);
    }

    [Fact] public async Task Two_concurrent_claimants_exactly_one_creates()
    {
        var t = await Create(); var today = new DateOnly(2026, 12, 15);
        var res = await Task.WhenAll(Enumerable.Range(0, 16).Select(i => Task.Run(() => _svc.ClaimAsync(i % 2 == 0 ? _actor : _other, _company, t.Id, 1, today))));
        Assert.All(res, r => Assert.True(r.IsOk));
        Assert.Equal(1, res.Count(r => r.Value!.Created)); Assert.Single(_runs.All);
    }

    [Fact] public async Task Claim_of_a_paused_template_or_skipped_cycle_or_unknown_template_is_refused()
    {
        var t = await Create(); var today = new DateOnly(2026, 12, 15);
        await _svc.PauseAsync(_actor, t.Id, 1);
        Assert.Equal(RecurringTemplateCodes.Paused, (await _svc.ClaimAsync(_actor, _company, t.Id, 0, today)).Code);
        Assert.Empty(_runs.All);
        Assert.True((await _svc.SkipAsync(_actor, _company, t.Id, 2, "holiday")).IsOk);   // skip allowed while paused (A3)
        await _svc.ResumeAsync(_actor, t.Id, 2);
        Assert.Equal(RecurringTemplateCodes.CycleSkipped, (await _svc.ClaimAsync(_actor, _company, t.Id, 2, today)).Code);
        Assert.Equal(RecurringTemplateCodes.NotFound, (await _svc.ClaimAsync(_actor, _company, Guid.NewGuid(), 0, today)).Code);
        Assert.True((await _svc.ClaimAsync(_actor, _company, t.Id, 1, today)).Value!.Created);   // other cycles unaffected
    }

    [Fact] public async Task Skip_refused_when_cycle_has_a_run_out_of_range_duplicate_or_invalid()
    {
        var t = (await _svc.CreateAsync(_actor, Req() with { End = new DateOnly(2026, 12, 31) })).Value!; var today = new DateOnly(2026, 12, 15);
        await _svc.ClaimAsync(_actor, _company, t.Id, 0, today);
        Assert.Equal(RecurringTemplateCodes.CycleHasRun, (await _svc.SkipAsync(_actor, _company, t.Id, 0, "late")).Code);   // 0079: a cycle that has a run cannot be skipped
        Assert.Equal(RecurringTemplateCodes.CycleOutOfRange, (await _svc.SkipAsync(_actor, _company, t.Id, 99, "x")).Code);
        Assert.True((await _svc.SkipAsync(_actor, _company, t.Id, 1, "x")).IsOk);
        Assert.Equal(RecurringTemplateCodes.CycleAlreadySkipped, (await _svc.SkipAsync(_actor, _company, t.Id, 1, "again")).Code);
        Assert.Equal(ConfigStatus.Invalid, (await _svc.SkipAsync(_actor, _company, t.Id, -1, "x")).Status);
        Assert.Equal(ConfigStatus.Invalid, (await _svc.SkipAsync(_actor, _company, t.Id, 1, " ")).Status);
        Assert.Equal(RecurringTemplateCodes.NotFound, (await _svc.SkipAsync(_actor, _company, Guid.NewGuid(), 0, "x")).Code);
        var skips = await _store.ListSkipsAsync(t.Id, default);
        Assert.Single(skips); Assert.Equal(new DateOnly(2026, 11, 1), skips[0].CycleDate); Assert.Equal(_actor, skips[0].SkippedBy);
    }

    [Fact] public async Task Skip_and_claim_of_the_same_cycle_concurrently_exactly_one_wins()
    {
        var t = await Create(); var today = new DateOnly(2026, 12, 15);
        for (var cycle = 0; cycle < 3; cycle++)
        {
            var c = cycle;
            var claimTask = Task.Run(() => _svc.ClaimAsync(_actor, _company, t.Id, c, today));
            var skipTask = Task.Run(() => _svc.SkipAsync(_other, _company, t.Id, c, "x"));
            await Task.WhenAll(claimTask, skipTask);
            var claimed = claimTask.Result.IsOk && claimTask.Result.Value!.Created; var skipped = skipTask.Result.IsOk;
            Assert.True(claimed ^ skipped, $"cycle {c}: claimed={claimed} skipped={skipped}");
            Assert.Equal(claimed, _runs.All.Any(r => r.CycleIndex == c));
            Assert.Equal(skipped, (await _store.ListSkipsAsync(t.Id, default)).Any(s => s.CycleIndex == c));
        }
    }

    [Fact] public async Task Retry_refused_while_paused_for_non_failed_or_unknown_and_succeeds_for_failed()
    {
        var t = await Create(); var today = new DateOnly(2026, 12, 15);
        var run = (await _svc.ClaimAsync(_actor, _company, t.Id, 0, today)).Value!.Run;
        Assert.Equal(RecurringTemplateCodes.RunNotFailed, (await _svc.RetryAsync(_actor, _company, t.Id, 0)).Code);
        Assert.Equal(RecurringTemplateCodes.RunNotFound, (await _svc.RetryAsync(_actor, _company, t.Id, 5)).Code);
        await _runs.FailAsync(_actor, _company, run.Id, run.Revision, "boom", default);
        await _svc.PauseAsync(_actor, t.Id, 1);
        Assert.Equal(RecurringTemplateCodes.Paused, (await _svc.RetryAsync(_actor, _company, t.Id, 0)).Code);   // 0079 f_cec5ebd1
        Assert.Equal(0, _runs.RetryCalls);
        await _svc.ResumeAsync(_actor, t.Id, 2);
        var retried = (await _svc.RetryAsync(_actor, _company, t.Id, 0)).Value!;
        Assert.Equal(RecurringRunStatus.Claimed, retried.Status); Assert.Equal(2, retried.Attempt);
        Assert.Equal(RecurringTemplateCodes.NotFound, (await _svc.RetryAsync(_actor, _company, Guid.NewGuid(), 0)).Code);
    }

    [Fact] public async Task Guarded_run_store_blocks_pause_skip_and_retry_for_the_engine_but_passes_unknown_templates_through()
    {
        var t = await Create(); var today = new DateOnly(2026, 12, 15); var g = _svc.GuardedRunStore;
        await _svc.PauseAsync(_actor, t.Id, 1);
        Assert.Equal(RecurringTemplateCodes.Paused, (await g.ClaimAsync(_actor, _company, t.Id, t.Rule, 0, today, default)).Code);
        // a run of a template row that does not exist is accepted as before (0079 header)
        var unknown = Guid.NewGuid();
        Assert.True((await g.ClaimAsync(_actor, _company, unknown, new RecurrenceRule(RecurrenceUnit.Day, 1, new DateOnly(2026, 12, 14), null), 0, today, default)).Value!.Created);
        // retry of an unlisted run is refused (fail closed)
        Assert.Equal(RecurringTemplateCodes.RunNotFound, (await g.RetryAsync(_actor, _company, Guid.NewGuid(), 1, default)).Code);
    }

    [Fact] public async Task Templates_are_never_deleted()
    {
        var t = await Create();
        var e = await Assert.ThrowsAsync<RecurringTemplateRuleViolationException>(() => _store.DeleteAsync(t.Id, default));
        Assert.Equal(RecurringTemplateRules.NeverDeleted, e.Rule); Assert.NotNull(await _store.GetAsync(t.Id, default));
    }

    [Fact] public async Task Unit_that_throws_rolls_the_skip_back()
    {
        var t = await Create();
        await Assert.ThrowsAsync<InvalidOperationException>(() => _store.WithTemplateLockAsync<int>(t.Id, RecurringTemplateLockMode.Edit, async u =>
        {
            await u.AddSkipAsync(new RecurringSkip(t.Id, 0, new DateOnly(2026, 10, 1), "x", _actor, T0), default); throw new InvalidOperationException("boom");
        }, default));
        Assert.Empty(await _store.ListSkipsAsync(t.Id, default));
    }
}
