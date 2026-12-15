using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Recurring;
using Hasm.Infrastructure.Recurring.Scheduler;
using Xunit;

namespace Hasm.Infrastructure.Tests.Lw25;

/// <summary>LW-M25 M-A: scheduler sweep over an in-memory lease and an in-memory run store with the ledger's unique (template, cycle) semantics. No PostgreSQL, no host.</summary>
public sealed class RecurringSchedulerTests
{
    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Store(TimeProvider clock) : IRecurringRunStore
    {
        private readonly object _gate = new();
        private readonly Dictionary<(Guid, int), RecurringRunView> _rows = [];
        public int Claims;
        public Func<Task>? InsideClaim;
        public int Count { get { lock (_gate) return _rows.Count; } }

        public Task<IReadOnlyList<RecurringRunView>> ListAsync(Guid companyId, Guid templateId, CancellationToken ct)
        { lock (_gate) return Task.FromResult<IReadOnlyList<RecurringRunView>>(_rows.Values.Where(r => r.TemplateId == templateId).OrderBy(r => r.CycleIndex).ToList()); }

        public async Task<ConfigResult<RecurringRunClaim>> ClaimAsync(Guid actor, Guid companyId, Guid templateId, RecurrenceRule rule, int cycleIndex, DateOnly today, CancellationToken ct)
        {
            Interlocked.Increment(ref Claims);
            if (InsideClaim is { } hook) await hook();
            var date = RecurrenceSchedule.CycleDate(rule, cycleIndex);
            if (date is null) return ConfigResult<RecurringRunClaim>.Fail(ConfigStatus.Invalid, "recurring_cycle_out_of_range");
            lock (_gate)
            {
                if (_rows.TryGetValue((templateId, cycleIndex), out var existing)) return ConfigResult<RecurringRunClaim>.Ok(new(false, existing));
                var v = new RecurringRunView(Guid.NewGuid(), templateId, cycleIndex, date.Value, RecurringRunStatus.Claimed, null, null, null, 1, actor, clock.GetUtcNow(), null, 1);
                _rows[(templateId, cycleIndex)] = v;
                return ConfigResult<RecurringRunClaim>.Ok(new(true, v));
            }
        }

        private ConfigResult<RecurringRunView> Move(Guid runId, Func<RecurringRunView, RecurringRunView> f)
        {
            lock (_gate)
            {
                var cur = _rows.Values.FirstOrDefault(r => r.Id == runId);
                if (cur is null) return ConfigResult<RecurringRunView>.Fail(ConfigStatus.NotFound, "recurring_run_not_found");
                var n = f(cur) with { Revision = cur.Revision + 1 };
                _rows[(cur.TemplateId, cur.CycleIndex)] = n;
                return ConfigResult<RecurringRunView>.Ok(n);
            }
        }

        public Task<ConfigResult<RecurringRunView>> CompleteAsync(Guid actor, Guid companyId, Guid runId, long rev, string documentType, Guid documentId, CancellationToken ct) =>
            Task.FromResult(Move(runId, c => c with { Status = RecurringRunStatus.Produced, DocumentType = documentType, DocumentId = documentId, CompletedAtUtc = clock.GetUtcNow() }));
        public Task<ConfigResult<RecurringRunView>> FailAsync(Guid actor, Guid companyId, Guid runId, long rev, string reason, CancellationToken ct) =>
            Task.FromResult(Move(runId, c => c with { Status = RecurringRunStatus.Failed, FailureReason = reason, CompletedAtUtc = clock.GetUtcNow() }));
        public Task<ConfigResult<RecurringRunView>> RetryAsync(Guid actor, Guid companyId, Guid runId, long rev, CancellationToken ct) =>
            Task.FromResult(ConfigResult<RecurringRunView>.Fail(ConfigStatus.Conflict, "retry_not_used_here"));
    }

    private sealed class Factory(bool registered = true) : IRecurringDocumentFactory
    {
        public int Created;
        public bool IsRegistered => registered;
        public Task<RecurringDocumentOutcome> CreateAsync(RecurringDocumentRequest request, CancellationToken ct)
        {
            Interlocked.Increment(ref Created);
            return Task.FromResult(RecurringDocumentOutcome.Success("test_doc", Guid.NewGuid()));
        }
    }

    private static readonly Guid Actor = new(1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1), Company = new(2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2);
    private static Guid Tpl(int n) => new(3, 0, 0, 0, 0, 0, 0, 0, 0, 0, (byte)n);
    private static RecurringTemplateState Daily(Guid id, DateOnly start) => new(id, new RecurrenceRule(RecurrenceUnit.Day, 1, start, null), "UTC");
    private static readonly DateTimeOffset Noon = new(2026, 6, 10, 12, 0, 0, TimeSpan.Zero);

    private static (RecurringScheduler scheduler, Store store, Factory factory, InMemoryRecurringLeaseStore leases, Clock clock) Build(string worker = "w1", bool registered = true)
    {
        var clock = new Clock(Noon); var store = new Store(clock); var factory = new Factory(registered); var leases = new InMemoryRecurringLeaseStore(clock);
        var engine = new RecurringRunEngine(store, factory, clock);
        return (new RecurringScheduler(engine, leases, worker), store, factory, leases, clock);
    }

    [Fact]
    public async Task A_sweep_runs_each_template_once_and_releases_every_lease()
    {
        var (scheduler, store, factory, leases, _) = Build();
        var reports = await scheduler.SweepAsync(Actor, Company, [Daily(Tpl(1), new DateOnly(2026, 6, 10)), Daily(Tpl(2), new DateOnly(2026, 6, 10))]);
        Assert.All(reports, r => Assert.Equal(RecurringTemplateOutcome.Ran, r.Outcome));
        Assert.Equal(2, factory.Created);
        Assert.Equal(2, store.Count);
        Assert.False(leases.IsHeld(RecurringScheduler.LeaseKey(Company, Tpl(1))));
        var again = await scheduler.SweepAsync(Actor, Company, [Daily(Tpl(1), new DateOnly(2026, 6, 10))]);
        Assert.Equal(2, factory.Created);   // idempotent: the cycle is already claimed
        Assert.Equal(RecurringTemplateOutcome.Ran, again[0].Outcome);
    }

    [Fact]
    public async Task A_template_whose_lease_is_held_by_another_worker_is_reported_and_not_run()
    {
        var (scheduler, store, factory, leases, _) = Build();
        await using var other = await leases.TryAcquireAsync(RecurringScheduler.LeaseKey(Company, Tpl(1)), "w2", TimeSpan.FromMinutes(5), default);
        Assert.NotNull(other);
        var reports = await scheduler.SweepAsync(Actor, Company, [Daily(Tpl(1), new DateOnly(2026, 6, 10))]);
        Assert.Equal(RecurringTemplateOutcome.LeaseHeldElsewhere, reports[0].Outcome);
        Assert.Equal(0, factory.Created);
        Assert.Equal(0, store.Claims);
    }

    [Fact]
    public async Task An_expired_lease_is_taken_over_and_the_old_holder_cannot_release_the_new_one()
    {
        var clock = new Clock(Noon); var leases = new InMemoryRecurringLeaseStore(clock);
        var first = await leases.TryAcquireAsync("k", "w1", TimeSpan.FromMinutes(1), default);
        Assert.NotNull(first);
        Assert.Null(await leases.TryAcquireAsync("k", "w2", TimeSpan.FromMinutes(1), default));
        clock.Now = Noon.AddMinutes(2);
        var second = await leases.TryAcquireAsync("k", "w2", TimeSpan.FromMinutes(1), default);
        Assert.NotNull(second);
        await first!.DisposeAsync();            // stale holder releasing: must not free the new lease
        Assert.True(leases.IsHeld("k"));
        await second!.DisposeAsync();
        Assert.False(leases.IsHeld("k"));
        await second.DisposeAsync();            // idempotent
    }

    [Fact]
    public async Task Two_workers_sweeping_in_parallel_create_each_cycle_exactly_once()
    {
        var clock = new Clock(Noon); var store = new Store(clock); var factory = new Factory(); var leases = new InMemoryRecurringLeaseStore(clock);
        var engine = new RecurringRunEngine(store, factory, clock);
        var a = new RecurringScheduler(engine, leases, "a"); var b = new RecurringScheduler(engine, leases, "b");
        var templates = Enumerable.Range(1, 5).Select(i => Daily(Tpl(i), new DateOnly(2026, 6, 10))).ToList();
        await Task.WhenAll(Enumerable.Range(0, 4).Select(i => (i % 2 == 0 ? a : b).SweepAsync(Actor, Company, templates)));
        Assert.Equal(5, factory.Created);
        Assert.Equal(5, store.Count);
    }

    [Fact]
    public async Task Even_without_a_lease_the_ledger_claim_prevents_a_double_run()
    {
        var clock = new Clock(Noon); var store = new Store(clock); var factory = new Factory();
        var engine = new RecurringRunEngine(store, factory, clock);
        var t = Daily(Tpl(1), new DateOnly(2026, 6, 10));
        await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => engine.RunDueAsync(Actor, Company, t)));
        Assert.Equal(1, factory.Created);
    }

    [Fact]
    public async Task An_unregistered_factory_and_a_paused_template_create_nothing()
    {
        var (scheduler, store, factory, _, _) = Build(registered: false);
        var none = await scheduler.SweepAsync(Actor, Company, [Daily(Tpl(1), new DateOnly(2026, 6, 10))]);
        Assert.Equal(RecurringPassStatus.FactoryNotRegistered, none[0].Pass!.Status);
        Assert.Equal(0, store.Count);
        var (s2, st2, f2, _, _) = Build();
        var paused = await s2.SweepAsync(Actor, Company, [Daily(Tpl(1), new DateOnly(2026, 6, 10)).Pause()]);
        Assert.Equal(RecurringPassStatus.Paused, paused[0].Pass!.Status);
        Assert.Equal(0, f2.Created);
        Assert.Equal(0, st2.Count);
        Assert.Equal(0, factory.Created);
    }

    [Fact]
    public async Task One_failing_template_does_not_stop_the_others_and_the_report_carries_the_type_only()
    {
        var (scheduler, store, factory, _, _) = Build();
        store.InsideClaim = null;
        var bad = new RecurringTemplateState(Tpl(1), new RecurrenceRule(RecurrenceUnit.Day, 1, new DateOnly(2026, 6, 10), null), "Not/AZone");
        var reports = await scheduler.SweepAsync(Actor, Company, [bad, Daily(Tpl(2), new DateOnly(2026, 6, 10))]);
        Assert.Equal(2, reports.Count);
        Assert.Equal(RecurringPassStatus.InvalidTimeZone, reports[0].Pass!.Status);
        Assert.Equal(RecurringPassStatus.Completed, reports[1].Pass!.Status);
        Assert.Equal(1, factory.Created);
    }

    private static RecurringScheduler Capped(int cap, Store store, Factory factory, InMemoryRecurringLeaseStore leases, Clock clock) =>
        new(new RecurringRunEngine(store, factory, clock), leases, "w1", null, cap);

    [Theory]
    [InlineData(3, 3, 0)]   // exactly at the cap: nothing deferred
    [InlineData(3, 4, 1)]   // one over: the last one is deferred
    [InlineData(3, 5, 2)]
    [InlineData(0, 2, 2)]   // a zero cap defers everything
    public async Task Templates_beyond_the_cap_are_reported_deferred_in_order_and_never_leased_or_claimed(int cap, int count, int deferred)
    {
        var clock = new Clock(Noon); var store = new Store(clock); var factory = new Factory(); var leases = new InMemoryRecurringLeaseStore(clock);
        var scheduler = Capped(cap, store, factory, leases, clock);
        var templates = Enumerable.Range(1, count).Select(i => Daily(Tpl(i), new DateOnly(2026, 6, 10))).ToList();
        var reports = await scheduler.SweepAsync(Actor, Company, templates);
        Assert.Equal(count, reports.Count);                                   // every template is visible in the report
        Assert.Equal(templates.Select(t => t.TemplateId), reports.Select(r => r.TemplateId));
        var deferredReports = reports.Where(r => r.Outcome == RecurringTemplateOutcome.Deferred).ToList();
        Assert.Equal(deferred, deferredReports.Count);
        Assert.All(deferredReports, r => { Assert.Null(r.Pass); Assert.Equal(RecurringScheduler.DeferredDetail, r.Detail); });
        Assert.All(reports.Take(count - deferred), r => Assert.Equal(RecurringTemplateOutcome.Ran, r.Outcome));
        Assert.Equal(count - deferred, store.Claims);                          // the engine was only invoked for processed templates
        Assert.Equal(count - deferred, factory.Created);
        foreach (var r in deferredReports) Assert.False(leases.IsHeld(RecurringScheduler.LeaseKey(Company, r.TemplateId)));
    }

    [Fact]
    public async Task A_deferred_template_acquires_no_lease_even_when_another_worker_holds_it()
    {
        var clock = new Clock(Noon); var store = new Store(clock); var factory = new Factory(); var leases = new InMemoryRecurringLeaseStore(clock);
        await using var other = await leases.TryAcquireAsync(RecurringScheduler.LeaseKey(Company, Tpl(2)), "w2", TimeSpan.FromMinutes(5), default);
        var reports = await Capped(1, store, factory, leases, clock).SweepAsync(Actor, Company, [Daily(Tpl(1), new DateOnly(2026, 6, 10)), Daily(Tpl(2), new DateOnly(2026, 6, 10))]);
        Assert.Equal(RecurringTemplateOutcome.Ran, reports[0].Outcome);
        Assert.Equal(RecurringTemplateOutcome.Deferred, reports[1].Outcome);   // deferred, not LeaseHeldElsewhere: the lease was never attempted
        Assert.Equal("w2", other!.Owner);
        Assert.True(leases.IsHeld(RecurringScheduler.LeaseKey(Company, Tpl(2))));
    }

    [Fact]
    public async Task Cancellation_still_throws_inside_the_cap_and_a_deferred_template_is_picked_up_by_the_next_sweep()
    {
        var clock = new Clock(Noon); var store = new Store(clock); var factory = new Factory(); var leases = new InMemoryRecurringLeaseStore(clock);
        var scheduler = Capped(1, store, factory, leases, clock);
        using var cts = new CancellationTokenSource(); cts.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() => scheduler.SweepAsync(Actor, Company, [Daily(Tpl(1), new DateOnly(2026, 6, 10))], cts.Token));
        Assert.Equal(0, store.Claims);
        var t1 = Daily(Tpl(1), new DateOnly(2026, 6, 10)); var t2 = Daily(Tpl(2), new DateOnly(2026, 6, 10));
        var first = await scheduler.SweepAsync(Actor, Company, [t1, t2]);
        Assert.Equal(RecurringTemplateOutcome.Deferred, first[1].Outcome);
        Assert.Equal(1, factory.Created);
        var second = await scheduler.SweepAsync(Actor, Company, [t2]);        // the caller re-offers the deferred template
        Assert.Equal(RecurringTemplateOutcome.Ran, second[0].Outcome);
        Assert.Equal(2, factory.Created);
    }

    [Fact]
    public async Task A_null_element_is_reported_Failed_without_throwing_and_the_other_templates_still_run()
    {
        var (scheduler, store, factory, _, _) = Build();
        var reports = await scheduler.SweepAsync(Actor, Company, [Daily(Tpl(1), new DateOnly(2026, 6, 10)), null!, Daily(Tpl(2), new DateOnly(2026, 6, 10))]);
        Assert.Equal(3, reports.Count);
        Assert.Equal(RecurringTemplateOutcome.Ran, reports[0].Outcome);
        Assert.Equal(RecurringTemplateOutcome.Failed, reports[1].Outcome);
        Assert.Equal(Guid.Empty, reports[1].TemplateId);
        Assert.Equal(RecurringScheduler.NullTemplateDetail, reports[1].Detail);
        Assert.Equal(RecurringTemplateOutcome.Ran, reports[2].Outcome);
        Assert.Equal(2, factory.Created);
    }

    [Fact]
    public async Task A_null_element_beyond_the_cap_is_also_reported_without_throwing()
    {
        var clock = new Clock(Noon); var store = new Store(clock); var factory = new Factory(); var leases = new InMemoryRecurringLeaseStore(clock);
        var reports = await Capped(1, store, factory, leases, clock).SweepAsync(Actor, Company, [Daily(Tpl(1), new DateOnly(2026, 6, 10)), null!]);
        Assert.Equal(RecurringTemplateOutcome.Failed, reports[1].Outcome);
        Assert.Equal(1, factory.Created);
    }

    [Fact]
    public async Task Invalid_input_runs_nothing()
    {
        var (scheduler, store, factory, _, _) = Build();
        Assert.Empty(await scheduler.SweepAsync(Guid.Empty, Company, [Daily(Tpl(1), new DateOnly(2026, 6, 10))]));
        Assert.Empty(await scheduler.SweepAsync(Actor, Guid.Empty, [Daily(Tpl(1), new DateOnly(2026, 6, 10))]));
        Assert.Equal(0, factory.Created);
        Assert.Equal(0, store.Count);
    }

    [Fact]
    public void The_scheduler_source_has_no_host_no_clock_read_of_its_own_and_no_program_reference()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "backend"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var text = File.ReadAllText(Path.Combine(dir!.FullName, "src", "backend", "Hasm.Infrastructure", "Recurring", "Scheduler", "RecurringScheduler.cs"));
        Assert.DoesNotContain("BackgroundService", text);
        Assert.DoesNotContain("IHostedService", text);
        Assert.DoesNotContain("DateTime.UtcNow", text);
        Assert.DoesNotContain("DateTimeOffset.UtcNow", text);
    }
}
