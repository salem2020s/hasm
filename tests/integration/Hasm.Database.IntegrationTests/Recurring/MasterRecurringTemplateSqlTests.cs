using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Recurring;
using Hasm.Infrastructure.Recurring.Template;
using Npgsql;
using Rr = Hasm.Infrastructure.CompanyDatabase.CompanySchema.RecurringRun;
using T = Hasm.Infrastructure.CompanyDatabase.CompanySchema.RecurringTemplate;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// A1 (F1, M-REC-01/02/05): the REAL <see cref="SqlRecurringTemplateStore"/> on the installed company migrations 0073/0079 and the approved N-3 contract (SPEC-atomic-replace-sql.md facts 1-7).
/// Written by Local; run only through scripts/test-pg/local-pg-test.sh (class-exact, strict). LOCAL EVIDENCE. Races are made deterministic by holding a unit open (a held row lock) and observing that the other side waits.
/// </summary>
public class MasterRecurringTemplateSqlTests : B6TestBase
{
    private static readonly DateOnly Today = new(2026, 6, 30);
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(900);
    private static readonly TimeSpan Cap = TimeSpan.FromSeconds(30);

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

    private async Task<RecurringTemplate> NewTemplate(DateOnly? end = null) =>
        Ok(await Svc.CreateAsync(Actor, new RecurringTemplateRequest("journal_entry", "PL-1", RecurrenceUnit.Day, 1, new DateOnly(2026, 1, 1), end, "UTC")));

    private async Task<NpgsqlConnection> Raw() { var c = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName)); await c.OpenAsync(); return c; }
    private static async Task Exec(NpgsqlConnection c, NpgsqlTransaction? tx, string sql) { await using var cmd = new NpgsqlCommand(sql, c, tx); await cmd.ExecuteNonQueryAsync(); }
    private static string InsRun(Guid template, int cycle) =>
        $"INSERT INTO {Rr.Table} ({Rr.Id}, {Rr.TemplateId}, {Rr.CycleIndex}, {Rr.CycleDate}, {Rr.Status}, {Rr.Attempt}, {Rr.ClaimedBy}, {Rr.ClaimedAtUtc}, {Rr.Revision}) VALUES ('{Guid.NewGuid()}', '{template}', {cycle}, DATE '2026-01-01' + {cycle}, 1, 1, '{Guid.NewGuid()}', now(), 1)";
    private static async Task<bool> StillWaiting(Task t) => await Task.WhenAny(t, Task.Delay(Settle)) != t;
    private Task<string> PayloadOf(Guid id) => Sql<string>($"SELECT {T.PayloadReference} FROM {T.Table} WHERE {T.Id} = '{id}'");
    private Task<long> RevisionOf(Guid id) => Sql<long>($"SELECT {T.Revision} FROM {T.Table} WHERE {T.Id} = '{id}'");

    /// <summary>Opens a unit in the given mode that signals when it holds its lock and ends only when released; <paramref name="after"/> runs inside the held unit once released.</summary>
    private (Task<TR> Done, Task Held, TaskCompletionSource Release) Hold<TR>(Guid id, RecurringTemplateLockMode mode, Func<IRecurringTemplateUnit, Task<TR>> after)
    {
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var done = Task.Run(() => Store.WithTemplateLockAsync(id, mode, async unit => { held.SetResult(); await release.Task; return await after(unit); }, default));
        return (done, held.Task, release);
    }

    [PostgresFact]
    public async Task Store_inserts_reads_lists_and_never_deletes_and_surfaces_the_0079_rules_as_rule_violations()
    {
        await Prep();
        var t = await NewTemplate();
        Assert.Equal(t.Id, (await Store.GetAsync(t.Id, default))!.Id);
        Assert.Contains(await Store.ListAsync(default), x => x.Id == t.Id);
        Assert.False(await Store.InsertAsync(t, default));                                          // duplicate id: false, not an exception
        Assert.Null(await Store.GetAsync(Guid.NewGuid(), default));
        Assert.Equal(RecurringTemplateRules.NeverDeleted, (await Assert.ThrowsAsync<RecurringTemplateRuleViolationException>(() => Store.DeleteAsync(t.Id, default))).Rule);
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {T.Table} WHERE {T.Id} = '{t.Id}'"));
        Assert.Equal(RecurringTemplateRules.StartsAtRevisionOne, (await Assert.ThrowsAsync<RecurringTemplateRuleViolationException>(() => Store.InsertAsync(t with { Id = Guid.NewGuid(), Revision = 2 }, default))).Rule);
        Assert.Equal(RecurringTemplateRules.CheckConstraint, (await Assert.ThrowsAsync<RecurringTemplateRuleViolationException>(() => Store.InsertAsync(t with { Id = Guid.NewGuid(), DocumentType = "Journal" }, default))).Rule);
        Assert.Equal(RecurringTemplateRules.PauseShape, (await Assert.ThrowsAsync<RecurringTemplateRuleViolationException>(() => Store.InsertAsync(t with { Id = Guid.NewGuid(), Paused = true }, default))).Rule);
        // store-level replace (pause) commits with revision + 1; a stale revision is PreconditionFailed with the current one
        var paused = Ok(await Store.ReplaceAsync(t with { Paused = true, PausedAtUtc = DateTimeOffset.UtcNow, PausedBy = Actor, Revision = 2, UpdatedBy = Actor }, 1, default));
        Assert.True(paused.Paused);
        var stale = await Store.ReplaceAsync(t with { Revision = 2 }, 1, default);
        Fails(stale, ConfigStatus.PreconditionFailed, RecurringTemplateCodes.RevisionMismatch);
        Assert.Equal(2L, stale.CurrentRevision);
        Assert.Empty(await Store.ListSkipsAsync(t.Id, default));
    }

    [PostgresFact]
    public async Task Fact1_a_service_claim_through_the_Claim_mode_unit_completes_without_self_deadlock()
    {
        await Prep();
        var t = await NewTemplate();
        var claim = await Svc.ClaimAsync(Actor, Company.Id, t.Id, 0, Today).WaitAsync(Cap);
        Assert.True(Ok(claim).Created);
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Rr.Table} WHERE {Rr.TemplateId} = '{t.Id}'"));
    }

    [PostgresFact]
    public async Task Fact2_a_claim_in_flight_makes_the_edit_wait_and_then_refuses_it_with_the_row_unchanged()
    {
        await Prep();
        var t = await NewTemplate();
        await using var raw = await Raw();
        await using var tx = await raw.BeginTransactionAsync();
        await Exec(raw, tx, InsRun(t.Id, 0));                                                      // the ledger transaction: INSERT fires the claim trigger (FOR SHARE on the template), not yet committed
        var edit = Svc.UpdateAsync(Actor, Company.Id, t.Id, 1, new RecurringTemplateChange(null, "PL-2"));
        Assert.True(await StillWaiting(edit));
        await tx.CommitAsync();
        Fails(await edit.WaitAsync(Cap), ConfigStatus.Conflict, RecurringTemplateService.EditBlockedByClaimedCycle);
        Assert.Equal(("PL-1", 1L), (await PayloadOf(t.Id), await RevisionOf(t.Id)));
    }

    [PostgresFact]
    public async Task Fact3_two_concurrent_edits_of_one_revision_give_one_Ok_and_one_PreconditionFailed_without_a_deadlock()
    {
        await Prep();
        var t = await NewTemplate();
        var (a, b) = (Svc.UpdateAsync(Actor, Company.Id, t.Id, 1, new RecurringTemplateChange(null, "PL-A")), Svc.UpdateAsync(Actor, Company.Id, t.Id, 1, new RecurringTemplateChange(null, "PL-B")));
        var results = await Task.WhenAll(a, b).WaitAsync(Cap);                                      // a 40P01 would surface as an exception here
        Assert.Equal(1, results.Count(r => r.IsOk));
        var lost = Assert.Single(results, r => !r.IsOk);
        Assert.Equal((ConfigStatus.PreconditionFailed, RecurringTemplateCodes.RevisionMismatch), (lost.Status, lost.Code));
        Assert.Equal(2L, await RevisionOf(t.Id));
    }

    [PostgresFact]
    public async Task Fact4_and_4b_an_edit_holding_its_lock_makes_a_claim_wait_and_the_claim_unit_then_reads_the_committed_payload()
    {
        await Prep();
        var t = await NewTemplate();
        var edit = Hold(t.Id, RecurringTemplateLockMode.Edit, async unit => { var cur = (await unit.GetAsync(default))!; return await unit.ReplaceAsync(cur with { PayloadRef = "PL-2", Revision = 2, UpdatedBy = Actor }, 1, default); });
        await edit.Held;
        var claimRead = Store.WithTemplateLockAsync(t.Id, RecurringTemplateLockMode.Claim, async unit => await unit.GetAsync(default), default);
        var claim = Svc.ClaimAsync(Actor, Company.Id, t.Id, 0, Today);
        Assert.True(await StillWaiting(claimRead));
        Assert.True(await StillWaiting(claim));
        edit.Release.SetResult();
        Assert.True((await edit.Done.WaitAsync(Cap)).IsOk);
        var seen = (await claimRead.WaitAsync(Cap))!;
        Assert.Equal(("PL-2", 2L), (seen.PayloadRef, seen.Revision));                               // the committed row, read by a statement AFTER the lock
        Assert.True(Ok(await claim.WaitAsync(Cap)).Created);
        // 4b: a claim unit opened after a committed edit sees that edit
        // (a payload edit is now refused by the claimed cycle, so the edit is an end date after the claimed cycle)
        Fails(await Svc.UpdateAsync(Actor, Company.Id, t.Id, 2, new RecurringTemplateChange(null, "PL-3")).WaitAsync(Cap), ConfigStatus.Conflict, RecurringTemplateService.EditBlockedByClaimedCycle);
        Assert.True((await Svc.UpdateAsync(Actor, Company.Id, t.Id, 2, new RecurringTemplateChange(new DateOnly(2026, 12, 31), null)).WaitAsync(Cap)).IsOk);
        var after = (await Store.WithTemplateLockAsync(t.Id, RecurringTemplateLockMode.Claim, u => u.GetAsync(default), default))!;
        Assert.Equal((new DateOnly(2026, 12, 31), 3L), (after.End!.Value, after.Revision));
    }

    [PostgresFact]
    public async Task Fact4a_end_date_race_claim_first_the_edit_waits_sees_the_new_run_and_refuses_moving_the_end_before_it()
    {
        await Prep();
        var t = await NewTemplate();
        var claimUnit = Hold(t.Id, RecurringTemplateLockMode.Claim, async unit =>
        {
            var cur = (await unit.GetAsync(default))!;
            return await Ledger.ClaimAsync(Actor, Company.Id, t.Id, cur.Rule, 10, Today);           // cycle 10 = 2026-01-11
        });
        await claimUnit.Held;
        var edit = Svc.UpdateAsync(Actor, Company.Id, t.Id, 1, new RecurringTemplateChange(new DateOnly(2026, 1, 5), null));
        Assert.True(await StillWaiting(edit));                                                       // FOR NO KEY UPDATE waits for the claim unit's FOR SHARE
        claimUnit.Release.SetResult();
        Assert.True(Ok(await claimUnit.Done.WaitAsync(Cap)).Created);
        Fails(await edit.WaitAsync(Cap), ConfigStatus.Conflict, RecurringTemplateService.EditBlockedByClaimedCycle);
        Assert.Null((await Store.GetAsync(t.Id, default))!.End);
    }

    [PostgresFact]
    public async Task Fact4a_end_date_race_edit_first_the_claim_waits_reads_the_new_end_and_is_refused_out_of_range()
    {
        await Prep();
        var t = await NewTemplate();
        var edit = Hold(t.Id, RecurringTemplateLockMode.Edit, async unit => await unit.ReplaceAsync((await unit.GetAsync(default))! with { End = new DateOnly(2026, 1, 5), Revision = 2, UpdatedBy = Actor }, 1, default));
        await edit.Held;
        var claim = Svc.ClaimAsync(Actor, Company.Id, t.Id, 10, Today);
        Assert.True(await StillWaiting(claim));
        edit.Release.SetResult();
        Assert.True((await edit.Done.WaitAsync(Cap)).IsOk);
        Fails(await claim.WaitAsync(Cap), ConfigStatus.Invalid, "recurring_cycle_out_of_range");
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Rr.Table} WHERE {Rr.TemplateId} = '{t.Id}'"));   // no cycle claimed past a committed End
    }

    [PostgresFact]
    public async Task Fact4c_a_waiting_edit_lock_does_not_deadlock_the_ledger_FOR_SHARE()
    {
        await Prep();
        var t = await NewTemplate();
        var claimUnit = Hold(t.Id, RecurringTemplateLockMode.Claim, async unit => await unit.GetAsync(default));
        await claimUnit.Held;
        var edit = Svc.UpdateAsync(Actor, Company.Id, t.Id, 1, new RecurringTemplateChange(null, "PL-2"));
        Assert.True(await StillWaiting(edit));
        var ledgerCall = await Ledger.ClaimAsync(Actor, Company.Id, t.Id, (await Store.GetAsync(t.Id, default))!.Rule, 0, Today).WaitAsync(Cap);   // C: its own FOR SHARE is granted while B waits
        Assert.True(Ok(ledgerCall).Created);
        claimUnit.Release.SetResult();
        await claimUnit.Done.WaitAsync(Cap);
        Fails(await edit.WaitAsync(Cap), ConfigStatus.Conflict, RecurringTemplateService.EditBlockedByClaimedCycle);   // the edit proceeds afterwards and sees the run
    }

    [PostgresFact]
    public async Task Fact5_unit_replace_commits_with_the_unit_rolls_back_with_it_and_reports_stale_unknown_and_rule_violations()
    {
        await Prep();
        var t = await NewTemplate();
        var ok = await Store.WithTemplateLockAsync(t.Id, RecurringTemplateLockMode.Edit, u => u.ReplaceAsync(t with { PayloadRef = "PL-2", Revision = 2, UpdatedBy = Actor }, 1, default), default);
        Assert.True(ok.IsOk);
        Assert.Equal(("PL-2", 2L), (await PayloadOf(t.Id), await RevisionOf(t.Id)));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Store.WithTemplateLockAsync<int>(t.Id, RecurringTemplateLockMode.Edit, async u =>
        {
            Assert.True((await u.ReplaceAsync(t with { PayloadRef = "PL-9", Revision = 3 }, 2, default)).IsOk);
            throw new InvalidOperationException("boom");
        }, default));
        Assert.Equal(("PL-2", 2L), (await PayloadOf(t.Id), await RevisionOf(t.Id)));                // replace-then-throw leaves the row unchanged
        var stale = await Store.WithTemplateLockAsync(t.Id, RecurringTemplateLockMode.Edit, u => u.ReplaceAsync(t with { Revision = 2 }, 1, default), default);
        Fails(stale, ConfigStatus.PreconditionFailed, RecurringTemplateCodes.RevisionMismatch);
        Assert.Equal(2L, stale.CurrentRevision);
        var unknown = Guid.NewGuid();
        var gone = await Store.WithTemplateLockAsync(unknown, RecurringTemplateLockMode.Edit, u => u.ReplaceAsync(t with { Id = unknown, Revision = 2 }, 1, default), default);
        Fails(gone, ConfigStatus.NotFound, RecurringTemplateCodes.NotFound);
        Assert.Equal(RecurringTemplateRules.FrozenColumns, (await Assert.ThrowsAsync<RecurringTemplateRuleViolationException>(() =>
            Store.WithTemplateLockAsync(t.Id, RecurringTemplateLockMode.Edit, u => u.ReplaceAsync(t with { Unit = RecurrenceUnit.Week, Revision = 3 }, 2, default), default))).Rule);
        Assert.Equal(RecurringTemplateRules.RevisionAdvancesByOne, (await Assert.ThrowsAsync<RecurringTemplateRuleViolationException>(() =>
            Store.WithTemplateLockAsync(t.Id, RecurringTemplateLockMode.Edit, u => u.ReplaceAsync(t with { Revision = 5 }, 2, default), default))).Rule);
        Assert.Equal(2L, await RevisionOf(t.Id));
    }

    [PostgresFact]
    public async Task Fact6_a_Claim_mode_unit_refuses_replace_and_skip_before_any_SQL()
    {
        await Prep();
        var t = await NewTemplate();
        await Assert.ThrowsAsync<InvalidOperationException>(() => Store.WithTemplateLockAsync(t.Id, RecurringTemplateLockMode.Claim, u => u.ReplaceAsync(t with { PayloadRef = "X", Revision = 2 }, 1, default), default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Store.WithTemplateLockAsync(t.Id, RecurringTemplateLockMode.Claim, u => u.AddSkipAsync(new RecurringSkip(t.Id, 0, new DateOnly(2026, 1, 1), "r", Actor, DateTimeOffset.UtcNow), default), default));
        Assert.Equal(("PL-1", 1L), (await PayloadOf(t.Id), await RevisionOf(t.Id)));
        Assert.Empty(await Store.ListSkipsAsync(t.Id, default));
    }

    /// <summary>Store and service composed on the REAL least-privilege runtime role (allowOverprivileged false): the admin single-principal resolver of the other facts cannot see a missing column privilege (review H-1).</summary>
    private async Task<(SqlRecurringTemplateStore Store, RecurringTemplateService Svc)> RuntimeComposition()
    {
        (await AsRuntime()).Dispose();                                                              // provisions the role and its grants
        var resolver = RealResolver();
        var store = new SqlRecurringTemplateStore(resolver, Company.Id, Clock);
        // M-01: the run ledger (run-row INSERT, its audit row, the edit-boundary run listing) is built on the SAME runtime-role resolver, never on the admin one
        var runtimeLedger = new RecurringRunLedgerService(resolver, new CompanyAuditedTransactions(resolver, Audit, Clock), Clock);
        return (store, new RecurringTemplateService(store, new RecurringRunLedgerStore(runtimeLedger), new RecurringTemplateGate(true), Clock));
    }

    [PostgresRoleFact]
    public async Task Runtime_role_1_create_replace_pause_resume_edit_and_unit_replace_succeed_under_the_column_grants()
    {
        await Prep();
        var (rt, svc) = await RuntimeComposition();
        var t = Ok(await svc.CreateAsync(Actor, new RecurringTemplateRequest("journal_entry", "PL-1", RecurrenceUnit.Day, 1, new DateOnly(2026, 1, 1), null, "UTC")));
        Ok(await svc.PauseAsync(Actor, t.Id, 1));
        Assert.True((await rt.GetAsync(t.Id, default))!.Paused);
        Ok(await svc.ResumeAsync(Actor, t.Id, 2));
        Ok(await svc.UpdateAsync(Actor, Company.Id, t.Id, 3, new RecurringTemplateChange(new DateOnly(2026, 12, 31), "PL-2")));
        var cur = (await rt.GetAsync(t.Id, default))!;
        Assert.Equal((4L, "PL-2", false), (cur.Revision, cur.PayloadRef, cur.Paused));
        Assert.Equal(new DateOnly(2026, 12, 31), cur.End);
        var viaUnit = await rt.WithTemplateLockAsync(t.Id, RecurringTemplateLockMode.Edit, u => u.ReplaceAsync(cur with { PayloadRef = "PL-3", Revision = 5, UpdatedBy = Actor }, 4, default), default);
        Assert.True(viaUnit.IsOk);
        Assert.Equal(("PL-3", 5L), (await PayloadOf(t.Id), await RevisionOf(t.Id)));
    }

    [PostgresRoleFact]
    public async Task Runtime_role_2_a_frozen_column_change_is_refused_in_C_sharp_before_the_UPDATE_and_the_row_is_unchanged()
    {
        await Prep();
        var (rt, svc) = await RuntimeComposition();
        var t = Ok(await svc.CreateAsync(Actor, new RecurringTemplateRequest("journal_entry", "PL-1", RecurrenceUnit.Day, 1, new DateOnly(2026, 1, 1), null, "UTC")));
        foreach (var frozen in new[] { t with { DocumentType = "sales_invoice", Revision = 2 }, t with { Unit = RecurrenceUnit.Week, Revision = 2 }, t with { Every = 2, Revision = 2 }, t with { Start = new DateOnly(2026, 2, 1), Revision = 2 },
                                       t with { TimeZoneId = "Asia/Riyadh", Revision = 2 }, t with { CreatedBy = Guid.NewGuid(), Revision = 2 }, t with { CreatedAtUtc = t.CreatedAtUtc.AddDays(1), Revision = 2 } })
        {
            // under the runtime role a refusal can only come from C#: a SET of a frozen column would be 42501, never a rule violation
            Assert.Equal(RecurringTemplateRules.FrozenColumns, (await Assert.ThrowsAsync<RecurringTemplateRuleViolationException>(() => rt.ReplaceAsync(frozen, 1, default))).Rule);
            Assert.Equal(RecurringTemplateRules.FrozenColumns, (await Assert.ThrowsAsync<RecurringTemplateRuleViolationException>(() =>
                rt.WithTemplateLockAsync(t.Id, RecurringTemplateLockMode.Edit, u => u.ReplaceAsync(frozen, 1, default), default))).Rule);
        }
        Assert.Equal(t, await rt.GetAsync(t.Id, default));
    }

    [PostgresRoleFact]
    public async Task Runtime_role_3_concurrent_edits_and_a_claim_race_run_through_the_runtime_role_without_a_deadlock()
    {
        await Prep();
        var (rt, svc) = await RuntimeComposition();
        var t = Ok(await svc.CreateAsync(Actor, new RecurringTemplateRequest("journal_entry", "PL-1", RecurrenceUnit.Day, 1, new DateOnly(2026, 1, 1), null, "UTC")));
        var edits = await Task.WhenAll(svc.UpdateAsync(Actor, Company.Id, t.Id, 1, new RecurringTemplateChange(null, "PL-A")), svc.UpdateAsync(Actor, Company.Id, t.Id, 1, new RecurringTemplateChange(null, "PL-B"))).WaitAsync(Cap);
        Assert.Equal(1, edits.Count(r => r.IsOk));
        Assert.Equal(ConfigStatus.PreconditionFailed, Assert.Single(edits, r => !r.IsOk).Status);
        var claims = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => svc.ClaimAsync(Guid.NewGuid(), Company.Id, t.Id, 4, Today))).WaitAsync(Cap);
        Assert.Equal(1, claims.Select(Ok).Count(c => c.Created));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Rr.Table} WHERE {Rr.TemplateId} = '{t.Id}'"));
        Fails(await svc.UpdateAsync(Actor, Company.Id, t.Id, 2, new RecurringTemplateChange(null, "PL-C")).WaitAsync(Cap), ConfigStatus.Conflict, RecurringTemplateService.EditBlockedByClaimedCycle);
    }

    [PostgresRoleFact]
    public async Task Runtime_role_4_a_skip_of_a_cycle_that_has_a_run_is_mapped_to_a_stable_rule_code_not_a_raw_database_error()
    {
        await Prep();
        var (rt, svc) = await RuntimeComposition();   // M-01: the runtime-role store AND runtime-role run ledger
        var t = Ok(await svc.CreateAsync(Actor, new RecurringTemplateRequest("journal_entry", "PL-1", RecurrenceUnit.Day, 1, new DateOnly(2026, 1, 1), null, "UTC")));
        Assert.True(Ok(await svc.ClaimAsync(Actor, Company.Id, t.Id, 2, Today)).Created);
        var skip = new RecurringSkip(t.Id, 2, new DateOnly(2026, 1, 3), "late", Actor, DateTimeOffset.UtcNow);
        Assert.Equal(SqlRecurringTemplateStore.SkipCycleHasRunRule, (await Assert.ThrowsAsync<RecurringTemplateRuleViolationException>(() => rt.WithTemplateLockAsync(t.Id, RecurringTemplateLockMode.Edit, u => u.AddSkipAsync(skip, default), default))).Rule);
        Assert.Empty(await rt.ListSkipsAsync(t.Id, default));
    }

    [PostgresFact]
    public async Task Fact7_a_claimed_cycle_cannot_be_skipped_and_a_skipped_cycle_cannot_be_claimed()
    {
        await Prep();
        var t = await NewTemplate();
        Assert.True(Ok(await Svc.ClaimAsync(Actor, Company.Id, t.Id, 0, Today)).Created);
        Fails(await Svc.SkipAsync(Actor, Company.Id, t.Id, 0, "holiday"), ConfigStatus.Conflict, RecurringTemplateCodes.CycleHasRun);
        Ok(await Svc.SkipAsync(Actor, Company.Id, t.Id, 3, "holiday"));
        Fails(await Svc.SkipAsync(Actor, Company.Id, t.Id, 3, "again"), ConfigStatus.Conflict, RecurringTemplateCodes.CycleAlreadySkipped);
        Fails(await Svc.ClaimAsync(Actor, Company.Id, t.Id, 3, Today), ConfigStatus.Conflict, RecurringTemplateCodes.CycleSkipped);
        Assert.Equal(new[] { 3 }, (await Store.ListSkipsAsync(t.Id, default)).Select(s => s.CycleIndex).ToArray());
    }
}
