using Hasm.Infrastructure.Recurring;
using Hasm.Infrastructure.Recurring.Scheduler;
using Hasm.Infrastructure.Recurring.Template;

namespace Hasm.Infrastructure.Tests.Recurring;

/// <summary>N1-T4: the scheduler tick over the stored templates, through the engine over the guarded run store (pause and skip obey the 0079 triggers).</summary>
public class RecurringSchedulerTickTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
    private readonly Guid _actor = Guid.NewGuid(), _company = Guid.NewGuid();
    private readonly TplClock _clock = new(T0);
    private readonly InMemoryRecurringTemplateStore _store;
    private readonly TplRunStore _runs;
    private readonly TplFactory _factory = new();
    private readonly RecurringTemplateService _svc;
    private readonly InMemoryRecurringLeaseStore _leases;

    public RecurringSchedulerTickTests()
    {
        _store = new InMemoryRecurringTemplateStore(_clock); _runs = new TplRunStore(_clock); _leases = new InMemoryRecurringLeaseStore(_clock);
        _svc = new RecurringTemplateService(_store, _runs, new RecurringTemplateGate(true), _clock);
    }

    private RecurringScheduler Scheduler(string worker = "w1", int cap = 200, RecurringRunPolicy? policy = null) =>
        new(new RecurringRunEngine(_svc.GuardedRunStore, _factory, _clock, policy), _leases, worker, null, cap);

    // monthly from 1 Oct: cycles 0,1,2 due on 15 Dec; with window 0 only the cycle dated today-or-later is not skipped, so use a start of 1 Dec (one cycle, dated inside the window)
    private async Task<RecurringTemplate> Tpl(DateOnly? start = null) => (await _svc.CreateAsync(_actor, new RecurringTemplateRequest("sales_invoice", "p", RecurrenceUnit.Month, 1, start ?? new DateOnly(2026, 12, 15), null, "UTC"))).Value!;

    [Fact] public async Task Tick_runs_every_active_template_once_and_creates_one_document_per_cycle()
    {
        var a = await Tpl(); var b = await Tpl();
        var tick = await Scheduler().TickAsync(_actor, _company, _store);
        Assert.Equal(2, tick.Reports.Count); Assert.All(tick.Reports, r => Assert.Equal(RecurringTemplateOutcome.Ran, r.Outcome));
        Assert.Equal(2, _factory.Calls.Count); Assert.Equal(2, _runs.All.Count(r => r.Status == RecurringRunStatus.Produced));
        // a second tick finds nothing new
        var again = await Scheduler().TickAsync(_actor, _company, _store);
        Assert.Equal(2, _factory.Calls.Count);
        Assert.All(again.Reports, r => Assert.Equal(RecurringPassStatus.Completed, r.Pass!.Status));
        Assert.Equal(new[] { a.Id, b.Id }.Order(), _runs.All.Select(r => r.TemplateId).Order());
    }

    [Fact] public async Task Paused_template_is_not_offered_to_the_engine_and_not_leased()
    {
        var a = await Tpl(); var b = await Tpl();
        await _svc.PauseAsync(_actor, b.Id, 1);
        var tick = await Scheduler().TickAsync(_actor, _company, _store);
        Assert.Equal(1, tick.PausedSkipped); Assert.Single(tick.Reports); Assert.Equal(a.Id, tick.Reports[0].TemplateId);
        Assert.Single(_factory.Calls); Assert.DoesNotContain(_runs.All, r => r.TemplateId == b.Id);
        Assert.False(_leases.IsHeld(RecurringScheduler.LeaseKey(_company, b.Id)));
    }

    [Fact] public async Task Resumed_template_runs_again()
    {
        var a = await Tpl(); await _svc.PauseAsync(_actor, a.Id, 1);
        Assert.Empty((await Scheduler().TickAsync(_actor, _company, _store)).Reports);
        await _svc.ResumeAsync(_actor, a.Id, 2);
        Assert.Single((await Scheduler().TickAsync(_actor, _company, _store)).Reports); Assert.Single(_factory.Calls);
    }

    [Fact] public async Task Skipped_cycle_produces_no_document_while_other_cycles_do()
    {
        var t = await Tpl(new DateOnly(2026, 11, 15));   // cycles 0 (15 Nov) and 1 (15 Dec) are due; window 31 so both are inside
        await _svc.SkipAsync(_actor, _company, t.Id, 0, "holiday");
        var tick = await Scheduler(policy: new RecurringRunPolicy(CatchUpWindowDays: 31)).TickAsync(_actor, _company, _store);
        Assert.Single(_factory.Calls); Assert.Equal(1, _factory.Calls[0].CycleIndex);
        var cycles = tick.Reports[0].Pass!.Cycles;
        Assert.Equal(RecurringCycleResult.AlreadyClaimed, cycles.Single(c => c.CycleIndex == 0).Result);   // refused by the guard: nothing created
        Assert.Equal(RecurringTemplateCodes.CycleSkipped, cycles.Single(c => c.CycleIndex == 0).Detail);
        Assert.Equal(RecurringCycleResult.Produced, cycles.Single(c => c.CycleIndex == 1).Result);
        Assert.DoesNotContain(_runs.All, r => r.CycleIndex == 0);
    }

    [Fact] public async Task Two_workers_ticking_concurrently_produce_each_cycle_exactly_once()
    {
        for (var i = 0; i < 5; i++) await Tpl();
        var w1 = Scheduler("w1"); var w2 = Scheduler("w2");
        await Task.WhenAll(Task.Run(() => w1.TickAsync(_actor, _company, _store)), Task.Run(() => w2.TickAsync(_actor, _company, _store)));
        await Task.WhenAll(Task.Run(() => w1.TickAsync(_actor, _company, _store)), Task.Run(() => w2.TickAsync(_actor, _company, _store)));
        Assert.Equal(5, _factory.Calls.Count); Assert.Equal(5, _factory.Calls.Select(c => c.IdempotencyKey).Distinct().Count());
        Assert.Equal(5, _runs.All.Count(r => r.Status == RecurringRunStatus.Produced));
    }

    [Fact] public async Task Lease_held_elsewhere_is_reported_and_nothing_runs()
    {
        var a = await Tpl();
        await using var held = await _leases.TryAcquireAsync(RecurringScheduler.LeaseKey(_company, a.Id), "other", TimeSpan.FromMinutes(5), default);
        var tick = await Scheduler().TickAsync(_actor, _company, _store);
        Assert.Equal(RecurringTemplateOutcome.LeaseHeldElsewhere, tick.Reports[0].Outcome); Assert.Empty(_factory.Calls);
    }

    [Fact] public async Task Deferred_templates_are_offered_first_in_the_next_tick()
    {
        var t1 = await Tpl(); _clock.Now = T0.AddSeconds(1); var t2 = await Tpl(); _clock.Now = T0.AddSeconds(2); var t3 = await Tpl();
        var s = Scheduler(cap: 1);
        var first = await s.TickAsync(_actor, _company, _store);
        Assert.Equal([RecurringTemplateOutcome.Ran, RecurringTemplateOutcome.Deferred, RecurringTemplateOutcome.Deferred], first.Reports.Select(r => r.Outcome).ToArray());
        Assert.Equal(t1.Id, first.Reports[0].TemplateId);
        var second = await s.TickAsync(_actor, _company, _store);
        Assert.Equal(t2.Id, second.Reports[0].TemplateId); Assert.Equal(RecurringTemplateOutcome.Ran, second.Reports[0].Outcome);   // t2 and t3 were deferred: they go first
        var third = await s.TickAsync(_actor, _company, _store);
        Assert.Equal(t3.Id, third.Reports[0].TemplateId);
        Assert.Equal(3, _factory.Calls.Count);
    }

    [Fact] public async Task Factory_failure_is_recorded_and_other_templates_still_run()
    {
        var a = await Tpl(); var b = await Tpl();
        _factory.Behaviour = r => r.TemplateId == a.Id ? RecurringDocumentOutcome.Failure("no_stock") : RecurringDocumentOutcome.Success("test_doc", Guid.NewGuid());
        var tick = await Scheduler().TickAsync(_actor, _company, _store);
        Assert.All(tick.Reports, r => Assert.Equal(RecurringTemplateOutcome.Ran, r.Outcome));
        Assert.Equal(RecurringRunStatus.Failed, _runs.All.Single(r => r.TemplateId == a.Id).Status);
        Assert.Equal(RecurringRunStatus.Produced, _runs.All.Single(r => r.TemplateId == b.Id).Status);
    }

    [Fact] public async Task Failed_run_is_retried_by_the_next_tick_within_the_attempt_bound_and_not_while_paused()
    {
        var a = await Tpl(); var fail = true;
        _factory.Behaviour = _ => fail ? RecurringDocumentOutcome.Failure("transient") : RecurringDocumentOutcome.Success("test_doc", Guid.NewGuid());
        await Scheduler().TickAsync(_actor, _company, _store);
        Assert.Equal(RecurringRunStatus.Failed, _runs.All.Single().Status);
        await _svc.PauseAsync(_actor, a.Id, 1);
        await Scheduler().TickAsync(_actor, _company, _store);   // paused: not offered, no retry
        Assert.Equal(0, _runs.RetryCalls);
        await _svc.ResumeAsync(_actor, a.Id, 2); fail = false;
        await Scheduler().TickAsync(_actor, _company, _store);
        var run = _runs.All.Single(); Assert.Equal(RecurringRunStatus.Produced, run.Status); Assert.Equal(2, run.Attempt);
    }

    [Fact] public async Task Pause_between_listing_and_claim_is_still_refused_by_the_guard()
    {
        var a = await Tpl();
        await _svc.PauseAsync(_actor, a.Id, 1);
        // an engine pass handed a stale (unpaused) state still cannot claim: the guard re-reads under the template lock
        var engine = new RecurringRunEngine(_svc.GuardedRunStore, _factory, _clock);
        var pass = await engine.RunDueAsync(_actor, _company, a.ToState());
        Assert.Empty(_factory.Calls); Assert.Empty(_runs.All);
        Assert.Equal(RecurringCycleResult.AlreadyClaimed, pass.Cycles.Single().Result); Assert.Equal(RecurringTemplateCodes.Paused, pass.Cycles.Single().Detail);
    }

    [Fact] public async Task Null_store_throws() => await Assert.ThrowsAsync<ArgumentNullException>(() => Scheduler().TickAsync(_actor, _company, null!));
}
