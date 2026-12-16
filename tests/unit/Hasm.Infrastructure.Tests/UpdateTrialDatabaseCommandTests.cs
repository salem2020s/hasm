using Hasm.Infrastructure.Updates;
using Xunit;

namespace Hasm.Infrastructure.Tests;

/// <summary>CLOUD-OPS-1 C07/C08: the restricted database-explicit trial migration mode and its adapters (refusal BEFORE the target is touched).</summary>
public sealed class UpdateTrialDatabaseCommandTests
{
    private const string Id = "0123456789abcdef0123456789abcdef";
    private static string Trial(string live = "hasm_company_a") => UpdateDbNaming.TrialName(Id, live);

    [Fact]
    public void Parse_needs_exactly_the_three_options_once_each()
    {
        var t = Trial();
        var p = UpdateTrialDatabaseCommand.Parse(["migrate-database", "--database", t, "--kind", "company", "--update-id", Id])!;
        Assert.Equal((t, UpdateTargetKind.Company, Id), (p.Database, p.Kind, p.UpdateId));
        Assert.Equal(UpdateTargetKind.System, UpdateTrialDatabaseCommand.Parse(["migrate-database", "--update-id", Id, "--kind", "system", "--database", t])!.Kind);
        Assert.Null(UpdateTrialDatabaseCommand.Parse(["migrate-database", "--database", t, "--database", t, "--update-id", Id]));
        Assert.Null(UpdateTrialDatabaseCommand.Parse(["migrate-database", "--database", t, "--kind", "other", "--update-id", Id]));
        Assert.Null(UpdateTrialDatabaseCommand.Parse(["migrate-database", "--database", t, "--kind", "company"]));
        Assert.Null(UpdateTrialDatabaseCommand.Parse(["migrate-database", "--database", t, "--kind", "company", "--update-id", Id, "--force", "x"]));
    }

    [Theory]
    [InlineData("hasm_system")]                                                    // a live database
    [InlineData("hasm_company_a")]
    [InlineData("postgres")]
    [InlineData("template1")]
    [InlineData("")]
    public async Task A_name_that_is_not_the_trial_shape_is_refused_before_anything_is_read(string name)
    {
        var touched = 0;
        var code = await UpdateTrialDatabaseCommand.RunAsync(new(name, UpdateTargetKind.Company, Id), _ => { touched++; return Task.FromResult(true); }, (_, _) => { touched++; return Task.FromResult(true); }, (_, _) => { touched++; return Task.CompletedTask; });
        Assert.Equal("trial_name_invalid", code); Assert.Equal(0, touched);
    }

    [Fact]
    public async Task The_pre_update_copy_and_retained_names_and_another_updates_trial_name_are_refused()
    {
        var other = "fedcba9876543210fedcba9876543210";
        foreach (var name in new[] { UpdateDbNaming.CopyName(Id, "hasm_company_a"), UpdateDbNaming.RetainedName(Id, "hasm_company_a"), UpdateDbNaming.TrialName(other, "hasm_company_a"), Trial() + "x", Trial().ToUpperInvariant() })
        {
            var migrated = false;
            Assert.Equal("trial_name_invalid", await UpdateTrialDatabaseCommand.RunAsync(new(name, UpdateTargetKind.Company, Id), _ => Task.FromResult(true), (_, _) => Task.FromResult(true), (_, _) => { migrated = true; return Task.CompletedTask; }));
            Assert.False(migrated);
        }
    }

    [Fact]
    public async Task A_missing_or_foreign_same_name_database_is_refused_and_never_migrated()
    {
        var migrated = false;
        Task Mig(string n, UpdateTargetKind k) { migrated = true; return Task.CompletedTask; }
        Assert.Equal("trial_database_missing", await UpdateTrialDatabaseCommand.RunAsync(new(Trial(), UpdateTargetKind.Company, Id), _ => Task.FromResult(false), (_, _) => Task.FromResult(true), Mig));
        Assert.Equal("trial_copy_not_owned", await UpdateTrialDatabaseCommand.RunAsync(new(Trial(), UpdateTargetKind.Company, Id), _ => Task.FromResult(true), (_, _) => Task.FromResult(false), Mig));    // a foreign database that merely carries the name
        Assert.False(migrated);
    }

    [Fact]
    public async Task An_owned_trial_copy_is_migrated_exactly_once_with_its_kind_and_a_failure_is_a_stable_code()
    {
        var calls = new List<(string, UpdateTargetKind)>();
        Assert.Null(await UpdateTrialDatabaseCommand.RunAsync(new(Trial(), UpdateTargetKind.System, Id), _ => Task.FromResult(true), (n, id) => Task.FromResult(id == Id), (n, k) => { calls.Add((n, k)); return Task.CompletedTask; }));
        Assert.Equal([(Trial(), UpdateTargetKind.System)], calls);
        Assert.Equal("migration_failed", await UpdateTrialDatabaseCommand.RunAsync(new(Trial(), UpdateTargetKind.Company, Id), _ => Task.FromResult(true), (_, _) => Task.FromResult(true), (_, _) => throw new InvalidOperationException("secret detail")));
    }

    [Fact]
    public async Task The_tool_adapter_refuses_a_non_trial_name_before_starting_any_process()
    {
        var started = false;
        var ctx = new UpdateRunContext(Id, "/state", "/inst", "", new UpdateTrust(1, []), null, "linux-x64", "1.0.0");
        var m = new UpdateTrialToolMigrator(_ => { started = true; return "/nonexistent"; });
        var live = new UpdateDbTarget("tag", UpdateTargetKind.Company, "hasm_company_a", Guid.NewGuid(), "rt");
        foreach (var name in new[] { "hasm_company_a", UpdateDbNaming.CopyName(Id, "hasm_company_a"), UpdateDbNaming.TrialName(Id, "hasm_other") })
            Assert.Equal("trial_name_invalid", (await Assert.ThrowsAsync<UpdateApplyException>(() => m.MigrateTrialAsync(ctx, live, name, default))).Code);
        Assert.False(started);
        Assert.Equal(["migrate-database", "--database", Trial(), "--kind", "company", "--update-id", Id], UpdateTrialToolMigrator.ArgumentsFor(ctx, live, Trial()));
    }

    [Fact]
    public async Task The_audit_proof_fails_closed_until_its_adapter_exists_and_the_plan_places_the_trial_after_quiesce()
    {
        var proofs = new UpdateTrialProofsAdapter(null!);
        Assert.Equal("trial_audit_verify_unavailable", await proofs.AuditVerifyAsync(null!, null!, "x", default));
        var names = new UpdateApplyPorts(new Bk(), new Hl(), [new S("quiesce")], [], [], Trial: [new S("trial-migration")]).Plan().Select(s => s.Name).ToList();
        Assert.True(names.IndexOf("quiesce") < names.IndexOf("trial-migration") && names.IndexOf("trial-migration") < names.IndexOf("pre-update-backup"));
        Assert.Contains("migrate-database", UpdateOpenMarkerGuard.UpdateOwn.Keys);                                           // runs inside the open window by design
        Assert.Contains("migrate-database", Hasm.Infrastructure.Approvals.ApprovalRouting.AdminCommands.Keys);
    }

    private sealed class S(string n) : IUpdateStep
    {
        public string Name => n; public bool IsPointOfNoReturn => false; public string Intent(UpdateRunContext c) => "";
        public Task ExecuteAsync(UpdateRunContext c, CancellationToken ct) => Task.CompletedTask;
        public Task CompensateAsync(UpdateRunContext c, string i, CancellationToken ct) => Task.CompletedTask;
    }
    private sealed class Bk : IUpdatePreUpdateBackup { public Task<string> RunAsync(CancellationToken ct) => Task.FromResult("r"); }
    private sealed class Hl : IUpdateHealthCheck { public Task<bool> CheckAsync(UpdateRunContext c, CancellationToken ct) => Task.FromResult(true); }
}
