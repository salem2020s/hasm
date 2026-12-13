using System.Net;
using Hasm.Infrastructure.Access;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// LW-M6 / P5 (Phase 3.25 e): the designer cannot widen anybody's rights or leak data, over real HTTP with the real base producers: private designs are invisible to others, a shared design is the design only (every run uses the
/// RUNNING user's base-report scope: a branch-restricted caller sees only his branch in rows and totals and a hidden branch is refused), only the owner changes or disables a design, a stored design edited outside the allow-list
/// or a stale one fails closed, nothing is ever written to the ledger. (Two-company isolation at HTTP level is NOT VERIFIED here: see docs/evidence/lw-m6/P5/RESULTS.md; the store and service are proven company-scoped in the unit tests.)
/// </summary>
public class ReportDesignerIsolationTests : ReportDesignerPgBase
{
    private async Task<long> JournalLines() => await Sql<long>("SELECT (SELECT count(*) FROM " + Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry.Table + ")");

    [PostgresFact]
    public async Task A_shared_design_shares_the_design_never_the_data_a_branch_caller_sees_only_his_branch()
    {
        await StartDesigner();
        await SeedLedger();
        var owner = await AdminCookie();
        var saved = await Save(owner, BranchDesign());
        var ownerRun = await Send(HttpMethod.Post, $"{Base}/designs/{saved.Id}/run", new { }, owner);
        var ownerCodes = ownerRun.Json.GetProperty("rows").EnumerateArray().Select(r => r.GetProperty("cells")[0].GetString()).ToList();
        Assert.True(ownerCodes.Count >= 2);                                                    // the administrator sees the main branch and B2

        var branchUser = await DesignerCookie([PermissionCatalog.Codes.LedgerReportsExport], ScopeKind.Branch, B2);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Post, $"{Base}/designs/{saved.Id}/run", new { }, branchUser)).Status);       // private: invisible
        Assert.Empty((await Send(HttpMethod.Get, $"{Base}/designs", cookie: branchUser)).Json.GetProperty("designs").EnumerateArray());
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Get, $"{Base}/designs/{saved.Id}", cookie: branchUser)).Status);

        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Post, $"{Base}/designs/{saved.Id}/share", new { shared = true }, owner, ifMatch: $"\"{saved.Revision}\"")).Status);
        Assert.Single((await Send(HttpMethod.Get, $"{Base}/designs", cookie: branchUser)).Json.GetProperty("designs").EnumerateArray());
        var peerRun = await Send(HttpMethod.Post, $"{Base}/designs/{saved.Id}/run", new { }, branchUser);
        Assert.Equal(HttpStatusCode.OK, peerRun.Status);
        var peerRows = peerRun.Json.GetProperty("rows").EnumerateArray().ToList();
        Assert.Single(peerRows);                                                               // ONE row: his own branch, whatever the owner's design could see
        Assert.Equal("30.0000", peerRows[0].GetProperty("cells")[3].GetString());              // March debit of B2 only
        Assert.DoesNotContain(peerRows, r => !ownerCodes.Contains(r.GetProperty("cells")[0].GetString()));

        // naming the hidden branch through an override is refused by the base report itself, not filtered by the designer
        var hidden = await Send(HttpMethod.Post, $"{Base}/designs/{saved.Id}/run", new { filters = new Dictionary<string, string> { ["branchId"] = Main.ToString() } }, branchUser);
        Assert.Equal((HttpStatusCode.Forbidden, "forbidden"), (hidden.Status, hidden.Error));
        // the same through the export
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Post, $"{Base}/designs/{saved.Id}/export?format=csv", new { filters = new Dictionary<string, string> { ["branchId"] = Main.ToString() } }, branchUser)).Status);
        var csv = await Send(HttpMethod.Post, $"{Base}/designs/{saved.Id}/export?format=csv", new { }, branchUser);
        Assert.Equal(HttpStatusCode.OK, csv.Status);
        Assert.Equal(2, csv.Body.Trim().Split('\n').Length);                                   // header + his one branch
    }

    [PostgresFact]
    public async Task A_cost_centre_caller_gets_the_cost_centre_view_only_and_the_branch_summary_stays_refused()
    {
        await StartDesigner();
        await SeedLedger();
        var owner = await AdminCookie();
        var cc = await Save(owner, new
        {
            schemaVersion = 1, baseDefinitionId = "cost-center-summary", nameAr = "م", nameEn = "CC",
            filters = new Dictionary<string, string> { ["from"] = "2026-03-01", ["to"] = "2026-03-31" },
            columns = new object[] { new { key = "code" }, new { key = "debit" } },
        });
        var branch = await Save(owner, BranchDesign());
        foreach (var id in new[] { cc.Id, branch.Id }) await Send(HttpMethod.Post, $"{Base}/designs/{id}/share", new { shared = true }, owner, ifMatch: "\"1\"");
        var ccUser = await DesignerCookie([PermissionCatalog.Codes.LedgerReportsExport], ScopeKind.CostCenter, c2);
        var run = await Send(HttpMethod.Post, $"{Base}/designs/{cc.Id}/run", new { }, ccUser);
        Assert.Equal(HttpStatusCode.OK, run.Status);
        var rows = run.Json.GetProperty("rows").EnumerateArray().Select(r => (r.GetProperty("cells")[0].GetString(), r.GetProperty("cells")[1].GetString())).ToList();
        Assert.Equal([("C2", "20.0000")], rows);                                                // never C1
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Post, $"{Base}/designs/{branch.Id}/run", new { }, ccUser)).Status);    // the branch summary names branches
    }

    [PostgresFact]
    public async Task Only_the_owner_edits_unshares_or_disables_and_a_disabled_design_keeps_its_history()
    {
        await StartDesigner();
        await SeedLedger();
        var owner = await AdminCookie();
        var saved = await Save(owner, BranchDesign());
        var other = await DesignerCookie([PermissionCatalog.Codes.LedgerReportsExport]);
        var shared = await Send(HttpMethod.Post, $"{Base}/designs/{saved.Id}/share", new { shared = true }, owner, ifMatch: $"\"{saved.Revision}\"");
        var rev = long.Parse(shared.Headers.ETag!.Tag.Trim('"'));
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Post, $"{Base}/designs/{saved.Id}/disable", new { disabled = true }, other, ifMatch: $"\"{rev}\"")).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Post, $"{Base}/designs/{saved.Id}/versions", BranchDesign("Hijack"), other, ifMatch: $"\"{rev}\"")).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Post, $"{Base}/designs/{saved.Id}/share", new { shared = false }, other, ifMatch: $"\"{rev}\"")).Status);
        var off = await Send(HttpMethod.Post, $"{Base}/designs/{saved.Id}/disable", new { disabled = true }, owner, ifMatch: $"\"{rev}\"");
        Assert.Equal(HttpStatusCode.OK, off.Status);
        Assert.True(off.Json.GetProperty("disabled").GetBoolean());
        var run = await Send(HttpMethod.Post, $"{Base}/designs/{saved.Id}/run", new { }, owner);
        Assert.Equal((HttpStatusCode.Conflict, "design_disabled"), (run.Status, run.Error));
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Get, $"{Base}/designs/{saved.Id}?version=1", cookie: owner)).Status);                  // history stays readable
        Assert.Equal(["Saved", "Shared", "Disabled"], DesignAudit.Select(a => a.Kind.ToString()));
    }

    [PostgresFact]
    public async Task A_tampered_or_stale_stored_design_fails_closed_with_a_named_code_and_nothing_is_written()
    {
        await StartDesigner();
        await SeedLedger();
        var owner = await AdminCookie();
        var saved = await Save(owner, BranchDesign());
        var linesBefore = await JournalLines();
        // edited outside the allow-list (a column the base report does not have), hash re-computed by the attacker
        Store.TamperBody(saved.Id, 1, "{\"schemaVersion\":1,\"baseDefinitionId\":\"branch-summary\",\"nameAr\":\"x\",\"nameEn\":\"x\",\"columns\":[{\"key\":\"companyId\"}]}", keepHash: false);
        var stale = await Send(HttpMethod.Post, $"{Base}/designs/{saved.Id}/run", new { }, owner);
        Assert.Equal((HttpStatusCode.Conflict, "design_stale_definition"), (stale.Status, stale.Error));
        // edited without the hash
        Store.TamperBody(saved.Id, 1, "{\"schemaVersion\":1,\"baseDefinitionId\":\"branch-summary\",\"nameAr\":\"x\",\"nameEn\":\"x\",\"columns\":[{\"key\":\"code\"}]}", keepHash: true);
        var corrupt = await Send(HttpMethod.Post, $"{Base}/designs/{saved.Id}/run", new { }, owner);
        Assert.Equal((HttpStatusCode.Conflict, "design_corrupt"), (corrupt.Status, corrupt.Error));
        // a formula that tries to escape the grammar never reaches the engine
        var inject = await Send(HttpMethod.Post, $"{Base}/designs", new
        {
            schemaVersion = 1, baseDefinitionId = "branch-summary", nameAr = "ح", nameEn = "Evil",
            columns = new object[] { new { key = "evil" } }, formulas = new[] { new { name = "evil", titleAr = "ش", titleEn = "Evil", expression = "debit; DROP TABLE x" } },
        }, owner);
        Assert.Equal(HttpStatusCode.BadRequest, inject.Status);
        Assert.Contains("formula_invalid_character", inject.Body);
        Assert.Equal(linesBefore, await JournalLines());
    }

    [PostgresFact]
    public async Task A_caller_without_the_base_export_permission_never_gets_data_through_any_designer_route()
    {
        await StartDesigner();
        await SeedLedger();
        var owner = await AdminCookie();
        var saved = await Save(owner, BranchDesign());
        await Send(HttpMethod.Post, $"{Base}/designs/{saved.Id}/share", new { shared = true }, owner, ifMatch: $"\"{saved.Revision}\"");
        var itemsOnly = await DesignerCookie([PermissionCatalog.Codes.ItemsView]);
        var run = await Send(HttpMethod.Post, $"{Base}/designs/{saved.Id}/run", new { }, itemsOnly);
        Assert.Equal(HttpStatusCode.Forbidden, run.Status);
        Assert.DoesNotContain("30.0000", run.Body);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Post, $"{Base}/designs/{saved.Id}/export?format=csv", new { }, itemsOnly)).Status);
        // a user with NO designer permission at all is refused before anything else, with the same answer for a real and an unknown id
        var (plain, _) = await Member([PermissionCatalog.Codes.LedgerReportsExport], ScopeKind.Company, null);
        var plainCookie = await SignIn(plain);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Post, $"{Base}/designs/{saved.Id}/run", new { }, plainCookie)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Post, $"{Base}/designs/{Guid.NewGuid()}/run", new { }, plainCookie)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Post, $"{Base}/designs", BranchDesign(), plainCookie)).Status);
    }
}
