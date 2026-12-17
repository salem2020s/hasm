using System.Reflection;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Updates;
using Xunit;

namespace Hasm.Infrastructure.Tests;

/// <summary>CLOUD-OPS-1 C08: audit-verify on an owned trial copy (command guards and the proof adapter over a tool-runner seam).</summary>
public sealed class UpdateTrialAuditVerifyTests
{
    private const string Id = "0123456789abcdef0123456789abcdef";
    private static readonly Guid A = Guid.Parse("11111111-1111-1111-1111-111111111111"), B = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly UpdateDbTarget Sys = new("system", UpdateTargetKind.System, "hasm_system", null, null), CoA = new("a", UpdateTargetKind.Company, "hasm_a", A, "rt_a"), CoB = new("b", UpdateTargetKind.Company, "hasm_b", B, "rt_b");
    private static UpdateRunContext Ctx() => new(Id, "/s", "/i", "", new UpdateTrust(1, []), null, "linux-x64", "1.0.0");

    /// <summary>An ops double where ONLY ListTargetsAsync works: every other member throws (the audit proof may touch nothing else).</summary>
    public class OpsProxy : DispatchProxy
    {
        public IReadOnlyList<UpdateDbTarget> Targets = [Sys, CoA, CoB];
        protected override object? Invoke(MethodInfo? m, object?[]? args) =>
            m!.Name == nameof(IUpdateDatabaseOps.ListTargetsAsync) ? Task.FromResult(Targets) : throw new InvalidOperationException("forbidden: " + m.Name);
    }
    private static IUpdateDatabaseOps Ops(IReadOnlyList<UpdateDbTarget>? t = null) { var o = DispatchProxy.Create<IUpdateDatabaseOps, OpsProxy>(); if (t is not null) ((OpsProxy)(object)o).Targets = t; return o; }

    private sealed class Runner(Func<IReadOnlyList<string>, int> rc) : IUpdateToolRunner
    {
        public readonly List<string> Calls = [];
        public Task<int> RunAsync(UpdateRunContext c, IReadOnlyList<string> a, CancellationToken ct) { Calls.Add(string.Join(' ', a)); return Task.FromResult(rc(a)); }
    }

    private static string Trial(UpdateDbTarget t) => UpdateDbNaming.TrialName(Id, t.LiveName);

    [Fact]
    public void Parse_accepts_exactly_stream_trial_database_and_update_id_and_nothing_else()
    {
        var p = UpdateTrialAuditVerifyCommand.Parse(["audit-verify", "system", "--trial-database", Trial(Sys), "--update-id", Id]);
        Assert.NotNull(p); Assert.Equal(Trial(Sys), p!.Database); Assert.Equal("system", p.Stream.Key);
        Assert.Null(UpdateTrialAuditVerifyCommand.Parse(["audit-verify", "system", "--trial-database", Trial(Sys)]));
        Assert.Null(UpdateTrialAuditVerifyCommand.Parse(["audit-verify", "system", "--update-id", Id, "--trial-database", Trial(Sys)]));      // fixed order
        Assert.Null(UpdateTrialAuditVerifyCommand.Parse(["audit-verify", "nonsense", "--trial-database", Trial(Sys), "--update-id", Id]));
        Assert.Null(UpdateTrialAuditVerifyCommand.Parse(["audit-export", "system", "--trial-database", Trial(Sys), "--update-id", Id]));
    }

    [Fact]
    public async Task Refuses_a_live_a_foreign_a_missing_and_a_not_owned_database_before_verifying_anything()
    {
        var verified = false;
        Task<AuditVerdict> Verify(string n, AuditStream s) { verified = true; return Task.FromResult(AuditVerdict.Verified); }
        AuditStream.TryParse("system", out var stream);
        foreach (var name in new[] { "hasm_system", UpdateDbNaming.CopyName(Id, "hasm_system"), UpdateDbNaming.TrialName("ffffffffffffffffffffffffffffffff", "hasm_system") })
        {
            var (r, v) = await UpdateTrialAuditVerifyCommand.RunAsync(new(stream, name, Id), _ => Task.FromResult(true), (_, _) => Task.FromResult(true), Verify);
            Assert.Equal("trial_name_invalid", r); Assert.Null(v);
        }
        Assert.Equal("trial_database_missing", (await UpdateTrialAuditVerifyCommand.RunAsync(new(stream, Trial(Sys), Id), _ => Task.FromResult(false), (_, _) => Task.FromResult(true), Verify)).Refusal);
        Assert.Equal("trial_copy_not_owned", (await UpdateTrialAuditVerifyCommand.RunAsync(new(stream, Trial(Sys), Id), _ => Task.FromResult(true), (_, _) => Task.FromResult(false), Verify)).Refusal);
        Assert.False(verified);
        var ok = await UpdateTrialAuditVerifyCommand.RunAsync(new(stream, Trial(Sys), Id), _ => Task.FromResult(true), (_, _) => Task.FromResult(true), Verify);
        Assert.Null(ok.Refusal); Assert.Equal(AuditVerdict.Verified, ok.Verdict); Assert.True(verified);
    }

    [Fact]
    public async Task The_system_copy_verifies_the_system_and_every_company_access_stream_a_company_copy_its_business_stream_only()
    {
        var r = new Runner(_ => 0);
        Assert.Null(await new UpdateTrialProofsAdapter(Ops(), r).AuditVerifyAsync(Ctx(), Sys, Trial(Sys), default));
        Assert.Equal([$"audit-verify system --trial-database {Trial(Sys)} --update-id {Id}", $"audit-verify {A:D} --trial-database {Trial(Sys)} --update-id {Id}", $"audit-verify {B:D} --trial-database {Trial(Sys)} --update-id {Id}"], r.Calls);
        var r2 = new Runner(_ => 0);
        Assert.Null(await new UpdateTrialProofsAdapter(Ops(), r2).AuditVerifyAsync(Ctx(), CoA, Trial(CoA), default));
        Assert.Equal([$"audit-verify business:{A:D} --trial-database {Trial(CoA)} --update-id {Id}"], r2.Calls);
    }

    [Theory]
    [InlineData(6, "trial_audit_failed")]
    [InlineData(7, "trial_audit_incomplete")]
    [InlineData(1, "trial_audit_verify_unavailable")]
    [InlineData(139, "trial_audit_verify_unavailable")]
    public async Task Only_exit_zero_passes_and_the_first_failure_stops(int rc, string code)
    {
        var r = new Runner(_ => rc);
        Assert.Equal(code, await new UpdateTrialProofsAdapter(Ops(), r).AuditVerifyAsync(Ctx(), Sys, Trial(Sys), default));
        Assert.Single(r.Calls);
    }

    [Fact]
    public async Task Without_a_tool_runner_a_foreign_trial_name_or_an_unverifiable_company_the_proof_fails_closed_without_starting_a_process()
    {
        Assert.Equal("trial_audit_verify_unavailable", await new UpdateTrialProofsAdapter(Ops(), null).AuditVerifyAsync(Ctx(), Sys, Trial(Sys), default));
        var r = new Runner(_ => 0);
        Assert.Equal("trial_audit_verify_unavailable", await new UpdateTrialProofsAdapter(Ops(), r).AuditVerifyAsync(Ctx(), Sys, "hasm_system", default));
        Assert.Equal("trial_audit_verify_unavailable", await new UpdateTrialProofsAdapter(Ops([Sys, new("x", UpdateTargetKind.Company, "hasm_x", null, null)]), r).AuditVerifyAsync(Ctx(), Sys, Trial(Sys), default));
        Assert.Equal("trial_audit_verify_unavailable", await new UpdateTrialProofsAdapter(Ops(), r).AuditVerifyAsync(Ctx(), new("x", UpdateTargetKind.Company, "hasm_x", null, null), UpdateDbNaming.TrialName(Id, "hasm_x"), default));
        Assert.Empty(r.Calls);
    }

    [Fact]
    public void The_admin_program_dispatches_the_trial_audit_verify_behind_the_activation_gate_and_through_an_admin_connection()
    {
        var program = File.ReadAllText(Path.Combine(RepositoryRoot(), "src", "backend", "Hasm.Admin", "Program.cs"));
        Assert.Contains("(command == \"migrate-database\" || trialAuditVerify is not null) && !updateGate.Wire", program);        // inert with the switch off
        Assert.Contains("requireAdmin: trialAuditVerify is not null ||", program);
        Assert.Contains("new UpdateTrialProofsAdapter(ops, new UpdateToolRunner())", program);
    }

    [Fact]
    public void C20_every_refusal_and_proof_code_of_the_trial_and_catalog_paths_is_a_fixed_token_without_names_paths_or_secrets()
    {
        var codes = new[] { UpdateTrialDatabaseCommand.InvalidCode, UpdateTrialDatabaseCommand.NotFoundCode, UpdateTrialDatabaseCommand.NotOwnedCode, UpdateTrialProofsAdapter.AuditUnavailableCode, UpdateTrialProofsAdapter.AuditFailedCode, UpdateTrialProofsAdapter.AuditIncompleteCode,
            UpdateHealthProofsAdapter.CatalogFailed, UpdateHealthProofsAdapter.CatalogUnavailable };
        Assert.All(codes, c => Assert.Matches("^[a-z_]{8,40}$", c));
        var program = File.ReadAllText(Path.Combine(RepositoryRoot(), "src", "backend", "Hasm.Admin", "Program.cs"));
        Assert.Contains("Refused: {trialRefusal}. The live databases were not touched.", program);                       // the code only; the database name is never printed
        Assert.DoesNotContain("trialAuditVerify.Database}", program);
    }

    private static string RepositoryRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "CLAUDE.md"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("repository root not found");
    }
}
