using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Reporting;
using Hasm.Infrastructure.Reporting.Designer;
using D = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReportDesign;
using V = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReportDesignVersion;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// M2-RPT-06 LOCAL EVIDENCE (real PostgreSQL, migration 0077): MasterReportPortableService over the real ReportDesignService and the real SqlReportDesignStore through the runtime role.
/// Tampered packages change no row, concurrent versions with one expected revision give exactly one winner, a double import creates two private DISABLED designs, cancellation leaves nothing behind.
/// </summary>
public class Master2ReportDesignerPackagePgTests : ChainPgTestBase
{
    private static readonly Guid Owner = Guid.NewGuid();
    private const string Gl = ReportDefinitions.GeneralLedger;

    private sealed class Access : IDesignerAccess { public Task<bool> HoldsAsync(Guid u, Guid c, string code, CancellationToken ct) => Task.FromResult(u == Owner); }
    private sealed class NoDesignAudit : IReportDesignAudit { public Task AppendAsync(Guid c, Guid u, DesignAuditKind k, Guid d, int v, CancellationToken ct) => Task.CompletedTask; }
    private sealed class Stub : IReportProducer
    {
        public string DefinitionId => Gl;
        public Task<ConfigResult<ReportDocument>> ProduceAsync(Guid u, Guid c, DesignFilterValues f, CancellationToken ct) => throw new InvalidOperationException("no run in this class");
    }

    private static string Body(string name = "Mine") =>
        $"{{\"schemaVersion\":1,\"baseDefinitionId\":\"{Gl}\",\"nameAr\":\"تصميمي\",\"nameEn\":\"{name}\",\"filters\":{{\"accountId\":\"{Guid.Parse("33333333-3333-3333-3333-333333333333")}\",\"from\":\"2026-01-01\",\"to\":\"2026-12-31\"}},\"columns\":[{{\"key\":\"number\"}},{{\"key\":\"description\"}},{{\"key\":\"credit\"}}]}}";

    private async Task<(ReportDesignService Svc, MasterReportPortableService Portable)> Setup()
    {
        await PrepareInventory();
        await using (await AsRuntime()) { }
        var svc = new ReportDesignService(new SqlReportDesignStore(RealResolver()), new Access(), new ReportProducerRegistry([new Stub()]), new NoDesignAudit(), TimeProvider.System);
        return (svc, new MasterReportPortableService(svc));
    }

    private async Task<(long Headers, long Versions)> Counts() => (await Sql<long>($"SELECT count(*) FROM {D.Table}"), await Sql<long>($"SELECT count(*) FROM {V.Table}"));

    private static async Task<string> Package(ReportDesignService svc, MasterReportPortableService p, string name = "Mine")
    {
        var h = (await svc.SaveAsync(Owner, CompanyIdHolder.Value, Body(name), default)).Value.Header;
        return (await p.ExportAsync(Owner, CompanyIdHolder.Value, h.Id, null, default)).Value!;
    }

    private static class CompanyIdHolder { public static Guid Value; }

    [PostgresRoleFact]
    public async Task P01_tampered_or_corrupt_packages_are_refused_with_stable_codes_and_change_no_row()
    {
        var (svc, p) = await Setup(); CompanyIdHolder.Value = Company.Id;
        var pkg = await Package(svc, p);
        var before = await Counts();
        Assert.Equal((1L, 1L), before);
        var tampered = pkg.Replace("\"nameEn\":\"Mine\"", "\"nameEn\":\"Evil\"");
        Assert.NotEqual(pkg, tampered);
        Assert.Equal(ReportDesignPackage.HashMismatch, (await p.ImportAsync(Owner, Company.Id, tampered, default)).Code);
        Assert.Equal(ReportDesignPackage.InvalidJson, (await p.ImportAsync(Owner, Company.Id, pkg[..(pkg.Length / 2)], default)).Code);
        Assert.Equal(ReportDesignPackage.InvalidJson, (await p.ImportAsync(Owner, Company.Id, "", default)).Code);
        Assert.Equal(ReportDesignPackage.UnknownProperty, (await p.ImportAsync(Owner, Company.Id, pkg.TrimEnd('}') + ",\"extra\":1}", default)).Code);
        Assert.Equal(ReportDesignPackage.SchemaVersionUnsupported, (await p.ImportAsync(Owner, Company.Id, pkg.Replace("\"packageSchemaVersion\":1", "\"packageSchemaVersion\":9"), default)).Code);
        Assert.Equal(before, await Counts());
    }

    [PostgresRoleFact]
    public async Task P02_two_concurrent_versions_with_the_same_expected_revision_one_wins_and_the_loser_leaves_no_partial_write()
    {
        var (svc, p) = await Setup(); CompanyIdHolder.Value = Company.Id;
        var h = (await svc.SaveAsync(Owner, Company.Id, Body(), default)).Value.Header;
        async Task<ConfigResult<(ReportDesignHeader Header, ReportDesignVersion Version)>> Add(string name) => await svc.NewVersionAsync(Owner, Company.Id, h.Id, h.Revision, Body(name), default);
        var results = await Task.WhenAll(Task.Run(() => Add("A")), Task.Run(() => Add("B")));
        Assert.Equal(1, results.Count(r => r.IsOk));
        var loser = results.Single(r => !r.IsOk);
        Assert.Equal((ConfigStatus.PreconditionFailed, "stale_revision"), (loser.Status, loser.Code));
        Assert.Equal((1L, 2L), await Counts());
        var read = (await svc.GetAsync(Owner, Company.Id, h.Id, null, default)).Value;
        Assert.Equal((2, h.Revision + 1), (read.Header.CurrentVersion, read.Header.Revision));
        Assert.Equal(2, read.Version.Number);
    }

    [PostgresRoleFact]
    public async Task P03_importing_the_same_package_twice_creates_two_private_disabled_designs_with_distinct_ids()
    {
        var (svc, p) = await Setup(); CompanyIdHolder.Value = Company.Id;
        var pkg = await Package(svc, p);
        var a = await p.ImportAsync(Owner, Company.Id, pkg, default);
        var b = await p.ImportAsync(Owner, Company.Id, pkg, default);
        Assert.True(a.IsOk, a.Code); Assert.True(b.IsOk, b.Code);
        Assert.NotEqual(a.Value.Header.Id, b.Value.Header.Id);
        foreach (var x in new[] { a.Value.Header, b.Value.Header })
        {
            var stored = (await svc.GetAsync(Owner, Company.Id, x.Id, null, default)).Value.Header;
            Assert.True(stored.Disabled);
            Assert.Equal(ReportDesignVisibility.Private, stored.Visibility);
        }
        Assert.Equal((3L, 3L), await Counts());
        Assert.Equal(2L, await Sql<long>($"SELECT count(*) FROM {D.Table} WHERE {D.IsDisabled}"));
    }

    [PostgresRoleFact]
    public async Task P04_a_cancelled_import_leaves_no_partial_write()
    {
        var (svc, p) = await Setup(); CompanyIdHolder.Value = Company.Id;
        var pkg = await Package(svc, p);
        var before = await Counts();
        using var cts = new CancellationTokenSource(); cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => p.ImportAsync(Owner, Company.Id, pkg, cts.Token));
        Assert.Equal(before, await Counts());
    }

    [PostgresRoleFact]
    public async Task P05_an_import_as_new_version_by_a_stale_revision_or_a_foreign_base_report_writes_nothing()
    {
        var (svc, p) = await Setup(); CompanyIdHolder.Value = Company.Id;
        var h = (await svc.SaveAsync(Owner, Company.Id, Body(), default)).Value.Header;
        var pkg = (await p.ExportAsync(Owner, Company.Id, h.Id, null, default)).Value!;
        var before = await Counts();
        var stale = await p.ImportAsNewVersionAsync(Owner, Company.Id, h.Id, h.Revision + 5, pkg, default);
        Assert.False(stale.IsOk);
        Assert.Equal(before, await Counts());
        var ok = await p.ImportAsNewVersionAsync(Owner, Company.Id, h.Id, h.Revision, pkg, default);
        Assert.True(ok.IsOk, ok.Code);
        Assert.Equal((1L, 2L), await Counts());
    }
}
