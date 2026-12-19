using Npgsql;
using T = Hasm.Infrastructure.CompanyDatabase.CompanySchema.RecurringTemplate;
using K = Hasm.Infrastructure.CompanyDatabase.CompanySchema.RecurringRunSkip;
using X = Hasm.Infrastructure.CompanyDatabase.CompanySchema.RecurringRunExclusion;
using Rr = Hasm.Infrastructure.CompanyDatabase.CompanySchema.RecurringRun;

namespace Hasm.Database.IntegrationTests;

/// <summary>Statement builders of the company migration 0079 tables and of the 0073 run ledger rows the exclusivity guard reads.</summary>
public abstract class RecurringSqlBase : ChainPgTestBase
{
    protected static string InsTemplate(Guid id, string type = "journal_entry", int every = 1, string startDate = "2026-01-01", string endDate = "NULL", bool paused = false, int revision = 1, string pausedAt = "now()") =>
        $"INSERT INTO {T.Table} ({T.Id}, {T.DocumentType}, {T.PayloadReference}, {T.Unit}, {T.Every}, {T.StartDate}, {T.EndDate}, {T.TimeZone}, {T.IsPaused}, {T.PausedAtUtc}, {T.PausedBy}, {T.Revision}, {T.CreatedBy}, {T.CreatedAtUtc}, {T.UpdatedBy}, {T.UpdatedAtUtc}) " +
        $"VALUES ('{id}', '{type}', 'PL-1', 3, {every}, '{startDate}', {(endDate == "NULL" ? "NULL" : $"'{endDate}'")}, 'UTC', {(paused ? "true" : "false")}, {(paused ? pausedAt : "NULL")}, {(paused ? $"'{Guid.NewGuid()}'" : "NULL")}, {revision}, '{Guid.NewGuid()}', now(), '{Guid.NewGuid()}', now())";

    protected static string Pause(Guid id, long newRevision) =>
        $"UPDATE {T.Table} SET {T.IsPaused} = true, {T.PausedAtUtc} = now(), {T.PausedBy} = '{Guid.NewGuid()}', {T.Revision} = {newRevision}, {T.UpdatedBy} = '{Guid.NewGuid()}', {T.UpdatedAtUtc} = now() WHERE {T.Id} = '{id}'";

    protected static string Unpause(Guid id, long newRevision) =>
        $"UPDATE {T.Table} SET {T.IsPaused} = false, {T.PausedAtUtc} = NULL, {T.PausedBy} = NULL, {T.Revision} = {newRevision}, {T.UpdatedAtUtc} = now() WHERE {T.Id} = '{id}'";

    protected static string InsSkip(Guid template, int cycle) =>
        $"INSERT INTO {K.Table} ({K.TemplateId}, {K.CycleIndex}, {K.CycleDate}, {K.Reason}, {K.SkippedBy}, {K.SkippedAtUtc}) VALUES ('{template}', {cycle}, '2026-0{1 + cycle % 8}-01', 'holiday', '{Guid.NewGuid()}', now())";

    protected static string InsRun(Guid id, Guid template, int cycle) =>
        $"INSERT INTO {Rr.Table} ({Rr.Id}, {Rr.TemplateId}, {Rr.CycleIndex}, {Rr.CycleDate}, {Rr.Status}, {Rr.Attempt}, {Rr.ClaimedBy}, {Rr.ClaimedAtUtc}, {Rr.Revision}) VALUES ('{id}', '{template}', {cycle}, DATE '2026-01-31', 1, 1, '{Guid.NewGuid()}', now(), 1)";

    protected static string FailRun(Guid id) =>
        $"UPDATE {Rr.Table} SET {Rr.Status} = 3, {Rr.FailureReason} = 'boom', {Rr.CompletedAtUtc} = now(), {Rr.Revision} = 2 WHERE {Rr.Id} = '{id}'";

    protected static string RetryRun(Guid id) =>
        $"UPDATE {Rr.Table} SET {Rr.Status} = 1, {Rr.FailureReason} = NULL, {Rr.CompletedAtUtc} = NULL, {Rr.Attempt} = 2, {Rr.Revision} = 3 WHERE {Rr.Id} = '{id}'";
}

/// <summary>Company migration 0079 (durable recurring template, run skip, claim/skip exclusivity) as the OWNER, with one mutant per key guard.</summary>
public class Chain0079RecurringTemplateTests : RecurringSqlBase
{
    [PostgresFact]
    public async Task T80_01_a_template_keeps_its_cycle_rule_changes_only_the_mutable_columns_by_one_revision_and_is_never_deleted()
    {
        await PrepareInventory();
        var id = Guid.NewGuid();
        await Committed(InsTemplate(id));
        await Refused(Guard, "starts at revision 1", InsTemplate(Guid.NewGuid(), revision: 2));
        await Refused(Check, null, InsTemplate(Guid.NewGuid(), type: "Journal"));
        await Refused(Check, null, InsTemplate(Guid.NewGuid(), every: 0));
        await Refused(Check, null, InsTemplate(Guid.NewGuid(), endDate: "2025-12-31"));
        await Refused(Check, null, InsTemplate(Guid.NewGuid(), paused: true, pausedAt: "NULL"));   // paused without a pause stamp
        foreach (var set in new[] { $"{T.Unit} = 2", $"{T.Every} = 2", $"{T.StartDate} = '2026-02-01'", $"{T.TimeZone} = 'Asia/Amman'", $"{T.DocumentType} = 'other'", $"{T.CreatedBy} = '{Guid.NewGuid()}'" })
            await Refused(Guard, "never change", $"UPDATE {T.Table} SET {set}, {T.Revision} = 2 WHERE {T.Id} = '{id}'");
        await Refused(Guard, "advances by one", Pause(id, 3));
        await Committed(Pause(id, 2));
        await Committed($"UPDATE {T.Table} SET {T.EndDate} = '2026-12-31', {T.PayloadReference} = 'PL-2', {T.Revision} = 3 WHERE {T.Id} = '{id}'");
        await Committed(Unpause(id, 4));
        await Refused(Guard, "never deleted", $"DELETE FROM {T.Table} WHERE {T.Id} = '{id}'");
        await Refused(Guard, "recurring templates are never deleted", $"TRUNCATE {T.Table} CASCADE");
        await Off(T.Table, T.TrRow);   // mutant: the cycle rule can then be changed
        await Committed($"UPDATE {T.Table} SET {T.Unit} = 2 WHERE {T.Id} = '{id}'");
    }

    [PostgresFact]
    public async Task T80_02_a_skip_is_insert_only_on_an_existing_template_and_never_on_a_cycle_that_has_a_run()
    {
        await PrepareInventory();
        var t = Guid.NewGuid();
        await Committed(InsTemplate(t));
        await Committed(InsSkip(t, 0));
        await Refused(Unique, null, InsSkip(t, 0));
        await Refused(Guard, "existing recurring template", InsSkip(Guid.NewGuid(), 1));
        await Committed(InsRun(Guid.NewGuid(), t, 1));
        await Refused(Guard, "has a run", InsSkip(t, 1));
        await Committed(Pause(t, 2));
        await Committed(InsSkip(t, 2));   // a paused template can still skip a cycle
        await Refused(Guard, "written once", $"UPDATE {K.Table} SET {K.Reason} = 'x' WHERE {K.TemplateId} = '{t}' AND {K.CycleIndex} = 0");
        await Refused(Guard, "written once", $"DELETE FROM {K.Table} WHERE {K.TemplateId} = '{t}' AND {K.CycleIndex} = 0");
        await Refused(Guard, "recurring run skip", $"TRUNCATE {K.Table} CASCADE");
        await Off(K.Table, K.TrUpdate);   // mutant
        await Committed($"UPDATE {K.Table} SET {K.Reason} = 'x' WHERE {K.TemplateId} = '{t}' AND {K.CycleIndex} = 0");
        await Off(K.Table, K.TrRow);   // mutant: a skip of a cycle that has a run is then accepted
        await Committed(InsSkip(t, 1));
    }

    [PostgresFact]
    public async Task T80_03_a_paused_template_or_a_skipped_cycle_is_never_claimed_or_retried_while_a_run_of_a_template_without_a_row_is_still_accepted()
    {
        await PrepareInventory();
        var t = Guid.NewGuid();
        await Committed(InsTemplate(t));
        var run0 = Guid.NewGuid();
        await Committed(InsRun(run0, t, 0));
        await Committed(InsSkip(t, 5));
        await Refused(Guard, "skipped cycle", InsRun(Guid.NewGuid(), t, 5));
        await Committed(FailRun(run0));
        await Committed(Pause(t, 2));
        await Refused(Guard, "paused", InsRun(Guid.NewGuid(), t, 6));   // claim
        await Refused(Guard, "paused", RetryRun(run0));   // retry of a failed run
        await Committed(Unpause(t, 3));
        await Committed(RetryRun(run0));
        await Committed(InsRun(Guid.NewGuid(), Guid.NewGuid(), 0));   // no template row: the existing engine tests keep working
        // mutants: the claim trigger and the retry trigger removed
        await Committed(Pause(t, 4));
        await Off(Rr.Table, X.TrRow);
        await Committed(InsRun(Guid.NewGuid(), t, 6));
        await Committed(FailRun(run0).Replace($"{Rr.Revision} = 2", $"{Rr.Revision} = 4"));
        await Off(Rr.Table, X.TrRetry);
        await Committed(RetryRun(run0).Replace($"{Rr.Attempt} = 2", $"{Rr.Attempt} = 3").Replace($"{Rr.Revision} = 3", $"{Rr.Revision} = 5"));
    }
}

/// <summary>Company migration 0079 as the REAL runtime role: the column UPDATE list and the FOR SHARE / FOR NO KEY UPDATE locks of the guards, which need a column UPDATE grant.</summary>
public class Chain0079RecurringTemplateRuntimeRoleTests : RecurringSqlBase
{
    protected override bool RolesRequired => true;

    [PostgresRoleFact]
    public async Task T80_R1_the_runtime_role_claims_skips_pauses_and_changes_only_the_mutable_template_columns()
    {
        await PrepareInventory();
        await using var rt = await AsRuntime();
        await AssertGrants(rt);
        var t = Guid.NewGuid();
        Assert.Equal((null, null), await RunOn(rt, InsTemplate(t)));
        Assert.Equal((null, null), await RunOn(rt, InsRun(Guid.NewGuid(), t, 0)));   // the claim guard reads the template FOR SHARE
        Assert.Equal((null, null), await RunOn(rt, InsSkip(t, 1)));   // the skip guard locks the template FOR NO KEY UPDATE
        Assert.Equal((null, null), await RunOn(rt, Pause(t, 2)));
        Assert.Equal(Privilege, (await RunOn(rt, $"UPDATE {T.Table} SET {T.Unit} = 2, {T.Revision} = 3 WHERE {T.Id} = '{t}'")).State);
        Assert.Equal(Privilege, (await RunOn(rt, $"UPDATE {T.Table} SET {T.CreatedBy} = '{Guid.NewGuid()}' WHERE {T.Id} = '{t}'")).State);
        Assert.Equal(Privilege, (await RunOn(rt, $"DELETE FROM {T.Table} WHERE {T.Id} = '{t}'")).State);
        Assert.Equal(Privilege, (await RunOn(rt, $"UPDATE {K.Table} SET {K.Reason} = 'x'")).State);
        Assert.Equal(Privilege, (await RunOn(rt, $"DELETE FROM {K.Table}")).State);
    }
}
