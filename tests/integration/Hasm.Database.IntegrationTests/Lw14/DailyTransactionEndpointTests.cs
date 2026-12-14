using System.Net;
using System.Text.Json;
using Hasm.Api.Company;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.Parties;
using Hasm.Infrastructure.Purchasing;
using Hasm.Infrastructure.Sales;
using Microsoft.Extensions.DependencyInjection;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using CDA = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentApproval;
using CDS = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentSnapshot;
using CL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentLine;

namespace Hasm.Database.IntegrationTests;

/// <summary>LW-M14 M-B: the daily transaction report over real HTTP, real sessions and real PostgreSQL (documents in every status created through the real services). Disposable cluster only.</summary>
public class DailyTransactionEndpointTests : Lw14TestBase
{
    private const string R = "/api/v1/company/document-reports/daily-transactions";
    private static readonly string[] AllCodes = [PermissionCatalog.Codes.CommercialView, PermissionCatalog.Codes.SalesView, PermissionCatalog.Codes.PurchasingView];

    private Guid A, B, C1, C2, Sup, I1, U1, I2, U2, WhA, Approver, Rep;
    private CommercialDocumentView S1 = null!, S2 = null!, R1 = null!, P1 = null!, P2 = null!, Draft = null!, Submitted = null!, Cancelled = null!, Rejected = null!;

    private new Task Start() => StartLw14Async(s => s.AddHasmDailyTransactionReport(), e => e.MapDailyTransactionEndpoints());

    private async Task SeedAsync()
    {
        A = await NewBranchId("DA"); B = await NewBranchId("DB"); C1 = await NewCustomerId("DC1"); C2 = await NewCustomerId("DC2"); Sup = await NewSupplier("DS1");
        (I1, U1) = await NewItemAndUnit("DI1"); (I2, U2) = await NewItemAndUnit("DI2"); WhA = await NewWarehouseId("DWA", A); Approver = await NewApprover();
        Rep = Ok(await Roles.CreateRepresentativeAsync(Admin.Id, Company.Id, new SalesRepresentativeInput("DR1", "مندوب", "Rep 1", null))).Id;
        S1 = await ApproveDraft(await DraftSale(SalesDocumentTypes.SalesInvoice, A, C1, new DateOnly(2026, 6, 10), WhA, Rep, (I1, U1, 2m), (I2, U2, 3m)), Approver);
        S2 = await ApprovedSale(SalesDocumentTypes.SalesInvoice, B, C2, Approver, new DateOnly(2026, 6, 20), null, (I1, U1, 1m));
        R1 = await ApproveDraft(await DraftSale(SalesDocumentTypes.SalesReturn, A, C1, new DateOnly(2026, 6, 15), null, Rep, (I1, U1, 1m)), Approver);
        P1 = await ApprovedPurchase(PurchaseDocumentTypes.SupplierInvoice, A, Sup, Approver, new DateOnly(2026, 6, 12), null, (I1, U1, 4m, 5.5m));
        P2 = await ApprovedPurchase(PurchaseDocumentTypes.PurchaseReturn, B, Sup, Approver, new DateOnly(2026, 6, 25), null, (I2, U2, 1m, 7m));
        Draft = await DraftSale(SalesDocumentTypes.SalesInvoice, A, C1, new DateOnly(2026, 6, 11), null, Rep, (I1, U1, 5m));
        Submitted = await SubmitDraft(await DraftSale(SalesDocumentTypes.SalesInvoice, A, C1, new DateOnly(2026, 6, 12), null, null, (I1, U1, 6m)));
        var toCancel = await DraftSale(SalesDocumentTypes.SalesInvoice, A, C2, new DateOnly(2026, 6, 13), null, null, (I1, U1, 7m));
        Cancelled = Ok(await FDocs.CancelAsync(Admin.Id, Company.Id, toCancel.Id, toCancel.Revision, "test cancel"));
        var toReject = await SubmitDraft(await DraftSale(SalesDocumentTypes.SalesInvoice, A, C2, new DateOnly(2026, 6, 14), null, null, (I1, U1, 8m)));
        Rejected = Ok(await FDocs.RejectAsync(Approver, Company.Id, toReject.Id, toReject.Revision, "test reject"));
    }

    private static JsonElement J(string body) => JsonDocument.Parse(body).RootElement.Clone();
    private async Task<JsonElement> Run(string cookie, string query) { var r = await Get($"{R}?from=2026-01-01&to=2026-12-31&limit=1000{query}", cookie); Assert.True(r.Status == HttpStatusCode.OK, r.Body); return J(r.Body); }
    private static List<Guid> Ids(JsonElement j) => [.. j.GetProperty("documents").EnumerateArray().Select(d => d.GetProperty("documentId").GetGuid())];
    private static JsonElement Summary(JsonElement j, string docType) => j.GetProperty("summary").EnumerateArray().Single(s => s.GetProperty("docType").GetString() == docType);

    [PostgresFact]
    public async Task Unauthenticated_malformed_and_unauthorized_requests_are_refused()
    {
        await Start();
        Assert.Equal(HttpStatusCode.Unauthorized, (await Get($"{R}?from=2026-01-01&to=2026-12-31", null)).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Get($"{R}?from=2026-01-01&to=2026-12-31", "forged")).Status);
        Assert.Equal(HttpStatusCode.Conflict, (await Get($"{R}?from=2026-01-01&to=2026-12-31", await SignIn(Admin, selectCompany: false))).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await Get($"{R}?from=2026-01-01&to=2026-12-31", await SignIn(Admin))).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await Get($"{R}?from=2026-01-01&to=2026-12-31", await SignIn(await Holder([PermissionCatalog.Codes.CommercialView], ScopeKind.Company, null)))).Status);
        var cookie = await SignIn(await Holder(AllCodes, ScopeKind.Company, null));
        foreach (var bad in new[] { "&bogus=1", "&status=weird", "&docType=quotation", "&partyId=x", "&representativeId=x", "&branchId=x", "&warehouseId=x", "&offset=-1", "&limit=0", "&limit=5000", "&from=2026-02-30", "&status=draft&status=all", "&docType=supplier_invoice&representativeId=" + Guid.NewGuid(), "&columns=a", "&lang=ar" })
        {
            var r = await Get($"{R}?from=2026-01-01&to=2026-12-31{bad}", cookie);
            Assert.True(r.Status == HttpStatusCode.BadRequest, $"{bad}: {r.Status}");
            Assert.Equal("validation_failed", J(r.Body).GetProperty("error").GetString());
        }
        Assert.Equal("representativeId", J((await Get($"{R}?from=2026-01-01&to=2026-12-31&docType=supplier_invoice&representativeId={Guid.NewGuid()}", cookie)).Body).GetProperty("fields")[0].GetProperty("field").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await Get($"{R}?from=2026-06-30&to=2026-06-01", cookie)).Status);
        var ok = await Get($"{R}?from=2026-01-01&to=2026-12-31", cookie);
        Assert.Equal(HttpStatusCode.OK, ok.Status); Assert.Contains("no-store", ok.Raw.Headers.CacheControl!.ToString());
    }

    [PostgresFact]
    public async Task The_default_is_approved_documents_in_chronological_order_and_the_summary_equals_the_sum_of_the_listed_documents()
    {
        await Start(); await SeedAsync();
        var cookie = await SignIn(await Holder(AllCodes, ScopeKind.Company, null));
        var j = await Run(cookie, "");
        Assert.Equal("approved", j.GetProperty("status").GetString());
        Assert.Equal("document_date", j.GetProperty("periodBasis").GetString());
        var docs = j.GetProperty("documents").EnumerateArray().ToList();
        Assert.Equal([S1.Id, P1.Id, R1.Id, S2.Id, P2.Id], Ids(j));   // by document date (06-10, 06-12, 06-15, 06-20, 06-25), never by creation order
        Assert.All(docs, d => { Assert.False(d.GetProperty("provisional").GetBoolean()); Assert.Equal("approved", d.GetProperty("status").GetString()); });
        Assert.Equal(0, j.GetProperty("provisionalDocuments").GetInt32());
        // independent oracle for the document totals and the summary
        var inv = docs.Where(d => d.GetProperty("docType").GetString() == "sales_invoice").ToList();
        decimal Sum(IEnumerable<JsonElement> es, string f) => es.Sum(e => decimal.Parse(e.GetProperty(f).GetString()!, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(60m, Sum(inv, "net")); Assert.Equal(Money(Sum(inv, "net")), Summary(j, "sales_invoice").GetProperty("net").GetString());
        Assert.Equal(Money(Sum(inv, "tax")), Summary(j, "sales_invoice").GetProperty("tax").GetString());
        Assert.Equal(Money(Sum(inv, "gross")), Summary(j, "sales_invoice").GetProperty("gross").GetString());
        Assert.Equal(2, Summary(j, "sales_invoice").GetProperty("documents").GetInt32());
        Assert.Equal(Money(10m), Summary(j, "sales_return").GetProperty("net").GetString());   // returns are a separate row, never netted
        Assert.Equal(Money(22m), Summary(j, "supplier_invoice").GetProperty("net").GetString());
        Assert.Equal(Money(7m), Summary(j, "purchase_return").GetProperty("net").GetString());
        Assert.Equal(4, j.GetProperty("summary").GetArrayLength());
    }

    [PostgresFact]
    public async Task Other_statuses_appear_only_when_asked_marked_provisional_with_null_totals_and_never_in_the_summary()
    {
        await Start(); await SeedAsync();
        var cookie = await SignIn(await Holder(AllCodes, ScopeKind.Company, null));
        var approvedSummary = (await Run(cookie, "")).GetProperty("summary").GetRawText();
        foreach (var (status, doc) in new[] { ("draft", Draft.Id), ("submitted", Submitted.Id), ("cancelled", Cancelled.Id), ("rejected", Rejected.Id) })
        {
            var j = await Run(cookie, $"&status={status}");
            Assert.Equal([doc], Ids(j));
            var d = j.GetProperty("documents")[0];
            Assert.True(d.GetProperty("provisional").GetBoolean()); Assert.Equal(status, d.GetProperty("status").GetString());
            Assert.Equal(JsonValueKind.Null, d.GetProperty("net").ValueKind); Assert.Equal(JsonValueKind.Null, d.GetProperty("tax").ValueKind); Assert.Equal(JsonValueKind.Null, d.GetProperty("gross").ValueKind);
            Assert.Equal(0, j.GetProperty("summary").GetArrayLength());   // a provisional document never contributes to the summary
            Assert.Equal(1, j.GetProperty("provisionalDocuments").GetInt32());
        }
        var all = await Run(cookie, "&status=all");
        Assert.Equal(9, all.GetProperty("total").GetInt32());
        Assert.Equal(4, all.GetProperty("provisionalDocuments").GetInt32());
        Assert.Equal(approvedSummary, all.GetProperty("summary").GetRawText());   // the summary of 'all' equals the summary of 'approved'
        Assert.Equal(4, all.GetProperty("documents").EnumerateArray().Count(d => d.GetProperty("provisional").GetBoolean()));
        Assert.Equal(Cancelled.Id, all.GetProperty("documents").EnumerateArray().Single(d => d.GetProperty("status").GetString() == "cancelled").GetProperty("documentId").GetGuid());
        Assert.DoesNotContain(all.GetProperty("documents").EnumerateArray(), d => d.GetProperty("status").GetString() == "cancelled" && d.GetProperty("net").ValueKind != JsonValueKind.Null);
    }

    [PostgresFact]
    public async Task Filters_party_representative_warehouse_branch_type_and_the_inclusive_document_date_period()
    {
        await Start(); await SeedAsync();
        var cookie = await SignIn(await Holder(AllCodes, ScopeKind.Company, null));
        Assert.Equal([S1.Id, R1.Id], Ids(await Run(cookie, $"&partyId={C1}")));
        Assert.Equal([S1.Id, R1.Id], Ids(await Run(cookie, $"&representativeId={Rep}")));   // sales documents only; the representative of S1 and R1
        Assert.Equal(new[] { S1.Id, R1.Id, Draft.Id }.Order(), Ids(await Run(cookie, $"&representativeId={Rep}&status=all")).Order());
        Assert.Equal([S1.Id], Ids(await Run(cookie, $"&warehouseId={WhA}")));
        Assert.Equal([S2.Id, P2.Id], Ids(await Run(cookie, $"&branchId={B}")));
        Assert.Equal([S1.Id, S2.Id], Ids(await Run(cookie, "&docType=sales_invoice")));
        Assert.Equal([P2.Id], Ids(await Run(cookie, "&docType=purchase_return")));
        Assert.Equal([P1.Id], Ids(await Run(cookie, $"&partyId={Sup}&docType=supplier_invoice")));
        Assert.Empty(Ids(await Run(cookie, $"&representativeId={Guid.NewGuid()}")));
        var one = await Get($"{R}?from=2026-06-10&to=2026-06-10", cookie);   // inclusive document date
        Assert.Equal([S1.Id], Ids(J(one.Body)));
        Assert.Equal([S1.Id, P1.Id], Ids(J((await Get($"{R}?from=2026-06-10&to=2026-06-12", cookie)).Body)));
        Assert.Empty(Ids(J((await Get($"{R}?from=2026-06-26&to=2026-12-31", cookie)).Body)));
        // paging concatenates to the whole list
        var paged = new List<Guid>();
        for (var off = 0; off < 5; off++) paged.AddRange(Ids(J((await Get($"{R}?from=2026-01-01&to=2026-12-31&limit=1&offset={off}", cookie)).Body)));
        Assert.Equal(Ids(await Run(cookie, "")), paged);
    }

    [PostgresFact]
    public async Task Branch_scope_is_applied_before_the_summary_and_a_tampered_snapshot_is_excluded_as_incomplete()
    {
        await Start(); await SeedAsync();
        var onlyA = await SignIn(await Holder(AllCodes, ScopeKind.Branch, A));
        var j = await Run(onlyA, "&status=all");
        Assert.DoesNotContain(S2.Id, Ids(j)); Assert.DoesNotContain(P2.Id, Ids(j));
        Assert.Equal(Money(50m), Summary(j, "sales_invoice").GetProperty("net").GetString());
        Assert.Equal(1, Summary(j, "sales_invoice").GetProperty("documents").GetInt32());
        // the purchase view only on branch A for purchase documents: a purchase document of branch B is invisible, a sales view only holder sees no purchase document at all
        var salesOnly = await SignIn(await Holder([PermissionCatalog.Codes.CommercialView, PermissionCatalog.Codes.SalesView], ScopeKind.Company, null));
        var js = await Run(salesOnly, "");
        Assert.DoesNotContain(P1.Id, Ids(js)); Assert.DoesNotContain(P2.Id, Ids(js)); Assert.Equal(3, Ids(js).Count);
        Assert.Equal(HttpStatusCode.Forbidden, (await Get($"{R}?from=2026-01-01&to=2026-12-31&docType=supplier_invoice", salesOnly)).Status);
        var all = await SignIn(await Holder(AllCodes, ScopeKind.Company, null));
        await Sql($"ALTER TABLE {CD.Table} DISABLE TRIGGER USER; UPDATE {CD.Table} SET {CDA.TaxHash} = repeat('a', 64) WHERE {CD.Id} = '{S2.Id}'; ALTER TABLE {CD.Table} ENABLE TRIGGER USER;");
        await Sql($"ALTER TABLE {CL.Table} DISABLE TRIGGER USER; UPDATE {CL.Table} SET {CDS.PricingHash} = repeat('b', 64) WHERE {CL.DocumentId} = '{P2.Id}'; ALTER TABLE {CL.Table} ENABLE TRIGGER USER;");
        var t = await Run(all, "");
        Assert.False(t.GetProperty("complete").GetBoolean());
        Assert.Equal(new[] { S2.Id, P2.Id }.Order(), t.GetProperty("unverifiedDocumentIds").EnumerateArray().Select(x => x.GetGuid()).Order());
        Assert.DoesNotContain(S2.Id, Ids(t)); Assert.DoesNotContain(P2.Id, Ids(t));
        Assert.Equal(Money(50m), Summary(t, "sales_invoice").GetProperty("net").GetString());
    }

    [PostgresFact]
    public async Task Exports_are_audited_complete_deterministic_and_write_nothing_else()
    {
        await Start(); await SeedAsync();
        // C1b (D-638): csv/xlsx/pdf need company.documentreports.export in addition to the view permissions; json does not.
        var viewOnly = await SignIn(await Holder(AllCodes, ScopeKind.Company, null));
        Assert.Equal(HttpStatusCode.OK, (await Get($"{R}?from=2026-01-01&to=2026-12-31", viewOnly)).Status);
        foreach (var f in new[] { "csv", "xlsx", "pdf" }) Assert.Equal(HttpStatusCode.Forbidden, (await Get($"{R}?from=2026-01-01&to=2026-12-31&format={f}", viewOnly)).Status);
        var cookie = await SignIn(await Holder([.. AllCodes, "company.documentreports.export"], ScopeKind.Company, null));
        var docs = await DocCount(); var audit = await Sql<long>($"SELECT count(*) FROM {Audit_.Table}");
        var a = await Get($"{R}?from=2026-01-01&to=2026-12-31&status=all&limit=1000", cookie); var b = await Get($"{R}?from=2026-01-01&to=2026-12-31&status=all&limit=1000", cookie);
        Assert.Equal(a.Body, b.Body);
        Assert.Equal((docs, audit), (await DocCount(), await Sql<long>($"SELECT count(*) FROM {Audit_.Table}")));
        var csv = await Get($"{R}?from=2026-01-01&to=2026-12-31&status=all&format=csv", cookie);
        Assert.Equal(HttpStatusCode.OK, csv.Status); Assert.Contains(Draft.Id.ToString(), csv.Body); Assert.Contains("provisional", csv.Body.ToLowerInvariant()); Assert.Contains("non-approved", csv.Body);
        Assert.Equal((byte)'P', (await Get($"{R}?from=2026-01-01&to=2026-12-31&format=xlsx", cookie)).Bytes[0]);
        var pdf = await Get($"{R}?from=2026-01-01&to=2026-12-31&format=pdf&lang=ar", cookie);
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(pdf.Bytes, 0, 4));
        Assert.Equal(3L, await Events(1110));
        Assert.Equal(HttpStatusCode.Forbidden, (await Get($"{R}?from=2026-01-01&to=2026-12-31&format=csv", await SignIn(Admin))).Status);
    }
}
