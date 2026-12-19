using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Reporting.Designer;
using Npgsql;
using D = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReportDesign;
using V = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReportDesignVersion;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// M-RPT-01/02 LOCAL EVIDENCE (real PostgreSQL, company migration 0077 installed in a disposable company database): the SQL store through the REAL per-company runtime role. Header and first version are one transaction, versions are append-only and contiguous,
/// a stale or concurrent update is refused, the runtime role can neither delete nor update a version, another company's database never shows the design.
/// </summary>
public class MasterReportDesignerSqlTests : ChainPgTestBase
{
    private static ReportDesignBody Body(string nameEn = "Branches", string baseId = "branch-summary", string col = "code") =>
        new(1, baseId, "تقرير", nameEn, new Dictionary<string, string> { ["from"] = "2026-03-01" }, [new DesignColumn(col)]);

    private static (string Json, string Sha) Seal(ReportDesignBody b) { var j = ReportDesignCodec.Canonical(b); return (j, ReportDesignCodec.Sha256(j)); }

    private async Task<SqlReportDesignStore> Store()
    {
        await PrepareInventory();
        await using (await AsRuntime()) { }   // grants the company's runtime role and stores its credential
        return new SqlReportDesignStore(RealResolver());
    }

    private static async Task<(ReportDesignHeader H, ReportDesignVersion V)> Create(SqlReportDesignStore s, Guid company, ReportDesignBody b, Guid? owner = null)
    {
        var (j, h) = Seal(b);
        return await s.CreateAsync(company, owner ?? Guid.NewGuid(), b, j, h, DateTimeOffset.UtcNow, default);
    }

    [PostgresFact]
    public async Task R01_header_and_first_version_are_created_together_and_read_back_exactly()
    {
        var s = await Store();
        var (h, v) = await Create(s, Company.Id, Body());
        var read = (await s.GetAsync(Company.Id, h.Id, default))!;
        Assert.Equal((h.Id, 1, 1, ReportDesignVisibility.Private, false, "branch-summary", Company.Id), (read.Id, read.CurrentVersion, read.Revision, read.Visibility, read.Disabled, read.BaseDefinitionId, read.CompanyId));
        var ver = (await s.GetVersionAsync(Company.Id, h.Id, null, default))!;
        Assert.Equal((1, v.BodyJson, v.Sha256), (ver.Number, ver.BodyJson, ver.Sha256));
        Assert.Equal(ReportDesignCodec.Sha256(ver.BodyJson), ver.Sha256);
        Assert.Single(await s.ListAsync(Company.Id, default));
        Assert.Single(await s.ListVersionsAsync(Company.Id, h.Id, default));
        Assert.Null(await s.GetVersionAsync(Company.Id, h.Id, 2, default));
    }

    [PostgresFact]
    public async Task R02_a_refused_write_leaves_neither_header_nor_version_behind()
    {
        var s = await Store();
        var b = Body(); var (j, _) = Seal(b);
        var ex = await Assert.ThrowsAsync<ReportDesignStoreRuleViolationException>(() => s.CreateAsync(Company.Id, Guid.NewGuid(), b, j, new string('a', 64), DateTimeOffset.UtcNow, default));
        Assert.NotNull(ex.Rule);
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {D.Table}"));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {V.Table}"));
        // mutant: the hash guard switched off; the same call then commits, so the test really exercised the database check
        await Off(V.Table, V.TrRow);
        await s.CreateAsync(Company.Id, Guid.NewGuid(), b, j, new string('a', 64), DateTimeOffset.UtcNow, default);
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {V.Table}"));
    }

    [PostgresFact]
    public async Task R03_a_new_version_is_contiguous_old_versions_never_change_and_a_stale_revision_is_refused()
    {
        var s = await Store();
        var (h, v1) = await Create(s, Company.Id, Body());
        var b2 = Body("Renamed", col: "nameEn"); var (j2, s2) = Seal(b2);
        var added = await s.AddVersionAsync(Company.Id, h.Id, 1, b2, j2, s2, Guid.NewGuid(), DateTimeOffset.UtcNow, default);
        Assert.True(added.IsOk, added.Code);
        Assert.Equal((2, 2, "Renamed"), (added.Value.Header.CurrentVersion, added.Value.Header.Revision, added.Value.Header.NameEn));
        var versions = await s.ListVersionsAsync(Company.Id, h.Id, default);
        Assert.Equal([1, 2], versions.Select(x => x.Number));
        Assert.Equal(v1.BodyJson, versions[0].BodyJson);   // the old version is byte-identical
        var stale = await s.AddVersionAsync(Company.Id, h.Id, 1, b2, j2, s2, Guid.NewGuid(), DateTimeOffset.UtcNow, default);
        Assert.Equal((ConfigStatus.PreconditionFailed, "stale_revision", 2L), (stale.Status, stale.Code, (long)stale.CurrentRevision!));
        Assert.Equal(2L, await Sql<long>($"SELECT count(*) FROM {V.Table}"));
        // a different base definition can never be adopted by a new version
        var other = Body(baseId: "trial-balance"); var (jo, so) = Seal(other);
        await Assert.ThrowsAsync<ReportDesignStoreRuleViolationException>(() => s.AddVersionAsync(Company.Id, h.Id, 2, other, jo, so, Guid.NewGuid(), DateTimeOffset.UtcNow, default));
    }

    [PostgresFact]
    public async Task R04_two_concurrent_new_versions_one_wins_the_other_is_stale_and_there_is_no_gap()
    {
        var s = await Store();
        var (h, _) = await Create(s, Company.Id, Body());
        async Task<ConfigResult<(ReportDesignHeader, ReportDesignVersion)>> Add(string name) { var b = Body(name); var (j, x) = Seal(b); return await s.AddVersionAsync(Company.Id, h.Id, 1, b, j, x, Guid.NewGuid(), DateTimeOffset.UtcNow, default); }
        var results = await Task.WhenAll(Task.Run(() => Add("A")), Task.Run(() => Add("B")));
        Assert.Equal(1, results.Count(r => r.IsOk));
        Assert.Equal(1, results.Count(r => r.Status == ConfigStatus.PreconditionFailed && r.Code == "stale_revision"));
        Assert.Equal([1, 2], (await s.ListVersionsAsync(Company.Id, h.Id, default)).Select(x => x.Number));
        Assert.Equal(2, (await s.GetAsync(Company.Id, h.Id, default))!.CurrentVersion);
    }

    [PostgresFact]
    public async Task R05_visibility_and_disabled_transitions_are_revision_fenced_and_a_disabled_design_takes_no_version()
    {
        var s = await Store();
        var (h, _) = await Create(s, Company.Id, Body());
        var shared = await s.SetVisibilityAsync(Company.Id, h.Id, 1, ReportDesignVisibility.Company, default);
        Assert.Equal((ReportDesignVisibility.Company, 2), (shared.Value.Visibility, shared.Value.Revision));
        Assert.Equal("stale_revision", (await s.SetVisibilityAsync(Company.Id, h.Id, 1, ReportDesignVisibility.Private, default)).Code);
        var off = await s.SetDisabledAsync(Company.Id, h.Id, 2, true, default);
        Assert.True(off.Value.Disabled);
        var b = Body("X"); var (j, x) = Seal(b);
        Assert.Equal("design_disabled", (await s.AddVersionAsync(Company.Id, h.Id, 3, b, j, x, Guid.NewGuid(), DateTimeOffset.UtcNow, default)).Code);
        Assert.Equal("design_not_found", (await s.SetDisabledAsync(Company.Id, Guid.NewGuid(), 1, true, default)).Code);
        var persisted = (await s.GetAsync(Company.Id, h.Id, default))!;
        Assert.Equal((ReportDesignVisibility.Company, true, 3), (persisted.Visibility, persisted.Disabled, persisted.Revision));
        Assert.True((await s.SetDisabledAsync(Company.Id, h.Id, 3, false, default)).IsOk);
    }

    [PostgresFact]
    public async Task R06_the_runtime_role_can_neither_delete_nor_update_a_version_nor_delete_a_design()
    {
        var s = await Store();
        var (h, _) = await Create(s, Company.Id, Body());
        await using var rt = await AsRuntime();
        async Task<string?> Try(string sql) { try { await using var c = new NpgsqlCommand(sql, rt); await c.ExecuteNonQueryAsync(); return null; } catch (PostgresException e) { return e.SqlState; } }
        Assert.Equal(Privilege, await Try($"DELETE FROM {V.Table} WHERE {V.DesignId} = '{h.Id}'"));
        Assert.Equal(Privilege, await Try($"UPDATE {V.Table} SET {V.BodyJson} = '{{}}' WHERE {V.DesignId} = '{h.Id}'"));
        Assert.Equal(Privilege, await Try($"DELETE FROM {D.Table} WHERE {D.Id} = '{h.Id}'"));
        Assert.Equal(Privilege, await Try($"UPDATE {D.Table} SET {D.OwnerUserId} = '{Guid.NewGuid()}' WHERE {D.Id} = '{h.Id}'"));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {V.Table}"));
        await AssertGrants(rt);
    }

    [PostgresFact]
    public async Task R07_another_company_never_sees_reads_or_changes_the_design()
    {
        var s = await Store();
        var (h, _) = await Create(s, Company.Id, Body());
        var b = await ReadyCompany();
        await new CompanyRuntimeProvisioner(Configured(useRoleAdmin: true), Registry).GrantAsync(b.Id);
        var sB = new SqlReportDesignStore(RealResolver());
        Assert.Null(await sB.GetAsync(b.Id, h.Id, default));
        Assert.Null(await sB.GetVersionAsync(b.Id, h.Id, null, default));
        Assert.Empty(await sB.ListAsync(b.Id, default));
        Assert.Empty(await sB.ListVersionsAsync(b.Id, h.Id, default));
        var nb = Body("B"); var (j, x) = Seal(nb);
        Assert.Equal("design_not_found", (await sB.AddVersionAsync(b.Id, h.Id, 1, nb, j, x, Guid.NewGuid(), DateTimeOffset.UtcNow, default)).Code);
        Assert.Equal("design_not_found", (await sB.SetVisibilityAsync(b.Id, h.Id, 1, ReportDesignVisibility.Company, default)).Code);
        var (hb, _) = await Create(sB, b.Id, Body("OnlyB"));
        Assert.Null(await s.GetAsync(Company.Id, hb.Id, default));
        Assert.Single(await s.ListAsync(Company.Id, default));
        Assert.Equal(1, (await s.GetAsync(Company.Id, h.Id, default))!.Revision);
    }
}
