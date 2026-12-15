using Hasm.Infrastructure.Recurring;
using Rr = Hasm.Infrastructure.CompanyDatabase.CompanySchema.RecurringRun;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// B2-QA-1: claim-race invariants of the EXISTING recurring run ledger (company 0073; no new schema) and the engine's stale-claim takeover. Written by Local; run only through scripts/test-pg/local-pg-test.sh (class-exact, strict). LOCAL EVIDENCE.
/// ROADMAP 3.21 acceptance: a run never creates the same cycle document twice. Three facts (the class is not in the Cloud registry, so the run passes --expect explicitly).
/// </summary>
public class RecurringClaimRaceInvariantTests : B6TestBase
{
    private sealed class PinnedClock(DateTimeOffset now) : TimeProvider { public override DateTimeOffset GetUtcNow() => now; }

    private sealed class CountingFactory : IRecurringDocumentFactory
    {
        public bool IsRegistered => true;
        public int Calls;
        public Task<RecurringDocumentOutcome> CreateAsync(RecurringDocumentRequest request, CancellationToken ct) { Interlocked.Increment(ref Calls); return Task.FromResult(RecurringDocumentOutcome.Success("test_doc", Guid.NewGuid())); }
    }

    private static readonly RecurrenceRule Daily = new(RecurrenceUnit.Day, 1, new DateOnly(2026, 1, 1), null);
    private static readonly DateOnly Today = new(2026, 6, 30);
    private RecurringRunLedgerService Svc = null!;
    private RecurringRunLedgerStore Store = null!;

    private async Task Prep() { await PrepareB6(); Svc = new RecurringRunLedgerService(Resolver, Atx, Clock); Store = new RecurringRunLedgerStore(Svc); }

    [PostgresFact]
    public async Task Sixteen_concurrent_claimants_on_one_template_cycle_yield_exactly_one_winner()
    {
        await Prep();
        var t = Guid.NewGuid();
        using var gate = new ManualResetEventSlim(false);
        var tasks = Enumerable.Range(0, 16).Select(_ => Task.Run(async () => { gate.Wait(); return await Svc.ClaimAsync(Actor, Company.Id, t, Daily, 0, Today); })).ToArray();
        gate.Set();
        var results = await Task.WhenAll(tasks);
        var claims = results.Select(Ok).ToList();
        Assert.Equal(1, claims.Count(c => c.Created));
        Assert.Single(claims.Select(c => c.Run.Id).Distinct());
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Rr.Table} WHERE {Rr.TemplateId} = '{t}' AND {Rr.CycleIndex} = 0"));
        Assert.Equal(1L, await Events(RecurringAuditEvents.RunClaimed));
    }

    [PostgresFact]
    public async Task Complete_fail_and_retry_respect_the_revision_fence_and_racing_transitions_have_one_winner()
    {
        await Prep();
        var run = Ok(await Svc.ClaimAsync(Actor, Company.Id, Guid.NewGuid(), Daily, 0, Today)).Run;
        // a stale or wrong expected revision never changes the row
        Assert.False((await Svc.CompleteAsync(Actor, Company.Id, run.Id, run.Revision + 5, "journal_entry", Guid.NewGuid())).IsOk);
        Assert.False((await Svc.FailAsync(Actor, Company.Id, run.Id, run.Revision + 5, "reason")).IsOk);
        var untouched = (await Svc.GetAsync(Company.Id, run.Id))!;
        Assert.Equal((RecurringRunStatus.Claimed, run.Revision), (untouched.Status, untouched.Revision));
        // racing fails of the same claimed revision: exactly one wins
        var fails = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Svc.FailAsync(Actor, Company.Id, run.Id, run.Revision, "boom")));
        Assert.Equal(1, fails.Count(f => f.IsOk));
        var failed = (await Svc.GetAsync(Company.Id, run.Id))!;
        Assert.Equal(RecurringRunStatus.Failed, failed.Status);
        // a retry with the OLD revision is refused; racing retries of the current revision: exactly one wins
        Assert.False((await Svc.RetryAsync(Actor, Company.Id, run.Id, run.Revision)).IsOk);
        var retries = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Svc.RetryAsync(Actor, Company.Id, run.Id, failed.Revision)));
        Assert.Equal(1, retries.Count(r => r.IsOk));
        var live = (await Svc.GetAsync(Company.Id, run.Id))!;
        Assert.Equal((RecurringRunStatus.Claimed, 2), (live.Status, live.Attempt));
        Assert.Equal(1L, await Events(RecurringAuditEvents.RunFailed));
        Assert.Equal(1L, await Events(RecurringAuditEvents.RunRetried));
    }

    [PostgresFact]
    public async Task A_stale_claim_is_taken_over_exactly_once_by_racing_engines_and_a_fresh_claim_is_left_alone()
    {
        await Prep();
        var t = Guid.NewGuid();
        var start = DateOnly.FromDateTime(DateTime.UtcNow);
        var rule = new RecurrenceRule(RecurrenceUnit.Day, 1, start, start);   // one cycle only: cycle 0
        var claimed = Ok(await Svc.ClaimAsync(Actor, Company.Id, t, rule, 0, start)).Run;
        var state = new RecurringTemplateState(t, rule, "UTC");

        var fresh = new CountingFactory();
        var tooEarly = new RecurringRunEngine(Store, fresh, new PinnedClock(claimed.ClaimedAtUtc.AddMinutes(29)));
        var early = await tooEarly.RunDueAsync(Actor, Company.Id, state, TimeZoneInfo.Utc);
        Assert.Equal(0, fresh.Calls);
        Assert.Contains(early.Cycles, c => c.Result == RecurringCycleResult.InFlight);

        var f = new CountingFactory();
        var engines = Enumerable.Range(0, 16).Select(_ => new RecurringRunEngine(Store, f, new PinnedClock(claimed.ClaimedAtUtc.AddMinutes(31)))).ToArray();
        using var gate = new ManualResetEventSlim(false);
        var tasks = engines.Select(e => Task.Run(async () => { gate.Wait(); return await e.RunDueAsync(Guid.NewGuid(), Company.Id, state, TimeZoneInfo.Utc); })).ToArray();
        gate.Set();
        var passes = await Task.WhenAll(tasks);
        Assert.All(passes, p => Assert.Equal(RecurringPassStatus.Completed, p.Status));
        Assert.Equal(1, f.Calls);
        Assert.Equal(1, passes.SelectMany(p => p.Cycles).Count(c => c.Result == RecurringCycleResult.Produced));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Rr.Table} WHERE {Rr.TemplateId} = '{t}'"));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Rr.Table} WHERE {Rr.TemplateId} = '{t}' AND {Rr.Status} = 2 AND {Rr.DocumentId} IS NOT NULL AND {Rr.Attempt} = 2"));
        Assert.Equal(1L, await Events(RecurringAuditEvents.RunClaimed));
        Assert.Equal(1L, await Events(RecurringAuditEvents.RunFailed));
        Assert.Equal(1L, await Events(RecurringAuditEvents.RunRetried));
        Assert.Equal(1L, await Events(RecurringAuditEvents.RunProduced));
    }
}
