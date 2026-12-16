using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Recurring;
using Hasm.Infrastructure.Recurring.Template;
using Rr = Hasm.Infrastructure.CompanyDatabase.CompanySchema.RecurringRun;
using Tpl = Hasm.Infrastructure.CompanyDatabase.CompanySchema.RecurringTemplate;
using Sk = Hasm.Infrastructure.CompanyDatabase.CompanySchema.RecurringRunSkip;
using Ex = Hasm.Infrastructure.CompanyDatabase.CompanySchema.RecurringRunExclusion;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// M-QA-01: the persistence invariants of the recurring template and run ledger on REAL PostgreSQL over the new <see cref="SqlRecurringTemplateStore"/> (not a second fake-only proof): one cycle has one identity under a claim race, an end-date
/// edit racing claims never leaves a cycle past the committed end, a refused or rolled-back write leaves no partial claim or skip, and the invariant tests can fail (mutation on the DISPOSABLE database: the guard trigger is switched off and the
/// invariant is seen to break). Run only through scripts/test-pg/local-pg-test.sh (class-exact, strict, no skip). LOCAL EVIDENCE.
/// </summary>
public class MasterRecurringPersistenceInvariantTests : B6TestBase
{
    private static readonly DateOnly Today = new(2026, 6, 30);
    private static readonly TimeSpan Cap = TimeSpan.FromSeconds(60);

    private SqlRecurringTemplateStore Store = null!;
    private RecurringRunLedgerService Ledger = null!;
    private RecurringTemplateService Svc = null!;

    private async Task Prep()
    {
        await PrepareB6();
        Store = new SqlRecurringTemplateStore(Resolver, Company.Id, Clock);
        Ledger = new RecurringRunLedgerService(Resolver, Atx, Clock);
        Svc = new RecurringTemplateService(Store, new RecurringRunLedgerStore(Ledger), new RecurringTemplateGate(true), Clock);
    }

    private async Task<RecurringTemplate> NewTemplate() =>
        Ok(await Svc.CreateAsync(Actor, new RecurringTemplateRequest("journal_entry", "PL-1", RecurrenceUnit.Day, 1, new DateOnly(2026, 1, 1), null, "UTC")));

    [PostgresFact]
    public async Task Sixteen_concurrent_claims_of_one_cycle_through_the_sql_store_give_one_identity_one_row_one_event()
    {
        await Prep();
        var t = await NewTemplate();
        using var gate = new ManualResetEventSlim(false);
        var tasks = Enumerable.Range(0, 16).Select(_ => Task.Run(async () => { gate.Wait(); return await Svc.ClaimAsync(Guid.NewGuid(), Company.Id, t.Id, 3, Today); })).ToArray();
        gate.Set();
        var results = await Task.WhenAll(tasks).WaitAsync(Cap);                                    // a deadlock (40P01) would surface as an exception
        var claims = results.Select(Ok).ToList();
        Assert.Equal(1, claims.Count(c => c.Created));
        Assert.Single(claims.Select(c => c.Run.Id).Distinct());
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Rr.Table} WHERE {Rr.TemplateId} = '{t.Id}' AND {Rr.CycleIndex} = 3"));
        Assert.Equal(1L, await Events(RecurringAuditEvents.RunClaimed));
    }

    [PostgresFact]
    public async Task An_end_date_edit_racing_claims_never_leaves_a_cycle_past_the_committed_end_and_nothing_deadlocks()
    {
        await Prep();
        int committedEnds = 0, refusedEdits = 0;
        for (var round = 0; round < 5; round++)
        {
            var t = await NewTemplate();
            var end = new DateOnly(2026, 1, 20);                                                    // cycle 19; claims below target cycles 10..29
            using var gate = new ManualResetEventSlim(false);
            var claims = Enumerable.Range(10, 20).Select(c => Task.Run(async () => { gate.Wait(); return await Svc.ClaimAsync(Actor, Company.Id, t.Id, c, Today); })).ToList();
            var edit = Task.Run(async () => { gate.Wait(); return await Svc.UpdateAsync(Actor, Company.Id, t.Id, 1, new RecurringTemplateChange(end, null)); });
            gate.Set();
            var claimResults = await Task.WhenAll(claims).WaitAsync(Cap);
            var editResult = await edit.WaitAsync(Cap);
            Assert.All(claimResults, r => Assert.True(r.IsOk || r.Status is ConfigStatus.Invalid or ConfigStatus.Conflict, $"{r.Status} {r.Code}"));
            Assert.True(editResult.IsOk || (editResult.Status == ConfigStatus.Conflict && editResult.Code == RecurringTemplateService.EditBlockedByClaimedCycle), $"{editResult.Status} {editResult.Code}");
            var final = (await Store.GetAsync(t.Id, default))!;
            var runs = await Ledger.ListAsync(Company.Id, t.Id);
            if (final.End is { } committed) { committedEnds++; Assert.All(runs, r => Assert.True(r.CycleDate <= committed, $"run {r.CycleIndex} on {r.CycleDate} is past the end {committed}")); }
            Assert.Equal(runs.Count, runs.Select(r => r.CycleIndex).Distinct().Count());           // one identity per cycle
            if (!editResult.IsOk) refusedEdits++;
            Assert.Equal(editResult.IsOk, final.End is not null);                                 // a refused edit changed nothing
        }
        Assert.Equal(5, committedEnds + refusedEdits);                                              // every round resolved to exactly one of the two outcomes (committed end, or refused by a claimed cycle)
    }

    [PostgresFact]
    public async Task A_refused_claim_and_a_rolled_back_skip_leave_no_partial_state_and_the_guard_is_proven_effective_by_a_mutant()
    {
        await Prep();
        var t = await NewTemplate();
        Ok(await Svc.PauseAsync(Actor, t.Id, 1));
        // the 0079 claim trigger refuses a paused template inside the ledger transaction: no run row, no audit event
        var refusal = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => Ledger.ClaimAsync(Actor, Company.Id, t.Id, new RecurrenceRule(RecurrenceUnit.Day, 1, new DateOnly(2026, 1, 1), null), 0, Today));
        Assert.Equal(Npgsql.PostgresErrorCodes.RaiseException, refusal.SqlState);
        Assert.Contains("paused", refusal.MessageText);
        Assert.Equal((0L, 0L), (await Sql<long>($"SELECT count(*) FROM {Rr.Table}"), await Events(RecurringAuditEvents.RunClaimed)));
        // a unit that writes a skip and then throws rolls the skip back (no partial skip)
        var skip = new RecurringSkip(t.Id, 5, new DateOnly(2026, 1, 6), "holiday", Actor, DateTimeOffset.UtcNow);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Store.WithTemplateLockAsync<int>(t.Id, RecurringTemplateLockMode.Edit, async u => { Assert.True(await u.AddSkipAsync(skip, default)); throw new InvalidOperationException("boom"); }, default));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Sk.Table} WHERE {Sk.TemplateId} = '{t.Id}'"));
        Assert.True(await Store.WithTemplateLockAsync(t.Id, RecurringTemplateLockMode.Edit, u => u.AddSkipAsync(skip, default), default));   // the same skip commits when the unit completes
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Sk.Table} WHERE {Sk.TemplateId} = '{t.Id}'"));
        // MUTANT on the disposable database: with the claim guard trigger switched off the paused template IS claimed, so the assertions above can fail
        await Sql($"ALTER TABLE {Rr.Table} DISABLE TRIGGER {Ex.TrRow}");
        var mutantClaim = await Ledger.ClaimAsync(Actor, Company.Id, t.Id, new RecurrenceRule(RecurrenceUnit.Day, 1, new DateOnly(2026, 1, 1), null), 0, Today);
        Assert.True(mutantClaim.IsOk);
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Rr.Table}"));                    // the invariant "a paused template has no run" is broken only by the mutant
        await Sql($"ALTER TABLE {Rr.Table} ENABLE TRIGGER {Ex.TrRow}");
    }

    [PostgresFact]
    public async Task The_template_row_is_never_deleted_and_a_stale_or_frozen_write_leaves_it_unchanged()
    {
        await Prep();
        var t = await NewTemplate();
        await Assert.ThrowsAsync<RecurringTemplateRuleViolationException>(() => Store.DeleteAsync(t.Id, default));
        var before = await Store.GetAsync(t.Id, default);
        Assert.False((await Store.ReplaceAsync(t with { PayloadRef = "X", Revision = 2 }, 7, default)).IsOk);                       // stale revision
        await Assert.ThrowsAsync<RecurringTemplateRuleViolationException>(() => Store.ReplaceAsync(t with { Every = 2, Revision = 2 }, 1, default));   // frozen column
        Assert.Equal(before, await Store.GetAsync(t.Id, default));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Tpl.Table} WHERE {Tpl.Id} = '{t.Id}'"));
    }
}
