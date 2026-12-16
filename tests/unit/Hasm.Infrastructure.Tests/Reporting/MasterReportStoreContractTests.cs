using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Reporting.Designer;

namespace Hasm.Infrastructure.Tests.Reporting;

/// <summary>M-RPT-01/02: the observable contract the SQL store must keep (same scenarios as MasterReportDesignerSqlTests R03/R05/R07), pinned on the in-memory reference store so the two cannot drift.</summary>
public class MasterReportStoreContractTests
{
    private static readonly Guid Co = Guid.NewGuid(), Other = Guid.NewGuid();
    private static ReportDesignBody Body(string nameEn = "Branches") => new(1, "branch-summary", "تقرير", nameEn, null, [new DesignColumn("code")]);
    private static (string Json, string Sha) Seal(ReportDesignBody b) { var j = ReportDesignCodec.Canonical(b); return (j, ReportDesignCodec.Sha256(j)); }

    private static async Task<ReportDesignHeader> Create(IReportDesignStore s, Guid company)
    {
        var b = Body(); var (j, h) = Seal(b);
        return (await s.CreateAsync(company, Guid.NewGuid(), b, j, h, DateTimeOffset.UtcNow, default)).Header;
    }

    [Fact]
    public async Task Versions_are_contiguous_and_a_stale_revision_is_refused_with_the_current_one()
    {
        var s = new InMemoryReportDesignStore(); var h = await Create(s, Co);
        var b2 = Body("Renamed"); var (j, x) = Seal(b2);
        Assert.True((await s.AddVersionAsync(Co, h.Id, 1, b2, j, x, Guid.NewGuid(), DateTimeOffset.UtcNow, default)).IsOk);
        var stale = await s.AddVersionAsync(Co, h.Id, 1, b2, j, x, Guid.NewGuid(), DateTimeOffset.UtcNow, default);
        Assert.Equal((ConfigStatus.PreconditionFailed, "stale_revision"), (stale.Status, stale.Code));
        Assert.Equal([1, 2], (await s.ListVersionsAsync(Co, h.Id, default)).Select(v => v.Number));
    }

    [Fact]
    public async Task Disabled_designs_take_no_version_and_unknown_or_foreign_ids_are_not_found()
    {
        var s = new InMemoryReportDesignStore(); var h = await Create(s, Co);
        Assert.True((await s.SetDisabledAsync(Co, h.Id, 1, true, default)).IsOk);
        var b = Body("X"); var (j, x) = Seal(b);
        Assert.Equal("design_disabled", (await s.AddVersionAsync(Co, h.Id, 2, b, j, x, Guid.NewGuid(), DateTimeOffset.UtcNow, default)).Code);
        Assert.Equal("design_not_found", (await s.SetVisibilityAsync(Other, h.Id, 1, ReportDesignVisibility.Company, default)).Code);
        Assert.Null(await s.GetAsync(Other, h.Id, default));
        Assert.Empty(await s.ListAsync(Other, default));
    }

    [Fact]
    public async Task A_wrong_hash_is_a_rule_violation_and_writes_nothing()
    {
        var s = new InMemoryReportDesignStore(); var b = Body(); var (j, _) = Seal(b);
        await Assert.ThrowsAsync<ReportDesignStoreRuleViolationException>(() => s.CreateAsync(Co, Guid.NewGuid(), b, j, new string('a', 64), DateTimeOffset.UtcNow, default));
        Assert.Empty(await s.ListAsync(Co, default));
    }
}
