using System.Net;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Reporting;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// LW-M6 / P1 (Phase 3.23 a): the branch-summary and cost-centre-summary endpoints over real HTTP and real posted ledger data: authentication, company from the session only, permission before parameter validation (403 before 400),
/// branch- and cost-centre-scoped callers, the separate export permission, an export equal to the screen, the audit record and no-store. Disposable cluster only.
/// </summary>
public class OperationalReportEndpointTests : LedgerReportTestBase
{
    private const string Base = "/api/v1/company/reports";
    private const string Mar = "from=2026-03-01&to=2026-03-31";
    private Guid c1, c2;

    private async Task Seed()
    {
        await StartApi();
        await PrepareReports();
        c1 = Ok(await Centers.CreateAsync(Admin.Id, Company.Id, new CostCenterInput("C1", null, "أ", "One", null, false))).Id;
        c2 = Ok(await Centers.CreateAsync(Admin.Id, Company.Id, new CostCenterInput("C2", null, "ب", "Two", null, false))).Id;
        await Posted(Entry("2026-02-10", Dr(Cash.Id, 400m, branch: B2), Cr(Sales.Id, 400m, branch: B2)));
        await Posted(Entry("2026-03-10", Dr(Cash.Id, 100m), Cr(Sales.Id, 100m)));
        await Posted(Entry("2026-03-11", Dr(Expense.Id, 30m, branch: B2, allocations: [(c1, 10m), (c2, 20m)]), Cr(Cash.Id, 30m)));
        await Draft(Entry("2026-03-12", Dr(Expense.Id, 999m), Cr(Cash.Id, 999m)));     // a draft is in no report
    }

    private Task<long> Exports() => Sql<long>($"SELECT count(*) FROM {Audit_.Table} WHERE {Audit_.EventType} = {ReportAuditEvents.Exported}");

    [PostgresFact]
    public async Task Authentication_company_selection_permission_and_parameter_rules_are_enforced_in_that_order()
    {
        await Seed();
        foreach (var route in new[] { "branch-summary", "cost-center-summary" })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, $"{Base}/{route}?{Mar}")).Status);
            Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, $"{Base}/{route}?{Mar}", cookie: "forged")).Status);
            var noCompany = await SignIn(Admin, selectCompany: false);
            var nc = await Send(HttpMethod.Get, $"{Base}/{route}?{Mar}", cookie: noCompany);
            Assert.Equal((HttpStatusCode.Conflict, "company_not_selected"), (nc.Status, nc.Error));

            var (nobody, _) = await Member([PermissionCatalog.Codes.ItemsView], ScopeKind.Company, null);
            var other = await SignIn(nobody);
            Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, $"{Base}/{route}?{Mar}", cookie: other)).Status);
            Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, $"{Base}/{route}?bogus=1", cookie: other)).Status);   // permission BEFORE validation: no 400 for a caller who may not use the route
            Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, $"{Base}/{route}?{Mar}&format=csv", cookie: other)).Status);

            var cookie = await SignIn(Admin);
            var ok = await Send(HttpMethod.Get, $"{Base}/{route}?{Mar}", cookie: cookie);
            Assert.Equal(HttpStatusCode.OK, ok.Status);
            Assert.Contains("no-store", ok.Headers.CacheControl!.ToString());
            var unknown = await Send(HttpMethod.Get, $"{Base}/{route}?{Mar}&companyId={Guid.NewGuid()}", cookie: cookie);          // the company comes from the session, never from the request
            Assert.Equal((HttpStatusCode.BadRequest, "invalid_request"), (unknown.Status, unknown.Error));
            Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Get, $"{Base}/{route}?from=2026-13-01&to=2026-03-31", cookie: cookie)).Status);
            Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Get, $"{Base}/{route}?from=2026-03-01", cookie: cookie)).Status);       // both dates are required
            Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Get, $"{Base}/{route}?from=2026-03-31&to=2026-03-01", cookie: cookie)).Status);
            Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Get, $"{Base}/{route}?{Mar}&branchId=not-a-guid", cookie: cookie)).Status);
            Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Get, $"{Base}/{route}?{Mar}&lang=fr", cookie: cookie)).Status);
            Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Get, $"{Base}/{route}?{Mar}&format=ods", cookie: cookie)).Status);
        }
    }

    [PostgresFact]
    public async Task The_branch_summary_screen_equals_the_engine_and_a_branch_viewer_sees_only_the_granted_branch()
    {
        await Seed();
        var cookie = await SignIn(Admin);
        var r = await Send(HttpMethod.Get, $"{Base}/branch-summary?{Mar}", cookie: cookie);
        Assert.Equal(HttpStatusCode.OK, r.Status);
        Assert.Equal("branch", r.Json.GetProperty("dimension").GetString());
        var engine = Ok(await RMg.BranchSummaryAsync(Admin.Id, Company.Id, new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31), null, false));
        Assert.Equal(engine.Rows.Count, r.Json.GetProperty("rows").GetArrayLength());
        Assert.Equal(engine.TotalDebit.ToString("0.0000"), r.Json.GetProperty("totals").GetProperty("debit").GetString());
        var b2 = r.Json.GetProperty("rows").EnumerateArray().Single(x => x.GetProperty("id").GetGuid() == B2);
        Assert.Equal(("0.0000", "30.0000", "0.0000", "30.0000"), (b2.GetProperty("opening").GetString(), b2.GetProperty("debit").GetString(), b2.GetProperty("credit").GetString(), b2.GetProperty("closing").GetString()));
        var onlyB2 = await Send(HttpMethod.Get, $"{Base}/branch-summary?{Mar}&branchId={B2}", cookie: cookie);
        Assert.Equal([B2], onlyB2.Json.GetProperty("rows").EnumerateArray().Select(x => x.GetProperty("id").GetGuid()));

        string[] view = [PermissionCatalog.Codes.LedgerReportsView];
        var (branchViewer, _) = await Member(view, ScopeKind.Branch, B2);
        var bv = await SignIn(branchViewer);
        var seen = await Send(HttpMethod.Get, $"{Base}/branch-summary?{Mar}", cookie: bv);
        Assert.Equal(HttpStatusCode.OK, seen.Status);
        Assert.Equal([B2], seen.Json.GetProperty("rows").EnumerateArray().Select(x => x.GetProperty("id").GetGuid()));              // never the other branch
        Assert.Equal("30.0000", seen.Json.GetProperty("totals").GetProperty("debit").GetString());                                  // the total never includes the hidden branch
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, $"{Base}/branch-summary?{Mar}&branchId={Main}", cookie: bv)).Status);

        var (ccViewer, _) = await Member(view, ScopeKind.CostCenter, c2);
        var cv = await SignIn(ccViewer);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, $"{Base}/branch-summary?{Mar}", cookie: cv)).Status);    // it names branches: refused to a cost-centre-only viewer
    }

    [PostgresFact]
    public async Task The_cost_centre_summary_counts_only_allocations_and_a_cost_centre_viewer_sees_only_the_granted_centre()
    {
        await Seed();
        var cookie = await SignIn(Admin);
        var all = await Send(HttpMethod.Get, $"{Base}/cost-center-summary?{Mar}", cookie: cookie);
        Assert.Equal(HttpStatusCode.OK, all.Status);
        Assert.Equal("costcenter", all.Json.GetProperty("dimension").GetString());
        var rows = all.Json.GetProperty("rows").EnumerateArray().ToDictionary(x => x.GetProperty("id").GetGuid(), x => x.GetProperty("debit").GetString());
        Assert.Equal(("10.0000", "20.0000"), (rows[c1], rows[c2]));
        Assert.Equal("30.0000", all.Json.GetProperty("totals").GetProperty("debit").GetString());

        var (ccViewer, _) = await Member([PermissionCatalog.Codes.LedgerReportsView], ScopeKind.CostCenter, c2);
        var cv = await SignIn(ccViewer);
        var seen = await Send(HttpMethod.Get, $"{Base}/cost-center-summary?{Mar}", cookie: cv);
        Assert.Equal(HttpStatusCode.OK, seen.Status);
        Assert.Equal([c2], seen.Json.GetProperty("rows").EnumerateArray().Select(x => x.GetProperty("id").GetGuid()));
        Assert.Equal("20.0000", seen.Json.GetProperty("totals").GetProperty("debit").GetString());
        var narrowed = await Send(HttpMethod.Get, $"{Base}/cost-center-summary?{Mar}&costCenterId={c1}", cookie: cv);                 // asking for a centre outside the grant yields nothing of it
        Assert.DoesNotContain(narrowed.Json.GetProperty("rows").EnumerateArray(), x => x.GetProperty("id").GetGuid() == c1);
    }

    [PostgresFact]
    public async Task An_export_needs_the_separate_export_permission_equals_the_screen_and_is_audited_in_every_format()
    {
        await Seed();
        var (viewer, _) = await Member([PermissionCatalog.Codes.LedgerReportsView], ScopeKind.Company, null);
        var viewCookie = await SignIn(viewer);
        var before = await Exports();
        foreach (var fmt in new[] { "csv", "xlsx", "pdf" })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await Lw6Http.Get(client, $"{Base}/branch-summary?{Mar}&format={fmt}", viewCookie)).Status);      // viewing is not exporting
            Assert.Equal(HttpStatusCode.Forbidden, (await Lw6Http.Get(client, $"{Base}/cost-center-summary?{Mar}&format={fmt}", viewCookie)).Status);
        }
        Assert.Equal(before, await Exports());                                                                                          // a refused export produced no file and no export record

        var cookie = await SignIn(Admin);
        var screen = await Send(HttpMethod.Get, $"{Base}/branch-summary?{Mar}", cookie: cookie);
        var csv = await Lw6Http.Get(client, $"{Base}/branch-summary?{Mar}&format=csv", cookie);
        Assert.Equal(HttpStatusCode.OK, csv.Status);
        Assert.Contains("no-store", csv.CacheControl);
        Assert.Equal($"branch-summary-2026-03-01-2026-03-31.csv", csv.Disposition);
        var lines = Lw6Http.CsvRows(csv);
        Assert.Equal(new[] { "Code", "Name (ar)", "Name (en)", "Opening", "Debit", "Credit", "Closing" }, lines[0]);
        var rows = screen.Json.GetProperty("rows").EnumerateArray().ToList();
        Assert.Equal(rows.Count + 2, lines.Count);                                                                                      // header + one line per branch + the total line
        foreach (var row in rows)
        {
            var line = lines.Single(l => l[0] == row.GetProperty("code").GetString());
            Assert.Equal(new[] { row.GetProperty("opening").GetString(), row.GetProperty("debit").GetString(), row.GetProperty("credit").GetString(), row.GetProperty("closing").GetString() }, line[3..7]);   // exact same figures
        }
        Assert.Equal(screen.Json.GetProperty("totals").GetProperty("closing").GetString(), lines[^1][6]);

        var xlsx = await Lw6Http.Get(client, $"{Base}/cost-center-summary?{Mar}&format=xlsx&lang=ar", cookie);
        Assert.Equal((HttpStatusCode.OK, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"), (xlsx.Status, xlsx.ContentType));
        Assert.Equal("PK", System.Text.Encoding.ASCII.GetString(xlsx.Body, 0, 2));
        var pdf = await Lw6Http.Get(client, $"{Base}/branch-summary?{Mar}&format=pdf&lang=en", cookie);
        Assert.Equal((HttpStatusCode.OK, "application/pdf"), (pdf.Status, pdf.ContentType));
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf.Body, 0, 4));
        Assert.Equal(before + 3, await Exports());                                                                                      // one audited export per delivered file
        var narrowedCsv = await Lw6Http.Get(client, $"{Base}/branch-summary?{Mar}&format=csv&columns=code,closing", cookie);
        Assert.Equal(new[] { "Code", "Closing" }, Lw6Http.CsvRows(narrowedCsv)[0]);
        Assert.Equal(HttpStatusCode.BadRequest, (await Lw6Http.Get(client, $"{Base}/branch-summary?{Mar}&format=csv&columns=code,secret", cookie)).Status);   // a column outside the definition is refused
    }

    [PostgresFact]
    public async Task A_branch_viewer_with_the_export_permission_exports_only_the_granted_branch()
    {
        await Seed();
        var (exporter, _) = await Member([PermissionCatalog.Codes.LedgerReportsView, PermissionCatalog.Codes.LedgerReportsExport], ScopeKind.Branch, B2);
        var cookie = await SignIn(exporter);
        var csv = await Lw6Http.Get(client, $"{Base}/branch-summary?{Mar}&format=csv", cookie);
        Assert.Equal(HttpStatusCode.OK, csv.Status);
        var lines = Lw6Http.CsvRows(csv);
        Assert.Equal(3, lines.Count);                                                                                                   // header, the one granted branch, the total
        Assert.DoesNotContain("MAIN", csv.Text);
        Assert.Equal("30.0000", lines[^1][4]);
    }
}
