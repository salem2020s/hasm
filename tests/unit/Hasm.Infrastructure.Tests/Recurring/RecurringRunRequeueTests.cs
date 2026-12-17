using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Recurring;
using Hasm.Infrastructure.Recurring.Scheduler;
using Hasm.Infrastructure.Recurring.Template;
using Xunit;

namespace Hasm.Infrastructure.Tests;

/// <summary>Q-L2: manual requeue of a Failed run (RecurringRunEngine.RequeueAsync), the tick driver and the advisory lock key. Deterministic, no PostgreSQL.</summary>
public class RecurringRunRequeueTests
{
    private sealed class FakeClock(DateTimeOffset now) : TimeProvider { public DateTimeOffset Now { get; set; } = now; public override DateTimeOffset GetUtcNow() => Now; }

    /// <summary>Ledger contract in memory: unique (company, template, cycle), revision and state checks, one lock for all moves.</summary>
    private sealed class Store(TimeProvider clock) : IRecurringRunStore
    {
        private readonly object _gate = new();
        private readonly Dictionary<(Guid, Guid, int), RecurringRunView> _rows = [];
        public int RetryCalls;
        public void Seed(Guid company, RecurringRunView v) { lock (_gate) _rows[(company, v.TemplateId, v.CycleIndex)] = v; }
        public IReadOnlyList<RecurringRunView> All { get { lock (_gate) return _rows.Values.ToList(); } }
        public Task<IReadOnlyList<RecurringRunView>> ListAsync(Guid companyId, Guid templateId, CancellationToken ct)
        { lock (_gate) return Task.FromResult<IReadOnlyList<RecurringRunView>>(_rows.Where(r => r.Key.Item1 == companyId && r.Key.Item2 == templateId).Select(r => r.Value).ToList()); }
        public Task<ConfigResult<RecurringRunClaim>> ClaimAsync(Guid actor, Guid companyId, Guid templateId, RecurrenceRule rule, int cycleIndex, DateOnly today, CancellationToken ct) =>
            throw new NotSupportedException();
        private ConfigResult<RecurringRunView> Move(Guid company, Guid runId, long rev, RecurringRunStatus from, Func<RecurringRunView, RecurringRunView> f)
        {
            lock (_gate)
            {
                var kv = _rows.FirstOrDefault(r => r.Key.Item1 == company && r.Value.Id == runId);
                if (kv.Value is null) return ConfigResult<RecurringRunView>.Fail(ConfigStatus.NotFound, "recurring_run_not_found");
                var cur = kv.Value;
                if (cur.Revision != rev) return ConfigResult<RecurringRunView>.Fail(ConfigStatus.PreconditionFailed, "revision_mismatch");
                if (cur.Status != from) return ConfigResult<RecurringRunView>.Fail(ConfigStatus.Conflict, "recurring_run_state_conflict");
                var n = f(cur) with { Revision = cur.Revision + 1 };
                _rows[kv.Key] = n;
                return ConfigResult<RecurringRunView>.Ok(n);
            }
        }
        public Task<ConfigResult<RecurringRunView>> CompleteAsync(Guid actor, Guid companyId, Guid runId, long rev, string documentType, Guid documentId, CancellationToken ct) =>
            Task.FromResult(Move(companyId, runId, rev, RecurringRunStatus.Claimed, c => c with { Status = RecurringRunStatus.Produced, DocumentType = documentType, DocumentId = documentId, CompletedAtUtc = clock.GetUtcNow() }));
        public Task<ConfigResult<RecurringRunView>> FailAsync(Guid actor, Guid companyId, Guid runId, long rev, string reason, CancellationToken ct) =>
            Task.FromResult(Move(companyId, runId, rev, RecurringRunStatus.Claimed, c => c with { Status = RecurringRunStatus.Failed, FailureReason = reason, CompletedAtUtc = clock.GetUtcNow() }));
        public Task<ConfigResult<RecurringRunView>> RetryAsync(Guid actor, Guid companyId, Guid runId, long rev, CancellationToken ct)
        {
            Interlocked.Increment(ref RetryCalls);
            return Task.FromResult(Move(companyId, runId, rev, RecurringRunStatus.Failed, c => c with { Status = RecurringRunStatus.Claimed, FailureReason = null, CompletedAtUtc = null, Attempt = c.Attempt + 1, ClaimedBy = actor, ClaimedAtUtc = clock.GetUtcNow() }));
        }
    }

    private sealed class Factory(bool registered = true) : IRecurringDocumentFactory
    {
        public bool IsRegistered => registered;
        public List<RecurringDocumentRequest> Calls { get; } = [];
        public Func<RecurringDocumentRequest, RecurringDocumentOutcome> Behaviour { get; set; } = _ => RecurringDocumentOutcome.Success("test_doc", Guid.NewGuid());
        public Task<RecurringDocumentOutcome> CreateAsync(RecurringDocumentRequest request, CancellationToken ct) { lock (Calls) Calls.Add(request); return Task.FromResult(Behaviour(request)); }
    }

    private static readonly Guid Actor = new(1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1), Company = new(2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2), Other = new(2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 9), Tpl = new(3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 3);
    private static readonly DateTimeOffset Now = new(2026, 3, 10, 12, 0, 0, TimeSpan.Zero);
    private static readonly RecurringTemplateState Template = new(Tpl, new RecurrenceRule(RecurrenceUnit.Day, 1, new DateOnly(2026, 3, 1), null), "UTC");

    private static RecurringRunView Run(RecurringRunStatus status, int attempt = 1, long rev = 2, int cycle = 0) =>
        new(Guid.NewGuid(), Tpl, cycle, new DateOnly(2026, 3, 1), status, null, null, status == RecurringRunStatus.Failed ? "real_reason" : null, attempt, Actor, Now.AddHours(-3), null, rev);

    private static (RecurringRunEngine engine, Store store, Factory factory) Build(Factory? f = null, int maxAttempts = 3)
    {
        var clock = new FakeClock(Now); var store = new Store(clock); f ??= new Factory();
        return (new RecurringRunEngine(store, f, clock, new RecurringRunPolicy(MaxAttempts: maxAttempts)), store, f);
    }

    [Fact]
    public async Task Failed_run_below_the_bound_is_requeued_once_and_produced_with_the_stable_key()
    {
        var (e, s, f) = Build(); var run = Run(RecurringRunStatus.Failed); s.Seed(Company, run);
        var r = await e.RequeueAsync(Actor, Company, Template, run.Id, run.Revision);
        Assert.True(r.Requeued); Assert.Equal(RecurringCycleResult.Produced, r.Outcome!.Result);
        var row = Assert.Single(s.All);
        Assert.Equal((RecurringRunStatus.Produced, 2), (row.Status, row.Attempt));
        var call = Assert.Single(f.Calls);
        Assert.Equal(RecurrenceSchedule.IdempotencyKey(Tpl, 0), call.IdempotencyKey);
        Assert.Equal(2, call.Attempt);
    }

    [Fact]
    public async Task A_factory_failure_after_requeue_records_the_new_real_reason_and_consumes_one_attempt()
    {
        var f = new Factory { Behaviour = _ => RecurringDocumentOutcome.Failure("downstream_refused") };
        var (e, s, _) = Build(f); var run = Run(RecurringRunStatus.Failed); s.Seed(Company, run);
        var r = await e.RequeueAsync(Actor, Company, Template, run.Id, run.Revision);
        Assert.True(r.Requeued); Assert.Equal(RecurringCycleResult.Failed, r.Outcome!.Result);
        var row = Assert.Single(s.All);
        Assert.Equal((RecurringRunStatus.Failed, 2, "downstream_refused"), (row.Status, row.Attempt, row.FailureReason));
    }

    [Fact]
    public async Task A_factory_exception_is_a_failure_without_the_message()
    {
        var f = new Factory { Behaviour = _ => throw new InvalidOperationException("secret detail") };
        var (e, s, _) = Build(f); var run = Run(RecurringRunStatus.Failed); s.Seed(Company, run);
        await e.RequeueAsync(Actor, Company, Template, run.Id, run.Revision);
        Assert.Equal("factory_exception", Assert.Single(s.All).FailureReason);
    }

    [Fact]
    public async Task A_run_at_the_attempt_bound_is_refused_and_nothing_changes()
    {
        var (e, s, f) = Build(maxAttempts: 3); var run = Run(RecurringRunStatus.Failed, attempt: 3); s.Seed(Company, run);
        var r = await e.RequeueAsync(Actor, Company, Template, run.Id, run.Revision);
        Assert.False(r.Requeued); Assert.Equal((ConfigStatus.Conflict, "recurring_retry_exhausted"), (r.Status, r.Code));
        Assert.Empty(f.Calls); Assert.Equal(0, s.RetryCalls); Assert.Equal(run, Assert.Single(s.All));
    }

    [Fact]
    public async Task Repeated_requeues_with_a_failing_factory_never_exceed_MaxAttempts()
    {
        var f = new Factory { Behaviour = _ => RecurringDocumentOutcome.Failure("nope") };
        var (e, s, _) = Build(f, maxAttempts: 3); var run = Run(RecurringRunStatus.Failed, attempt: 1); s.Seed(Company, run);
        var refused = 0;
        for (var i = 0; i < 6; i++)
        {
            var cur = Assert.Single(s.All);
            var r = await e.RequeueAsync(Actor, Company, Template, cur.Id, cur.Revision);
            if (!r.Requeued) { refused++; Assert.Equal("recurring_retry_exhausted", r.Code); }
        }
        Assert.Equal(4, refused); Assert.Equal(3, Assert.Single(s.All).Attempt); Assert.Equal(2, f.Calls.Count);
    }

    [Theory]
    [InlineData(RecurringRunStatus.Claimed)]
    [InlineData(RecurringRunStatus.Produced)]
    public async Task A_claimed_even_stale_or_produced_run_is_refused_not_failed(RecurringRunStatus status)
    {
        var (e, s, f) = Build(); var run = Run(status); s.Seed(Company, run);
        var r = await e.RequeueAsync(Actor, Company, Template, run.Id, run.Revision);
        Assert.Equal((false, ConfigStatus.Conflict, "recurring_run_not_failed"), (r.Requeued, r.Status, r.Code));
        Assert.Empty(f.Calls); Assert.Equal(0, s.RetryCalls); Assert.Equal(run, Assert.Single(s.All));
    }

    [Fact]
    public async Task Stale_revision_and_unknown_run_are_refused_with_the_ledger_codes()
    {
        var (e, s, f) = Build(); var run = Run(RecurringRunStatus.Failed); s.Seed(Company, run);
        var stale = await e.RequeueAsync(Actor, Company, Template, run.Id, run.Revision + 1);
        Assert.Equal((ConfigStatus.PreconditionFailed, "revision_mismatch"), (stale.Status, stale.Code));
        var unknown = await e.RequeueAsync(Actor, Company, Template, Guid.NewGuid(), 1);
        Assert.Equal((ConfigStatus.NotFound, "recurring_run_not_found"), (unknown.Status, unknown.Code));
        Assert.Empty(f.Calls); Assert.Equal(run, Assert.Single(s.All));
    }

    [Fact]
    public async Task Another_company_cannot_requeue_the_run()
    {
        var (e, s, f) = Build(); var run = Run(RecurringRunStatus.Failed); s.Seed(Company, run);
        var r = await e.RequeueAsync(Actor, Other, Template, run.Id, run.Revision);
        Assert.Equal("recurring_run_not_found", r.Code);
        Assert.Empty(f.Calls); Assert.Equal(run, Assert.Single(s.All));
    }

    [Fact]
    public async Task Sixteen_parallel_requeues_of_the_same_revision_produce_exactly_one_document_call()
    {
        var (e, s, f) = Build(); var run = Run(RecurringRunStatus.Failed); s.Seed(Company, run);
        var rs = await Task.WhenAll(Enumerable.Range(0, 16).Select(_ => Task.Run(() => e.RequeueAsync(Actor, Company, Template, run.Id, run.Revision))));
        Assert.Equal(1, rs.Count(r => r.Requeued));
        Assert.All(rs.Where(r => !r.Requeued), r => Assert.Contains(r.Code, new[] { "revision_mismatch", "recurring_run_state_conflict" }));
        Assert.Single(f.Calls); var row = Assert.Single(s.All); Assert.Equal(2, row.Attempt); Assert.Equal(RecurringRunStatus.Produced, row.Status);
    }

    [Fact]
    public async Task Unregistered_factory_paused_template_and_invalid_input_write_nothing()
    {
        var run = Run(RecurringRunStatus.Failed);
        var (e1, s1, _) = Build(new Factory(registered: false)); s1.Seed(Company, run);
        Assert.Equal("recurring_factory_not_registered", (await e1.RequeueAsync(Actor, Company, Template, run.Id, run.Revision)).Code);
        var (e2, s2, f2) = Build(); s2.Seed(Company, run);
        Assert.Equal("recurring_template_paused", (await e2.RequeueAsync(Actor, Company, Template.Pause(), run.Id, run.Revision)).Code);
        Assert.Equal("recurring_run_invalid", (await e2.RequeueAsync(Guid.Empty, Company, Template, run.Id, run.Revision)).Code);
        Assert.Equal("recurring_run_invalid", (await e2.RequeueAsync(Actor, Company, Template, Guid.Empty, run.Revision)).Code);
        Assert.Equal(0, s1.RetryCalls + s2.RetryCalls); Assert.Empty(f2.Calls); Assert.Equal(run, Assert.Single(s2.All));
    }

    [Fact]
    public async Task Requeue_notifies_Retried_then_Produced_and_an_observer_cannot_change_the_outcome()
    {
        var clock = new FakeClock(Now); var store = new Store(clock); var run = Run(RecurringRunStatus.Failed); store.Seed(Company, run);
        var events = new List<RecurringCycleEvent>();
        var e = new RecurringRunEngine(store, new Factory(), clock, null, new Obs(events));
        Assert.True((await e.RequeueAsync(Actor, Company, Template, run.Id, run.Revision)).Requeued);
        Assert.Equal([RecurringCycleEvent.Retried, RecurringCycleEvent.Produced], events);
    }

    private sealed class Obs(List<RecurringCycleEvent> events) : IRecurringRunObserver
    {
        public void Observe(RecurringCycleEvent evt, Guid companyId, Guid templateId, int cycleIndex, string? detail) { events.Add(evt); throw new InvalidOperationException("observer"); }
    }

    // ---- tick driver

    private static RecurringTickDriver Driver(Func<CancellationToken, Task<IReadOnlyList<Guid>>> companies, Func<Guid, IRecurringTemplateStore> storeFor, Guid? actor = null)
    {
        var clock = new FakeClock(Now);
        var engine = new RecurringRunEngine(new Store(clock), new Factory(registered: false), clock);
        return new RecurringTickDriver(new RecurringScheduler(engine, new InMemoryRecurringLeaseStore(clock), "w"), companies, storeFor, actor ?? Actor, clock);
    }

    [Fact]
    public async Task Driver_ticks_each_company_once_and_one_failure_never_stops_the_rest()
    {
        var seen = new List<Guid>();
        var d = Driver(_ => Task.FromResult<IReadOnlyList<Guid>>([Company, Other, Company, Guid.Empty, new Guid(2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 7)]),
            c => { seen.Add(c); return c == Other ? throw new InvalidOperationException("db down: secret") : new InMemoryRecurringTemplateStore(); });
        var reports = await d.TickOnceAsync();
        Assert.Equal(3, reports.Count);
        Assert.Equal([Company, Other, new Guid(2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 7)], reports.Select(r => r.CompanyId));
        Assert.Equal("InvalidOperationException", reports[1].Failure); Assert.Null(reports[1].Tick);
        Assert.NotNull(reports[0].Tick); Assert.NotNull(reports[2].Tick); Assert.Null(reports[2].Failure);
    }

    [Fact]
    public async Task Driver_reports_an_enumerator_failure_by_type_and_ticks_nothing_with_an_empty_actor()
    {
        var d = Driver(_ => throw new TimeoutException("x"), _ => new InMemoryRecurringTemplateStore());
        Assert.Equal("TimeoutException", Assert.Single(await d.TickOnceAsync()).Failure);
        var none = Driver(_ => Task.FromResult<IReadOnlyList<Guid>>([Company]), _ => new InMemoryRecurringTemplateStore(), Guid.Empty);
        Assert.Empty(await none.TickOnceAsync());
    }

    [Fact]
    public async Task Driver_cancellation_propagates_from_a_tick_and_ends_the_loop_normally()
    {
        using var cts = new CancellationTokenSource(); cts.Cancel();
        var d = Driver(_ => Task.FromResult<IReadOnlyList<Guid>>([Company]), _ => new InMemoryRecurringTemplateStore());
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => d.TickOnceAsync(cts.Token));
        await d.RunAsync(TimeSpan.FromSeconds(1), cts.Token);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => d.RunAsync(TimeSpan.Zero, CancellationToken.None));
    }

    [Fact]
    public void Driver_is_a_plain_class_not_a_hosted_service()
    {
        Assert.DoesNotContain(typeof(RecurringTickDriver).GetInterfaces(), i => i.Name.Contains("Hosted"));
        Assert.DoesNotContain(typeof(PgAdvisoryRecurringLeaseStore).GetInterfaces(), i => i.Name.Contains("Hosted"));
    }

    // ---- advisory lock key

    [Fact]
    public void Advisory_key_is_stable_per_lease_key_and_distinct_across_templates()
    {
        var a = RecurringScheduler.LeaseKey(Company, Tpl); var b = RecurringScheduler.LeaseKey(Company, new Guid(3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 4));
        Assert.Equal(PgAdvisoryRecurringLeaseStore.LockKey(a), PgAdvisoryRecurringLeaseStore.LockKey(a));
        Assert.NotEqual(PgAdvisoryRecurringLeaseStore.LockKey(a), PgAdvisoryRecurringLeaseStore.LockKey(b));
    }

    // ---- review fixes M-2 and M-3

    [Fact]
    public async Task M2_a_failed_or_false_unlock_discards_the_physical_connection_and_a_clean_unlock_does_not()
    {
        var discarded = 0;
        Assert.True(await PgAdvisoryRecurringLeaseStore.ReleaseAsync(() => Task.FromResult(true), () => discarded++)); Assert.Equal(0, discarded);
        Assert.False(await PgAdvisoryRecurringLeaseStore.ReleaseAsync(() => Task.FromResult(false), () => discarded++)); Assert.Equal(1, discarded);
        Assert.False(await PgAdvisoryRecurringLeaseStore.ReleaseAsync(() => throw new InvalidOperationException("unlock failed"), () => discarded++)); Assert.Equal(2, discarded);
    }

    private static RecurringTemplate Stored(bool paused) =>
        new(Tpl, "sales_invoice", "p", RecurrenceUnit.Day, 1, new DateOnly(2026, 3, 1), null, "UTC", paused, paused ? Now : null, paused ? Actor : null, 1, Actor, Now, Actor, Now);

    [Fact]
    public async Task M3_the_pause_state_comes_from_the_template_store_not_from_the_caller()
    {
        var (e, s, f) = Build(); var run = Run(RecurringRunStatus.Failed); s.Seed(Company, run);
        var templates = new InMemoryRecurringTemplateStore(); Assert.True(await templates.InsertAsync(Stored(paused: true), default));
        var r = await e.RequeueAsync(Actor, Company, templates, Tpl, run.Id, run.Revision);   // the engine never sees a caller-supplied Paused=false
        Assert.Equal((false, "recurring_template_paused"), (r.Requeued, r.Code));
        Assert.Empty(f.Calls); Assert.Equal(0, s.RetryCalls);
    }

    [Fact]
    public async Task M3_an_unpaused_stored_template_requeues_and_an_unknown_template_is_refused()
    {
        var (e, s, f) = Build(); var run = Run(RecurringRunStatus.Failed); s.Seed(Company, run);
        var templates = new InMemoryRecurringTemplateStore(); Assert.True(await templates.InsertAsync(Stored(paused: false), default));
        Assert.Equal("recurring_run_not_found", (await e.RequeueAsync(Actor, Company, new InMemoryRecurringTemplateStore(), Tpl, run.Id, run.Revision)).Code);
        Assert.Equal(0, s.RetryCalls);
        Assert.True((await e.RequeueAsync(Actor, Company, templates, Tpl, run.Id, run.Revision)).Requeued);
        Assert.Single(f.Calls);
    }
}
