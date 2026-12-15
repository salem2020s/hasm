using Hasm.Infrastructure.Updates;
using Xunit;

namespace Hasm.Infrastructure.Tests;

public sealed class UpdatePreflightRunnerTests : IDisposable
{
    private readonly string state = Path.Combine(Path.GetTempPath(), "hasm-pf-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { try { Directory.Delete(state, true); } catch (IOException) { } }

    private static UpdateManifest Manifest() => new(1, "hasm", "1.2.0", "b1", DateTimeOffset.UnixEpoch, "uk-x", new("1.0.0", "1.1.9"), ["win-x64"],
        new(2, 2, [new("system", "s1", "a1"), new("system", "s2", "a2"), new("company", "c1", "b1"), new("company", "c2", "b2")]), [16],
        new(3, new("1.0.0", "1.2.0")), new(2, []), []);

    private sealed class FakeFacts : IUpdatePreflightFacts
    {
        public IReadOnlyList<LiveDatabaseFacts> Live = [new("system", false, null, [new AppliedMigration("s1", "a1")]), new("c-1", true, "Ready", [new AppliedMigration("c1", "b1")])];
        public AdminPrivilegeFacts? Admin = new(true, true);
        public IReadOnlyList<RoleFacts>? Roles = [new("rt_sys", false, -1, false, false, false, true, false, false, [])];
        public IReadOnlyList<DatabaseSize>? Sizes = [new("system", 100), new("c-1", 200)];
        public long? Payload = 50, Free = 1_000;
        public List<string> Calls = [];
        public Task<IReadOnlyList<LiveDatabaseFacts>> ReadLiveFactsAsync(CancellationToken ct) { Calls.Add("live"); return Task.FromResult(Live); }
        public Task<AdminPrivilegeFacts?> ReadAdminPrivilegesAsync(CancellationToken ct) { Calls.Add("admin"); return Task.FromResult(Admin); }
        public Task<IReadOnlyList<RoleFacts>?> ReadRuntimeRolesAsync(CancellationToken ct) { Calls.Add("roles"); return Task.FromResult(Roles); }
        public Task<IReadOnlyList<DatabaseSize>?> ReadDatabaseSizesAsync(CancellationToken ct) { Calls.Add("sizes"); return Task.FromResult(Sizes); }
        public long? PayloadBytes(UpdateManifest m) => Payload;
        public long? FreeBytes(string d) => Free;
    }

    [Fact]
    public async Task A_healthy_installation_passes_checks_3_5_6_and_7_and_returns_the_role_snapshot()
    {
        var f = new FakeFacts();
        var r = await UpdatePreflightRunner.RunAsync(f, Manifest(), "/inst", "ack", CancellationToken.None);
        Assert.True(r.Ok); Assert.True(r.SpaceChecked); Assert.Single(r.RolesBefore!);
        Assert.Equal(["live", "admin", "roles", "sizes"], f.Calls);
    }

    [Fact]
    public async Task Without_an_install_directory_check_7_is_not_run_and_says_so()
    {
        var f = new FakeFacts();
        var r = await UpdatePreflightRunner.RunAsync(f, Manifest(), null, null, CancellationToken.None);
        Assert.True(r.Ok); Assert.False(r.SpaceChecked);
        Assert.DoesNotContain("sizes", f.Calls);
    }

    [Fact]
    public async Task Each_check_refuses_with_its_own_code_and_all_findings_are_collected_in_check_order()
    {
        var f = new FakeFacts { Live = [new("system", false, null, [new AppliedMigration("s1", "zz")])], Admin = new(false, true), Roles = null };
        var r = await UpdatePreflightRunner.RunAsync(f, Manifest(), "/inst", null, CancellationToken.None);
        Assert.Equal(["migration_journal_incompatible", "admin_cannot_create_database", "role_snapshot_unreadable", "db_space_unconfirmed"], r.Findings.Select(x => x.Code));
        Assert.False(r.Ok);
    }

    [Fact]
    public async Task Unreadable_facts_are_refusals_never_passes()
    {
        var f = new FakeFacts { Admin = null, Sizes = null };
        var r = await UpdatePreflightRunner.RunAsync(f, Manifest(), "/inst", "ack", CancellationToken.None);
        Assert.Contains(r.Findings, x => x.Code == "admin_privileges_unknown");
        Assert.Contains(r.Findings, x => x.Code == "space_facts_invalid");
    }

    private UpdateRunContext Ctx(bool staged)
    {
        var c = new UpdateRunContext("0123456789abcdef0123456789abcdef", state, "/inst", "", new UpdateTrust(1, []), null, "win-x64", "1.0.0");
        if (staged) c.Staging = new UpdateStagingResult(Manifest(), "uk-x", Path.Combine(state, "staging"), []);
        return c;
    }

    [Fact]
    public async Task The_apply_step_refuses_with_the_first_finding_code_and_rolls_back_without_changing_anything_itself()
    {
        var f = new FakeFacts { Admin = new(true, false) };
        var after = false;
        var after_step = new UpdateDelegateStep("after", _ => "", (_, _) => { after = true; return Task.CompletedTask; }, (_, _, _) => Task.CompletedTask);
        var engine = new UpdateApplyEngine(new UpdateApplyJournal(state), [UpdatePreflightSteps.Rerun(f, "ack"), after_step]);
        Assert.Equal(UpdateRunResult.RolledBack, await engine.RunAsync(Ctx(true)));
        Assert.False(after);
        Assert.Equal("admin_cannot_create_role", new UpdateApplyJournal(state).Observe().FailureCode);
    }

    [Fact]
    public async Task The_apply_step_passes_on_a_healthy_installation_and_requires_a_staged_package()
    {
        var f = new FakeFacts();
        Assert.Equal(UpdateRunResult.Applied, await new UpdateApplyEngine(new UpdateApplyJournal(state), [UpdatePreflightSteps.Rerun(f, "ack")]).RunAsync(Ctx(true)));
        var s2 = state + "-2";
        try
        {
            var c = new UpdateRunContext("0123456789abcdef0123456789abcdef", s2, "/inst", "", new UpdateTrust(1, []), null, "win-x64", "1.0.0");
            Assert.Equal(UpdateRunResult.RolledBack, await new UpdateApplyEngine(new UpdateApplyJournal(s2), [UpdatePreflightSteps.Rerun(f, "ack")]).RunAsync(c));
            Assert.Equal("preflight_requires_staged_package", new UpdateApplyJournal(s2).Observe().FailureCode);
        }
        finally { try { Directory.Delete(s2, true); } catch (IOException) { } }
    }

    [Fact]
    public async Task A_reader_exception_fails_the_step_closed()
    {
        var f = new ThrowingFacts();
        var r = await new UpdateApplyEngine(new UpdateApplyJournal(state), [UpdatePreflightSteps.Rerun(f, null)]).RunAsync(Ctx(true));
        Assert.Equal(UpdateRunResult.RolledBack, r);
        Assert.Equal("step_failed", new UpdateApplyJournal(state).Observe().FailureCode);
    }

    private sealed class ThrowingFacts : IUpdatePreflightFacts
    {
        public Task<IReadOnlyList<LiveDatabaseFacts>> ReadLiveFactsAsync(CancellationToken ct) => throw new InvalidOperationException("db down");
        public Task<AdminPrivilegeFacts?> ReadAdminPrivilegesAsync(CancellationToken ct) => throw new InvalidOperationException();
        public Task<IReadOnlyList<RoleFacts>?> ReadRuntimeRolesAsync(CancellationToken ct) => throw new InvalidOperationException();
        public Task<IReadOnlyList<DatabaseSize>?> ReadDatabaseSizesAsync(CancellationToken ct) => throw new InvalidOperationException();
        public long? PayloadBytes(UpdateManifest m) => null;
        public long? FreeBytes(string d) => null;
    }
}
