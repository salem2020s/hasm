using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.DataMigration;
using Hasm.Infrastructure.DataMigration.Analysis;
using Hasm.Infrastructure.DataMigration.Reader;
using Hasm.Infrastructure.Imports;
using Xunit;

namespace Hasm.Infrastructure.Tests;

/// <summary>LW-M19 M-A: the analysis runner is fail closed in order (gate, context), touches no source before the gate, never authorizes an apply and withholds the plan hash when anything is missing.</summary>
public class MigrationAnalysisRunnerTests
{
    private sealed class Cfg : IControlConfigurationSource
    {
        public int Calls;
        public Task<ControlConfigurationSnapshot> ReadAsync(Guid companyId, CancellationToken ct = default) { Calls++; return Task.FromResult(ControlConfigurationSnapshot.Empty); }
    }
    private sealed class Refs : IReferenceDataSource
    {
        public int Calls;
        public Task<MigrationReferenceData> ReadAsync(Guid companyId, CancellationToken ct = default) { Calls++; return Task.FromResult(new MigrationReferenceData([], [], [], [], [], new Dictionary<string, string?>())); }
    }
    private sealed class Ctx(MigrationContext? value) : IMigrationContextProvider
    {
        public int Calls;
        public Task<MigrationContext?> GetAsync(Guid companyId, DateOnly cutover, CancellationToken ct = default) { Calls++; return Task.FromResult(value); }
    }

    private static readonly DateOnly Cutover = new(2026, 1, 1);
    private static MigrationContext Context() => new("JOD", new Dictionary<string, int> { ["JOD"] = 3 }, Cutover, false);
    private static readonly AnalysisFiles NoFiles = new(null, null, null, null);

    [Fact]
    public async Task The_gate_is_off_by_default_and_no_source_is_touched()
    {
        var cfg = new Cfg(); var refs = new Refs(); var ctx = new Ctx(Context());
        var r = await new MigrationAnalysisRunner(cfg, refs, ctx, new ImportOptions()).RunAsync(Guid.NewGuid(), Cutover, null, NoFiles);
        Assert.Equal((ConfigStatus.Conflict, MigrationAnalysisRunner.NotEnabled), (r.Status, r.Code));
        Assert.Equal((0, 0, 0), (cfg.Calls, refs.Calls, ctx.Calls));
    }

    [Fact]
    public async Task A_missing_company_context_is_refused_before_any_snapshot_is_read()
    {
        var cfg = new Cfg(); var refs = new Refs();
        var r = await new MigrationAnalysisRunner(cfg, refs, new Ctx(null), new ImportOptions(), enabled: true).RunAsync(Guid.NewGuid(), Cutover, null, NoFiles);
        Assert.Equal((ConfigStatus.Conflict, MigrationAnalysisRunner.ContextUnavailable), (r.Status, r.Code));
        Assert.Equal((0, 0), (cfg.Calls, refs.Calls));
    }

    [Fact]
    public async Task An_enabled_run_without_files_never_passes_never_authorizes_apply_and_withholds_the_hash()
    {
        var cfg = new Cfg(); var refs = new Refs();
        var r = await new MigrationAnalysisRunner(cfg, refs, new Ctx(Context()), new ImportOptions(), enabled: true).RunAsync(Guid.NewGuid(), Cutover, null, NoFiles);
        Assert.True(r.IsOk);
        Assert.False(r.Value!.Passed);
        Assert.False(r.Value.ApplyAuthorized);
        Assert.Null(r.Value.PlanHash); Assert.Null(r.Value.EvidenceDigest);
        Assert.Equal((1, 1), (cfg.Calls, refs.Calls));
    }

    [Fact]
    public async Task A_garbage_file_is_reported_as_a_refused_file_and_the_result_cannot_pass()
    {
        var bad = new AnalysisFile("opening_trial_balance.csv", [0xFF, 0xFE, 0x00, 0x01]);
        var r = await new MigrationAnalysisRunner(new Cfg(), new Refs(), new Ctx(Context()), new ImportOptions(), enabled: true).RunAsync(Guid.NewGuid(), Cutover, null, new AnalysisFiles(bad, null, null, null));
        Assert.True(r.IsOk);
        Assert.False(r.Value!.Passed);
        Assert.NotEmpty(r.Value.Issues);
        Assert.Null(r.Value.PlanHash);
    }
}
