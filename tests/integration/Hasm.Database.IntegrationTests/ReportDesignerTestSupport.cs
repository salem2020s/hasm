using System.Net;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Reporting.Designer;
using Microsoft.Extensions.DependencyInjection;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Shared setup of the LW-M6/P5 designer PostgreSQL classes. The designer's OWN permission codes are not in the permission catalog yet (Cloud-owned, CATALOG-REQUEST.md), so no real role can hold them: a test-only
/// <see cref="IDesignerAccess"/> grants them by user id. EVERYTHING else is real: HTTP, session, the base report producers, their authorization (export permission, branch and cost-centre scope), the posted ledger and the
/// export gate. The in-memory store is registered by the test only (production registers none, hence 501).
/// </summary>
public abstract class ReportDesignerPgBase : LedgerReportTestBase
{
    protected const string Base = "/api/v1/company/report-designer";
    protected readonly InMemoryReportDesignStore Store = new();
    protected readonly HashSet<Guid> DesignerUsers = [];
    protected readonly List<(Guid User, DesignAuditKind Kind, Guid Design)> DesignAudit = [];

    private sealed class TestAccess(HashSet<Guid> users) : IDesignerAccess
    {
        public Task<bool> HoldsAsync(Guid userId, Guid companyId, string code, CancellationToken ct) => Task.FromResult(users.Contains(userId));
    }

    private sealed class TestAudit(List<(Guid, DesignAuditKind, Guid)> sink) : IReportDesignAudit
    {
        public Task AppendAsync(Guid companyId, Guid userId, DesignAuditKind kind, Guid designId, int version, CancellationToken ct) { sink.Add((userId, kind, designId)); return Task.CompletedTask; }
    }

    protected async Task StartDesigner(bool enabled = true)
    {
        await StartApi(configure: b => b.ConfigureServices(s =>
        {
            s.AddSingleton<IDesignerAccess>(new TestAccess(DesignerUsers));
            if (!enabled) return;
            s.AddSingleton<IReportDesignStore>(Store);
            s.AddSingleton<IReportDesignAudit>(new TestAudit(DesignAudit));
        }));
        await PrepareReports();
    }

    protected Guid c1, c2;

    /// <summary>Posted ledger: branch Main and branch B2 both have March activity; C1/C2 allocations on B2.</summary>
    protected async Task SeedLedger()
    {
        c1 = Ok(await Centers.CreateAsync(Admin.Id, Company.Id, new CostCenterInput("C1", null, "أ", "One", null, false))).Id;
        c2 = Ok(await Centers.CreateAsync(Admin.Id, Company.Id, new CostCenterInput("C2", null, "ب", "Two", null, false))).Id;
        await Posted(Entry("2026-02-10", Dr(Cash.Id, 400m, branch: B2), Cr(Sales.Id, 400m, branch: B2)));
        await Posted(Entry("2026-03-10", Dr(Cash.Id, 100m), Cr(Sales.Id, 100m)));
        await Posted(Entry("2026-03-11", Dr(Expense.Id, 30m, branch: B2, allocations: [(c1, 10m), (c2, 20m)]), Cr(Cash.Id, 30m)));
    }

    protected async Task<string> DesignerCookie(string[] permissions, ScopeKind scope = ScopeKind.Company, Guid? scopeId = null)
    {
        var (user, _) = await Member(permissions, scope, scopeId);
        DesignerUsers.Add(user.Id);
        return await SignIn(user);
    }

    protected async Task<string> AdminCookie()
    {
        DesignerUsers.Add(Admin.Id);
        return await SignIn(Admin);
    }

    protected static object BranchDesign(string name = "Branches", object[]? columns = null, object? extra = null, string baseId = "branch-summary") => new
    {
        schemaVersion = 1, baseDefinitionId = baseId, nameAr = "تصميم", nameEn = name,
        filters = new Dictionary<string, string> { ["from"] = "2026-03-01", ["to"] = "2026-03-31" },
        columns = columns ?? [new { key = "code" }, new { key = "nameEn" }, new { key = "opening" }, new { key = "debit" }, new { key = "credit" }, new { key = "closing" }],
    };

    protected async Task<(Guid Id, long Revision)> Save(string cookie, object body)
    {
        var r = await Send(HttpMethod.Post, $"{Base}/designs", body, cookie);
        Assert.True(r.Status == HttpStatusCode.Created, r.Body);
        return (r.Json.GetProperty("id").GetGuid(), long.Parse(r.Headers.ETag!.Tag.Trim('"')));
    }
}
