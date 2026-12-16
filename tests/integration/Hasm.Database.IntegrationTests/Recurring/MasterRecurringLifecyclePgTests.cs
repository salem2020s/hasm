using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Recurring;
using Hasm.Infrastructure.Recurring.Scheduler;
using Hasm.Infrastructure.Recurring.Template;
using Rr = Hasm.Infrastructure.CompanyDatabase.CompanySchema.RecurringRun;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// M-REC-07 on REAL PostgreSQL: the recurring lifecycle (tick, pause/resume with the catch-up window, skip, bounded retry, exhaustion, closed/unknown policy, two racing workers) through the REAL <see cref="SqlRecurringTemplateStore"/>,
/// the REAL run ledger (0073, audit in the same transaction) and the approved factory composition (<see cref="EligibleRecurringDocumentFactory"/>) with a TEST draft port: the real draft service is MASTER-02 M2-REC-05 (deferred), so
/// nothing here claims a real document. The snapshot registry is the in-memory one (the durable registry needs N-2). Run only through scripts/test-pg/local-pg-test.sh. LOCAL EVIDENCE.
/// </summary>
public class MasterRecurringLifecyclePgTests : B6TestBase
{
    private sealed class PinnedClock(DateTimeOffset now) : TimeProvider { public override DateTimeOffset GetUtcNow() => now; }

    private sealed class TestDraftPort : IRecurringDraftPort
    {
        public List<RecurringDraftCommand> Calls { get; } = [];
        public Func<RecurringDraftCommand, RecurringDocumentOutcome>? Behaviour { get; set; }
        public Task<RecurringDocumentOutcome> CreateDraftAsync(RecurringDraftCommand c, CancellationToken ct)
        {
            lock (Calls) Calls.Add(c);
            return Task.FromResult(Behaviour?.Invoke(c) ?? RecurringDocumentOutcome.Success(c.Snapshot.DocumentType, Guid.NewGuid()));
        }
    }

    private static readonly DateTimeOffset T0 = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
    private static readonly string[] Types = ["sales_invoice"];

    private PinnedClock _clock = null!;
    private SqlRecurringTemplateStore _store = null!;
    private RecurringRunLedgerService _ledger = null!;
    private RecurringTemplateService _svc = null!;
    private TestDraftPort _port = null!;
    private RecurringRunEngine _engine = null!;
    private RecurringScheduler _scheduler = null!;

    private async Task Prep(int maxAttempts = 2)
    {
        await PrepareB6();
        _clock = new PinnedClock(T0);
        _store = new SqlRecurringTemplateStore(Resolver, Company.Id, _clock);
        _ledger = new RecurringRunLedgerService(Resolver, Atx, _clock);
        _port = new TestDraftPort();
        var policy = new RecurringDraftPolicy(Types, ["payment_voucher"]);
        _svc = new RecurringTemplateService(_store, new RecurringRunLedgerStore(_ledger), new RecurringTemplateGate(true), _clock, policy);
        var factory = new EligibleRecurringDocumentFactory(_store, policy, _port, new InMemoryRecurringSnapshotRegistry());
        _engine = new RecurringRunEngine(_svc.GuardedRunStore, factory, _clock, new RecurringRunPolicy(CatchUpWindowDays: 40, MaxAttempts: maxAttempts));
        _scheduler = new RecurringScheduler(_engine, new InMemoryRecurringLeaseStore(_clock), "worker-1");
    }

    private static RecurringTemplateRequest Req(DateOnly start) => new("sales_invoice", "payload-1", RecurrenceUnit.Month, 1, start, null, "UTC");
    private async Task<RecurringTemplate> Make(DateOnly start) => Ok(await _svc.CreateAsync(Actor, Req(start)));
    private Task<IReadOnlyList<RecurringRunView>> Runs(Guid template) => _ledger.ListAsync(Company.Id, template);
    private Task<long> RunRows() => Sql<long>($"SELECT count(*) FROM {Rr.Table}");

    [PostgresFact]
    public async Task Tick_creates_one_draft_per_cycle_and_a_second_tick_adds_nothing()
    {
        await Prep();
        var t = await Make(new DateOnly(2026, 11, 6));   // 11-06 and 12-06 are inside the 40-day window
        await _scheduler.TickAsync(Actor, Company.Id, _store);
        var runs = await Runs(t.Id);
        Assert.Equal(2, runs.Count(r => r.Status == RecurringRunStatus.Produced)); Assert.Equal(2, _port.Calls.Count);
        await _scheduler.TickAsync(Actor, Company.Id, _store);
        Assert.Equal(2, _port.Calls.Count); Assert.Equal(2L, await RunRows());
        Assert.Equal(_port.Calls.Count, _port.Calls.Select(c => c.Request.IdempotencyKey).Distinct().Count());   // one cycle, one draft identity
        Assert.All(runs, r => Assert.NotNull(r.DocumentId));
    }

    [PostgresFact]
    public async Task Pause_stops_production_and_resume_back_fills_only_within_the_window()
    {
        await Prep();
        var t = await Make(new DateOnly(2026, 8, 1));   // cycles 8-1 .. 12-1; window 40 days before 12-15 = 11-05
        Ok(await _svc.PauseAsync(Actor, t.Id, 1));
        var tick = await _scheduler.TickAsync(Actor, Company.Id, _store);
        Assert.Equal(1, tick.PausedSkipped); Assert.Equal(0L, await RunRows()); Assert.Empty(_port.Calls);
        Fails(await _svc.ClaimAsync(Actor, Company.Id, t.Id, 0, new DateOnly(2026, 12, 15)), ConfigStatus.Conflict, RecurringTemplateCodes.Paused);   // the service guard
        Ok(await _svc.ResumeAsync(Actor, t.Id, 2));
        await _scheduler.TickAsync(Actor, Company.Id, _store);
        var cycles = (await Runs(t.Id)).Select(r => r.CycleIndex).ToArray();
        Assert.Equal(new[] { 4 }, cycles);   // 12-01 only; older cycles beyond the window are never silently created
    }

    [PostgresFact]
    public async Task A_paused_template_is_refused_by_the_0079_trigger_even_when_the_service_guard_is_bypassed()
    {
        await Prep();
        var t = await Make(new DateOnly(2026, 12, 1));
        Ok(await _svc.PauseAsync(Actor, t.Id, 1));
        var refusal = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => _ledger.ClaimAsync(Actor, Company.Id, t.Id, new RecurrenceRule(RecurrenceUnit.Month, 1, new DateOnly(2026, 12, 1), null), 0, new DateOnly(2026, 12, 15)));
        Assert.Equal(Npgsql.PostgresErrorCodes.RaiseException, refusal.SqlState);
        Assert.Contains("paused", refusal.MessageText);
        Assert.Equal(0L, await RunRows());
    }

    [PostgresFact]
    public async Task A_skipped_cycle_is_never_claimed_and_a_cycle_with_a_run_cannot_be_skipped()
    {
        await Prep();
        var t = await Make(new DateOnly(2026, 11, 20));   // cycles 11-20 (past) and 12-20 (not due)
        Ok(await _svc.SkipAsync(Actor, Company.Id, t.Id, 0, "closed"));
        await _scheduler.TickAsync(Actor, Company.Id, _store);
        Assert.Equal(0L, await RunRows()); Assert.Empty(_port.Calls);
        var u = await Make(new DateOnly(2026, 12, 1));
        await _scheduler.TickAsync(Actor, Company.Id, _store);
        Fails(await _svc.SkipAsync(Actor, Company.Id, u.Id, 0, "late"), ConfigStatus.Conflict, RecurringTemplateCodes.CycleHasRun);
        Assert.Single(await _store.ListSkipsAsync(t.Id, default));
    }

    [PostgresFact]
    public async Task A_failed_draft_is_retried_within_the_bound_with_the_same_identity_and_then_exhausted()
    {
        await Prep();
        var t = await Make(new DateOnly(2026, 12, 1));
        var fail = true; _port.Behaviour = _ => fail ? RecurringDocumentOutcome.Failure("downstream_down") : RecurringDocumentOutcome.Success("sales_invoice", Guid.NewGuid());
        await _scheduler.TickAsync(Actor, Company.Id, _store);
        Assert.Equal(RecurringRunStatus.Failed, Assert.Single(await Runs(t.Id)).Status);
        fail = false;
        await _scheduler.TickAsync(Actor, Company.Id, _store);   // retry: attempt 2, same cycle, same idempotency key (the retry trigger takes the template FOR SHARE: no deadlock)
        var run = Assert.Single(await Runs(t.Id));
        Assert.Equal((RecurringRunStatus.Produced, 2), (run.Status, run.Attempt));
        Assert.Equal(2, _port.Calls.Count); Assert.Equal(1, _port.Calls.Select(c => c.Request.IdempotencyKey).Distinct().Count());
        // exhaustion on a second template: MaxAttempts 2, never a third attempt, never a second identity
        var u = await Make(new DateOnly(2026, 12, 2));
        _port.Calls.Clear(); _port.Behaviour = _ => RecurringDocumentOutcome.Failure("always");
        for (var i = 0; i < 4; i++) await _scheduler.TickAsync(Actor, Company.Id, _store);
        Assert.Equal(2, _port.Calls.Count(c => c.Request.TemplateId == u.Id));
        Assert.Equal(RecurringRunStatus.Failed, Assert.Single(await Runs(u.Id)).Status);
    }

    [PostgresFact]
    public async Task Unknown_or_closed_policy_creates_nothing_and_the_template_cannot_even_be_created()
    {
        await Prep();
        Assert.Equal("recurring_document_type_not_registered", (await _svc.CreateAsync(Actor, Req(new DateOnly(2026, 12, 1)) with { DocumentType = "ghost_type" })).Code);
        Assert.Equal("recurring_payment_type_forbidden", (await _svc.CreateAsync(Actor, Req(new DateOnly(2026, 12, 1)) with { DocumentType = "payment_voucher" })).Code);
        Assert.Empty(await _store.ListAsync(default));
        var closed = new EligibleRecurringDocumentFactory(_store, new RecurringDraftPolicy([], []), _port);
        var engine = new RecurringRunEngine(_svc.GuardedRunStore, closed, _clock);
        var t = await Make(new DateOnly(2026, 12, 1));
        Assert.Equal(RecurringPassStatus.FactoryNotRegistered, (await engine.RunDueAsync(Actor, Company.Id, t.ToState())).Status);
        Assert.Equal(0L, await RunRows()); Assert.Empty(_port.Calls);
    }

    [PostgresFact]
    public async Task Two_workers_racing_the_same_cycle_produce_one_draft_on_real_postgresql()
    {
        await Prep();
        var t = await Make(new DateOnly(2026, 12, 1));
        var other = new RecurringScheduler(_engine, new InMemoryRecurringLeaseStore(_clock), "worker-2");
        await Task.WhenAll(_scheduler.TickAsync(Actor, Company.Id, _store), other.TickAsync(Actor, Company.Id, _store));
        Assert.Single(await Runs(t.Id)); Assert.Single(_port.Calls);
        Assert.Equal(1L, await Events(RecurringAuditEvents.RunClaimed));
    }
}
