using System.Net;
using System.Text.Json;
using Hasm.Api.Company;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Sales;
using Microsoft.Extensions.DependencyInjection;

namespace Hasm.Database.IntegrationTests;

/// <summary>LW-M14 M-B: company isolation and hostile input of the daily transaction report over real HTTP and PostgreSQL. Disposable cluster only.</summary>
public class DailyTransactionIsolationTests : Lw14TestBase
{
    private const string R = "/api/v1/company/document-reports/daily-transactions";
    private static readonly string[] Codes = [PermissionCatalog.Codes.CommercialView, PermissionCatalog.Codes.SalesView, PermissionCatalog.Codes.PurchasingView];

    private new Task Start() => StartLw14Async(s => s.AddHasmDailyTransactionReport(), e => e.MapDailyTransactionEndpoints());

    [PostgresFact]
    public async Task A_session_never_reads_another_company_and_a_foreign_company_cannot_be_selected_or_forced()
    {
        await Start();
        var branch = await NewBranchId("DIA"); var customer = await NewCustomerId("DIC"); var (item, unit) = await NewItemAndUnit("DII"); var approver = await NewApprover();
        var doc = await ApprovedSale(SalesDocumentTypes.SalesInvoice, branch, customer, approver, null, null, (item, unit, 1m));
        var cookie = await SignIn(await Holder(Codes, ScopeKind.Company, null));
        Assert.Equal([doc.Id], JsonDocument.Parse((await Get($"{R}?from=2026-01-01&to=2026-12-31", cookie)).Body).RootElement.GetProperty("documents").EnumerateArray().Select(d => d.GetProperty("documentId").GetGuid()));
        var other = await ReadyCompany();
        Assert.NotEqual(HttpStatusCode.OK, (await Send(HttpMethod.Post, "/api/v1/session/company", new { companyId = other.Id }, cookie)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Get($"{R}?from=2026-01-01&to=2026-12-31&companyId={other.Id}", cookie)).Status);
        // the document id of this company as a party/branch filter matches nothing and discloses nothing
        var probe = await Get($"{R}?from=2026-01-01&to=2026-12-31&partyId={doc.Id}&branchId={doc.Id}", cookie);
        Assert.Equal(HttpStatusCode.OK, probe.Status);
        Assert.Equal(0, JsonDocument.Parse(probe.Body).RootElement.GetProperty("total").GetInt32());
    }

    [PostgresFact]
    public async Task Hostile_and_oversized_input_is_refused_cleanly_without_server_errors_or_leaks()
    {
        await Start();
        var cookie = await SignIn(await Holder(Codes, ScopeKind.Company, null));
        var hostile = new[]
        {
            "&partyId=' OR 1=1 --", "&representativeId=" + new string('a', 5000), "&warehouseId=" + string.Join("&warehouseId=", Enumerable.Range(0, 60).Select(_ => Guid.NewGuid())), "&status=" + Uri.EscapeDataString("all;DROP TABLE x"),
            "&offset=99999999999999999999", "&limit=-5", "&format=csv%00", "&docType=" + Uri.EscapeDataString("sales_invoice' --"), "&lang=" + new string('z', 4000), "&columns=" + new string('x', 3000),
        };
        foreach (var extra in hostile)
        {
            var r = await Get($"{R}?from=2026-01-01&to=2026-12-31{extra}", cookie);
            Assert.True((int)r.Status is 400 or 403 or 404 or 414, $"{extra[..Math.Min(40, extra.Length)]}: {r.Status}");
            Assert.DoesNotContain("Exception", r.Body); Assert.DoesNotContain("   at ", r.Body); Assert.DoesNotContain("Npgsql", r.Body);
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await Get($"{R}?from=2026-01-01&to=2026-12-31&" + string.Join("&", Enumerable.Range(0, 400).Select(i => $"k{i}=v")), cookie)).Status);
        using var post = new HttpRequestMessage(HttpMethod.Post, R); post.Headers.Add("X-Hasm-Request", "1"); post.Headers.Add("Cookie", $"{CookieName}={cookie}");
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await client.SendAsync(post)).StatusCode);
    }
}
