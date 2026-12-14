using Hasm.Infrastructure.Recurring;
using Rr = Hasm.Infrastructure.CompanyDatabase.CompanySchema.RecurringRun;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// LW-M3 phase 3.21: the run ENGINE and the store adapter over the real PostgreSQL ledger (company 0073). Written by Local; registered and run by Cloud/owner on the disposable cluster only.
/// Direct coverage of the NEW code: <see cref="RecurringRunEngine"/> and <see cref="RecurringRunLedgerStore"/>. The ledger service itself is covered by <see cref="RecurringRunLedgerTests"/>.
/// </summary>
public class RecurringRunEngineIntegrationTests : B6TestBase
{
    private sealed class PinnedClock(DateTimeOffset now) : TimeProvider { public override DateTimeOffset GetUtcNow() => now; }

    private sealed class CountingFactory : IRecurringDocumentFactory
    {
        public bool IsRegistered => true;
        public int Calls;
        public Func<RecurringDocumentRequest, RecurringDocumentOutcome> Behaviour { get; set; } = _ => RecurringDocumentOutcome.Success("test_doc", Guid.NewGuid());
        public Task<RecurringDocumentOutcome> CreateAsync(RecurringDocumentRequest request, CancellationToken ct) { Interlocked.Increment(ref Calls); return Task.FromResult(Behaviour(request)); }
    }

    private static readonly DateTimeOffset Now = new(2026, 3, 10, 12, 0, 0, TimeSpan.Zero);
    private RecurringRunLedgerStore Store = null!;

    private async Task Prep() { await PrepareB6(); Store = new RecurringRunLedgerStore(new RecurringRunLedgerService(Resolver, Atx, Clock)); }
    private static RecurringTemplateState Daily(Guid t, DateOnly start) => new(t, new RecurrenceRule(RecurrenceUnit.Day, 1, start, null), "UTC");

    [PostgresFact]
    public async Task Two_engines_racing_for_the_same_cycle_produce_one_document_one_row_and_one_claim_event()
    {
        await Prep();
        var f = new CountingFactory();
        var t = Guid.NewGuid();
        var e1 = new RecurringRunEngine(Store, f, new PinnedClock(Now));
        var e2 = new RecurringRunEngine(Store, f, new PinnedClock(Now));
        var results = await Task.WhenAll(e1.RunDueAsync(Actor, Company.Id, Daily(t, new DateOnly(2026, 3, 10)), TimeZoneInfo.Utc), e2.RunDueAsync(Guid.NewGuid(), Company.Id, Daily(t, new DateOnly(2026, 3, 10)), TimeZoneInfo.Utc));
        Assert.All(results, r => Assert.Equal(RecurringPassStatus.Completed, r.Status));
        Assert.Equal(1, f.Calls);
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Rr.Table} WHERE {Rr.TemplateId} = '{t}'"));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Rr.Table} WHERE {Rr.TemplateId} = '{t}' AND {Rr.Status} = 2 AND {Rr.DocumentId} IS NOT NULL"));
        Assert.Equal(1L, await Events(RecurringAuditEvents.RunClaimed));
        Assert.Equal(1L, await Events(RecurringAuditEvents.RunProduced));
    }

    [PostgresFact]
    public async Task A_second_pass_creates_nothing_and_default_policy_back_fills_no_older_cycle()
    {
        await Prep();
        var f = new CountingFactory();
        var t = Guid.NewGuid();
        var engine = new RecurringRunEngine(Store, f, new PinnedClock(Now));
        var first = await engine.RunDueAsync(Actor, Company.Id, Daily(t, new DateOnly(2026, 3, 5)), TimeZoneInfo.Utc);
        Assert.Equal(5, first.Cycles.Count(c => c.Result == RecurringCycleResult.SkippedBeyondWindow));
        Assert.Equal(1, f.Calls);
        var second = await engine.RunDueAsync(Actor, Company.Id, Daily(t, new DateOnly(2026, 3, 5)), TimeZoneInfo.Utc);
        Assert.Equal(1, f.Calls);
        Assert.DoesNotContain(second.Cycles, c => c.Result == RecurringCycleResult.Produced);
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Rr.Table}"));                  // skipped cycles are reported, never written
    }

    [PostgresFact]
    public async Task A_failing_factory_keeps_the_reason_retries_to_the_bound_then_stays_failed()
    {
        await Prep();
        var f = new CountingFactory { Behaviour = _ => RecurringDocumentOutcome.Failure("no_template") };
        var t = Guid.NewGuid();
        var engine = new RecurringRunEngine(Store, f, new PinnedClock(Now), new RecurringRunPolicy(MaxAttempts: 2));
        var tpl = Daily(t, new DateOnly(2026, 3, 10));
        await engine.RunDueAsync(Actor, Company.Id, tpl, TimeZoneInfo.Utc);
        await engine.RunDueAsync(Actor, Company.Id, tpl, TimeZoneInfo.Utc);
        var third = await engine.RunDueAsync(Actor, Company.Id, tpl, TimeZoneInfo.Utc);
        Assert.Equal(RecurringCycleResult.RetryExhausted, Assert.Single(third.Cycles).Result);
        Assert.Equal(2, f.Calls);
        Assert.Equal("3,2,no_template", await Sql<string>($"SELECT {Rr.Status}::text || ',' || {Rr.Attempt}::text || ',' || {Rr.FailureReason} FROM {Rr.Table}"));
        Assert.Equal(1L, await Events(RecurringAuditEvents.RunRetried));
    }

    [PostgresFact]
    public async Task A_retry_that_succeeds_completes_the_same_ledger_row_and_a_document_id_belongs_to_one_run()
    {
        await Prep();
        var f = new CountingFactory();
        var n = 0;
        f.Behaviour = _ => ++n == 1 ? RecurringDocumentOutcome.Failure("transient") : RecurringDocumentOutcome.Success("test_doc", Guid.NewGuid());
        var t = Guid.NewGuid();
        var engine = new RecurringRunEngine(Store, f, new PinnedClock(Now));
        var tpl = Daily(t, new DateOnly(2026, 3, 10));
        await engine.RunDueAsync(Actor, Company.Id, tpl, TimeZoneInfo.Utc);
        await engine.RunDueAsync(Actor, Company.Id, tpl, TimeZoneInfo.Utc);
        Assert.Equal("2,2", await Sql<string>($"SELECT {Rr.Status}::text || ',' || {Rr.Attempt}::text FROM {Rr.Table}"));
        // a second template whose factory returns the SAME document id: PostgreSQL refuses it, the engine records a failure and keeps no second "produced" row
        var existing = await Sql<Guid>($"SELECT {Rr.DocumentId} FROM {Rr.Table}");
        var dup = new CountingFactory { Behaviour = _ => RecurringDocumentOutcome.Success("test_doc", existing) };
        var other = new RecurringRunEngine(Store, dup, new PinnedClock(Now));
        var r = await other.RunDueAsync(Actor, Company.Id, Daily(Guid.NewGuid(), new DateOnly(2026, 3, 10)), TimeZoneInfo.Utc);
        Assert.Equal(RecurringCycleResult.Failed, Assert.Single(r.Cycles).Result);
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Rr.Table} WHERE {Rr.Status} = 2"));
    }

    [PostgresFact]
    public async Task A_stale_claim_in_the_database_is_expired_and_retried_by_the_engine()
    {
        await Prep();
        var t = Guid.NewGuid();
        var rule = new RecurrenceRule(RecurrenceUnit.Day, 1, new DateOnly(2026, 3, 10), null);
        // a worker claims through the ledger and then "crashes" (never completes)
        Ok(await new RecurringRunLedgerService(Resolver, Atx, Clock).ClaimAsync(Guid.NewGuid(), Company.Id, t, rule, 0, new DateOnly(2026, 3, 10)));
        var f = new CountingFactory();
        var cycle0Calls = 0;
        f.Behaviour = req => { if (req.CycleIndex == 0) Interlocked.Increment(ref cycle0Calls); return RecurringDocumentOutcome.Success("test_doc", Guid.NewGuid()); };
        // the ledger stamped the claim with the test clock; a pass far in the future finds it stale
        var engine = new RecurringRunEngine(Store, f, new PinnedClock(DateTimeOffset.UtcNow.AddDays(400)), new RecurringRunPolicy(CatchUpWindowDays: 3660));
        var r = await engine.RunDueAsync(Actor, Company.Id, new RecurringTemplateState(t, rule, "UTC"), TimeZoneInfo.Utc);
        Assert.Contains(r.Cycles, c => c.CycleIndex == 0 && c.Result == RecurringCycleResult.Produced);
        Assert.Equal(1, cycle0Calls);                                                           // the crashed cycle is produced exactly once (the window also back-fills later cycles, which this test does not count)
        Assert.Equal(2, await Sql<int>($"SELECT {Rr.Attempt} FROM {Rr.Table} WHERE {Rr.CycleIndex} = 0"));
    }

    [PostgresFact]
    public async Task An_unregistered_factory_and_a_paused_template_write_nothing()
    {
        await Prep();
        var t = Guid.NewGuid();
        var off = new RecurringRunEngine(Store, new UnregisteredRecurringDocumentFactory(), new PinnedClock(Now));
        Assert.Equal(RecurringPassStatus.FactoryNotRegistered, (await off.RunDueAsync(Actor, Company.Id, Daily(t, new DateOnly(2026, 3, 10)), TimeZoneInfo.Utc)).Status);
        var on = new RecurringRunEngine(Store, new CountingFactory(), new PinnedClock(Now));
        Assert.Equal(RecurringPassStatus.Paused, (await on.RunDueAsync(Actor, Company.Id, Daily(t, new DateOnly(2026, 3, 10)).Pause(), TimeZoneInfo.Utc)).Status);
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Rr.Table}"));
        Assert.Equal(0L, await Events(RecurringAuditEvents.RunClaimed));
    }
}
