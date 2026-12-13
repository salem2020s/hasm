using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Companies;
using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 4.6 S3b/S4 (review finding L4): the `business:&lt;company&gt;` stream read through the SAME least-privilege path the Admin commands use for a business stream (the company runtime role, as
/// `VerifierConnectionAsync` builds it), not the administrator connection. The export equals the stored rows, verifies offline against the checkpoints, carries only that company's stream, and neither the
/// export nor the retention report changes the stream. Uses REAL distinct PostgreSQL roles (role-capable disposable cluster only).
/// </summary>
public class AuditExportRuntimeRoleTests : ChartTestBase
{
    protected override bool RolesRequired => true;

    private async Task<string> RuntimeConnection()
    {
        await new CompanyRuntimeProvisioner(Configured(useRoleAdmin: true), Registry).GrantAsync(Company.Id);
        var credential = (await new FileCompanyCredentialStore(CredentialDirectory).GetAsync(Company.Id))!;
        Assert.Equal(CompanyRuntimeRole.NameFor(Company.PhysicalDatabaseName), credential.Username);
        return new NpgsqlConnectionStringBuilder(Configured().BuildCompanyRuntimeConnectionString(Company.PhysicalDatabaseName, credential.Username, credential.Password)) { Pooling = false }.ConnectionString;
    }

    private static string PrivateDir()
    {
        var d = Path.Combine(Path.GetTempPath(), "hasm-lw46-it-" + Guid.NewGuid().ToString("N"));
        if (OperatingSystem.IsWindows()) Directory.CreateDirectory(d);
        else Directory.CreateDirectory(d, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return d;
    }

    [PostgresRoleFact]
    public async Task A_business_stream_export_through_the_company_runtime_role_equals_the_stored_rows_and_verifies()
    {
        await PrepareChart();
        _ = Ok(await Chart().CreateAsync(Admin.Id, Company.Id, Root("1", "asset", "الأصول", "Assets")));
        _ = Ok(await Chart().CreateAsync(Admin.Id, Company.Id, Root("5", "expense", null, "Expenses")));
        var stream = AuditStream.ForBusiness(Company.Id);
        var rowsBefore = await Count(Company, Audit_.Table);
        Assert.True(rowsBefore >= 2);

        var runtime = new PostgresAuditRecordSource(await RuntimeConnection());
        var viaRuntime = await runtime.ReadRangeAsync(stream, null, null, CancellationToken.None);
        var viaAdmin = await new PostgresAuditRecordSource(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName)).ReadRangeAsync(stream, null, null, CancellationToken.None);
        Assert.Equal(rowsBefore, viaRuntime.Count);
        Assert.Equal(viaAdmin.Select(r => Convert.ToHexString(r.Hash)), viaRuntime.Select(r => Convert.ToHexString(r.Hash)));
        Assert.All(viaRuntime, r => { Assert.Equal(stream.Key, r.StreamKey); Assert.Equal(Company.Id, r.CompanyId); });

        var dir = PrivateDir();
        try
        {
            var file = Path.Combine(dir, "business.hae");
            var (o, e) = (new StringWriter(), new StringWriter());
            Assert.Equal(0, await AuditExportCommands.RunExportAsync(new AuditExportArgs(stream, file, null, null), runtime, TimeProvider.System, o, e));
            Assert.Equal(0, await AuditExportCommands.RunVerifyAsync(new AuditVerifyArgs(file, null), AuditKeys, AuditCheckpoints, o, e));
            Assert.Contains("Verdict: VERIFIED", o.ToString());
            var text = await File.ReadAllTextAsync(file);
            Assert.Contains($"\"stream\":\"{stream.Key}\"", text.Split('\n')[0]);   // the manifest names the business stream of this company
        }
        finally { Directory.Delete(dir, true); }

        Assert.Equal(rowsBefore, await Count(Company, Audit_.Table));   // the export changed nothing
        Assert.Equal(AuditVerdict.Verified, (await Verifier(Company).VerifyAsync(stream)).Verdict);
    }

    [PostgresRoleFact]
    public async Task The_runtime_role_retention_report_and_preview_of_a_business_stream_count_every_row_and_change_nothing()
    {
        await PrepareChart();
        _ = Ok(await Chart().CreateAsync(Admin.Id, Company.Id, Root("1", "asset", "الأصول", "Assets")));
        var stream = AuditStream.ForBusiness(Company.Id);
        var rowsBefore = await Count(Company, Audit_.Table);

        var runtime = new PostgresAuditRecordSource(await RuntimeConnection());
        var (o, e) = (new StringWriter(), new StringWriter());
        // the rows carry the timestamps of the test's FakeClock, so the retention math uses that clock, not the wall clock
        Assert.Equal(0, await AuditExportCommands.RunRetentionReportAsync(stream, runtime, Clock, o, e));
        Assert.Equal(0, await AuditExportCommands.RunRetentionPreviewAsync(new AuditPreviewArgs(stream, 1), runtime, Clock, o, e));
        var acc = new AuditRetentionAccumulator(Clock.GetUtcNow(), 1);
        await foreach (var row in runtime.ReadRowInfoAsync(stream, CancellationToken.None)) acc.Add(row);
        Assert.Equal(rowsBefore, acc.Report().Count);
        Assert.Equal(0, acc.Preview().WouldRemoveCount);   // everything is fresh
        Assert.Equal(rowsBefore, await Count(Company, Audit_.Table));
        Assert.Equal(AuditVerdict.Verified, (await Verifier(Company).VerifyAsync(stream)).Verdict);
    }
}
