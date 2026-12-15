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
        public bool Migrated;
        public Task<IReadOnlyList<RoleFacts>> ReadRolesAsync(IReadOnlyList<UpdateDbTarget> t, CancellationToken ct) => Task.FromResult(Migrated && RolesAfterMigration is not null ? RolesAfterMigration() : Roles);
        public Task<bool> DatabaseExistsAsync(string d, CancellationToken ct) => Task.FromResult(Dbs.ContainsKey(d));
        public Task MarkOwnedByUpdateAsync(string d, string id, CancellationToken ct) { Log.Add("mark:" + d); Dbs[d] = id; return Task.CompletedTask; }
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
        public Task<IReadOnlyList<string>?> ReadMigrationNamesAsync(UpdateDbTarget t, CancellationToken ct) => throw new InvalidOperationException("forbidden");
    }

    private sealed class Copier(Ops ops) : IUpdateTrialCopier
    {
        public string? FailFor; public bool FailAfterCreate;
        public readonly List<string> Copied = [];
        public Task CopyStreamedAsync(UpdateDbTarget live, string trial, CancellationToken ct)
        {
            if (FailFor == live.Tag) throw new UpdateApplyException(UpdateDbCodes.CopyFailed);
            ops.Dbs[trial] = null; Copied.Add(live.Tag);
            if (FailAfterCreate) throw new UpdateApplyException(UpdateDbCodes.CopyFailed);
            return Task.CompletedTask;
        }
    }

    private sealed class Migrator(Ops ops) : IUpdateMigrator
    {
        public string? FailTag; public readonly List<string> Names = [];
        public Task MigrateAsync(UpdateRunContext c, UpdateDbTarget t, CancellationToken ct)
        {
            Names.Add(t.LiveName); ops.Migrated = true;
            if (FailTag == t.Tag) throw new UpdateApplyException(UpdateDbCodes.MigrationFailed);
            return Task.CompletedTask;
        }
    }

    private static UpdateRunContext Ctx() => new(Id, "/state", "/inst", "", new UpdateTrust(1, []), null, "win-x64", "1.0.0");

    [Fact]
    public async Task Every_target_is_migrated_on_a_disposable_copy_which_is_always_dropped_and_the_live_names_are_never_migrated()
    {
        var o = new Ops(); var m = new Migrator(o);
        var r = await UpdateTrialMigration.RunAsync(o, new Copier(o), m, Ctx(), [Sys, Co], CancellationToken.None);
        Assert.True(r.Ok);
        Assert.Equal([UpdateDbNaming.TrialName(Id, "sysdb"), UpdateDbNaming.TrialName(Id, "codb")], m.Names);
        Assert.DoesNotContain("sysdb", m.Names); Assert.DoesNotContain("codb", m.Names);
        Assert.Equal(["sysdb", "codb"], o.Dbs.Keys);            // only the live databases remain
        Assert.Equal(2, o.Log.Count(x => x.StartsWith("drop:")));
    }

    [Fact]
    public async Task A_failing_migration_is_a_finding_the_copy_is_still_dropped_and_the_next_target_is_still_tried()
    {
        var o = new Ops(); var m = new Migrator(o) { FailTag = "system" };
        var r = await UpdateTrialMigration.RunAsync(o, new Copier(o), m, Ctx(), [Sys, Co], CancellationToken.None);
        Assert.False(r.Ok);
        Assert.Equal([UpdateTrialMigration.TrialFailedCode + ":system"], r.Findings.Select(f => f.Code + ":" + f.Tag).Where(x => x.EndsWith(":system")));
        Assert.Equal(2, m.Names.Count);
        Assert.Equal(["sysdb", "codb"], o.Dbs.Keys);
    }

    [Fact]
    public async Task A_copy_failure_is_a_finding_with_the_copy_code_and_leaves_no_database_behind()
    {
        var o = new Ops(); var c = new Copier(o) { FailAfterCreate = true };
        var r = await UpdateTrialMigration.RunAsync(o, c, new Migrator(o), Ctx(), [Sys], CancellationToken.None);
        Assert.Contains(r.Findings, f => f.Code == UpdateDbCodes.CopyFailed && f.Tag == "system");
        Assert.Equal(["sysdb", "codb"], o.Dbs.Keys);
    }

    [Fact]
    public async Task A_database_that_merely_carries_the_trial_name_is_never_touched_or_dropped()
    {
        var o = new Ops(); o.Dbs[UpdateDbNaming.TrialName(Id, "sysdb")] = "foreign";
        var c = new Copier(o); var m = new Migrator(o);
        var r = await UpdateTrialMigration.RunAsync(o, c, m, Ctx(), [Sys], CancellationToken.None);
        Assert.Contains(r.Findings, f => f.Code == UpdateDbCodes.CopyExists);
        Assert.Empty(c.Copied); Assert.Empty(m.Names);
        Assert.Equal("foreign", o.Dbs[UpdateDbNaming.TrialName(Id, "sysdb")]);
        Assert.DoesNotContain(o.Log, x => x.StartsWith("drop:"));
    }

    [Fact]
    public async Task A_role_changed_by_the_migration_is_refused_with_role_changed_by_update()
    {
        var o = new Ops { RolesAfterMigration = () => [Role("rt_sys", login: true), Role("rt_c1")] };
        var r = await UpdateTrialMigration.RunAsync(o, new Copier(o), new Migrator(o), Ctx(), [Sys, Co], CancellationToken.None);
        Assert.False(r.Ok);
        Assert.Contains(r.Findings, f => f.Code == "role_changed_by_update" && f.Tag == "rt_sys");
        Assert.Equal(["sysdb", "codb"], o.Dbs.Keys);
    }

    [Fact]
    public async Task An_added_or_removed_role_is_refused_too()
    {
        var o = new Ops { RolesAfterMigration = () => [Role("rt_sys")] };
        var r = await UpdateTrialMigration.RunAsync(o, new Copier(o), new Migrator(o), Ctx(), [Sys, Co], CancellationToken.None);
        Assert.Contains(r.Findings, f => f.Code == "role_changed_by_update" && f.Tag == "rt_c1");
    }

    [Fact]
    public async Task Cancellation_still_drops_the_copy_and_never_reports_success()
    {
        var o = new Ops(); var cts = new CancellationTokenSource();
        var m = new CancelMigrator(cts);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => UpdateTrialMigration.RunAsync(o, new Copier(o), m, Ctx(), [Sys, Co], cts.Token));
        Assert.Equal(["sysdb", "codb"], o.Dbs.Keys);
    }

    private sealed class CancelMigrator(CancellationTokenSource cts) : IUpdateMigrator
    {
        public Task MigrateAsync(UpdateRunContext c, UpdateDbTarget t, CancellationToken ct) { cts.Cancel(); ct.ThrowIfCancellationRequested(); return Task.CompletedTask; }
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
    public async Task The_step_refuses_the_update_with_the_first_finding_before_anything_else_runs()
    {
        var o = new Ops(); var m = new Migrator(o) { FailTag = "system" };
        var dir = Path.Combine(Path.GetTempPath(), "hasm-tr-" + Guid.NewGuid().ToString("N"));
        try
        {
            var engine = new UpdateApplyEngine(new UpdateApplyJournal(dir), [UpdateTrialSteps.Trial(o, new Copier(o), m)]);
            Assert.Equal(UpdateRunResult.RolledBack, await engine.RunAsync(new UpdateRunContext(Id, dir, "/inst", "", new UpdateTrust(1, []), null, "win-x64", "1.0.0")));
            Assert.Equal(UpdateTrialMigration.TrialFailedCode, new UpdateApplyJournal(dir).Observe().FailureCode);
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    }
}
