using Hasm.Infrastructure.Reporting.Designer;
using D = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReportDesign;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// N-9/F6 (Cloud): the SQL store creates a design DISABLED in ONE transaction (header, version 1, then the disable at revision 2), with no schema change. Real PostgreSQL, company migration 0077, runtime role. NOT RUN by the author; the lead
/// validates through scripts/test-pg/cloud-validate.sh. Mutation notes: (M-A) drop the in-transaction UPDATE: the disabled assertions fail; (M-B) default createDisabled to true: the enabled/revision-1 assertions of the default create fail.
/// </summary>
public class MasterReportDesignerAtomicCreatePgTests : ChainPgTestBase
{
    private static ReportDesignBody Body(string nameEn) =>
        new(1, "branch-summary", "تقرير", nameEn, new Dictionary<string, string> { ["from"] = "2026-03-01" }, [new DesignColumn("code")]);

    private static (string Json, string Sha) Seal(ReportDesignBody b) { var j = ReportDesignCodec.Canonical(b); return (j, ReportDesignCodec.Sha256(j)); }

    private async Task<SqlReportDesignStore> Store()
    {
        await PrepareInventory();
        await using (await AsRuntime()) { }
        return new SqlReportDesignStore(RealResolver());
    }

    [PostgresFact]
    public async Task A_design_created_disabled_is_committed_disabled_at_revision_two_with_its_version()
    {
        var s = await Store();
        var b = Body("Atomic"); var (j, h) = Seal(b);
        var (hdr, ver) = await s.CreateAsync(Company.Id, Guid.NewGuid(), b, j, h, DateTimeOffset.UtcNow, default, createDisabled: true);
        Assert.True(hdr.Disabled); Assert.Equal(2, hdr.Revision); Assert.Equal(1, hdr.CurrentVersion);
        var read = (await s.GetAsync(Company.Id, hdr.Id, default))!;
        Assert.True(read.Disabled); Assert.Equal(2, read.Revision); Assert.Equal(ReportDesignVisibility.Private, read.Visibility);
        Assert.Equal(ver.Sha256, (await s.GetVersionAsync(Company.Id, hdr.Id, null, default))!.Sha256);
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {D.Table} WHERE {D.Id} = '{hdr.Id}' AND {D.IsDisabled}"));
    }

    [PostgresFact]
    public async Task The_default_create_is_still_enabled_at_revision_one_and_a_revision_two_fence_then_works_for_the_disabled_one()
    {
        var s = await Store();
        var b = Body("Plain"); var (j, h) = Seal(b);
        var (plain, _) = await s.CreateAsync(Company.Id, Guid.NewGuid(), b, j, h, DateTimeOffset.UtcNow, default);
        Assert.False(plain.Disabled); Assert.Equal(1, plain.Revision);
        var b2 = Body("Off"); var (j2, h2) = Seal(b2);
        var (off, _) = await s.CreateAsync(Company.Id, Guid.NewGuid(), b2, j2, h2, DateTimeOffset.UtcNow, default, createDisabled: true);
        var re = await s.SetDisabledAsync(Company.Id, off.Id, 2, false, default);   // the former two-call import left revision 2: same fence
        Assert.True(re.IsOk, re.Code);
        Assert.Equal(2, (await s.ListAsync(Company.Id, default)).Count);
    }

    [PostgresFact]
    public async Task A_failing_disabled_create_leaves_no_design_behind()
    {
        var s = await Store();
        var b = Body("Bad"); var (j, _) = Seal(b);
        await Assert.ThrowsAnyAsync<Exception>(() => s.CreateAsync(Company.Id, Guid.NewGuid(), b, j, new string('0', 64), DateTimeOffset.UtcNow, default, createDisabled: true));
        Assert.Empty(await s.ListAsync(Company.Id, default));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {D.Table}"));
    }
}
