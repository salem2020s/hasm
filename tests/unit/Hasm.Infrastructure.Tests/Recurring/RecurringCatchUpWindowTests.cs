using Hasm.Infrastructure.Recurring;
using Hasm.Infrastructure.Recurring.Template;

namespace Hasm.Infrastructure.Tests.Recurring;

/// <summary>Catch-up window (default 0 days, company-configurable up to 31; D-634 D4, D-637) and the 30-minute stale claim, through the template service and the guarded run store.</summary>
public class RecurringCatchUpWindowTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
    private readonly Guid _actor = Guid.NewGuid(), _company = Guid.NewGuid();
    private readonly TplClock _clock = new(T0);
    private readonly InMemoryRecurringTemplateStore _store;
    private readonly TplRunStore _runs;
    private readonly TplFactory _factory = new();
    private readonly RecurringTemplateService _svc;

    public RecurringCatchUpWindowTests()
    {
        _store = new InMemoryRecurringTemplateStore(_clock); _runs = new TplRunStore(_clock);
        _svc = new RecurringTemplateService(_store, _runs, new RecurringTemplateGate(true), _clock);
    }

    // daily from 10 Dec: cycles 0..5 are dated 10..15 Dec; today is 15 Dec
    private async Task<RecurringTemplate> Daily() => (await _svc.CreateAsync(_actor, new RecurringTemplateRequest("sales_invoice", "p", RecurrenceUnit.Day, 1, new DateOnly(2026, 12, 10), null, "UTC"))).Value!;
    private RecurringRunEngine Engine(RecurringRunPolicy? p) => new(_svc.GuardedRunStore, _factory, _clock, p);

    [Fact] public async Task Default_window_is_zero_only_todays_cycle_is_produced_older_are_reported_skipped_beyond_window()
    {
        var t = await Daily();
        var pass = await Engine(null).RunDueAsync(_actor, _company, t.ToState());
        Assert.Equal(0, new RecurringRunPolicy().CatchUpWindowDays);
        Assert.Single(_factory.Calls); Assert.Equal(new DateOnly(2026, 12, 15), _factory.Calls[0].CycleDate);
        Assert.Equal(5, pass.Cycles.Count(c => c.Result == RecurringCycleResult.SkippedBeyondWindow));   // never silent
        Assert.Equal(1, pass.Cycles.Count(c => c.Result == RecurringCycleResult.Produced));
    }

    [Theory]
    [InlineData(0, 1)] [InlineData(1, 2)] [InlineData(3, 4)] [InlineData(5, 6)] [InlineData(31, 6)]
    public async Task Window_boundaries_decide_how_many_cycles_are_back_filled(int window, int produced)
    {
        var t = await Daily();
        await Engine(RecurringTemplateValidator.PolicyForWindow(window)).RunDueAsync(_actor, _company, t.ToState());
        Assert.Equal(produced, _factory.Calls.Count);
        Assert.Equal(Enumerable.Range(6 - produced, produced), _factory.Calls.Select(c => c.CycleIndex).Order());   // the NEWEST cycles
    }

    [Fact] public async Task Window_above_31_is_not_a_valid_company_setting() => Assert.Null(RecurringTemplateValidator.PolicyForWindow(32));

    [Fact] public async Task Resume_back_fills_only_inside_the_window_and_loses_no_cycle_record()
    {
        var t = await Daily();
        await _svc.PauseAsync(_actor, t.Id, 1);
        _clock.Now = T0.AddDays(2);   // now 17 Dec: cycles 0..7 due
        var paused = await Engine(RecurringTemplateValidator.PolicyForWindow(1)).RunDueAsync(_actor, _company, (await _store.GetAsync(t.Id, default))!.ToState());
        Assert.Equal(RecurringPassStatus.Paused, paused.Status); Assert.Empty(_factory.Calls);
        await _svc.ResumeAsync(_actor, t.Id, 2);
        var pass = await Engine(RecurringTemplateValidator.PolicyForWindow(1)).RunDueAsync(_actor, _company, (await _store.GetAsync(t.Id, default))!.ToState());
        Assert.Equal([6, 7], _factory.Calls.Select(c => c.CycleIndex).Order().ToArray());   // 16 and 17 Dec (window 1)
        Assert.Equal(6, pass.Cycles.Count(c => c.Result == RecurringCycleResult.SkippedBeyondWindow));
    }

    [Fact] public async Task Pass_cap_defers_the_rest_without_skipping_them()
    {
        var t = await Daily();
        var pass = await Engine(new RecurringRunPolicy(CatchUpWindowDays: 31, MaxCyclesPerPass: 2)).RunDueAsync(_actor, _company, t.ToState());
        Assert.Equal(2, _factory.Calls.Count); Assert.Equal(4, pass.Cycles.Count(c => c.Result == RecurringCycleResult.DeferredByPassCap));
        await Engine(new RecurringRunPolicy(CatchUpWindowDays: 31, MaxCyclesPerPass: 10)).RunDueAsync(_actor, _company, t.ToState());
        Assert.Equal(6, _factory.Calls.Count); Assert.Equal(6, _factory.Calls.Select(c => c.CycleIndex).Distinct().Count());   // each cycle exactly once
    }

    // ---- 30-minute stale claim
    private async Task<RecurringRunView> ClaimedRun(RecurringTemplate t)
    {
        var claim = (await _svc.ClaimAsync(_actor, _company, t.Id, 5, new DateOnly(2026, 12, 15))).Value!;
        Assert.True(claim.Created); return claim.Run;
    }

    [Fact] public async Task Default_stale_claim_is_thirty_minutes() => Assert.Equal(TimeSpan.FromMinutes(30), new RecurringRunPolicy().StaleClaim);

    [Fact] public async Task Claim_younger_than_thirty_minutes_is_in_flight_and_untouched()
    {
        var t = await Daily(); await ClaimedRun(t);
        _clock.Now = T0.AddMinutes(30).AddTicks(-1);
        var pass = await Engine(null).RunDueAsync(_actor, _company, t.ToState());
        Assert.Equal(RecurringCycleResult.InFlight, pass.Cycles.Single(c => c.CycleIndex == 5).Result);
        Assert.Equal(RecurringRunStatus.Claimed, _runs.All.Single(r => r.CycleIndex == 5).Status); Assert.DoesNotContain(_factory.Calls, c => c.CycleIndex == 5);
    }

    [Fact] public async Task Claim_of_exactly_thirty_minutes_expires_with_claim_expired_and_is_retried()
    {
        var t = await Daily(); await ClaimedRun(t);
        _clock.Now = T0.AddMinutes(30);
        var pass = await Engine(null).RunDueAsync(_actor, _company, t.ToState());
        var run = _runs.All.Single(r => r.CycleIndex == 5);
        Assert.Equal(RecurringCycleResult.Produced, pass.Cycles.Single(c => c.CycleIndex == 5).Result);   // expired (claim_expired) then retried by the engine as attempt 2
        Assert.Equal(2, run.Attempt); Assert.Equal(RecurringRunStatus.Produced, run.Status);
    }

    [Fact] public async Task Stale_claim_on_a_paused_template_is_expired_by_nobody_and_not_retried()
    {
        var t = await Daily(); await ClaimedRun(t);
        await _svc.PauseAsync(_actor, t.Id, 1);
        _clock.Now = T0.AddHours(2);
        var pass = await Engine(null).RunDueAsync(_actor, _company, (await _store.GetAsync(t.Id, default))!.ToState());
        Assert.Equal(RecurringPassStatus.Paused, pass.Status);
        Assert.Equal(RecurringRunStatus.Claimed, _runs.All.Single().Status); Assert.Equal(0, _runs.RetryCalls);
    }

    [Fact] public async Task Retry_attempts_are_bounded_then_reported_exhausted()
    {
        var t = await Daily(); _factory.Behaviour = _ => RecurringDocumentOutcome.Failure("always");
        var policy = new RecurringRunPolicy(MaxAttempts: 2);
        await Engine(policy).RunDueAsync(_actor, _company, t.ToState());   // attempt 1 fails
        await Engine(policy).RunDueAsync(_actor, _company, t.ToState());   // retry: attempt 2 fails
        var last = await Engine(policy).RunDueAsync(_actor, _company, t.ToState());
        Assert.Equal(RecurringCycleResult.RetryExhausted, last.Cycles.Single(c => c.Result == RecurringCycleResult.RetryExhausted).Result);
        Assert.Equal(2, _runs.All.Single().Attempt);
    }
}
