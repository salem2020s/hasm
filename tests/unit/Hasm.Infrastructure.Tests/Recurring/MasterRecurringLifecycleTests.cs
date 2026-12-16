using Hasm.Infrastructure.Recurring;
using Hasm.Infrastructure.Recurring.Scheduler;
using Hasm.Infrastructure.Recurring.Template;

namespace Hasm.Infrastructure.Tests.Recurring;

/// <summary>
/// M-REC-07 (unit composition): the complete lifecycle through the real template service, guarded run ledger, scheduler tick, engine and the eligible draft factory.
/// The PostgreSQL variant is NOT written here (NEEDS N-1: development base not authorized); nothing in this class claims PostgreSQL.
/// </summary>
public class MasterRecurringLifecycleTests
{
    private static readonly DateTimeOffset T0 = RecurringTemplateServiceTests.T0;   // 2026-12-15
    private readonly Guid _actor = Guid.NewGuid(), _company = Guid.NewGuid();
    private readonly TplClock _clock = new(T0);
    private readonly InMemoryRecurringTemplateStore _store;
    private readonly TplRunStore _runs;
    private readonly RecurringTemplateService _svc;
    private readonly DraftPort _port = new();
    private readonly RecurringScheduler _scheduler;
    private readonly RecurringRunEngine _engine;
    private static readonly string[] Types = ["sales_invoice"];

    public MasterRecurringLifecycleTests()
    {
        _store = new InMemoryRecurringTemplateStore(_clock); _runs = new TplRunStore(_clock);
        var policy = new RecurringDraftPolicy(Types, ["payment_voucher"]);
        _svc = new RecurringTemplateService(_store, _runs, new RecurringTemplateGate(true), _clock, policy);
        var factory = new EligibleRecurringDocumentFactory(_store, policy, _port, new InMemoryRecurringSnapshotRegistry());
        _engine = new RecurringRunEngine(_svc.GuardedRunStore, factory, _clock, new RecurringRunPolicy(CatchUpWindowDays: 40, MaxAttempts: 2));
        _scheduler = new RecurringScheduler(_engine, new InMemoryRecurringLeaseStore(_clock), "worker-1");
    }

    private async Task<RecurringTemplate> Make(DateOnly start) => (await _svc.CreateAsync(_actor, RecurringTemplateServiceTests.Req(start))).Value!;
    private int Produced => _runs.All.Count(r => r.Status == RecurringRunStatus.Produced);

    [Fact] public async Task Tick_creates_one_draft_per_cycle_and_a_second_tick_adds_nothing()
    {
        var t = await Make(new DateOnly(2026, 11, 6));   // 11-06 and 12-06 are inside the 40-day window
        await _scheduler.TickAsync(_actor, _company, _store);
        Assert.Equal(2, Produced); Assert.Equal(2, _port.Calls.Count);
        await _scheduler.TickAsync(_actor, _company, _store);
        Assert.Equal(2, _port.Calls.Count);
        Assert.Equal(_port.Calls.Count, _port.Calls.Select(c => c.Request.IdempotencyKey).Distinct().Count());
        Assert.All(_runs.All, r => Assert.NotNull(r.DocumentId));
        Assert.Equal(t.Id, _runs.All[0].TemplateId);
    }

    [Fact] public async Task Pause_stops_production_and_resume_back_fills_only_within_the_window()
    {
        var t = await Make(new DateOnly(2026, 8, 1));   // cycles 8-1, 9-1, 10-1, 11-1, 12-1; window 40 days before 12-15 = 11-05
        await _svc.PauseAsync(_actor, t.Id, 1);
        var tick = await _scheduler.TickAsync(_actor, _company, _store);
        Assert.Equal(1, tick.PausedSkipped); Assert.Empty(_runs.All); Assert.Empty(_port.Calls);
        Assert.Equal(RecurringTemplateCodes.Paused, (await _svc.ClaimAsync(_actor, _company, t.Id, 0, new DateOnly(2026, 12, 15))).Code);
        await _svc.ResumeAsync(_actor, t.Id, 2);
        await _scheduler.TickAsync(_actor, _company, _store);
        Assert.Equal([4], _runs.All.Select(r => r.CycleIndex));   // 12-01 only; older cycles beyond the window are reported, never silently created
    }

    [Fact] public async Task A_skipped_cycle_is_never_claimed_and_a_cycle_with_a_run_cannot_be_skipped()
    {
        var t = await Make(new DateOnly(2026, 11, 20));   // cycles 11-20 and 12-20 (not due)
        Assert.True((await _svc.SkipAsync(_actor, _company, t.Id, 0, "closed")).IsOk);
        await _scheduler.TickAsync(_actor, _company, _store);
        Assert.Empty(_runs.All); Assert.Empty(_port.Calls);
        var u = await Make(new DateOnly(2026, 12, 1));
        await _scheduler.TickAsync(_actor, _company, _store);
        Assert.Equal(RecurringTemplateCodes.CycleHasRun, (await _svc.SkipAsync(_actor, _company, u.Id, 0, "late")).Code);
    }

    [Fact] public async Task A_failed_draft_is_retried_within_the_bound_with_the_same_identity_and_then_exhausted()
    {
        await Make(new DateOnly(2026, 12, 1));
        var fail = true; _port.Behaviour = c => fail ? RecurringDocumentOutcome.Failure("downstream_down") : RecurringDocumentOutcome.Success("sales_invoice", Guid.NewGuid());
        await _scheduler.TickAsync(_actor, _company, _store);
        Assert.Equal(RecurringRunStatus.Failed, _runs.All.Single().Status);
        fail = false;
        await _scheduler.TickAsync(_actor, _company, _store);   // retry: attempt 2, same cycle, same idempotency key
        var run = _runs.All.Single();
        Assert.Equal(RecurringRunStatus.Produced, run.Status); Assert.Equal(2, run.Attempt);
        Assert.Equal(2, _port.Calls.Count); Assert.Equal(1, _port.Calls.Select(c => c.Request.IdempotencyKey).Distinct().Count());
    }

    [Fact] public async Task Retry_exhaustion_stops_and_never_creates_a_second_draft_identity()
    {
        await Make(new DateOnly(2026, 12, 1));
        _port.Behaviour = _ => RecurringDocumentOutcome.Failure("always");
        for (var i = 0; i < 4; i++) await _scheduler.TickAsync(_actor, _company, _store);
        Assert.Equal(2, _port.Calls.Count);   // MaxAttempts 2
        Assert.Equal(RecurringRunStatus.Failed, _runs.All.Single().Status);
    }

    [Fact] public async Task Unknown_or_closed_policy_creates_nothing_and_the_template_cannot_even_be_created()
    {
        Assert.Equal("recurring_document_type_not_registered", (await _svc.CreateAsync(_actor, RecurringTemplateServiceTests.Req() with { DocumentType = "ghost_type" })).Code);
        Assert.Equal("recurring_payment_type_forbidden", (await _svc.CreateAsync(_actor, RecurringTemplateServiceTests.Req() with { DocumentType = "payment_voucher" })).Code);
        var closed = new EligibleRecurringDocumentFactory(_store, new RecurringDraftPolicy([], []), _port);
        var engine = new RecurringRunEngine(_svc.GuardedRunStore, closed, _clock);
        var t = await Make(new DateOnly(2026, 12, 1));
        Assert.Equal(RecurringPassStatus.FactoryNotRegistered, (await engine.RunDueAsync(_actor, _company, t.ToState())).Status);
        Assert.Empty(_runs.All); Assert.Empty(_port.Calls);
    }

    [Fact] public async Task Two_workers_racing_the_same_cycle_produce_one_draft()
    {
        await Make(new DateOnly(2026, 12, 1));
        var other = new RecurringScheduler(_engine, new InMemoryRecurringLeaseStore(_clock), "worker-2");
        await Task.WhenAll(_scheduler.TickAsync(_actor, _company, _store), other.TickAsync(_actor, _company, _store));
        Assert.Single(_runs.All); Assert.Single(_port.Calls);
    }
}
