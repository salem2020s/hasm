using System.Net;
using System.Text;
using System.Text.Json;
using Hasm.Api.LocalWork;
using Hasm.Api.Company;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Sales;
using AR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.AllocationRecord;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// LW-M21 M-D behavioural facts of the inert allocation write seam, over the real pipeline: the routes are mounted ONLY by this test host (Program.cs does not map them). Order of answers: 401, 403 (code held nowhere), 404 (target branch not covered, no existence leak),
/// 501 while the gate is closed; the closed gate writes nothing. Disposable cluster only.
/// </summary>
public class AllocationWriteSeamTests : Lw14TestBase
{
    private const string Route = "/api/v1/company/receivables/allocations";

    private async Task<(HttpStatusCode Status, string Body)> Post(string path, string? cookie, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json") };
        request.Headers.Add("X-Hasm-Request", "1");
        if (cookie is not null) request.Headers.Add("Cookie", $"{CookieName}={cookie}");
        var response = await client.SendAsync(request);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    private static object Body(Guid target) => new { direction = "receivable", sourceKind = "cash_voucher", sourceId = Guid.NewGuid(), targetDocumentId = target, amount = "1.00", idempotencyKey = "seam-key-0001" };

    /// <summary>A body whose SOURCE the holder can see (a document at the holder's branch). The service guard resolves the source branch BEFORE the gate (Opus M-1: an unseen or unknown source is the 400 field error <c>sourceId</c>), so the closed-gate 501 is only reachable with a visible source.</summary>
    private static object VisibleSourceBody(Guid target, Guid sourceDocument) => new { direction = "receivable", sourceKind = "document", sourceId = sourceDocument, targetDocumentId = target, amount = "1.00", idempotencyKey = "seam-key-0001" };

    [PostgresFact]
    public async Task A_closed_gate_answers_401_403_404_then_501_and_never_writes()
    {
        await StartLw14Async(s => { s.AddHasmAllocationRead(); s.AddHasmAllocationWrites(); }, e => e.MapAllocationEndpoints());
        var branchA = await NewBranchId("AA"); var branchB = await NewBranchId("AB");
        var customer = await NewCustomerId("AC1"); var (item, unit) = await NewItemAndUnit("AI1"); var approver = await NewApprover();
        var docA = await ApprovedSale(SalesDocumentTypes.SalesInvoice, branchA, customer, approver, null, null, (item, unit, 1m));
        var docB = await ApprovedSale(SalesDocumentTypes.SalesInvoice, branchB, customer, approver, null, null, (item, unit, 1m));
        var sourceA = await ApprovedSale(SalesDocumentTypes.SalesInvoice, branchA, customer, approver, null, null, (item, unit, 1m));
        var before = await Sql<long>($"SELECT count(*) FROM {AR.Table}");

        Assert.Equal(HttpStatusCode.Unauthorized, (await Post(Route, null, Body(docA.Id))).Status);

        var nobody = await SignIn(await Holder([PermissionCatalog.Codes.CommercialView], ScopeKind.Company, null));
        Assert.Equal(HttpStatusCode.Forbidden, (await Post(Route, nobody, Body(docA.Id))).Status);

        var holder = await SignIn(await Holder(["company.allocations.allocate"], ScopeKind.Branch, branchA));
        var hidden = await Post(Route, holder, Body(docB.Id));
        Assert.Equal(HttpStatusCode.NotFound, hidden.Status);
        var unknown = await Post(Route, holder, Body(Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.NotFound, unknown.Status);
        Assert.Equal(hidden.Body, unknown.Body);   // indistinguishable: no existence leak

        var closed = await Post(Route, holder, VisibleSourceBody(docA.Id, sourceA.Id));
        Assert.Equal(HttpStatusCode.NotImplemented, closed.Status);
        Assert.Contains("allocation_writes_not_enabled", closed.Body);

        // D-637: the ordinary allocate code never approves; production's approval authority denies, also for an unknown id
        var approve = await Post($"{Route}/{Guid.NewGuid()}/approve", holder, new { });
        Assert.Equal(HttpStatusCode.Forbidden, approve.Status);
        Assert.Contains("forbidden", approve.Body);   // the shared mapper's generic 403 body (the specific code is in the service result)

        Assert.Equal(before, await Sql<long>($"SELECT count(*) FROM {AR.Table}"));   // nothing was written
    }
}
