using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Reporting.Designer;
using D = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReportDesign;
using V = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReportDesignVersion;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// M-QA-02 LOCAL EVIDENCE (real PostgreSQL, 0077 installed): report-design persistence invariants of SqlReportDesignStore through the real per-company runtime role across TWO company databases: no cross-company visibility, no version gap, no header without its
/// version and no version without its header (partial writes refused at commit), and a stale-revision race leaves exactly one winner with contiguous history.
/// </summary>
public class MasterReportPersistenceInvariantTests : DesignerSqlBase
{
    private static ReportDesignBody Body(string nameEn, string col = "code") =>
        new(1, "branch-summary", "تقرير", nameEn, new Dictionary<string, string> { ["from"] = "2026-03-01" }, [new DesignColumn(col)]);

    private static (string Json, string Sha) Seal(ReportDesignBody b) { var j = ReportDesignCodec.Canonical(b); return (j, ReportDesignCodec.Sha256(j)); }

    private static async Task<ReportDesignHeader> Create(SqlReportDesignStore s, Guid company, string nameEn)
    {
        var b = Body(nameEn); var (j, h) = Seal(b);
        return (await s.CreateAsync(company, Guid.NewGuid(), b, j, h, DateTimeOffset.UtcNow, default)).Item1;
    }

    [PostgresFact]
    public async Task Q01_two_companies_never_see_each_others_designs_or_versions()
    {
        await PrepareInventory();
        await using (await AsRuntime()) { }
        var a = new SqlReportDesignStore(RealResolver());
        var other = await ReadyCompany();
        await new CompanyRuntimeProvisioner(Configured(useRoleAdmin: true), Registry).GrantAsync(other.Id);
        var b = new SqlReportDesignStore(RealResolver());
        var ha = await Create(a, Company.Id, "A-only");
        Assert.Single(await a.ListAsync(Company.Id, default));
        Assert.Empty(await b.ListAsync(other.Id, default));
        Assert.Null(await b.GetAsync(other.Id, ha.Id, default));
        Assert.Null(await b.GetVersionAsync(other.Id, ha.Id, null, default));
        var nb = Body("B-edit", "name"); var (j, h) = Seal(nb);
        var cross = await b.AddVersionAsync(other.Id, ha.Id, 1, nb, j, h, Guid.NewGuid(), DateTimeOffset.UtcNow, default);
        Assert.Equal("design_not_found", cross.Code);                         // another company's design id is simply unknown, never "forbidden"
        Assert.Equal(1L, (await a.ListVersionsAsync(Company.Id, ha.Id, default)).Count);
    }

    [PostgresFact]
    public async Task Q02_a_version_gap_a_lone_version_and_a_lone_header_update_are_refused_at_commit_and_leave_nothing()
    {
        await PrepareInventory();
        var id = await Design();
        await Refused(Guard, "contiguously", InsVersion(id, 3), Bump(id, 2, 3));      // gap 1 -> 3
        await Refused(Guard, "highest version", InsVersion(id, 2));                    // version without its header update
        await Refused(Guard, "highest version", Bump(id, 2, 2));                       // header update without its version
        await Refused(Guard, "highest version", InsDesign(Guid.NewGuid()));            // header without a version
        Assert.Equal((1L, 1), (await Sql<long>($"SELECT count(*) FROM {V.Table} WHERE {V.DesignId} = '{id}'"), await Sql<int>($"SELECT {D.CurrentVersion} FROM {D.Table} WHERE {D.Id} = '{id}'")));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {D.Table}"));
        // mutant (disposable database): the gap is refused by TWO independent guards (version row and header row); with both switched off it commits, so the refusals above really came from the database
        await Off(V.Table, V.TrRow);
        await Off(D.Table, D.TrRow);
        await Committed(InsVersion(id, 3), Bump(id, 2, 3));
        Assert.Equal(3, await Sql<int>($"SELECT {D.CurrentVersion} FROM {D.Table} WHERE {D.Id} = '{id}'"));
    }

    [PostgresFact]
    public async Task Q03_concurrent_updates_with_the_same_revision_have_one_winner_and_the_history_stays_contiguous_and_atomic()
    {
        await PrepareInventory();
        await using (await AsRuntime()) { }
        var s = new SqlReportDesignStore(RealResolver());
        var h = await Create(s, Company.Id, "Race");
        var attempts = await Task.WhenAll(Enumerable.Range(0, 5).Select(i => Task.Run(async () =>
        {
            var b = Body("Race v" + i, "c" + i); var (j, sha) = Seal(b);
            return await s.AddVersionAsync(Company.Id, h.Id, h.Revision, b, j, sha, Guid.NewGuid(), DateTimeOffset.UtcNow, default);
        })));
        Assert.Equal(1, attempts.Count(x => x.IsOk));
        Assert.All(attempts.Where(x => !x.IsOk), x => Assert.Equal("stale_revision", x.Code));
        Assert.Equal((2L, 2, 2L), (await Sql<long>($"SELECT count(*) FROM {V.Table} WHERE {V.DesignId} = '{h.Id}'"), await Sql<int>($"SELECT max({V.Number}) FROM {V.Table} WHERE {V.DesignId} = '{h.Id}'"), await Sql<long>($"SELECT {D.Revision} FROM {D.Table} WHERE {D.Id} = '{h.Id}'")));
        Assert.Equal(2, await Sql<int>($"SELECT {D.CurrentVersion} FROM {D.Table} WHERE {D.Id} = '{h.Id}'"));
    }
}
