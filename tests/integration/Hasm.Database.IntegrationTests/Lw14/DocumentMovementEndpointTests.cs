using System.Net;
using System.Text.Json;
using Hasm.Api.Company;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.Purchasing;
using Hasm.Infrastructure.Sales;
using Microsoft.Extensions.DependencyInjection;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using CDA = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentApproval;
using CDS = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentSnapshot;
using CL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentLine;

namespace Hasm.Database.IntegrationTests;

/// <summary>LW-M14 M-A: the document movement report over real HTTP (real sessions and permissions), real PostgreSQL and documents approved through the real services. Disposable cluster only.</summary>
public class DocumentMovementEndpointTests : Lw14TestBase
{
    private const string R = "/api/v1/company/document-reports/movement";
    private static readonly string[] AllCodes = [PermissionCatalog.Codes.CommercialView, PermissionCatalog.Codes.SalesView, PermissionCatalog.Codes.PurchasingView];

    private Guid A, B, C1, C2, Sup, I1, U1, I2, U2, WhA, Approver;
    private CommercialDocumentView S1 = null!, S2 = null!, R1 = null!, P1 = null!, P2 = null!;

    private new Task Start() => StartLw14Async(s => s.AddHasmDocumentMovementReport(), e => e.MapDocumentMovementEndpoints());

    private static decimal Vat(decimal net) => Math.Round(net * 0.16m, 2, MidpointRounding.AwayFromZero);

    /// <summary>S1 sales invoice A (2 x i1, 3 x i2, warehouse A, 2026-06-10); S2 sales invoice B (1 x i1, 2026-06-20); R1 sales return A (1 x i1, 2026-06-15); P1 supplier invoice A (4 x i1 at 5.5, 2026-06-12); P2 purchase return B (1 x i2 at 7, 2026-06-25).</summary>
    private async Task SeedAsync()
    {
        A = await NewBranchId("MA"); B = await NewBranchId("MB"); C1 = await NewCustomerId("MC1"); C2 = await NewCustomerId("MC2"); Sup = await NewSupplier("MS1");
        (I1, U1) = await NewItemAndUnit("MI1"); (I2, U2) = await NewItemAndUnit("MI2"); WhA = await NewWarehouseId("MWA", A); Approver = await NewApprover();
        S1 = await ApprovedSale(SalesDocumentTypes.SalesInvoice, A, C1, Approver, new DateOnly(2026, 6, 10), WhA, (I1, U1, 2m), (I2, U2, 3m));
        S2 = await ApprovedSale(SalesDocumentTypes.SalesInvoice, B, C2, Approver, new DateOnly(2026, 6, 20), null, (I1, U1, 1m));
        R1 = await ApprovedSale(SalesDocumentTypes.SalesReturn, A, C1, Approver, new DateOnly(2026, 6, 15), null, (I1, U1, 1m));
        P1 = await ApprovedPurchase(PurchaseDocumentTypes.SupplierInvoice, A, Sup, Approver, new DateOnly(2026, 6, 12), null, (I1, U1, 4m, 5.5m));
        P2 = await ApprovedPurchase(PurchaseDocumentTypes.PurchaseReturn, B, Sup, Approver, new DateOnly(2026, 6, 25), null, (I2, U2, 1m, 7m));
    }

    private static JsonElement J(string body) => JsonDocument.Parse(body).RootElement.Clone();
    private static JsonElement Total(JsonElement root, string docType) => root.GetProperty("totals").EnumerateArray().Single(t => t.GetProperty("docType").GetString() == docType);
    private async Task<string> CookieOf(string[] codes, Hasm.Infrastructure.Access.ScopeKind scope, Guid? id) => await SignIn(await Holder(codes, scope, id));
    private string Q(string family, string extra = "") => $"{R}?family={family}&from=2026-01-01&to=2026-12-31{extra}";

    [PostgresFact]
    public async Task Unauthenticated_and_malformed_requests_are_refused_without_leaking()
    {
        await Start();
        Assert.Equal(HttpStatusCode.Unauthorized, (await Get(Q("sales"), null)).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Get(Q("sales"), "forged")).Status);
        Assert.Equal(HttpStatusCode.Conflict, (await Get(Q("sales"), await SignIn(Admin, selectCompany: false))).Status);
        var cookie = await CookieOf(AllCodes, ScopeKind.Company, null);
        foreach (var bad in new[] { "&bogus=1", "&partyId=nope", "&itemId=00000000-0000-0000-0000-000000000000", "&groupBy=color", "&view=wide", "&offset=-1", "&limit=0", "&limit=5000", "&from=2026-13-01", "&docType=supplier_invoice", "&family=purchase", "&warehouseId=x", "&partyId=" + Guid.NewGuid() + "&partyId=" + Guid.NewGuid() })
        {
            var r = await Get(Q("sales", bad), cookie);
            Assert.True(r.Status == HttpStatusCode.BadRequest, $"{bad}: {r.Status}");
            Assert.Equal("validation_failed", J(r.Body).GetProperty("error").GetString());
            Assert.DoesNotContain("Exception", r.Body); Assert.DoesNotContain("SELECT", r.Body);
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await Get($"{R}?from=2026-01-01&to=2026-12-31", cookie)).Status);   // family is required
        Assert.Equal(HttpStatusCode.BadRequest, (await Get($"{R}?family=sales&to=2026-12-31", cookie)).Status);
        var ok = await Get(Q("sales"), cookie);
        Assert.Equal(HttpStatusCode.OK, ok.Status);
        Assert.Contains("no-store", ok.Raw.Headers.CacheControl!.ToString());
    }

    [PostgresFact]
    public async Task Totals_equal_an_independent_oracle_and_families_and_returns_are_never_mixed()
    {
        await Start(); await SeedAsync();
        var cookie = await CookieOf(AllCodes, ScopeKind.Company, null);
        var sales = J((await Get(Q("sales", "&limit=1000"), cookie)).Body);
        Assert.True(sales.GetProperty("complete").GetBoolean());
        Assert.Equal("document_date", sales.GetProperty("periodBasis").GetString());
        var inv = Total(sales, "sales_invoice"); var ret = Total(sales, "sales_return");
        Assert.Equal(2, sales.GetProperty("totals").GetArrayLength());   // no purchase type on the sales view
        var netInv = 20m + 30m + 10m; var taxInv = Vat(20m) + Vat(30m) + Vat(10m);
        Assert.Equal((Money(netInv), Money(taxInv), Money(netInv + taxInv), 2, 3, "JOD"), (inv.GetProperty("net").GetString(), inv.GetProperty("tax").GetString(), inv.GetProperty("gross").GetString(), inv.GetProperty("documents").GetInt32(), inv.GetProperty("lines").GetInt32(), inv.GetProperty("currency").GetString()));
        Assert.Equal((Money(10m), Money(Vat(10m)), 1), (ret.GetProperty("net").GetString(), ret.GetProperty("tax").GetString(), ret.GetProperty("documents").GetInt32()));   // returns are NOT netted against invoices
        Assert.Equal(Money(6m), inv.GetProperty("quantity").GetString());
        var rows = sales.GetProperty("rows").EnumerateArray().ToList();
        Assert.Equal(4, rows.Count);
        // total ordering: document date, official number, document id, line number
        var order = rows.Select(r => (r.GetProperty("documentDate").GetString()!, r.GetProperty("officialNumber").GetString()!, r.GetProperty("lineNo").GetInt32())).ToList();
        Assert.Equal(order.OrderBy(x => x.Item1, StringComparer.Ordinal).ThenBy(x => x.Item2, StringComparer.Ordinal).ThenBy(x => x.Item3).ToList(), order);
        Assert.Contains(rows, r => r.GetProperty("documentId").GetGuid() == S1.Id && r.GetProperty("itemId").GetGuid() == I1 && r.GetProperty("warehouseId").GetGuid() == WhA);   // drill-down ids
        Assert.DoesNotContain(rows, r => r.GetProperty("documentId").GetGuid() == P1.Id);

        var purchase = J((await Get(Q("purchase"), cookie)).Body);
        Assert.Equal(2, purchase.GetProperty("totals").GetArrayLength());
        Assert.Equal((Money(22m), Money(0m)), (Total(purchase, "supplier_invoice").GetProperty("net").GetString(), Total(purchase, "supplier_invoice").GetProperty("tax").GetString()));
        Assert.Equal(Money(7m), Total(purchase, "purchase_return").GetProperty("net").GetString());
        Assert.Equal(Money(4m), Total(purchase, "supplier_invoice").GetProperty("quantity").GetString());
    }

    [PostgresFact]
    public async Task Branch_scope_is_applied_before_totals_and_the_family_view_is_required()
    {
        await Start(); await SeedAsync();
        var onlyA = await CookieOf(AllCodes, ScopeKind.Branch, A);
        var sales = J((await Get(Q("sales"), onlyA)).Body);
        Assert.Equal(Money(50m), Total(sales, "sales_invoice").GetProperty("net").GetString());   // S2 (branch B) contributes nothing
        Assert.Equal(1, Total(sales, "sales_invoice").GetProperty("documents").GetInt32());
        Assert.DoesNotContain(S2.Id.ToString(), (await Get(Q("sales"), onlyA)).Body);
        Assert.Equal(Money(22m), Total(J((await Get(Q("purchase"), onlyA)).Body), "supplier_invoice").GetProperty("net").GetString());
        Assert.DoesNotContain(J((await Get(Q("purchase"), onlyA)).Body).GetProperty("totals").EnumerateArray(), t => t.GetProperty("docType").GetString() == "purchase_return");
        // asking for a branch the caller cannot see yields nothing (never the other branch's figures)
        Assert.Equal(0, J((await Get(Q("sales", $"&branchId={B}"), onlyA)).Body).GetProperty("totals").GetArrayLength());
        // sales view only: the purchase family is refused (403); commercial view alone is refused for both
        var salesOnly = await CookieOf([PermissionCatalog.Codes.CommercialView, PermissionCatalog.Codes.SalesView], ScopeKind.Company, null);
        Assert.Equal(HttpStatusCode.OK, (await Get(Q("sales"), salesOnly)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await Get(Q("purchase"), salesOnly)).Status);
        var commercialOnly = await CookieOf([PermissionCatalog.Codes.CommercialView], ScopeKind.Company, null);
        Assert.Equal(HttpStatusCode.Forbidden, (await Get(Q("sales"), commercialOnly)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await Get(Q("purchase"), commercialOnly)).Status);
        var noSales = await CookieOf([PermissionCatalog.Codes.SalesView], ScopeKind.Company, null);
        Assert.Equal(HttpStatusCode.Forbidden, (await Get(Q("sales"), noSales)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await Get(Q("sales"), await SignIn(Admin))).Status);   // the administrator preset holds none of these codes
    }

    [PostgresFact]
    public async Task Every_filter_narrows_the_result_and_the_period_is_the_inclusive_document_date()
    {
        await Start(); await SeedAsync();
        var cookie = await CookieOf(AllCodes, ScopeKind.Company, null);
        async Task<JsonElement> Run(string family, string extra, string range = "from=2026-01-01&to=2026-12-31") => J((await Get($"{R}?family={family}&{range}{extra}&limit=1000", cookie)).Body);
        Assert.Equal(Money(50m), Total(await Run("sales", $"&partyId={C1}&docType=sales_invoice"), "sales_invoice").GetProperty("net").GetString());
        Assert.Equal(Money(10m), Total(await Run("sales", $"&partyId={C2}"), "sales_invoice").GetProperty("net").GetString());
        Assert.Equal(Money(30m), Total(await Run("sales", $"&itemId={I1}&docType=sales_invoice"), "sales_invoice").GetProperty("net").GetString());   // 20 + 10
        Assert.Equal(Money(30m), Total(await Run("sales", $"&itemId={I2}"), "sales_invoice").GetProperty("net").GetString());
        var group = await Sql<Guid>($"SELECT {Hasm.Infrastructure.CompanyDatabase.CompanySchema.Item.GroupId} FROM {Hasm.Infrastructure.CompanyDatabase.CompanySchema.Item.Table} WHERE {Hasm.Infrastructure.CompanyDatabase.CompanySchema.Item.Id} = '{I2}'");
        Assert.Equal(Money(30m), Total(await Run("sales", $"&itemGroupId={group}"), "sales_invoice").GetProperty("net").GetString());
        var wh = await Run("sales", $"&warehouseId={WhA}");
        Assert.Equal(Money(50m), Total(wh, "sales_invoice").GetProperty("net").GetString());
        Assert.Equal(1, wh.GetProperty("totals").GetArrayLength());
        Assert.Equal(Money(10m), Total(await Run("sales", $"&branchId={B}"), "sales_invoice").GetProperty("net").GetString());
        Assert.Equal(1, (await Run("sales", "&docType=sales_return")).GetProperty("totals").GetArrayLength());
        // the period is the DOCUMENT date, inclusive: 2026-06-10 is S1's date
        Assert.Equal(1, Total(await Run("sales", "&docType=sales_invoice", "from=2026-06-10&to=2026-06-10"), "sales_invoice").GetProperty("documents").GetInt32());
        Assert.Equal(0, (await Run("sales", "", "from=2026-06-11&to=2026-06-14")).GetProperty("totals").GetArrayLength());
        Assert.Equal(1, Total(await Run("sales", "&docType=sales_invoice", "from=2026-06-20&to=2026-06-20"), "sales_invoice").GetProperty("documents").GetInt32());
        Assert.Equal((HttpStatusCode.BadRequest, "invalid_range"), await Range("from=2026-06-20&to=2026-06-10", cookie));
    }

    private async Task<(HttpStatusCode, string)> Range(string range, string cookie)
    {
        var r = await Get($"{R}?family=sales&{range}", cookie);
        return (r.Status, J(r.Body).GetProperty("fields")[0].GetProperty("code").GetString()!);
    }

    [PostgresFact]
    public async Task Grouping_subtotals_sum_to_the_totals_and_pages_concatenate_to_the_whole_result()
    {
        await Start(); await SeedAsync();
        var cookie = await CookieOf(AllCodes, ScopeKind.Company, null);
        foreach (var by in new[] { "party", "item", "itemGroup", "warehouse", "branch" })
        {
            var s = J((await Get(Q("sales", $"&groupBy={by}&view=summary&limit=1000"), cookie)).Body);
            var groups = s.GetProperty("groups").EnumerateArray().ToList();
            foreach (var dt in new[] { "sales_invoice", "sales_return" })
            {
                var sum = groups.Where(g => g.GetProperty("docType").GetString() == dt).Sum(g => decimal.Parse(g.GetProperty("net").GetString()!, System.Globalization.CultureInfo.InvariantCulture));
                Assert.Equal(decimal.Parse(Total(s, dt).GetProperty("net").GetString()!, System.Globalization.CultureInfo.InvariantCulture), sum);
            }
            Assert.Equal("live", s.GetProperty("itemGroupClassification").GetString());
        }
        var byParty = J((await Get(Q("sales", "&groupBy=party&view=summary&docType=sales_invoice"), cookie)).Body).GetProperty("groups").EnumerateArray().ToDictionary(g => g.GetProperty("key").GetString()!, g => g.GetProperty("net").GetString()!);
        Assert.Equal((Money(50m), Money(10m)), (byParty[C1.ToString()], byParty[C2.ToString()]));
        // paging: pages of 1 concatenate to the unpaged list, in the same order
        var all = J((await Get(Q("sales", "&limit=1000"), cookie)).Body).GetProperty("rows").EnumerateArray().Select(r => (r.GetProperty("documentId").GetGuid(), r.GetProperty("lineNo").GetInt32())).ToList();
        var paged = new List<(Guid, int)>();
        for (var off = 0; off < 6; off++)
            paged.AddRange(J((await Get(Q("sales", $"&limit=1&offset={off}"), cookie)).Body).GetProperty("rows").EnumerateArray().Select(r => (r.GetProperty("documentId").GetGuid(), r.GetProperty("lineNo").GetInt32())));
        Assert.Equal(all, paged);
        Assert.Equal(4, J((await Get(Q("sales", "&limit=1"), cookie)).Body).GetProperty("total").GetInt32());
    }

    [PostgresFact]
    public async Task A_document_whose_sealed_snapshot_fails_verification_is_excluded_and_the_report_says_it_is_incomplete()
    {
        await Start(); await SeedAsync();
        var cookie = await CookieOf(AllCodes, ScopeKind.Company, null);
        await Sql($"ALTER TABLE {CD.Table} DISABLE TRIGGER USER; UPDATE {CD.Table} SET {CDA.TaxHash} = repeat('a', 64) WHERE {CD.Id} = '{S2.Id}'; ALTER TABLE {CD.Table} ENABLE TRIGGER USER;");
        var s = J((await Get(Q("sales"), cookie)).Body);
        Assert.False(s.GetProperty("complete").GetBoolean());
        Assert.Equal([S2.Id], s.GetProperty("unverifiedDocumentIds").EnumerateArray().Select(x => x.GetGuid()).ToList());
        Assert.Equal(Money(50m), Total(s, "sales_invoice").GetProperty("net").GetString());   // S2 is in no figure
        // a tampered line net is detected too (the tax snapshot and the pricing snapshot no longer agree with the stored column)
        await Sql($"ALTER TABLE {CL.Table} DISABLE TRIGGER USER; UPDATE {CL.Table} SET {CDS.LineNet} = {CDS.LineNet} + 1 WHERE {CL.DocumentId} = '{P1.Id}'; ALTER TABLE {CL.Table} ENABLE TRIGGER USER;");
        var p = J((await Get(Q("purchase"), cookie)).Body);
        Assert.False(p.GetProperty("complete").GetBoolean());
        Assert.Equal([P1.Id], p.GetProperty("unverifiedDocumentIds").EnumerateArray().Select(x => x.GetGuid()).ToList());
        Assert.DoesNotContain(p.GetProperty("totals").EnumerateArray(), t => t.GetProperty("docType").GetString() == "supplier_invoice");
        // a tampered pricing snapshot of a sales line is detected as well
        await Sql($"ALTER TABLE {CL.Table} DISABLE TRIGGER USER; UPDATE {CL.Table} SET {CDS.PricingHash} = repeat('b', 64) WHERE {CL.DocumentId} = '{R1.Id}'; ALTER TABLE {CL.Table} ENABLE TRIGGER USER;");
        var s2 = J((await Get(Q("sales"), cookie)).Body);
        Assert.Contains(R1.Id, s2.GetProperty("unverifiedDocumentIds").EnumerateArray().Select(x => x.GetGuid()));
        Assert.DoesNotContain(s2.GetProperty("totals").EnumerateArray(), t => t.GetProperty("docType").GetString() == "sales_return");
    }

    [PostgresFact]
    public async Task Exports_are_complete_audited_and_nothing_else_is_written_and_two_runs_are_identical()
    {
        await Start(); await SeedAsync();
        // C1b (D-638): csv/xlsx/pdf need company.documentreports.export in addition to the view permissions; json does not.
        var viewOnly = await CookieOf(AllCodes, ScopeKind.Company, null);
        Assert.Equal(HttpStatusCode.OK, (await Get(Q("sales"), viewOnly)).Status);
        foreach (var f in new[] { "csv", "xlsx", "pdf" }) Assert.Equal(HttpStatusCode.Forbidden, (await Get(Q("sales", $"&format={f}"), viewOnly)).Status);
        var cookie = await CookieOf([.. AllCodes, "company.documentreports.export"], ScopeKind.Company, null);
        var docs = await DocCount(); var auditBefore = await Sql<long>($"SELECT count(*) FROM {Audit_.Table}");
        var first = await Get(Q("sales", "&limit=1000"), cookie); var second = await Get(Q("sales", "&limit=1000"), cookie);
        Assert.Equal(first.Body, second.Body);   // deterministic
        Assert.Equal((docs, auditBefore), (await DocCount(), await Sql<long>($"SELECT count(*) FROM {Audit_.Table}")));   // a JSON read writes nothing
        var csv = await Get(Q("sales", "&format=csv&groupBy=party"), cookie);
        Assert.Equal(HttpStatusCode.OK, csv.Status);
        Assert.Contains("text/csv", csv.Raw.Content.Headers.ContentType!.ToString());
        Assert.Contains("Document type", csv.Body);
        Assert.Contains(S1.OfficialNumber!, csv.Body); Assert.Contains(R1.OfficialNumber!, csv.Body); Assert.DoesNotContain(P1.Id.ToString(), csv.Body);
        var xlsx = await Get(Q("sales", "&format=xlsx"), cookie); Assert.Equal(HttpStatusCode.OK, xlsx.Status); Assert.Equal((byte)'P', xlsx.Bytes[0]);
        var pdf = await Get(Q("sales", "&format=pdf&view=summary&groupBy=item&lang=ar"), cookie); Assert.Equal(HttpStatusCode.OK, pdf.Status); Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(pdf.Bytes, 0, 4));
        Assert.Equal(3L, await Events(1110));   // one audited export event per export; nothing else is written
        Assert.Equal(docs, await DocCount());
        Assert.Equal(HttpStatusCode.BadRequest, (await Get(Q("sales", "&format=docx"), cookie)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await Get(Q("sales", "&format=csv"), await SignIn(Admin))).Status);   // no export without the view permissions
    }
}
