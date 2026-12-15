using Hasm.Infrastructure.Updates;
using Xunit;

namespace Hasm.Infrastructure.Tests;

public sealed class UpdateTrialMigrationTests
{
    private const string Id = "0123456789abcdef0123456789abcdef";
    private static readonly UpdateDbTarget Sys = new("system", UpdateTargetKind.System, "sysdb", null, "rt_sys");
    private static readonly UpdateDbTarget Co = new("c1", UpdateTargetKind.Company, "codb", Guid.NewGuid(), "rt_c1");
    private static RoleFacts Role(string n, bool login = false) => new(n, login, -1, false, false, false, true, false, false, []);

    private sealed class Ops : IUpdateDatabaseOps
    {
        public readonly Dictionary<string, string?> Dbs = new() { ["sysdb"] = null, ["codb"] = null };     // name -> owner comment
        public readonly List<string> Log = [];
        public IReadOnlyList<RoleFacts> Roles = [Role("rt_sys"), Role("rt_c1")];
        public Func<IReadOnlyList<RoleFacts>>? RolesAfterMigration;
        public bool Migrated, FailMark;
        public Task<IReadOnlyList<RoleFacts>> ReadRolesAsync(IReadOnlyList<UpdateDbTarget> t, CancellationToken ct) => Task.FromResult(Migrated && RolesAfterMigration is not null ? RolesAfterMigration() : Roles);
        public Task<bool> DatabaseExistsAsync(string d, CancellationToken ct) => Task.FromResult(Dbs.ContainsKey(d));
        public Task MarkOwnedByUpdateAsync(string d, string id, CancellationToken ct) { if (FailMark) throw new UpdateApplyException("mark_failed"); Log.Add("mark:" + d); Dbs[d] = id; return Task.CompletedTask; }
        public Task<bool> IsOwnedByUpdateAsync(string d, string id, CancellationToken ct) => Task.FromResult(Dbs.TryGetValue(d, out var o) && o == id);
        public Task DropDatabaseAsync(string d, CancellationToken ct) { Log.Add("drop:" + d); Dbs.Remove(d); return Task.CompletedTask; }
        // everything below must NEVER be used by a trial: it would disturb the live databases
        public Task<IReadOnlyList<UpdateDbTarget>> ListTargetsAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<UpdateDbTarget>>([Sys, Co]);
        public Task SetRoleLoginAsync(string role, bool canLogin, int l, CancellationToken ct) => throw new InvalidOperationException("forbidden");
        public Task TerminateRoleSessionsAsync(IReadOnlyList<string> r, CancellationToken ct) => throw new InvalidOperationException("forbidden");
        public Task<int> CountRoleSessionsAsync(IReadOnlyList<string> r, CancellationToken ct) => throw new InvalidOperationException("forbidden");
        public Task AcquireExclusiveLockAsync(CancellationToken ct) => throw new InvalidOperationException("forbidden");
        public Task ReleaseExclusiveLockAsync(CancellationToken ct) => throw new InvalidOperationException("forbidden");
        public Task CreateCopyAsync(UpdateDbTarget l, string c, CancellationToken ct) => throw new InvalidOperationException("forbidden");
        public Task ApplyDatabasePropertiesAsync(string l, string c, CancellationToken ct) => throw new InvalidOperationException("forbidden");
        public Task<IReadOnlyList<string>> ReadGrantFactsAsync(string d, CancellationToken ct) => throw new InvalidOperationException("forbidden");
        public Task<bool> IsConnectionAllowedAsync(string d, CancellationToken ct) => throw new InvalidOperationException("forbidden");
        public Task SetAllowConnectionsAsync(string d, bool a, CancellationToken ct) => throw new InvalidOperationException("forbidden");
        public Task TerminateDatabaseSessionsAsync(string d, CancellationToken ct) => throw new InvalidOperationException("forbidden");
        public Task RenameDatabaseAsync(string f, string t, CancellationToken ct) => throw new InvalidOperationException("forbidden");
        public Task RevokeRuntimePrivilegesAsync(string d, IReadOnlyList<string> r, CancellationToken ct) => throw new InvalidOperationException("forbidden");
        public readonly Dictionary<string, List<string>> Applied = new() { ["sysdb"] = ["0001"], ["codb"] = ["0001"] };     // the LIVE applied migration names
        public Task<IReadOnlyList<string>?> ReadMigrationNamesAsync(UpdateDbTarget t, CancellationToken ct) => Task.FromResult<IReadOnlyList<string>?>(Applied.TryGetValue(t.LiveName, out var n) ? n.ToList() : null);
    }

    private sealed class Copier(Ops ops) : IUpdateTrialCopier
    {
        public string? FailFor; public bool FailAfterCreate;
        public readonly List<string> Copied = [];
        public Task CopyStreamedAsync(UpdateDbTarget live, string trial, CancellationToken ct)
        {
            if (FailFor == live.Tag) throw new UpdateApplyException(UpdateDbCodes.CopyFailed);
            ops.Dbs[trial] = null; Copied.Add(live.Tag);
            if (FailAfterCreate) { ops.Dbs.Remove(trial); throw new UpdateApplyException(UpdateDbCodes.CopyFailed); }     // the copier contract: it removes its own half copy
            return Task.CompletedTask;
        }
    }

    private sealed class Migrator(Ops ops) : IUpdateTrialMigrator
    {
        public string? FailTag, TouchLiveTag; public readonly List<string> Names = [];
        public Task MigrateTrialAsync(UpdateRunContext c, UpdateDbTarget t, string trial, CancellationToken ct)
        {
            Names.Add(trial); ops.Migrated = true;
            if (TouchLiveTag == t.Tag) ops.Applied[t.LiveName].Add("0002");          // a migrator that (like UpdateToolMigrator) migrates the LIVE database by tag
            if (FailTag == t.Tag) throw new UpdateApplyException(UpdateDbCodes.MigrationFailed);
            return Task.CompletedTask;
        }
    }

    private sealed class Proofs : IUpdateTrialProofs
    {
        public string? SchemaFor, AuditFor; public bool ThrowAudit; public readonly List<string> Seen = [];
        public Task<string?> SchemaGateAsync(UpdateRunContext c, UpdateDbTarget t, string trial, CancellationToken ct) { Seen.Add("schema:" + trial); return Task.FromResult<string?>(SchemaFor == t.Tag ? UpdateTrialSchemaGate.Code : null); }
        public Task<string?> AuditVerifyAsync(UpdateRunContext c, UpdateDbTarget t, string trial, CancellationToken ct) { Seen.Add("audit:" + trial); if (ThrowAudit) throw new InvalidOperationException("boom"); return Task.FromResult<string?>(AuditFor == t.Tag ? "whatever" : null); }
    }

    private static Task<UpdatePreflightReport> Run(Ops o, IUpdateTrialCopier c, IUpdateTrialMigrator m, IUpdateTrialProofs? p = null, params UpdateDbTarget[] targets) =>
        UpdateTrialMigration.RunAsync(o, c, m, p ?? new Proofs(), Ctx(), targets.Length == 0 ? [Sys, Co] : targets, CancellationToken.None);

    private static UpdateRunContext Ctx() => new(Id, "/state", "/inst", "", new UpdateTrust(1, []), null, "win-x64", "1.0.0");

    [Fact]
    public async Task Every_target_is_migrated_on_a_disposable_copy_which_is_always_dropped_and_the_live_names_are_never_migrated()
    {
        var o = new Ops(); var m = new Migrator(o);
        var r = await Run(o, new Copier(o), m);
        Assert.True(r.Ok);
        Assert.Equal([UpdateDbNaming.TrialName(Id, "sysdb"), UpdateDbNaming.TrialName(Id, "codb")], m.Names);
        Assert.DoesNotContain("sysdb", m.Names); Assert.DoesNotContain("codb", m.Names);
        Assert.Equal(["sysdb", "codb"], o.Applied.Keys);
        Assert.Equal(["sysdb", "codb"], o.Dbs.Keys);            // only the live databases remain
        Assert.Equal(2, o.Log.Count(x => x.StartsWith("drop:")));
    }

    [Fact]
    public async Task A_failing_migration_is_a_finding_the_copy_is_still_dropped_and_the_next_target_is_still_tried()
    {
        var o = new Ops(); var m = new Migrator(o) { FailTag = "system" };
        var r = await Run(o, new Copier(o), m);
        Assert.False(r.Ok);
        Assert.Equal([UpdateTrialMigration.TrialFailedCode + ":system"], r.Findings.Select(f => f.Code + ":" + f.Tag).Where(x => x.EndsWith(":system")));
        Assert.Equal(2, m.Names.Count);
        Assert.Equal(["sysdb", "codb"], o.Dbs.Keys);
    }

    [Fact]
    public async Task A_copy_failure_is_a_finding_with_the_copy_code_and_leaves_no_database_behind()
    {
        var o = new Ops(); var c = new Copier(o) { FailAfterCreate = true };
        var r = await Run(o, c, new Migrator(o), null, Sys);
        Assert.Contains(r.Findings, f => f.Code == UpdateDbCodes.CopyFailed && f.Tag == "system");
        Assert.Equal(["sysdb", "codb"], o.Dbs.Keys);
    }

    [Fact]
    public async Task A_database_that_merely_carries_the_trial_name_is_never_touched_or_dropped()
    {
        var o = new Ops(); o.Dbs[UpdateDbNaming.TrialName(Id, "sysdb")] = "foreign";
        var c = new Copier(o); var m = new Migrator(o);
        var r = await Run(o, c, m, null, Sys);
        Assert.Contains(r.Findings, f => f.Code == UpdateDbCodes.CopyExists);
        Assert.Empty(c.Copied); Assert.Empty(m.Names);
        Assert.Equal("foreign", o.Dbs[UpdateDbNaming.TrialName(Id, "sysdb")]);
        Assert.DoesNotContain(o.Log, x => x.StartsWith("drop:"));
    }

    [Fact]
    public async Task A_role_changed_by_the_migration_is_refused_with_role_changed_by_update()
    {
        var o = new Ops { RolesAfterMigration = () => [Role("rt_sys", login: true), Role("rt_c1")] };
        var r = await Run(o, new Copier(o), new Migrator(o));
        Assert.False(r.Ok);
        Assert.Contains(r.Findings, f => f.Code == "role_changed_by_update" && f.Tag == "rt_sys");
        Assert.Equal(["sysdb", "codb"], o.Dbs.Keys);
    }

    [Fact]
    public async Task An_added_or_removed_role_is_refused_too()
    {
        var o = new Ops { RolesAfterMigration = () => [Role("rt_sys")] };
        var r = await Run(o, new Copier(o), new Migrator(o));
        Assert.Contains(r.Findings, f => f.Code == "role_changed_by_update" && f.Tag == "rt_c1");
    }

    [Fact]
    public async Task Cancellation_still_drops_the_copy_and_never_reports_success()
    {
        var o = new Ops(); var cts = new CancellationTokenSource();
        var m = new CancelMigrator(cts);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => UpdateTrialMigration.RunAsync(o, new Copier(o), m, new Proofs(), Ctx(), [Sys, Co], cts.Token));
        Assert.Equal(["sysdb", "codb"], o.Dbs.Keys);
    }

    private sealed class CancelMigrator(CancellationTokenSource cts) : IUpdateTrialMigrator
    {
        public Task MigrateTrialAsync(UpdateRunContext c, UpdateDbTarget t, string trial, CancellationToken ct) { cts.Cancel(); ct.ThrowIfCancellationRequested(); return Task.CompletedTask; }
    }

    [Fact]
    public void The_trial_name_is_deterministic_distinct_from_copy_and_retained_names_and_a_valid_identifier()
    {
        var t = UpdateDbNaming.TrialName(Id, "sysdb");
        Assert.Equal(t, UpdateDbNaming.TrialName(Id, "sysdb"));
        Assert.NotEqual(t, UpdateDbNaming.CopyName(Id, "sysdb"));
        Assert.NotEqual(t, UpdateDbNaming.RetainedName(Id, "sysdb"));
        Assert.Matches("^[a-z][a-z0-9_]*$", t);
        Assert.StartsWith("hupdt", t);
    }

    [Fact]
    public async Task A_migrator_that_touches_a_live_database_is_refused_trial_touched_live()
    {
        var o = new Ops(); var m = new Migrator(o) { TouchLiveTag = "c1" };
        var r = await Run(o, new Copier(o), m);
        Assert.False(r.Ok);
        Assert.Contains(r.Findings, f => f.Code == UpdateTrialMigration.TouchedLiveCode && f.Tag == "c1");
        Assert.DoesNotContain(r.Findings, f => f.Code == UpdateTrialMigration.TouchedLiveCode && f.Tag == "system");
        Assert.Equal(["sysdb", "codb"], o.Dbs.Keys);
    }

    [Fact]
    public async Task D6_an_unreadable_live_journal_is_refused_trial_live_unreadable_never_treated_as_unchanged()
    {
        var o = new Ops(); o.Applied.Remove("codb");                       // the live journal of the company cannot be read (null before and after)
        var r = await Run(o, new Copier(o), new Migrator(o));
        Assert.False(r.Ok);
        Assert.Contains(r.Findings, f => f.Code == UpdateTrialMigration.LiveUnreadableCode && f.Tag == "c1");
        Assert.DoesNotContain(r.Findings, f => f.Tag == "system");
    }

    [Fact]
    public async Task D5_a_half_copy_whose_own_cleanup_failed_is_reported_not_owned_and_left_alone()
    {
        var o = new Ops(); var trial = UpdateDbNaming.TrialName(Id, "sysdb");
        var c = new CleanupFailingCopier(o);
        var r = await Run(o, c, new Migrator(o), null, Sys);
        Assert.Contains(r.Findings, f => f.Code == UpdateDbCodes.CopyFailed);
        Assert.Contains(r.Findings, f => f.Code == UpdateTrialMigration.NotOwnedCode);
        Assert.True(o.Dbs.ContainsKey(trial));
        Assert.DoesNotContain(o.Log, x => x.StartsWith("drop:"));
    }

    private sealed class CleanupFailingCopier(Ops ops) : IUpdateTrialCopier
    {
        public Task CopyStreamedAsync(UpdateDbTarget live, string trial, CancellationToken ct) { ops.Dbs[trial] = null; throw new UpdateApplyException(UpdateDbCodes.CopyFailed); }
    }

    [Fact]
    public async Task A_database_that_appears_after_the_check_and_makes_the_copier_refuse_is_never_dropped()
    {
        var o = new Ops(); var trial = UpdateDbNaming.TrialName(Id, "sysdb");
        var raced = new RacingCopier(o, trial);
        var r = await Run(o, raced, new Migrator(o), null, Sys);
        Assert.Contains(r.Findings, f => f.Code == UpdateDbCodes.CopyExists);
        Assert.Contains(r.Findings, f => f.Code == UpdateTrialMigration.NotOwnedCode);
        Assert.Equal("foreign", o.Dbs[trial]);
        Assert.DoesNotContain(o.Log, x => x.StartsWith("drop:"));
    }

    private sealed class RacingCopier(Ops ops, string trial) : IUpdateTrialCopier
    {
        public Task CopyStreamedAsync(UpdateDbTarget live, string t, CancellationToken ct) { ops.Dbs[trial] = "foreign"; throw new UpdateApplyException(UpdateDbCodes.CopyExists); }
    }

    [Fact]
    public async Task A_copy_that_completed_is_dropped_even_when_the_ownership_mark_fails()
    {
        var o = new Ops { FailMark = true };
        var r = await Run(o, new Copier(o), new Migrator(o), null, Sys);
        Assert.False(r.Ok);
        Assert.Equal(["sysdb", "codb"], o.Dbs.Keys);
    }

    [Fact]
    public async Task The_schema_gate_and_audit_verify_run_on_every_trial_copy_and_their_failures_are_findings()
    {
        var o = new Ops(); var p = new Proofs();
        Assert.True((await Run(o, new Copier(o), new Migrator(o), p)).Ok);
        Assert.Equal(["schema:" + UpdateDbNaming.TrialName(Id, "sysdb"), "audit:" + UpdateDbNaming.TrialName(Id, "sysdb"), "schema:" + UpdateDbNaming.TrialName(Id, "codb"), "audit:" + UpdateDbNaming.TrialName(Id, "codb")], p.Seen);

        var g = new Proofs { SchemaFor = "system" };
        var o2 = new Ops(); var rg2 = await Run(o2, new Copier(o2), new Migrator(o2), g, Sys);
        Assert.Contains(rg2.Findings, f => f.Code == UpdateTrialSchemaGate.Code && f.Tag == "system");
        Assert.DoesNotContain("audit:" + UpdateDbNaming.TrialName(Id, "sysdb"), g.Seen);        // the audit proof is not run after a failed schema gate
        Assert.Equal(["sysdb", "codb"], o2.Dbs.Keys);

        var o3 = new Ops(); var a = new Proofs { AuditFor = "c1" };
        Assert.Contains((await Run(o3, new Copier(o3), new Migrator(o3), a)).Findings, f => f.Code == "whatever" && f.Tag == "c1");
        var o4 = new Ops(); var t = new Proofs { ThrowAudit = true };
        Assert.Contains((await Run(o4, new Copier(o4), new Migrator(o4), t)).Findings, f => f.Code == UpdateTrialMigration.AuditVerifyCode);
        Assert.Equal(["sysdb", "codb"], o4.Dbs.Keys);
    }

    [Fact]
    public async Task The_sweep_drops_only_owned_trial_copies_and_never_a_foreign_one()
    {
        var o = new Ops();
        o.Dbs[UpdateDbNaming.TrialName(Id, "sysdb")] = Id;                 // owned leftover of a crashed run
        o.Dbs[UpdateDbNaming.TrialName(Id, "codb")] = "foreign";
        Assert.Equal(1, await UpdateTrialMigration.SweepOwnedTrialCopiesAsync(o, Id, [Sys, Co], CancellationToken.None));
        Assert.False(o.Dbs.ContainsKey(UpdateDbNaming.TrialName(Id, "sysdb")));
        Assert.Equal("foreign", o.Dbs[UpdateDbNaming.TrialName(Id, "codb")]);
    }

    [Fact]
    public async Task The_compensation_of_the_step_sweeps_the_owned_trial_copies_left_by_a_crash()
    {
        var o = new Ops(); o.Dbs[UpdateDbNaming.TrialName(Id, "sysdb")] = Id;
        var step = UpdateTrialSteps.Trial(o, new Copier(o), new Migrator(o), new Proofs());
        await step.CompensateAsync(Ctx(), "", CancellationToken.None);
        Assert.Equal(["sysdb", "codb"], o.Dbs.Keys);
    }

    [Fact]
    public async Task The_step_refuses_the_update_with_the_first_finding_before_anything_else_runs()
    {
        var o = new Ops(); var m = new Migrator(o) { FailTag = "system" };
        var dir = Path.Combine(Path.GetTempPath(), "hasm-tr-" + Guid.NewGuid().ToString("N"));
        try
        {
            var engine = new UpdateApplyEngine(new UpdateApplyJournal(dir), [UpdateTrialSteps.Trial(o, new Copier(o), m, new Proofs())]);
            Assert.Equal(UpdateRunResult.RolledBack, await engine.RunAsync(new UpdateRunContext(Id, dir, "/inst", "", new UpdateTrust(1, []), null, "win-x64", "1.0.0")));
            Assert.Equal(UpdateTrialMigration.TrialFailedCode, new UpdateApplyJournal(dir).Observe().FailureCode);
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    }
}
