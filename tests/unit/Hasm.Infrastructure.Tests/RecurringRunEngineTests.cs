using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Recurring;
using Xunit;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 3.21 engine tests: deterministic, no PostgreSQL. The in-memory store mirrors the ledger contract (unique (template, cycle), revision checks, state transitions).</summary>
public class RecurringRunEngineTests
{
    private sealed class FakeClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class MemoryStore : IRecurringRunStore
    {
        private readonly object _gate = new();
        private readonly Dictionary<(Guid, int), RecurringRunView> _rows = new();
        private readonly TimeProvider _clock;
        public MemoryStore(TimeProvider clock) => _clock = clock;
        public int ClaimAttempts;
        public Func<Task>? BeforeClaim;
        public IReadOnlyList<RecurringRunView> All { get { lock (_gate) return _rows.Values.OrderBy(r => r.CycleIndex).ToList(); } }

        public void Seed(RecurringRunView v) { lock (_gate) _rows[(v.TemplateId, v.CycleIndex)] = v; }

        public Task<IReadOnlyList<RecurringRunView>> ListAsync(Guid companyId, Guid templateId, CancellationToken ct)
        { lock (_gate) return Task.FromResult<IReadOnlyList<RecurringRunView>>(_rows.Values.Where(r => r.TemplateId == templateId).OrderBy(r => r.CycleIndex).ToList()); }

        public async Task<ConfigResult<RecurringRunClaim>> ClaimAsync(Guid actor, Guid companyId, Guid templateId, RecurrenceRule rule, int cycleIndex, DateOnly today, CancellationToken ct)
        {
            Interlocked.Increment(ref ClaimAttempts);
            if (BeforeClaim is { } b) await b();
            var date = RecurrenceSchedule.CycleDate(rule, cycleIndex);
            if (date is null) return ConfigResult<RecurringRunClaim>.Fail(ConfigStatus.Invalid, "recurring_cycle_out_of_range");
            if (date > today) return ConfigResult<RecurringRunClaim>.Fail(ConfigStatus.PreconditionFailed, "recurring_cycle_not_due");
            lock (_gate)
            {
                if (_rows.TryGetValue((templateId, cycleIndex), out var existing)) return ConfigResult<RecurringRunClaim>.Ok(new(false, existing));
                var v = new RecurringRunView(Guid.NewGuid(), templateId, cycleIndex, date.Value, RecurringRunStatus.Claimed, null, null, null, 1, actor, _clock.GetUtcNow(), null, 1);
                _rows[(templateId, cycleIndex)] = v;
                return ConfigResult<RecurringRunClaim>.Ok(new(true, v));
            }
        }

        private ConfigResult<RecurringRunView> Move(Guid runId, long rev, RecurringRunStatus from, Func<RecurringRunView, RecurringRunView> f)
        {
            lock (_gate)
            {
                var cur = _rows.Values.FirstOrDefault(r => r.Id == runId);
                if (cur is null) return ConfigResult<RecurringRunView>.Fail(ConfigStatus.NotFound, "recurring_run_not_found");
                if (cur.Revision != rev) return ConfigResult<RecurringRunView>.Fail(ConfigStatus.PreconditionFailed, "revision_mismatch");
                if (cur.Status != from) return ConfigResult<RecurringRunView>.Fail(ConfigStatus.Conflict, "recurring_run_state_conflict");
                var n = f(cur) with { Revision = cur.Revision + 1 };
                _rows[(cur.TemplateId, cur.CycleIndex)] = n;
                return ConfigResult<RecurringRunView>.Ok(n);
            }
        }

        public Task<ConfigResult<RecurringRunView>> CompleteAsync(Guid actor, Guid companyId, Guid runId, long rev, string documentType, Guid documentId, CancellationToken ct) =>
            Task.FromResult(Move(runId, rev, RecurringRunStatus.Claimed, c => c with { Status = RecurringRunStatus.Produced, DocumentType = documentType, DocumentId = documentId, CompletedAtUtc = _clock.GetUtcNow() }));
        public Task<ConfigResult<RecurringRunView>> FailAsync(Guid actor, Guid companyId, Guid runId, long rev, string reason, CancellationToken ct) =>
            Task.FromResult(Move(runId, rev, RecurringRunStatus.Claimed, c => c with { Status = RecurringRunStatus.Failed, FailureReason = reason, CompletedAtUtc = _clock.GetUtcNow() }));
        public Task<ConfigResult<RecurringRunView>> RetryAsync(Guid actor, Guid companyId, Guid runId, long rev, CancellationToken ct) =>
            Task.FromResult(Move(runId, rev, RecurringRunStatus.Failed, c => c with { Status = RecurringRunStatus.Claimed, FailureReason = null, CompletedAtUtc = null, Attempt = c.Attempt + 1, ClaimedBy = actor, ClaimedAtUtc = _clock.GetUtcNow() }));
    }

    private sealed class Factory : IRecurringDocumentFactory
    {
        public bool IsRegistered => true;
        public List<RecurringDocumentRequest> Calls { get; } = [];
        public Func<RecurringDocumentRequest, RecurringDocumentOutcome> Behaviour { get; set; } = r => RecurringDocumentOutcome.Success("test_doc", Guid.NewGuid());
        public Task<RecurringDocumentOutcome> CreateAsync(RecurringDocumentRequest request, CancellationToken ct)
        { lock (Calls) Calls.Add(request); return Task.FromResult(Behaviour(request)); }
    }

    private sealed class Recorder : IRecurringRunObserver
    {
        public List<(RecurringCycleEvent, int)> Events { get; } = [];
        public void Observe(RecurringCycleEvent evt, Guid companyId, Guid templateId, int cycleIndex, string? detail) { lock (Events) Events.Add((evt, cycleIndex)); }
    }

    private static readonly Guid Actor = new(1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1), Company = new(2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2), Tpl = new(3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 3);
    private static readonly TimeZoneInfo Utc = TimeZoneInfo.Utc;

    private static (RecurringRunEngine engine, MemoryStore store, Factory factory, FakeClock clock, Recorder rec) Build(DateTimeOffset now, RecurringRunPolicy? p = null)
    {
        var clock = new FakeClock(now); var store = new MemoryStore(clock); var f = new Factory(); var rec = new Recorder();
        return (new RecurringRunEngine(store, f, clock, p, rec), store, f, clock, rec);
    }

    private static RecurringTemplateState Daily(DateOnly start, DateOnly? end = null) => new(Tpl, new RecurrenceRule(RecurrenceUnit.Day, 1, start, end), "UTC");
    private static DateTimeOffset At(int y, int m, int d, int h = 12) => new(y, m, d, h, 0, 0, TimeSpan.Zero);

    // ---- company-local date (time zone, DST, date line)

    [Fact]
    public void LocalDateFollowsOffsetAcrossMidnight()
    {
        var plus3 = TimeZoneInfo.CreateCustomTimeZone("t+3", TimeSpan.FromHours(3), "t+3", "t+3");
        var minus8 = TimeZoneInfo.CreateCustomTimeZone("t-8", TimeSpan.FromHours(-8), "t-8", "t-8");
        var instant = At(2026, 3, 10, 22);   // 22:00 UTC
        Assert.Equal(new DateOnly(2026, 3, 11), RecurringRunEngine.CompanyLocalDate(instant, plus3));
        Assert.Equal(new DateOnly(2026, 3, 10), RecurringRunEngine.CompanyLocalDate(instant, minus8));
        Assert.Equal(new DateOnly(2026, 3, 10), RecurringRunEngine.CompanyLocalDate(instant, Utc));
    }

    [Fact]
    public void LocalDateAcrossDstSpringForwardAndFallBack()
    {
        // US-style rule on a custom zone: +1h from 2026-03-08 02:00 to 2026-11-01 02:00 (UTC-5 base).
        var start = TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1, 1, 1, 2, 0, 0), 3, 8);
        var end = TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1, 1, 1, 2, 0, 0), 11, 1);
        var rule = TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(new DateTime(2026, 1, 1), new DateTime(2026, 12, 31), TimeSpan.FromHours(1), start, end);
        var zone = TimeZoneInfo.CreateCustomTimeZone("dst", TimeSpan.FromHours(-5), "dst", "dst", "dst-d", [rule]);
        // 2026-03-08 04:30 UTC is 23:30 on 7 March in standard time (-5) -> still 7 March; one hour later DST applies (-4).
        Assert.Equal(new DateOnly(2026, 3, 7), RecurringRunEngine.CompanyLocalDate(At(2026, 3, 8, 4).AddMinutes(30), zone));
        Assert.Equal(new DateOnly(2026, 3, 8), RecurringRunEngine.CompanyLocalDate(At(2026, 3, 8, 5).AddMinutes(30), zone));   // 05:30 UTC = 01:30 -4? before switch: 00:30 std -> 8 March
        // Summer: 03:30 UTC on 1 July is 23:30 (-4) on 30 June.
        Assert.Equal(new DateOnly(2026, 6, 30), RecurringRunEngine.CompanyLocalDate(At(2026, 7, 1, 3).AddMinutes(30), zone));
        // Fall back day: 2026-11-02 04:30 UTC = 23:30 on 1 Nov (-5, standard again).
        Assert.Equal(new DateOnly(2026, 11, 1), RecurringRunEngine.CompanyLocalDate(At(2026, 11, 2, 4).AddMinutes(30), zone));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Not/AZone")]
    public void UnknownTimeZoneIdIsNullAndEngineStops(string id)
    {
        Assert.Null(RecurringRunEngine.CompanyLocalDate(At(2026, 3, 10), id));
        var (e, s, f, _, _) = Build(At(2026, 3, 10));
        var t = Daily(new DateOnly(2026, 3, 10)) with { TimeZoneId = id };
        var r = e.RunDueAsync(Actor, Company, t).GetAwaiter().GetResult();
        Assert.Equal(RecurringPassStatus.InvalidTimeZone, r.Status);
        Assert.Empty(s.All); Assert.Empty(f.Calls);
    }

    // ---- schedule edge cases the engine relies on

    [Fact]
    public void LeapDayYearlyAndMonthEndCycles()
    {
        var yearly = new RecurrenceRule(RecurrenceUnit.Year, 1, new DateOnly(2024, 2, 29), null);
        Assert.Equal(new DateOnly(2025, 2, 28), RecurrenceSchedule.CycleDate(yearly, 1));
        Assert.Equal(new DateOnly(2028, 2, 29), RecurrenceSchedule.CycleDate(yearly, 4));
        var monthly = new RecurrenceRule(RecurrenceUnit.Month, 1, new DateOnly(2026, 1, 31), null);
        Assert.Equal(new DateOnly(2026, 4, 30), RecurrenceSchedule.CycleDate(monthly, 3));
        Assert.Equal(new DateOnly(2027, 1, 31), RecurrenceSchedule.CycleDate(monthly, 12));
    }

    [Fact]
    public async Task MonthEndSeriesRunsOnClampedDates()
    {
        var (e, s, f, _, _) = Build(At(2026, 3, 31), new RecurringRunPolicy(CatchUpWindowDays: 90));
        var t = new RecurringTemplateState(Tpl, new RecurrenceRule(RecurrenceUnit.Month, 1, new DateOnly(2026, 1, 31), null), "UTC");
        var r = await e.RunDueAsync(Actor, Company, t, Utc);
        Assert.Equal([new DateOnly(2026, 1, 31), new DateOnly(2026, 2, 28), new DateOnly(2026, 3, 31)], f.Calls.Select(c => c.CycleDate).OrderBy(d => d).ToArray());
        Assert.All(r.Cycles, c => Assert.Equal(RecurringCycleResult.Produced, c.Result));
        Assert.Equal(3, s.All.Count);
    }

    // ---- due computation, window and cap

    [Fact]
    public async Task NotYetDueCreatesNothing()
    {
        var (e, s, f, _, _) = Build(At(2026, 3, 9));
        var r = await e.RunDueAsync(Actor, Company, Daily(new DateOnly(2026, 3, 10)), Utc);
        Assert.Equal(RecurringPassStatus.Completed, r.Status);
        Assert.Empty(r.Cycles); Assert.Empty(s.All); Assert.Empty(f.Calls);
    }

    [Fact]
    public async Task DefaultPolicyDoesNotBackFillOlderCycles()
    {
        var (e, s, f, _, rec) = Build(At(2026, 3, 10));
        var r = await e.RunDueAsync(Actor, Company, Daily(new DateOnly(2026, 3, 5)), Utc);
        Assert.Single(f.Calls);
        Assert.Equal(new DateOnly(2026, 3, 10), f.Calls[0].CycleDate);
        Assert.Equal(5, r.Cycles.Count(c => c.Result == RecurringCycleResult.SkippedBeyondWindow));
        Assert.Single(s.All);
        Assert.Equal(5, rec.Events.Count(x => x.Item1 == RecurringCycleEvent.SkippedBeyondWindow));
    }

    [Fact]
    public async Task WindowAllowsBoundedBackFillOldestFirst()
    {
        var (e, _, f, _, _) = Build(At(2026, 3, 10), new RecurringRunPolicy(CatchUpWindowDays: 2));
        var r = await e.RunDueAsync(Actor, Company, Daily(new DateOnly(2026, 3, 5)), Utc);
        Assert.Equal([new DateOnly(2026, 3, 8), new DateOnly(2026, 3, 9), new DateOnly(2026, 3, 10)], f.Calls.Select(c => c.CycleDate).ToArray());
        Assert.Equal(3, r.Cycles.Count(c => c.Result == RecurringCycleResult.SkippedBeyondWindow));
    }

    [Fact]
    public async Task PassCapDefersTheRemainderAndNextPassContinues()
    {
        var (e, s, f, _, _) = Build(At(2026, 3, 10), new RecurringRunPolicy(CatchUpWindowDays: 10, MaxCyclesPerPass: 2));
        var t = Daily(new DateOnly(2026, 3, 8));
        var first = await e.RunDueAsync(Actor, Company, t, Utc);
        Assert.Equal(2, first.Cycles.Count(c => c.Result == RecurringCycleResult.Produced));
        Assert.Equal(1, first.Cycles.Count(c => c.Result == RecurringCycleResult.DeferredByPassCap));
        var second = await e.RunDueAsync(Actor, Company, t, Utc);
        Assert.Equal(1, second.Cycles.Count(c => c.Result == RecurringCycleResult.Produced));
        Assert.Equal(3, f.Calls.Count); Assert.Equal(3, s.All.Count);
    }

    [Fact]
    public async Task RuleEndStopsCycles()
    {
        var (e, _, f, _, _) = Build(At(2026, 3, 20), new RecurringRunPolicy(CatchUpWindowDays: 30));
        await e.RunDueAsync(Actor, Company, Daily(new DateOnly(2026, 3, 8), new DateOnly(2026, 3, 9)), Utc);
        Assert.Equal(2, f.Calls.Count);
    }

    [Fact]
    public async Task ScanLimitFailsClosedWithoutRunningAnything()
    {
        var (e, s, f, _, _) = Build(At(2030, 1, 1), new RecurringRunPolicy(CatchUpWindowDays: 3660, MaxScan: 10));
        var r = await e.RunDueAsync(Actor, Company, Daily(new DateOnly(2026, 1, 1)), Utc);
        Assert.Equal(RecurringPassStatus.ScanLimitExceeded, r.Status);
        Assert.Empty(s.All); Assert.Empty(f.Calls);
    }

    // ---- idempotency and concurrency

    [Fact]
    public async Task SecondPassIsIdempotent()
    {
        var (e, s, f, _, _) = Build(At(2026, 3, 10));
        var t = Daily(new DateOnly(2026, 3, 10));
        await e.RunDueAsync(Actor, Company, t, Utc);
        var again = await e.RunDueAsync(Actor, Company, t, Utc);
        Assert.Single(f.Calls); Assert.Single(s.All);
        Assert.Empty(again.Cycles);
    }

    [Fact]
    public async Task TwoWorkersRacingForTheSameOccurrenceCreateOneDocument()
    {
        var (e1, store, factory, clock, _) = Build(At(2026, 3, 10));
        var e2 = new RecurringRunEngine(store, factory, clock);
        var gate = new TaskCompletionSource();
        var arrived = 0;
        store.BeforeClaim = async () => { if (Interlocked.Increment(ref arrived) == 2) gate.SetResult(); await gate.Task; };   // both pass the list step and meet at the claim
        var t = Daily(new DateOnly(2026, 3, 10));
        var results = await Task.WhenAll(e1.RunDueAsync(Actor, Company, t, Utc), e2.RunDueAsync(Guid.NewGuid(), Company, t, Utc));
        Assert.Single(factory.Calls);
        Assert.Single(store.All);
        Assert.Equal(1, results.SelectMany(r => r.Cycles).Count(c => c.Result == RecurringCycleResult.Produced));
        Assert.Equal(1, results.SelectMany(r => r.Cycles).Count(c => c.Result == RecurringCycleResult.AlreadyClaimed));
    }

    [Fact]
    public async Task ManyWorkersManyCyclesEachCycleOnce()
    {
        var (_, store, factory, clock, _) = Build(At(2026, 3, 10));
        var policy = new RecurringRunPolicy(CatchUpWindowDays: 20);
        var t = Daily(new DateOnly(2026, 3, 1));
        var workers = Enumerable.Range(0, 8).Select(_ => new RecurringRunEngine(store, factory, clock, policy)).ToArray();
        await Task.WhenAll(workers.Select(w => Task.Run(() => w.RunDueAsync(Guid.NewGuid(), Company, t, Utc))));
        Assert.Equal(10, factory.Calls.Count);
        Assert.Equal(10, factory.Calls.Select(c => c.CycleIndex).Distinct().Count());
        Assert.Equal(10, store.All.Count(r => r.Status == RecurringRunStatus.Produced));
    }

    [Fact]
    public async Task FactoryReceivesStableIdempotencyKey()
    {
        var (e, _, f, _, _) = Build(At(2026, 3, 10));
        await e.RunDueAsync(Actor, Company, Daily(new DateOnly(2026, 3, 10)), Utc);
        Assert.Equal(RecurrenceSchedule.IdempotencyKey(Tpl, 0), f.Calls[0].IdempotencyKey);
        Assert.Equal(1, f.Calls[0].Attempt);
    }

    // ---- failure, retry, stale claim

    [Fact]
    public async Task FactoryFailureIsKeptThenRetriedUpToTheBound()
    {
        var (e, s, f, _, rec) = Build(At(2026, 3, 10), new RecurringRunPolicy(MaxAttempts: 3));
        f.Behaviour = _ => RecurringDocumentOutcome.Failure("no_template");
        var t = Daily(new DateOnly(2026, 3, 10));
        var p1 = await e.RunDueAsync(Actor, Company, t, Utc);
        Assert.Equal(RecurringCycleResult.Failed, Assert.Single(p1.Cycles).Result);
        Assert.Equal(("no_template", 1), (s.All[0].FailureReason, s.All[0].Attempt));
        await e.RunDueAsync(Actor, Company, t, Utc);   // attempt 2
        await e.RunDueAsync(Actor, Company, t, Utc);   // attempt 3
        Assert.Equal(3, f.Calls.Count);
        Assert.Equal(3, s.All[0].Attempt);
        var p4 = await e.RunDueAsync(Actor, Company, t, Utc);   // exhausted: no fourth attempt
        Assert.Equal(RecurringCycleResult.RetryExhausted, Assert.Single(p4.Cycles).Result);
        Assert.Equal(3, f.Calls.Count);
        Assert.Equal(RecurringRunStatus.Failed, s.All[0].Status);
        Assert.Contains((RecurringCycleEvent.RetryExhausted, 0), rec.Events);
    }

    [Fact]
    public async Task RetrySucceedsOnLaterAttempt()
    {
        var (e, s, f, _, _) = Build(At(2026, 3, 10));
        var n = 0;
        f.Behaviour = _ => ++n == 1 ? RecurringDocumentOutcome.Failure("transient") : RecurringDocumentOutcome.Success("test_doc", Guid.NewGuid());
        var t = Daily(new DateOnly(2026, 3, 10));
        await e.RunDueAsync(Actor, Company, t, Utc);
        var r = await e.RunDueAsync(Actor, Company, t, Utc);
        Assert.Equal(RecurringCycleResult.Produced, Assert.Single(r.Cycles).Result);
        Assert.Equal(RecurringRunStatus.Produced, s.All[0].Status);
        Assert.Equal(2, s.All[0].Attempt);
        Assert.Equal(2, f.Calls[1].Attempt);
    }

    [Fact]
    public async Task FactoryExceptionIsRecordedWithoutLeakingItsMessage()
    {
        var (e, s, f, _, _) = Build(At(2026, 3, 10));
        f.Behaviour = _ => throw new InvalidOperationException("secret connection string");
        var r = await e.RunDueAsync(Actor, Company, Daily(new DateOnly(2026, 3, 10)), Utc);
        Assert.Equal("factory_exception", Assert.Single(r.Cycles).Detail);
        Assert.Equal("factory_exception", s.All[0].FailureReason);
    }

    [Fact]
    public async Task SuccessWithoutDocumentIdIsFailure()
    {
        var (e, s, f, _, _) = Build(At(2026, 3, 10));
        f.Behaviour = _ => new RecurringDocumentOutcome(true, "test_doc", null, null);
        await e.RunDueAsync(Actor, Company, Daily(new DateOnly(2026, 3, 10)), Utc);
        Assert.Equal(RecurringRunStatus.Failed, s.All[0].Status);
        f.Behaviour = _ => new RecurringDocumentOutcome(true, "test_doc", Guid.Empty, null);
        await e.RunDueAsync(Actor, Company, Daily(new DateOnly(2026, 3, 10)), Utc);
        Assert.Equal(RecurringRunStatus.Failed, s.All[0].Status);
    }

    [Fact]
    public async Task OverlongFailureReasonIsTruncatedToLedgerLimit()
    {
        var (e, s, f, _, _) = Build(At(2026, 3, 10));
        f.Behaviour = _ => RecurringDocumentOutcome.Failure(new string('x', 500));
        await e.RunDueAsync(Actor, Company, Daily(new DateOnly(2026, 3, 10)), Utc);
        Assert.Equal(200, s.All[0].FailureReason!.Length);
    }

    [Fact]
    public async Task FreshClaimIsInFlightAndStaleClaimExpiresThenRetries()
    {
        var (e, s, f, clock, rec) = Build(At(2026, 3, 10, 10), new RecurringRunPolicy(StaleClaimAfter: TimeSpan.FromMinutes(30)));
        var t = Daily(new DateOnly(2026, 3, 10));
        s.Seed(new RecurringRunView(Guid.NewGuid(), Tpl, 0, new DateOnly(2026, 3, 10), RecurringRunStatus.Claimed, null, null, null, 1, Guid.NewGuid(), clock.Now, null, 1));
        clock.Now = clock.Now.AddMinutes(10);
        var fresh = await e.RunDueAsync(Actor, Company, t, Utc);
        Assert.Equal(RecurringCycleResult.InFlight, Assert.Single(fresh.Cycles).Result);
        Assert.Empty(f.Calls);
        clock.Now = clock.Now.AddMinutes(40);
        var stale = await e.RunDueAsync(Actor, Company, t, Utc);
        Assert.Equal(RecurringCycleResult.Produced, Assert.Single(stale.Cycles).Result);
        Assert.Equal(2, s.All[0].Attempt);
        Assert.Contains((RecurringCycleEvent.StaleClaimExpired, 0), rec.Events);
    }

    [Fact]
    public async Task StaleClaimWithExhaustedAttemptsStaysFailed()
    {
        var (e, s, f, clock, _) = Build(At(2026, 3, 10, 10), new RecurringRunPolicy(MaxAttempts: 1));
        s.Seed(new RecurringRunView(Guid.NewGuid(), Tpl, 0, new DateOnly(2026, 3, 10), RecurringRunStatus.Claimed, null, null, null, 1, Guid.NewGuid(), clock.Now.AddHours(-2), null, 1));
        var r = await e.RunDueAsync(Actor, Company, Daily(new DateOnly(2026, 3, 10)), Utc);
        Assert.Equal(RecurringCycleResult.RetryExhausted, Assert.Single(r.Cycles).Result);
        Assert.Equal("claim_expired", s.All[0].FailureReason);
        Assert.Empty(f.Calls);
    }

    [Fact]
    public async Task ProducedRunIsNeverTouchedAgain()
    {
        var (e, s, f, clock, _) = Build(At(2026, 3, 10));
        var doc = Guid.NewGuid();
        s.Seed(new RecurringRunView(Guid.NewGuid(), Tpl, 0, new DateOnly(2026, 3, 10), RecurringRunStatus.Produced, "test_doc", doc, null, 1, Actor, clock.Now, clock.Now, 2));
        var r = await e.RunDueAsync(Actor, Company, Daily(new DateOnly(2026, 3, 10)), Utc);
        Assert.Empty(r.Cycles); Assert.Empty(f.Calls);
        Assert.Equal(doc, s.All[0].DocumentId);
    }

    // ---- pause / resume

    [Fact]
    public async Task PausedTemplateDoesNothingAndResumeBoundsBackFill()
    {
        var (e, s, f, clock, _) = Build(At(2026, 3, 10), new RecurringRunPolicy(CatchUpWindowDays: 1));
        var t = Daily(new DateOnly(2026, 3, 10)).Pause();
        var paused = await e.RunDueAsync(Actor, Company, t, Utc);
        Assert.Equal(RecurringPassStatus.Paused, paused.Status);
        Assert.Empty(s.All); Assert.Empty(f.Calls);
        clock.Now = At(2026, 3, 14);
        var resumed = await e.RunDueAsync(Actor, Company, t.Resume(), Utc);
        Assert.Equal(RecurringPassStatus.Completed, resumed.Status);
        Assert.Equal([new DateOnly(2026, 3, 13), new DateOnly(2026, 3, 14)], f.Calls.Select(c => c.CycleDate).ToArray());
        Assert.Equal(3, resumed.Cycles.Count(c => c.Result == RecurringCycleResult.SkippedBeyondWindow));   // 10, 11, 12 reported, never silent
    }

    // ---- inert-by-default and input validation

    [Fact]
    public async Task UnregisteredFactoryClaimsNothing()
    {
        var clock = new FakeClock(At(2026, 3, 10)); var store = new MemoryStore(clock);
        var e = new RecurringRunEngine(store, new UnregisteredRecurringDocumentFactory(), clock);
        var r = await e.RunDueAsync(Actor, Company, Daily(new DateOnly(2026, 3, 10)), Utc);
        Assert.Equal(RecurringPassStatus.FactoryNotRegistered, r.Status);
        Assert.Empty(store.All); Assert.Equal(0, store.ClaimAttempts);
    }

    [Fact]
    public async Task InvalidInputsFailClosed()
    {
        var (e, s, f, _, _) = Build(At(2026, 3, 10));
        var good = Daily(new DateOnly(2026, 3, 10));
        Assert.Equal(RecurringPassStatus.InvalidInput, (await e.RunDueAsync(Guid.Empty, Company, good, Utc)).Status);
        Assert.Equal(RecurringPassStatus.InvalidInput, (await e.RunDueAsync(Actor, Guid.Empty, good, Utc)).Status);
        Assert.Equal(RecurringPassStatus.InvalidInput, (await e.RunDueAsync(Actor, Company, good with { TemplateId = Guid.Empty }, Utc)).Status);
        var badRule = good with { Rule = new RecurrenceRule(RecurrenceUnit.Day, 0, new DateOnly(2026, 3, 10), null) };
        Assert.Equal(RecurringPassStatus.InvalidInput, (await e.RunDueAsync(Actor, Company, badRule, Utc)).Status);
        Assert.Empty(s.All); Assert.Empty(f.Calls);
    }

    [Theory]
    [InlineData(-1, 1, 1)]
    [InlineData(0, 0, 1)]
    [InlineData(0, 1, 0)]
    [InlineData(0, 1, 21)]
    public async Task InvalidPolicyFailsClosed(int window, int cap, int attempts)
    {
        var (e, s, _, _, _) = Build(At(2026, 3, 10), new RecurringRunPolicy(window, cap, attempts));
        Assert.Equal(RecurringPassStatus.InvalidInput, (await e.RunDueAsync(Actor, Company, Daily(new DateOnly(2026, 3, 10)), Utc)).Status);
        Assert.Empty(s.All);
    }

    [Fact]
    public async Task ObserverExceptionNeverChangesOutcome()
    {
        var clock = new FakeClock(At(2026, 3, 10)); var store = new MemoryStore(clock); var f = new Factory();
        var e = new RecurringRunEngine(store, f, clock, null, new Throwing());
        var r = await e.RunDueAsync(Actor, Company, Daily(new DateOnly(2026, 3, 10)), Utc);
        Assert.Equal(RecurringCycleResult.Produced, Assert.Single(r.Cycles).Result);
    }

    private sealed class Throwing : IRecurringRunObserver
    {
        public void Observe(RecurringCycleEvent evt, Guid companyId, Guid templateId, int cycleIndex, string? detail) => throw new InvalidOperationException("boom");
    }

    [Fact]
    public async Task ObserverSeesClaimProducedSequence()
    {
        var (e, _, _, _, rec) = Build(At(2026, 3, 10));
        await e.RunDueAsync(Actor, Company, Daily(new DateOnly(2026, 3, 10)), Utc);
        Assert.Equal([(RecurringCycleEvent.Claimed, 0), (RecurringCycleEvent.Produced, 0)], rec.Events.ToArray());
    }

    [Fact]
    public async Task CancellationStopsThePass()
    {
        var (e, s, _, _, _) = Build(At(2026, 3, 10));
        using var cts = new CancellationTokenSource(); cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => e.RunDueAsync(Actor, Company, Daily(new DateOnly(2026, 3, 10)), Utc, cts.Token));
        Assert.Empty(s.All);
    }
}
