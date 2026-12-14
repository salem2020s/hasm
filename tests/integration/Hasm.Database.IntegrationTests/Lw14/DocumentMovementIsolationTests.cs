using System.Net;
using System.Text.Json;
using Hasm.Api.Company;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Sales;
using Microsoft.Extensions.DependencyInjection;

namespace Hasm.Database.IntegrationTests;

/// <summary>LW-M14 M-A: company isolation and hostile input of the movement report over real HTTP and PostgreSQL. Disposable cluster only.</summary>
public class DocumentMovementIsolationTests : Lw14TestBase
{
    private const string R = "/api/v1/company/document-reports/movement";
    private static readonly string[] Codes = [PermissionCatalog.Codes.CommercialView, PermissionCatalog.Codes.SalesView, PermissionCatalog.Codes.PurchasingView];

    private new Task Start() => StartLw14Async(s => s.AddHasmDocumentMovementReport(), e => e.MapDocumentMovementEndpoints());

    [PostgresFact]
    public async Task A_session_never_reads_another_company_and_selecting_a_foreign_company_is_refused()
    {
        await Start();
        var branch = await NewBranchId("IA"); var customer = await NewCustomerId("IC1"); var (item, unit) = await NewItemAndUnit("II1"); var approver = await NewApprover();
        await ApprovedSale(SalesDocumentTypes.SalesInvoice, branch, customer, approver, null, null, (item, unit, 2m));
        var user = await Holder(Codes, ScopeKind.Company, null);
        var cookie = await SignIn(user);
        var own = await Get($"{R}?family=sales&from=2026-01-01&to=2026-12-31", cookie);
        Assert.Equal(1, JsonDocument.Parse(own.Body).RootElement.GetProperty("includedDocuments").GetInt32());
        // the same user selects a company he is not a member of: refused; the report then answers company_not_selected, never data of either company
        var other = await ReadyCompany();
        var select = await Send(HttpMethod.Post, "/api/v1/session/company", new { companyId = other.Id }, cookie);
        Assert.NotEqual(HttpStatusCode.OK, select.Status);
        var afterRefusal = await Get($"{R}?family=sales&from=2026-01-01&to=2026-12-31", cookie);
        Assert.Equal(1, JsonDocument.Parse(afterRefusal.Body).RootElement.GetProperty("includedDocuments").GetInt32());   // still the own company (the failed selection changed nothing)
        // a company id sent as a query parameter is not a known parameter (the company comes only from the session)
        var forged = await Get($"{R}?family=sales&from=2026-01-01&to=2026-12-31&companyId={other.Id}", cookie);
        Assert.Equal(HttpStatusCode.BadRequest, forged.Status);
        // a document id of company A used as a filter or party in a session of company A never leaks documents of another company; unknown ids simply match nothing
        var nothing = await Get($"{R}?family=sales&from=2026-01-01&to=2026-12-31&partyId={Guid.NewGuid()}", cookie);
        Assert.Equal(0, JsonDocument.Parse(nothing.Body).RootElement.GetProperty("totals").GetArrayLength());
    }

    [PostgresFact]
    public async Task Hostile_and_oversized_input_is_refused_cleanly_without_server_errors_or_leaks()
    {
        await Start();
        var cookie = await SignIn(await Holder(Codes, ScopeKind.Company, null));
        var hostile = new[]
        {
            "&partyId=' OR 1=1 --", "&itemId=" + new string('a', 5000), "&warehouseId=" + string.Join("&warehouseId=", Enumerable.Range(0, 60).Select(_ => Guid.NewGuid())), "&groupBy=" + Uri.EscapeDataString("party;DROP TABLE x"),
            "&offset=99999999999999999999", "&limit=-5", "&columns=" + new string('x', 3000), "&format=csv%00", "&view=" + Uri.EscapeDataString("<script>"), "&docType=" + Uri.EscapeDataString("sales_invoice' --"), "&from=0000-00-00", "&lang=" + new string('z', 4000),
        };
        foreach (var extra in hostile)
        {
            var r = await Get($"{R}?family=sales&from=2026-01-01&to=2026-12-31{extra}", cookie);
            Assert.True((int)r.Status is 400 or 403 or 404 or 414, $"{extra[..Math.Min(40, extra.Length)]}: {r.Status}");
            Assert.DoesNotContain("Exception", r.Body); Assert.DoesNotContain("   at ", r.Body); Assert.DoesNotContain("Npgsql", r.Body);
        }
        var huge = await Get($"{R}?family=sales&from=2026-01-01&to=2026-12-31&" + string.Join("&", Enumerable.Range(0, 400).Select(i => $"k{i}=v")), cookie);
        Assert.Equal(HttpStatusCode.BadRequest, huge.Status);
        // a wrong method is not a read
        using var post = new HttpRequestMessage(HttpMethod.Post, R); post.Headers.Add("X-Hasm-Request", "1"); post.Headers.Add("Cookie", $"{CookieName}={cookie}");
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await client.SendAsync(post)).StatusCode);
    }
}
