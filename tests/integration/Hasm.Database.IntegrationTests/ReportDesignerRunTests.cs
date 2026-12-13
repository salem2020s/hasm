using System.Globalization;
using System.Net;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Reporting;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// LW-M6 / P5 (Phase 3.25): running a saved design over real HTTP, the real base report producers and real posted ledger data. A design with default settings equals the base report for the same filters; formulas are exact;
/// the run needs the base report's own permission; the export goes through the shared gate and is audited; the designer is fail-closed (501) without a registered store. Disposable cluster only.
/// </summary>
public class ReportDesignerRunTests : ReportDesignerPgBase
{
    private Task<long> Exports() => Sql<long>($"SELECT count(*) FROM {Audit_.Table} WHERE {Audit_.EventType} = {ReportAuditEvents.Exported}");

    [PostgresFact]
    public async Task Without_a_registered_store_every_designer_route_answers_501_after_authentication()
    {
        await StartDesigner(enabled: false);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, $"{Base}/definitions")).Status);
        var cookie = await AdminCookie();
        foreach (var (method, path) in new[] { (HttpMethod.Get, "definitions"), (HttpMethod.Get, "designs"), (HttpMethod.Post, "designs"), (HttpMethod.Get, $"designs/{Guid.NewGuid()}"), (HttpMethod.Post, $"designs/{Guid.NewGuid()}/run"), (HttpMethod.Post, $"designs/{Guid.NewGuid()}/export?format=csv") })
        {
            var r = await Send(method, $"{Base}/{path}", method == HttpMethod.Post ? new { } : null, cookie);
            Assert.Equal((HttpStatusCode)501, r.Status);
            Assert.Equal("report_designer_not_enabled", r.Error);
            Assert.Contains("no-store", r.Headers.CacheControl!.ToString());
        }
    }

    [PostgresFact]
    public async Task Discovery_lists_the_nine_base_reports_with_their_complete_allow_list()
    {
        await StartDesigner();
        var cookie = await AdminCookie();
        var r = await Send(HttpMethod.Get, $"{Base}/definitions", cookie: cookie);
        Assert.Equal(HttpStatusCode.OK, r.Status);
        Assert.Contains("no-store", r.Headers.CacheControl!.ToString());
        var ids = r.Json.GetProperty("reports").EnumerateArray().Select(x => x.GetProperty("id").GetString()).Order().ToArray();
        Assert.Equal(new[] { "balance-sheet", "branch-summary", "cash-movement", "cost-center-summary", "general-ledger", "profit-and-loss", "tax-report", "trading-account", "trial-balance" }.Order(), ids);
        var branch = r.Json.GetProperty("reports").EnumerateArray().Single(x => x.GetProperty("id").GetString() == "branch-summary");
        Assert.Equal(new[] { "code", "nameAr", "nameEn", "opening", "debit", "credit", "closing" }, branch.GetProperty("columns").EnumerateArray().Select(c => c.GetProperty("key").GetString()));
        Assert.Equal(new[] { "from", "to", "branchId", "excludeClosing" }, branch.GetProperty("parameters").EnumerateArray().Select(c => c.GetProperty("name").GetString()));
        // somebody without any designer permission gets nothing
        var (nobody, _) = await Member([PermissionCatalog.Codes.ItemsView], ScopeKind.Company, null);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, $"{Base}/definitions", cookie: await SignIn(nobody))).Status);
    }

    [PostgresFact]
    public async Task A_default_design_equals_the_base_report_and_a_formula_column_is_exact()
    {
        await StartDesigner();
        await SeedLedger();
        var cookie = await AdminCookie();
        var saved = await Save(cookie, BranchDesign(extra: null));
        var run = await Send(HttpMethod.Post, $"{Base}/designs/{saved.Id}/run", new { }, cookie);
        Assert.Equal(HttpStatusCode.OK, run.Status);
        Assert.Contains("no-store", run.Headers.CacheControl!.ToString());

        var screen = await Send(HttpMethod.Get, $"/api/v1/company/reports/branch-summary?from=2026-03-01&to=2026-03-31", cookie: cookie);
        static string? S(System.Text.Json.JsonElement e) => e.ValueKind == System.Text.Json.JsonValueKind.Object ? e.GetProperty("en").GetString() : e.ValueKind == System.Text.Json.JsonValueKind.Null ? null : e.GetString();
        var expected = screen.Json.GetProperty("rows").EnumerateArray().Select(x => new[] { S(x.GetProperty("code")), S(x.GetProperty("nameEn")), S(x.GetProperty("opening")), S(x.GetProperty("debit")), S(x.GetProperty("credit")), S(x.GetProperty("closing")) }).ToList();
        var actual = run.Json.GetProperty("rows").EnumerateArray().Where(r => r.GetProperty("kind").GetString() == "detail").Select(r => r.GetProperty("cells").EnumerateArray().Select(c => S(c)).ToArray()).ToList();
        Assert.NotEmpty(expected);
        Assert.Equal(expected.Count, actual.Count);
        foreach (var e in expected) Assert.Contains(actual, a => a.SequenceEqual(e));
        Assert.Equal(expected.Count, run.Json.GetProperty("sourceRows").GetInt64());

        // a formula column: net = debit - credit, exact to four decimals, plus a subtotal/total row
        var withFormula = await Save(cookie, new
        {
            schemaVersion = 1, baseDefinitionId = "branch-summary", nameAr = "ص", nameEn = "Net",
            filters = new Dictionary<string, string> { ["from"] = "2026-03-01", ["to"] = "2026-03-31" },
            columns = new object[] { new { key = "code" }, new { key = "debit", subtotal = true }, new { key = "credit", subtotal = true }, new { key = "net", subtotal = true } },
            formulas = new[] { new { name = "net", titleAr = "الصافي", titleEn = "Net", expression = "round(debit - credit, 2)" } },
        });
        var r2 = await Send(HttpMethod.Post, $"{Base}/designs/{withFormula.Id}/run", new { }, cookie);
        Assert.Equal(HttpStatusCode.OK, r2.Status);
        var rows = r2.Json.GetProperty("rows").EnumerateArray().ToList();
        foreach (var d in rows.Where(r => r.GetProperty("kind").GetString() == "detail"))
        {
            var c = d.GetProperty("cells").EnumerateArray().Select(x => S(x)).ToArray();
            Assert.Equal(decimal.Parse(c[1], CultureInfo.InvariantCulture) - decimal.Parse(c[2], CultureInfo.InvariantCulture), decimal.Parse(c[3], CultureInfo.InvariantCulture));
        }
        var total = rows.Single(r => r.GetProperty("kind").GetString() == "total").GetProperty("cells").EnumerateArray().Select(x => S(x)).ToArray();
        Assert.Equal(screen.Json.GetProperty("totals").GetProperty("debit").GetString(), total[1]);
        Assert.Equal(screen.Json.GetProperty("totals").GetProperty("credit").GetString(), total[2]);
    }

    [PostgresFact]
    public async Task A_run_needs_the_base_reports_export_permission_and_an_override_reaches_the_producer()
    {
        await StartDesigner();
        await SeedLedger();
        var owner = await AdminCookie();
        var saved = await Save(owner, BranchDesign());
        // designer permission but ONLY the view permission of the base report: the base producer refuses (a design never widens rights)
        var viewOnly = await DesignerCookie([PermissionCatalog.Codes.LedgerReportsView]);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Post, $"{Base}/designs/{saved.Id}/run", new { }, viewOnly)).Status);   // private design of another user: not even visible
        await Send(HttpMethod.Post, $"{Base}/designs/{saved.Id}/share", new { shared = true }, owner, ifMatch: $"\"{saved.Revision}\"");
        var denied = await Send(HttpMethod.Post, $"{Base}/designs/{saved.Id}/run", new { }, viewOnly);
        Assert.Equal((HttpStatusCode.Forbidden, "forbidden"), (denied.Status, denied.Error));
        var exporter = await DesignerCookie([PermissionCatalog.Codes.LedgerReportsExport]);
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Post, $"{Base}/designs/{saved.Id}/run", new { }, exporter)).Status);
        // an override of a base parameter (the other date range) is applied; a name outside the allow-list is refused with its field
        var feb = await Send(HttpMethod.Post, $"{Base}/designs/{saved.Id}/run", new { filters = new Dictionary<string, string> { ["from"] = "2026-02-01", ["to"] = "2026-02-28" } }, exporter);
        Assert.Equal(HttpStatusCode.OK, feb.Status);
        Assert.Equal("400.0000", feb.Json.GetProperty("rows").EnumerateArray().Select(r => r.GetProperty("cells").EnumerateArray().Select(c => c.GetString()).ToArray()).Single(c => c[3] != "0.0000")[3]);
        var bad = await Send(HttpMethod.Post, $"{Base}/designs/{saved.Id}/run", new { filters = new Dictionary<string, string> { ["tenant"] = "other" } }, exporter);
        Assert.Equal(HttpStatusCode.BadRequest, bad.Status);
        Assert.Equal("design_unknown_filter", bad.Json.GetProperty("fields")[0].GetProperty("code").GetString());
    }

    [PostgresFact]
    public async Task Export_goes_through_the_shared_gate_is_audited_and_neutralises_hostile_names()
    {
        await StartDesigner();
        await SeedLedger();
        var cookie = await AdminCookie();
        var saved = await Save(cookie, BranchDesign("=HYPERLINK(\"http://x\")"));
        var before = await Exports();
        var csv = await Send(HttpMethod.Post, $"{Base}/designs/{saved.Id}/export?format=csv&lang=en", new { }, cookie);
        Assert.Equal(HttpStatusCode.OK, csv.Status);
        Assert.Contains("no-store", csv.Headers.CacheControl!.ToString());
        Assert.Contains("Code,Name (en)", csv.Body);
        Assert.Equal(before + 1, await Exports());
        var detail = await Sql<string>($"SELECT {Audit_.Detail} FROM {Audit_.Table} WHERE {Audit_.EventType} = {ReportAuditEvents.Exported} ORDER BY {Audit_.OccurredAtUtc} DESC LIMIT 1");
        Assert.Contains("report=design:branch-summary", detail);
        Assert.DoesNotContain("password", detail);
        foreach (var format in new[] { "xlsx", "pdf" }) Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Post, $"{Base}/designs/{saved.Id}/export?format={format}&lang=ar", new { }, cookie)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Post, $"{Base}/designs/{saved.Id}/export?format=ods", new { }, cookie)).Status);
        Assert.Equal((HttpStatusCode.BadRequest, "format_required"), ((await Send(HttpMethod.Post, $"{Base}/designs/{saved.Id}/export", new { }, cookie)) is var f ? (f.Status, f.Error) : default));
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Post, $"{Base}/designs/{saved.Id}/export?format=csv&companyId={Guid.NewGuid()}", new { }, cookie)).Status);
        // a user who may not export the base report gets no file and no audit record of an export
        var viewOnly = await DesignerCookie([PermissionCatalog.Codes.LedgerReportsView]);
        var count = await Exports();
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Post, $"{Base}/designs/{saved.Id}/export?format=csv", new { }, viewOnly)).Status);
        Assert.Equal(count, await Exports());
    }

    [PostgresFact]
    public async Task The_api_enforces_body_limits_unknown_properties_revisions_and_no_store()
    {
        await StartDesigner();
        await SeedLedger();
        var cookie = await AdminCookie();
        // unknown property in the design, oversize body, malformed json
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Post, $"{Base}/designs", new { schemaVersion = 1, baseDefinitionId = "branch-summary", nameAr = "أ", nameEn = "A", columns = new[] { new { key = "code" } }, sql = "select 1" }, cookie)).Status);
        var big = await Send(HttpMethod.Post, $"{Base}/designs", new { schemaVersion = 1, baseDefinitionId = "branch-summary", nameAr = new string('x', 80_000), nameEn = "A", columns = new[] { new { key = "code" } } }, cookie);
        Assert.Equal((HttpStatusCode)413, big.Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Post, $"{Base}/designs", new { }, cookie)).Status);
        var saved = await Save(cookie, BranchDesign());
        var get = await Send(HttpMethod.Get, $"{Base}/designs/{saved.Id}", cookie: cookie);
        Assert.Equal(HttpStatusCode.OK, get.Status);
        Assert.Equal($"\"{saved.Revision}\"", get.Headers.ETag!.Tag);
        Assert.Contains("no-store", get.Headers.CacheControl!.ToString());
        Assert.Equal(64, get.Json.GetProperty("version").GetProperty("sha256").GetString()!.Length);
        // new version: If-Match is mandatory, stale is 412, current works and bumps the revision
        Assert.Equal((HttpStatusCode)428, (await Send(HttpMethod.Post, $"{Base}/designs/{saved.Id}/versions", BranchDesign("V2"), cookie)).Status);
        var v2 = await Send(HttpMethod.Post, $"{Base}/designs/{saved.Id}/versions", BranchDesign("V2"), cookie, ifMatch: $"\"{saved.Revision}\"");
        Assert.Equal(HttpStatusCode.OK, v2.Status);
        Assert.Equal(2, v2.Json.GetProperty("currentVersion").GetInt32());
        Assert.Equal((HttpStatusCode)412, (await Send(HttpMethod.Post, $"{Base}/designs/{saved.Id}/versions", BranchDesign("V3"), cookie, ifMatch: $"\"{saved.Revision}\"")).Status);
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Get, $"{Base}/designs/{saved.Id}?version=1", cookie: cookie)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Get, $"{Base}/designs/{saved.Id}?x=1", cookie: cookie)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Post, $"{Base}/designs/{saved.Id}/run?x=1", new { }, cookie)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Post, $"{Base}/designs/{saved.Id}/run", new { version = 1, evil = true }, cookie)).Status);
        Assert.Contains(DesignAudit, a => a.Kind == Hasm.Infrastructure.Reporting.Designer.DesignAuditKind.VersionAdded);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Post, $"{Base}/designs/{saved.Id}/run", new { })).Status);
    }
}
