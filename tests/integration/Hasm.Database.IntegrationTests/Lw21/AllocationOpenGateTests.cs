using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Hasm.Api.Company;
using Hasm.Api.LocalWork;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Receivables;
using Hasm.Infrastructure.Receivables.Allocation;
using Hasm.Infrastructure.Sales;
using Microsoft.Extensions.DependencyInjection;
using AP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashVoucherApproval;
using AR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.AllocationRecord;
using CV = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashVoucher;
using VD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashVoucherVoid;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// LW-M21 M-D / T-QA-001 scenario, LOCAL EVIDENCE ONLY: the allocation write seam in an ISOLATED TEST HOST where the gate and the approval authority are the test-only fixed implementations (open / allowing) and one reviewed allocatable
/// type is registered for the test. Production composes the closed gate, the denying authority and no allocatable type. FIDELITY NOTE: the cash voucher is FABRICATED exactly as in AllocationRecordTests (owner SQL on the disposable cluster
/// with the voucher guards of migrations 0040 and 0064 and the foreign keys to the cash account, fiscal year and journal entry disabled), because the real approval path sits behind the D-214 gate. Disposable cluster only.
/// </summary>
public class AllocationOpenGateTests : Lw14TestBase
{
    private const string Route = "/api/v1/company/receivables/allocations";

    private async Task<(HttpStatusCode Status, string Body)> Post(string path, string cookie, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json") };
        request.Headers.Add("X-Hasm-Request", "1");
        request.Headers.Add("Cookie", $"{CookieName}={cookie}");
        var response = await client.SendAsync(request);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    private async Task<Guid> FabricateVoucher(Guid branch, Guid party, string currency, Guid approvedBy, decimal total)
    {
        await Sql($@"ALTER TABLE {CV.Table} DROP CONSTRAINT {CV.FkCashAccount};
            ALTER TABLE {CV.Table} DISABLE TRIGGER {CV.TrRow}; ALTER TABLE {CV.Table} DISABLE TRIGGER {CV.TrHistory};
            ALTER TABLE {AP.Table} DROP CONSTRAINT {AP.FkYear}; ALTER TABLE {AP.Table} DROP CONSTRAINT {AP.FkEntry};
            ALTER TABLE {AP.Table} DISABLE TRIGGER {AP.TrRow}; ALTER TABLE {CV.Table} DISABLE TRIGGER {AP.TrFinal};
            ALTER TABLE {VD.Table} DROP CONSTRAINT {VD.FkReversal};
            ALTER TABLE {VD.Table} DISABLE TRIGGER {VD.TrRow}; ALTER TABLE {VD.Table} DISABLE TRIGGER {VD.TrCoherent};");
        var id = Guid.NewGuid();
        await Sql($@"INSERT INTO {CV.Table} ({CV.Id}, {CV.Kind}, {CV.CashAccountId}, {CV.BranchId}, {CV.Currency}, {CV.VoucherDate}, {CV.PartyId}, {CV.Status}, {CV.LinesRevision}, {CV.IdempotencyKey}, {CV.PayloadHash}, {CV.UpdatedBy}, {CV.Revision}, {CV.CreatedBy}, {CV.CreatedAtUtc}, {CV.UpdatedAtUtc})
            VALUES ('{id}', 1, gen_random_uuid(), '{branch}', '{currency}', DATE '2026-06-15', '{party}', 2, 1, 'fake-voucher-qa0001', repeat('a', 64), '{approvedBy}', 1, '{approvedBy}', now(), now())");
        await Sql($@"INSERT INTO {AP.Table} ({AP.VoucherId}, {AP.VoucherRevision}, {AP.ApprovedBy}, {AP.ApprovedAtUtc}, {AP.OfficialNumber}, {AP.FiscalYearId}, {AP.JournalEntryId}, {AP.Total})
            VALUES ('{id}', 1, '{approvedBy}', now(), 'FAKE-QA0001', gen_random_uuid(), gen_random_uuid(), {total.ToString(CultureInfo.InvariantCulture)})");
        return id;
    }

    [PostgresFact]
    public async Task With_a_test_only_open_gate_the_ordinary_holder_requests_the_requester_cannot_approve_and_an_independent_approver_can()
    {
        var types = new AllocatableDocumentTypes(new Dictionary<string, DocumentTypeClassification> { [SalesDocumentTypes.SalesInvoice] = new(AllocationDirection.Receivable, "test composition") });
        await StartLw14Async(s =>
        {
            s.AddSingleton<IAllocatableDocumentTypes>(types);                       // registered first: the TryAdd of AddHasmAllocationRead keeps it
            s.AddSingleton<IAllocationWriteGate>(new FixedAllocationWriteGate(true));
            s.AddSingleton<IAllocationApprovalAuthority>(new FixedAllocationApprovalAuthority(true));
            s.AddHasmAllocationRead(); s.AddHasmAllocationWrites();
        }, e => e.MapAllocationEndpoints());
        var branch = await NewBranchId("OA"); var customer = await NewCustomerId("OC1"); var (item, unit) = await NewItemAndUnit("OI1"); var approver = await NewApprover();
        var doc = await ApprovedSale(SalesDocumentTypes.SalesInvoice, branch, customer, approver, null, null, (item, unit, 1m));
        var gross = doc.TotalGross!.Value;
        var voucher = await FabricateVoucher(branch, customer, doc.Currency, approver, gross * 2m);

        var requester = await Holder(["company.allocations.allocate"], ScopeKind.Branch, branch);
        var cookie = await SignIn(requester);
        var body = new { direction = "receivable", sourceKind = "cash_voucher", sourceId = voucher, targetDocumentId = doc.Id, amount = gross.ToString(CultureInfo.InvariantCulture), idempotencyKey = "qa-open-0001" };
        var request = await Post(Route, cookie, body);
        Assert.True(request.Status is HttpStatusCode.OK or HttpStatusCode.Created, $"request: {request.Status} {request.Body}");
        var requestId = await Sql<Guid>($"SELECT {AR.Id} FROM {AR.Table} WHERE {AR.Kind} = 1");
        Assert.Equal(0m, await Sql<decimal>($"SELECT coalesce(sum({AR.Amount}), 0) FROM {AR.Table} WHERE {AR.Kind} = 2"));   // a request reserves and records nothing active

        // the requester never approves, even with the authority allowing everyone (the unchanged AllocationService rule)
        var self = await Post($"{Route}/{requestId}/approve", cookie, new { });
        Assert.Equal(HttpStatusCode.Conflict, self.Status);
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {AR.Table} WHERE {AR.Kind} = 2"));

        // an independent approver (any other signed-in user: the authority port decides, the allocate code is not consulted)
        var other = await SignIn(await Holder([PermissionCatalog.Codes.CommercialView], ScopeKind.Company, null));
        var approved = await Post($"{Route}/{requestId}/approve", other, new { });
        Assert.True(approved.Status is HttpStatusCode.OK or HttpStatusCode.Created, $"approve: {approved.Status} {approved.Body}");
        Assert.Equal(gross, await Sql<decimal>($"SELECT coalesce(sum({AR.Amount}), 0) FROM {AR.Table} WHERE {AR.Kind} = 2 AND {AR.TargetDocumentId} = '{doc.Id}'"));
    }

    [PostgresFact]
    public async Task A_source_voucher_at_a_branch_the_holder_cannot_see_is_answered_exactly_like_an_unknown_source_and_records_nothing()
    {
        // Opus intake M-1 (docs/review-records/local-v2-intake-opus-2026-12-15.md): the allocate code is checked at the SOURCE voucher's branch too; a hidden source gets the field error of an id that does not exist
        var types = new AllocatableDocumentTypes(new Dictionary<string, DocumentTypeClassification> { [SalesDocumentTypes.SalesInvoice] = new(AllocationDirection.Receivable, "test composition") });
        await StartLw14Async(s =>
        {
            s.AddSingleton<IAllocatableDocumentTypes>(types);
            s.AddSingleton<IAllocationWriteGate>(new FixedAllocationWriteGate(true));
            s.AddSingleton<IAllocationApprovalAuthority>(new FixedAllocationApprovalAuthority(true));
            s.AddHasmAllocationRead(); s.AddHasmAllocationWrites();
        }, e => e.MapAllocationEndpoints());
        var visible = await NewBranchId("OV"); var hidden = await NewBranchId("OH"); var customer = await NewCustomerId("OC2"); var (item, unit) = await NewItemAndUnit("OI2"); var approver = await NewApprover();
        var doc = await ApprovedSale(SalesDocumentTypes.SalesInvoice, visible, customer, approver, null, null, (item, unit, 1m));
        var gross = doc.TotalGross!.Value;
        var hiddenVoucher = await FabricateVoucher(hidden, customer, doc.Currency, approver, gross * 2m);
        var cookie = await SignIn(await Holder(["company.allocations.allocate"], ScopeKind.Branch, visible));
        object Body(Guid source, string key) => new { direction = "receivable", sourceKind = "cash_voucher", sourceId = source, targetDocumentId = doc.Id, amount = gross.ToString(CultureInfo.InvariantCulture), idempotencyKey = key };
        var seen = await Post(Route, cookie, Body(hiddenVoucher, "qa-hidden-0001"));
        var unknown = await Post(Route, cookie, Body(Guid.NewGuid(), "qa-unknown-0001"));
        Assert.Equal(unknown.Status, seen.Status);
        Assert.NotEqual(HttpStatusCode.OK, seen.Status);
        Assert.NotEqual(HttpStatusCode.Created, seen.Status);
        Assert.Contains("allocation_source_not_found", seen.Body);
        Assert.Contains("allocation_source_not_found", unknown.Body);
        Assert.Contains("sourceId", seen.Body);
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {AR.Table}"));   // nothing is requested, reserved or recorded
    }
}
