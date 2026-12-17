using Hasm.Infrastructure.Updates;
using Xunit;

namespace Hasm.Infrastructure.Tests;

public sealed class UpdateFullHealthCheckTests : IDisposable
{
    private readonly string state = Path.Combine(Path.GetTempPath(), "hasm-hc-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { try { Directory.Delete(state, true); } catch (IOException) { } }

    private static readonly UpdateDbTarget Sys = new("system", UpdateTargetKind.System, "sysdb", null, "rt_sys");
    private static readonly UpdateDbTarget Co = new("c1", UpdateTargetKind.Company, "codb", Guid.NewGuid(), "rt_c1");

    private static UpdateManifest Manifest() => new(1, "hasm", "1.2.0", "b1", DateTimeOffset.UnixEpoch, "uk-x", new("1.0.0", "1.1.9"), ["win-x64"],
        new(2, 2, [new("system", "s1", "a1"), new("system", "s2", "a2"), new("company", "c1", "b1"), new("company", "c2", "b2")]), [16],
        new(3, new("1.0.0", "1.2.0")), new(2, []), []);

    private sealed class Ops : IUpdateDatabaseOps
    {
        public IReadOnlyList<string>? SystemNames = ["s1", "s2"], CompanyNames = ["c1", "c2"];
        public Task<IReadOnlyList<UpdateDbTarget>> ListTargetsAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<UpdateDbTarget>>([Sys, Co]);
        public Task<IReadOnlyList<string>?> ReadMigrationNamesAsync(UpdateDbTarget t, CancellationToken ct) => Task.FromResult(t.Kind == UpdateTargetKind.System ? SystemNames : CompanyNames);
        public Task<IReadOnlyList<RoleFacts>> ReadRolesAsync(IReadOnlyList<UpdateDbTarget> t, CancellationToken ct) => throw new NotSupportedException();
        public Task SetRoleLoginAsync(string role, bool canLogin, int l, CancellationToken ct) => throw new NotSupportedException();
        public Task TerminateRoleSessionsAsync(IReadOnlyList<string> r, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountRoleSessionsAsync(IReadOnlyList<string> r, CancellationToken ct) => throw new NotSupportedException();
        public Task AcquireExclusiveLockAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task ReleaseExclusiveLockAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> DatabaseExistsAsync(string d, CancellationToken ct) => throw new NotSupportedException();
        public Task CreateCopyAsync(UpdateDbTarget l, string c, CancellationToken ct) => throw new NotSupportedException();
        public Task MarkOwnedByUpdateAsync(string d, string u, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> IsOwnedByUpdateAsync(string d, string u, CancellationToken ct) => throw new NotSupportedException();
        public Task ApplyDatabasePropertiesAsync(string l, string c, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<string>> ReadGrantFactsAsync(string d, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> IsConnectionAllowedAsync(string d, CancellationToken ct) => throw new NotSupportedException();
        public Task SetAllowConnectionsAsync(string d, bool a, CancellationToken ct) => throw new NotSupportedException();
        public Task TerminateDatabaseSessionsAsync(string d, CancellationToken ct) => throw new NotSupportedException();
        public Task RenameDatabaseAsync(string f, string t, CancellationToken ct) => throw new NotSupportedException();
        public Task DropDatabaseAsync(string d, CancellationToken ct) => throw new NotSupportedException();
        public Task RevokeRuntimePrivilegesAsync(string d, IReadOnlyList<string> r, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class Proofs : IUpdateHealthProofs
    {
        public UpdateHealthProof? Catalog = UpdateHealthProof.Pass, Audit = UpdateHealthProof.Pass, Keys = UpdateHealthProof.Pass, Binary = UpdateHealthProof.Pass;
        public bool ThrowOnAudit;
        public readonly List<string> Calls = [];
        public Task<UpdateHealthProof> CatalogPrivilegesAsync(UpdateRunContext c, IReadOnlyList<UpdateDbTarget> t, CancellationToken ct) { Calls.Add("catalog"); return Task.FromResult(Catalog!); }
        public Task<UpdateHealthProof> AuditHeadsAsync(UpdateRunContext c, IReadOnlyList<UpdateDbTarget> t, CancellationToken ct) { Calls.Add("audit"); if (ThrowOnAudit) throw new InvalidOperationException("db"); return Task.FromResult(Audit!); }
        public Task<UpdateHealthProof> KeyIdsAsync(IReadOnlyList<UpdateDbTarget> t, CancellationToken ct) { Calls.Add("keys"); return Task.FromResult(Keys!); }
        public Task<UpdateHealthProof> NewBinaryHealthAsync(UpdateRunContext c, CancellationToken ct) { Calls.Add("binary"); return Task.FromResult(Binary!); }
    }

    private UpdateRunContext Ctx(bool staged = true)
    {
        var c = new UpdateRunContext("0123456789abcdef0123456789abcdef", state, "/inst", "", new UpdateTrust(1, []), null, "win-x64", "1.0.0");
        if (staged) c.Staging = new UpdateStagingResult(Manifest(), "uk-x", Path.Combine(state, "staging"), []);
        return c;
    }

    [Fact]
    public async Task All_proofs_run_in_order_after_the_schema_gate_and_pass()
    {
        var p = new Proofs(); var hc = new UpdateFullHealthCheck(new Ops(), p);
        Assert.True(await hc.CheckAsync(Ctx(), default));
        Assert.Equal(["catalog", "audit", "keys", "binary"], p.Calls);
        Assert.Null(hc.FailureCode);
    }

    [Fact]
    public async Task A_schema_gate_failure_stops_before_any_proof()
    {
        var p = new Proofs(); var hc = new UpdateFullHealthCheck(new Ops { CompanyNames = ["c1"] }, p);
        Assert.False(await hc.CheckAsync(Ctx(), default));
        Assert.Equal(UpdateFullHealthCheck.SchemaGateCode, hc.FailureCode);
        Assert.Empty(p.Calls);
    }

    [Theory]
    [InlineData("catalog", "catalog_privilege_mismatch", "catalog")]
    [InlineData("audit", "audit_head_mismatch", "catalog,audit")]
    [InlineData("keys", "key_id_unknown", "catalog,audit,keys")]
    [InlineData("binary", "new_binary_unhealthy", "catalog,audit,keys,binary")]
    public async Task The_first_failing_proof_stops_the_check_and_names_its_code(string which, string code, string expectedCalls)
    {
        var p = new Proofs(); var bad = new UpdateHealthProof(code);
        switch (which) { case "catalog": p.Catalog = bad; break; case "audit": p.Audit = bad; break; case "keys": p.Keys = bad; break; default: p.Binary = bad; break; }
        var hc = new UpdateFullHealthCheck(new Ops(), p);
        Assert.False(await hc.CheckAsync(Ctx(), default));
        Assert.Equal(code, hc.FailureCode);
        Assert.Equal(expectedCalls.Split(','), p.Calls);
    }

    [Fact]
    public async Task A_reader_exception_a_null_proof_or_a_blank_code_fail_closed()
    {
        var p = new Proofs { ThrowOnAudit = true }; var hc = new UpdateFullHealthCheck(new Ops(), p);
        Assert.False(await hc.CheckAsync(Ctx(), default));
        Assert.Equal(UpdateFullHealthCheck.UnavailableCode, hc.FailureCode);
        var p2 = new Proofs { Keys = null }; var hc2 = new UpdateFullHealthCheck(new Ops(), p2);
        Assert.False(await hc2.CheckAsync(Ctx(), default));
        Assert.Equal(UpdateFullHealthCheck.ProofMissingCode, hc2.FailureCode);
        var p3 = new Proofs { Binary = new UpdateHealthProof(" ") }; var hc3 = new UpdateFullHealthCheck(new Ops(), p3);
        Assert.False(await hc3.CheckAsync(Ctx(), default));
        Assert.Equal(UpdateFullHealthCheck.ProofMissingCode, hc3.FailureCode);
    }

    [Fact]
    public async Task A_missing_staged_manifest_is_refused_as_before()
    {
        var hc = new UpdateFullHealthCheck(new Ops(), new Proofs());
        await Assert.ThrowsAsync<UpdateApplyException>(() => hc.CheckAsync(Ctx(staged: false), default));
    }

    [Fact]
    public async Task The_failure_code_is_journaled_by_the_health_step_and_the_update_rolls_back()
    {
        var p = new Proofs { Audit = new UpdateHealthProof("audit_head_mismatch") }; var hc = new UpdateFullHealthCheck(new Ops(), p);
        var engine = new UpdateApplyEngine(new UpdateApplyJournal(state), [UpdateFileSteps.HealthCheck(hc)]);
        Assert.Equal(UpdateRunResult.RolledBack, await engine.RunAsync(Ctx()));
        Assert.Equal("audit_head_mismatch", new UpdateApplyJournal(state).Observe().FailureCode);
    }

    [Fact]
    public async Task A_plain_health_check_keeps_the_generic_code()
    {
        var engine = new UpdateApplyEngine(new UpdateApplyJournal(state), [UpdateFileSteps.HealthCheck(new Plain())]);
        Assert.Equal(UpdateRunResult.RolledBack, await engine.RunAsync(Ctx()));
        Assert.Equal("health_check_failed", new UpdateApplyJournal(state).Observe().FailureCode);
    }

    private sealed class Plain : IUpdateHealthCheck { public Task<bool> CheckAsync(UpdateRunContext c, CancellationToken ct) => Task.FromResult(false); }
}
