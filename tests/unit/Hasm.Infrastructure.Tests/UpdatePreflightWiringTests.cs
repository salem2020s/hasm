using Hasm.Infrastructure.Updates;
using Xunit;

namespace Hasm.Infrastructure.Tests;

/// <summary>CLOUD-OPS-1 C05/C06: the standalone preflight and the apply re-run use the one runner; the re-run sits after stage and before quiesce.</summary>
public sealed class UpdatePreflightWiringTests
{
    private sealed class Facts : IUpdatePreflightFacts
    {
        public Task<IReadOnlyList<LiveDatabaseFacts>> ReadLiveFactsAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<LiveDatabaseFacts>>([]);
        public Task<AdminPrivilegeFacts?> ReadAdminPrivilegesAsync(CancellationToken ct) => Task.FromResult<AdminPrivilegeFacts?>(new(true, true));
        public Task<IReadOnlyList<RoleFacts>?> ReadRuntimeRolesAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<RoleFacts>?>([]);
        public Task<IReadOnlyList<DatabaseSize>?> ReadDatabaseSizesAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<DatabaseSize>?>([]);
        public long? PayloadBytes(UpdateManifest m) => 1;
        public long? FreeBytes(string d) => 1_000;
    }

    private sealed class Step(string name) : IUpdateStep
    {
        public string Name => name; public bool IsPointOfNoReturn => false;
        public string Intent(UpdateRunContext c) => "";
        public Task ExecuteAsync(UpdateRunContext c, CancellationToken ct) => Task.CompletedTask;
        public Task CompensateAsync(UpdateRunContext c, string i, CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class NoBackup : IUpdatePreUpdateBackup { public Task<string> RunAsync(CancellationToken ct) => Task.FromResult("r"); }
    private sealed class NoHealth : IUpdateHealthCheck { public Task<bool> CheckAsync(UpdateRunContext c, CancellationToken ct) => Task.FromResult(true); }

    private static UpdateApplyPorts Ports(IUpdatePreflightFacts? facts) => new(new NoBackup(), new NoHealth(), [new Step("quiesce")], [], [], PreflightFacts: facts);

    [Fact]
    public void C06_the_rerun_is_directly_after_stage_and_before_quiesce_and_only_with_facts()
    {
        var with = Ports(new Facts()).Plan().Select(s => s.Name).ToList();
        Assert.Equal(["open-marker", "stage", "preflight-rerun", "quiesce"], with.Take(4));
        Assert.Equal(1, with.Count(n => n == "preflight-rerun"));
        Assert.DoesNotContain("preflight-rerun", Ports(null).Plan().Select(s => s.Name));
    }

    [Fact]
    public void C05_update_preflight_and_the_apply_call_the_one_runner_and_the_inline_composition_is_gone()
    {
        var program = File.ReadAllText(Path.Combine(RepositoryRoot(), "src", "backend", "Hasm.Admin", "Program.cs"));
        var preflight = program[program.IndexOf("case \"update-preflight\":", StringComparison.Ordinal)..];
        preflight = preflight[..preflight.IndexOf("case \"migrate-companies\":", StringComparison.Ordinal)];
        Assert.Contains("UpdatePreflightRunner.RunAsync(new LiveUpdatePreflightFacts(", preflight);
        Assert.DoesNotContain("UpdateAdminPrivilegeCheck.Evaluate", preflight);
        Assert.DoesNotContain("UpdateSpaceCheck.Evaluate", preflight);
        Assert.Contains("check 7 NOT run (no --install-dir)", preflight);                                  // the honest text when the space check did not run
        Assert.Contains("new LiveUpdatePreflightFacts(options, new CompanyRegistry(systemConnection))", program);   // the apply composition
    }

    [Fact]
    public void The_apply_accepts_the_space_acknowledgement_only_on_update_apply()
    {
        string[] apply = ["update-apply", "/p.hup", "--trust", "/t", "--state-dir", "/s", "--install-dir", "/i", "--platform", "win-x64", "--db-space-ack", "10 GiB free on db host"];
        Assert.True(UpdateApplyCommands.IsValid(apply));
        Assert.Equal("10 GiB free on db host", UpdateApplyCommands.DbSpaceAckOf(apply));
        Assert.False(UpdateApplyCommands.IsValid([.. apply, "--db-space-ack", "twice"]));
        Assert.False(UpdateApplyCommands.IsValid(["update-rollback", "--state-dir", "/s", "--install-dir", "/i", "--db-space-ack", "x"]));
        Assert.Null(UpdateApplyCommands.DbSpaceAckOf(["update-apply", "/p.hup", "--trust", "/t", "--state-dir", "/s", "--install-dir", "/i", "--platform", "win-x64"]));
    }

    private static string RepositoryRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "CLAUDE.md"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("repository root not found");
    }
}
