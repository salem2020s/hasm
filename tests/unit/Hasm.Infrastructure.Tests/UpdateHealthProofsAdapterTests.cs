using Hasm.Infrastructure.Updates;
using Xunit;

namespace Hasm.Infrastructure.Tests;

/// <summary>CLOUD-OPS-1 C09/C10: the real health proof adapters over seams, the ordered failure behaviour of the full check composed with them.</summary>
public sealed class UpdateHealthProofsAdapterTests
{
    private static readonly Guid A = Guid.Parse("11111111-1111-1111-1111-111111111111"), B = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly IReadOnlyList<UpdateDbTarget> Targets = [new("system", UpdateTargetKind.System, "hasm_system", null, null), new("a", UpdateTargetKind.Company, "hasm_a", A, "rt_a"), new("b", UpdateTargetKind.Company, "hasm_b", B, "rt_b")];
    private static UpdateRunContext Ctx() => new("0123456789abcdef0123456789abcdef", "/s", "/i", "", new UpdateTrust(1, []), null, "linux-x64", "1.0.0");

    private sealed class Runner(Func<IReadOnlyList<string>, int> rc) : IUpdateToolRunner
    {
        public readonly List<string> Calls = [];
        public Task<int> RunAsync(UpdateRunContext context, IReadOnlyList<string> arguments, CancellationToken ct) { Calls.Add(string.Join(' ', arguments)); return Task.FromResult(rc(arguments)); }
    }
    private sealed class Keys(IReadOnlyList<string>? ids) : IUpdateStoredKeyIds { public Task<IReadOnlyList<string>?> ReadAsync(IReadOnlyList<UpdateDbTarget> t, CancellationToken ct) => Task.FromResult(ids); }

    private static UpdateHealthProofsAdapter Adapter(Runner r, IReadOnlyList<string>? ids = null, Func<string, bool>? known = null) => new(r, new Keys(ids ?? []), known ?? (_ => true));

    [Fact]
    public async Task Audit_heads_verify_the_system_stream_and_both_streams_of_every_company_and_the_first_failure_stops()
    {
        var r = new Runner(_ => 0);
        Assert.True((await Adapter(r).AuditHeadsAsync(Ctx(), Targets, default)).Ok);
        Assert.Equal(["audit-verify system", $"audit-verify {A:D}", $"audit-verify business:{A:D}", $"audit-verify {B:D}", $"audit-verify business:{B:D}"], r.Calls);
        var stop = new Runner(a => a[1] == A.ToString("D") ? 6 : 0);
        var p = await Adapter(stop).AuditHeadsAsync(Ctx(), Targets, default);
        Assert.Equal("health_audit_failed", p.Code); Assert.Equal(["audit-verify system", $"audit-verify {A:D}"], stop.Calls);
    }

    [Theory]
    [InlineData(6, "health_audit_failed")]
    [InlineData(7, "health_audit_incomplete")]
    [InlineData(3, "health_audit_unavailable")]
    [InlineData(139, "health_audit_unavailable")]
    public async Task Only_exit_zero_passes_the_audit_proof(int rc, string code) => Assert.Equal(code, (await Adapter(new Runner(_ => rc)).AuditHeadsAsync(Ctx(), Targets, default)).Code);

    [Fact]
    public async Task A_tool_that_cannot_run_is_unavailable_never_a_pass()
    {
        var throwing = new ThrowingRunner();
        Assert.Equal("health_audit_unavailable", (await new UpdateHealthProofsAdapter(throwing, new Keys([]), _ => true).AuditHeadsAsync(Ctx(), Targets, default)).Code);
    }
    private sealed class ThrowingRunner : IUpdateToolRunner { public Task<int> RunAsync(UpdateRunContext c, IReadOnlyList<string> a, CancellationToken ct) => throw new UpdateApplyException("migration_failed"); }

    [Fact]
    public async Task Key_ids_pass_only_when_readable_and_every_stored_id_is_known()
    {
        var r = new Runner(_ => 0);
        Assert.True((await Adapter(r, ["ak-1", "ak-2"], id => id is "ak-1" or "ak-2").KeyIdsAsync(Targets, default)).Ok);
        Assert.Equal("health_key_unknown", (await Adapter(r, ["ak-1", "ak-9"], id => id == "ak-1").KeyIdsAsync(Targets, default)).Code);
        Assert.Equal("health_key_ids_unreadable", (await new UpdateHealthProofsAdapter(r, new Keys(null), _ => true).KeyIdsAsync(Targets, default)).Code);
    }

    [Fact]
    public async Task The_new_binary_health_mode_is_the_update_health_command_and_only_exit_zero_passes()
    {
        var ok = new Runner(_ => 0);
        Assert.True((await Adapter(ok).NewBinaryHealthAsync(Ctx(), default)).Ok); Assert.Equal(["update-health"], ok.Calls);
        Assert.Equal("health_new_binary_failed", (await Adapter(new Runner(_ => 1)).NewBinaryHealthAsync(Ctx(), default)).Code);
    }

    [Fact]
    public async Task The_catalog_privilege_proof_runs_the_new_tool_per_target_and_only_exit_zero_passes()
    {
        var r = new Runner(_ => 0);
        Assert.True((await Adapter(r).CatalogPrivilegesAsync(Ctx(), Targets, default)).Ok);
        Assert.Equal(["update-health --catalog system", $"update-health --catalog {A:D}", $"update-health --catalog {B:D}"], r.Calls);
        Assert.DoesNotContain("full_health_check", UpdateApplyReadiness.UnbuiltPrerequisites);                        // all five proofs have adapters now
        Assert.Contains("runtime_grants_after_migration", UpdateApplyReadiness.UnbuiltPrerequisites);                 // the grants of NEW tables stay owner-gated: such an update fails this proof, closed
        Assert.Equal("health_catalog_failed", (await Adapter(new Runner(_ => 1)).CatalogPrivilegesAsync(Ctx(), Targets, default)).Code);
        foreach (var rc in new[] { 2, 3, 139 }) Assert.Equal("health_catalog_unavailable", (await Adapter(new Runner(_ => rc)).CatalogPrivilegesAsync(Ctx(), Targets, default)).Code);
        var stop = new Runner(a => a[2] == "system" ? 1 : 0);
        Assert.Equal("health_catalog_failed", (await Adapter(stop).CatalogPrivilegesAsync(Ctx(), Targets, default)).Code); Assert.Single(stop.Calls);
        var noId = new Runner(_ => 0);
        Assert.Equal("health_catalog_unavailable", (await Adapter(noId).CatalogPrivilegesAsync(Ctx(), [new("x", UpdateTargetKind.Company, "hasm_x", null, null)], default)).Code); Assert.Empty(noId.Calls);
    }

    [Fact]
    public void The_real_ports_use_the_full_health_check_with_the_required_proofs_and_the_command_is_read_only()
    {
        var src = File.ReadAllText(Path.Combine(RepositoryRoot(), "src", "backend", "Hasm.Infrastructure", "Updates", "UpdateDatabasePorts.cs"));
        Assert.Contains("new UpdateFullHealthCheck(ops, healthProofs)", src);
        Assert.DoesNotContain("new UpdateDatabaseHealthCheck(ops)", src);                                           // the schema-gate-only check is no longer the production check
        Assert.Contains("update-health", UpdateOpenMarkerGuard.ReadOnly.Keys);
        Assert.Contains("update-health", Hasm.Infrastructure.Approvals.ApprovalRouting.AdminCommands.Keys);
    }

    private static string RepositoryRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "CLAUDE.md"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("repository root not found");
    }
}
