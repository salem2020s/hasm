using System.Net;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.Reporting;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using CDA = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentApproval;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// LW-M6 / P1 (Phase 3.23 b): the tax-report endpoint over real HTTP and real sealed snapshots of approved documents: authentication, permission before validation, branch-scoped viewers, an unverifiable snapshot excluded and announced,
/// an export equal to the screen, the engine-only authorization (no extra export code exists), the unknown-parameter rule and no-store. Disposable cluster only.
/// </summary>
public class OperationalTaxReportEndpointTests : PurchaseTestBase
{
    private const string Base = "/api/v1/company/reports/tax-report";
    private const string Year = "from=2026-01-01&to=2026-12-31";
    private Guid a, b;
    private CommercialDocumentView docA = null!, docB = null!;

    private Task Unguarded(string update) => Sql($"ALTER TABLE {CD.Table} DISABLE TRIGGER USER; {update}; ALTER TABLE {CD.Table} ENABLE TRIGGER USER");

    private async Task Seed()
    {
        await StartApi(configure: s => s.ConfigureServices(RegisterTestType));
        await ComposeAsync();
        a = await NewBranchId("BA"); b = await NewBranchId("BB");
        var party = await NewCustomerId("C1"); var (item, unit) = await NewItemAndUnit("TX1");
        var approver = await NewApprover();
        docA = await NewApproved(a, party, "tax-ep-key-000001", approver, CommercialTestType.Name, (item, unit, 2m));
        docB = await NewApproved(b, party, "tax-ep-key-000002", approver, CommercialTestType.Name, (item, unit, 3m));
        await NewDraft(a, party, item, unit, "tax-ep-key-000003");                         // a draft never counts
    }

    private async Task<string> Cookie(string[] permissions) => await SignIn(await PHolder(permissions, ScopeKind.Company, null));

    [PostgresFact]
    public async Task Authentication_permission_and_parameters_are_enforced_in_that_order()
    {
        await Seed();
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, $"{Base}?{Year}")).Status);
        var noCompany = await SignIn(Admin, selectCompany: false);
        Assert.Equal("company_not_selected", (await Send(HttpMethod.Get, $"{Base}?{Year}", cookie: noCompany)).Error);
        var noTax = await Cookie([PermissionCatalog.Codes.CommercialView]);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, $"{Base}?{Year}", cookie: noTax)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, $"{Base}?nonsense=1", cookie: noTax)).Status);              // 403 before 400
        var noDocs = await Cookie([PermissionCatalog.Codes.TaxView]);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, $"{Base}?{Year}", cookie: noDocs)).Status);                  // the tax view alone is not enough: the documents' own view applies
        var full = await Cookie([PermissionCatalog.Codes.TaxView, PermissionCatalog.Codes.CommercialView]);
        var ok = await Send(HttpMethod.Get, $"{Base}?{Year}", cookie: full);
        Assert.Equal(HttpStatusCode.OK, ok.Status);
        Assert.Contains("no-store", ok.Headers.CacheControl!.ToString());
        foreach (var bad in new[] { $"{Year}&companyId={Guid.NewGuid()}", "from=2026-01-01", "from=2026-02-01&to=2026-01-01", $"{Year}&docType=a%3Bdrop", $"{Year}&docType={new string('a', 41)}", $"{Year}&branchId=x", $"{Year}&format=ods", $"{Year}&lang=fr" })
            Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Get, $"{Base}?{bad}", cookie: full)).Status);
        var unknown = await Send(HttpMethod.Get, $"{Base}?{Year}&companyId={Guid.NewGuid()}", cookie: full);
        Assert.Equal("invalid_request", unknown.Error);
    }

    [PostgresFact]
    public async Task The_screen_lists_sealed_figures_branch_viewers_see_their_branch_and_a_tampered_snapshot_is_excluded_and_listed()
    {
        await Seed();
        var full = await Cookie([PermissionCatalog.Codes.TaxView, PermissionCatalog.Codes.CommercialView]);
        var r = await Send(HttpMethod.Get, $"{Base}?{Year}", cookie: full);
        Assert.Equal(2, r.Json.GetProperty("includedDocuments").GetInt32());
        Assert.Empty(r.Json.GetProperty("excludedDocumentIds").EnumerateArray());
        var total = r.Json.GetProperty("totals").EnumerateArray().Single();
        Assert.Equal(((docA.TotalTax!.Value + docB.TotalTax!.Value).ToString("0.0000"), (docA.TotalNet!.Value + docB.TotalNet!.Value).ToString("0.0000"), 2),(total.GetProperty("tax").GetString(), total.GetProperty("net").GetString(), total.GetProperty("documents").GetInt32()));
        Assert.Equal(CommercialTestType.Name, total.GetProperty("docType").GetString());
        Assert.Equal(0, (await Send(HttpMethod.Get, $"{Base}?from=2025-01-01&to=2025-12-31", cookie: full)).Json.GetProperty("totals").GetArrayLength());
        Assert.Equal(1, (await Send(HttpMethod.Get, $"{Base}?{Year}&docType={CommercialTestType.Name}&branchId={a}", cookie: full)).Json.GetProperty("includedDocuments").GetInt32());

        // company-wide tax view, document view limited to branch A: only branch A documents; another user's grant on branch B never widens it
        var limited = await PHolder([PermissionCatalog.Codes.TaxView], ScopeKind.Company, null);
        await PHolder([PermissionCatalog.Codes.CommercialView], ScopeKind.Branch, a, limited);
        var scoped = await Send(HttpMethod.Get, $"{Base}?{Year}", cookie: await SignIn(limited));
        Assert.Equal(HttpStatusCode.OK, scoped.Status);
        Assert.Equal(1, scoped.Json.GetProperty("includedDocuments").GetInt32());
        Assert.Equal(docA.TotalTax!.Value.ToString("0.0000"), scoped.Json.GetProperty("totals").EnumerateArray().Single().GetProperty("tax").GetString());
        // a user holding the tax view only on one branch does not hold the company-wide tax view the engine requires: refused, never widened
        var branchTax = await PHolder([PermissionCatalog.Codes.TaxView, PermissionCatalog.Codes.CommercialView], ScopeKind.Branch, a);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, $"{Base}?{Year}", cookie: await SignIn(branchTax))).Status);

        // tamper with the stored hash of document B: it is excluded from the figures, listed by id on the screen, announced by a count in the export
        await Unguarded($"UPDATE {CD.Table} SET {CDA.TaxHash} = '{new string('d', 64)}' WHERE {CD.Id} = '{docB.Id}'");
        var after = await Send(HttpMethod.Get, $"{Base}?{Year}", cookie: full);
        Assert.Equal(1, after.Json.GetProperty("includedDocuments").GetInt32());
        Assert.Equal([docB.Id], after.Json.GetProperty("excludedDocumentIds").EnumerateArray().Select(x => x.GetGuid()));
        Assert.Equal(docA.TotalTax!.Value.ToString("0.0000"), after.Json.GetProperty("totals").EnumerateArray().Single().GetProperty("tax").GetString());
    }

    [PostgresFact]
    public async Task The_export_equals_the_screen_announces_exclusions_by_count_and_is_audited()
    {
        await Seed();
        var full = await Cookie([PermissionCatalog.Codes.TaxView, PermissionCatalog.Codes.CommercialView]);
        await Unguarded($"UPDATE {CD.Table} SET {CDA.TaxHash} = '{new string('d', 64)}' WHERE {CD.Id} = '{docB.Id}'");
        var screen = await Send(HttpMethod.Get, $"{Base}?{Year}", cookie: full);
        var before = await Sql<long>($"SELECT count(*) FROM {Audit_.Table} WHERE {Audit_.EventType} = {ReportAuditEvents.Exported}");
        var csv = await Lw6Http.Get(client, $"{Base}?{Year}&format=csv", full);
        Assert.Equal(HttpStatusCode.OK, csv.Status);
        Assert.Contains("no-store", csv.CacheControl);
        Assert.Equal("tax-report-2026-01-01-2026-12-31.csv", csv.Disposition);
        var lines = Lw6Http.CsvRows(csv);
        Assert.Equal("Document type", lines[0][0]);
        var rows = screen.Json.GetProperty("rows").EnumerateArray().ToList();
        Assert.NotEmpty(rows);
        var detail = lines.Where(l => l[0] == CommercialTestType.Name && l.Length >= 8 && l[3] != "TOTAL").ToList();
        Assert.Equal(rows.Count, detail.Count);
        Assert.Equal(rows[0].GetProperty("amount").GetString(), detail[0][7]);                                                           // the same exact figure as the screen
        Assert.Contains("1 document(s) were excluded", csv.Text);                                                                       // the count is announced in the file ...
        Assert.DoesNotContain(docB.Id.ToString(), csv.Text);                                                                            // ... never the document id
        var pdf = await Lw6Http.Get(client, $"{Base}?{Year}&format=pdf&lang=ar", full);
        Assert.Equal(HttpStatusCode.OK, pdf.Status);
        Assert.Equal("application/pdf", pdf.ContentType);
        var x = await Lw6Http.Get(client, $"{Base}?{Year}&format=xlsx", full);
        Assert.Equal(HttpStatusCode.OK, x.Status);
        Assert.Equal(before + 3, await Sql<long>($"SELECT count(*) FROM {Audit_.Table} WHERE {Audit_.EventType} = {ReportAuditEvents.Exported}"));
        // the engine's own authorization applies to the export too
        var noDocs = await Cookie([PermissionCatalog.Codes.TaxView]);
        Assert.Equal(HttpStatusCode.Forbidden, (await Lw6Http.Get(client, $"{Base}?{Year}&format=csv", noDocs)).Status);
    }
}
