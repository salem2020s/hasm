using System.Net;
using Hasm.Api.Company;
using Hasm.Infrastructure.Access;
using Microsoft.Extensions.DependencyInjection;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// LW-M14 M-J: every route of the package mounted TOGETHER on the real pipeline and attacked the same way: no session, malformed ids, oversized and unknown query, wrong methods, no stack trace, SQL or exception text in any body, and <c>no-store</c> on every response.
/// None of the routes reads a request body, so the wrong-content-type case (415) does not apply to them (a body-less GET/POST pair is covered by the 405 check). Disposable cluster only.
/// </summary>
public class Lw14RouteHardeningTests : Lw14TestBase
{
    private const string C = "/api/v1/company";
    private static readonly string[] Codes =
    [
        PermissionCatalog.Codes.CommercialView, PermissionCatalog.Codes.SalesView, PermissionCatalog.Codes.PurchasingView, PermissionCatalog.Codes.ReceivablesView, PermissionCatalog.Codes.StockTrackingView,
        PermissionCatalog.Codes.NumberingView, PermissionCatalog.Codes.ReconciliationView,
    ];

    /// <summary>Every GET route of the package with a valid-looking query (a gate or a business answer is fine; a 5xx never is).</summary>
    private static IEnumerable<string> Routes()
    {
        var g = Guid.NewGuid();
        yield return $"{C}/document-reports/movement?family=sales&from=2026-01-01&to=2026-12-31";
        yield return $"{C}/document-reports/daily-transactions?from=2026-01-01&to=2026-12-31";
        yield return $"{C}/print/standard-templates";
        yield return $"{C}/print/standard-templates/stock_document/a4/en";
        yield return $"{C}/bank-reconciliation/accounts/{g}/report";
        yield return $"{C}/receivables/allocation-suggestion?sourceKind=document&sourceId={g}&sourceOpenAmount=10";
        yield return $"{C}/receivables/allocations/{g}";
        yield return $"{C}/receivables/documents/{g}/allocations";
        yield return $"{C}/stock-tracking/reports/balances";
        yield return $"{C}/stock-tracking/reports/expiry-register";
        yield return $"{C}/stock-tracking/reports/trace?kind=lot&itemId={g}&lotCode=A";
        yield return $"{C}/numbering-register";
        yield return $"{C}/numbering-register/summary";
        yield return $"{C}/commercial-documents/{g}/flow";
    }

    private static void Clean(string body, string where)
    {
        foreach (var bad in new[] { "Exception", "   at ", "Npgsql", "SELECT ", "INSERT ", "stack trace", "StackTrace", "c_9", "t_7" })
            Assert.False(body.Contains(bad, StringComparison.OrdinalIgnoreCase), $"{where}: body leaks '{bad}'");
    }

    [PostgresFact]
    public async Task Every_route_refuses_without_a_session_hostile_input_and_wrong_methods_cleanly_with_no_store_and_never_leaks_internals()
    {
        await StartLw14Async(s =>
        {
            s.AddHasmDocumentMovementReport(); s.AddHasmDailyTransactionReport(); s.AddHasmCommercialPrintSource(); s.AddHasmBankReconciliationReport(); s.AddHasmAllocationRead();
            s.AddHasmTrackingReports(); s.AddHasmNumberingRegister(); s.AddHasmDocumentFlow();
        }, e =>
        {
            e.MapDocumentMovementEndpoints(); e.MapDailyTransactionEndpoints(); e.MapPrintStandardTemplateEndpoints(); e.MapBankReconciliationReportEndpoints(); e.MapAllocationReadEndpoints();
            e.MapTrackingReportEndpoints(); e.MapNumberingRegisterEndpoints(); e.MapDocumentFlowEndpoints();
        });
        var cookie = await SignIn(await Holder(Codes, ScopeKind.Company, null));
        var stranger = await SignIn(await Holder([PermissionCatalog.Codes.AccountsView], ScopeKind.Company, null));

        foreach (var route in Routes())
        {
            // 1. no session: 401
            var anonymous = await Get(route, null);
            Assert.True(anonymous.Status == HttpStatusCode.Unauthorized, $"{route}: anonymous {anonymous.Status}");
            Clean(anonymous.Body, route);

            // 2. a session without the permission or with the permission: never a 5xx, no-store, no internals
            foreach (var (who, c) in new[] { ("stranger", stranger), ("holder", cookie) })
            {
                var r = await Get(route, c);
                Assert.True((int)r.Status < 500, $"{route} as {who}: {r.Status} {r.Body}");
                Assert.Contains("no-store", r.Raw.Headers.CacheControl?.ToString() ?? "");
                Clean(r.Body, $"{route} as {who}");
            }

            // 3. oversized query: 400 (permitted caller) or 403/414, never 5xx, never a leak
            var many = route + (route.Contains('?') ? "&" : "?") + string.Join("&", Enumerable.Range(0, 400).Select(i => $"k{i}=v"));
            var huge = await Get(many, cookie);
            Assert.True((int)huge.Status is 400 or 403 or 404 or 414, $"{route}: oversized query {huge.Status}");
            Clean(huge.Body, $"{route} oversized");
            var long1 = await Get(route + (route.Contains('?') ? "&" : "?") + "x=" + new string('a', 9000), cookie);
            Assert.True((int)long1.Status is 400 or 403 or 404 or 414 or 431, $"{route}: long value {long1.Status}");
            Clean(long1.Body, $"{route} long value");

            // 4. wrong methods on a GET-only route: 405 (and still no leak)
            foreach (var method in new[] { HttpMethod.Post, HttpMethod.Put, HttpMethod.Delete })
            {
                using var req = new HttpRequestMessage(method, route); req.Headers.Add("X-Hasm-Request", "1"); req.Headers.Add("Cookie", $"{CookieName}={cookie}");
                var response = await client.SendAsync(req);
                Assert.True(response.StatusCode == HttpStatusCode.MethodNotAllowed, $"{route}: {method} gave {response.StatusCode}");
                Clean(await response.Content.ReadAsStringAsync(), $"{route} {method}");
            }
        }

        // 5. malformed ids in the path: a clean 400 (or 403/404), never 5xx
        foreach (var bad in new[]
        {
            $"{C}/bank-reconciliation/accounts/not-a-guid/report", $"{C}/receivables/allocations/not-a-guid", $"{C}/receivables/documents/not-a-guid/allocations", $"{C}/commercial-documents/not-a-guid/flow",
            $"{C}/commercial-documents/{Guid.Empty}/flow", $"{C}/receivables/allocations/{new string('9', 300)}",
            $"{C}/print/standard-templates/..%2F..%2Fetc/a4/en", $"{C}/print/standard-templates/stock_document/a4/en%27%3B--", $"{C}/print/standard-templates/stock_document/{new string('a', 300)}/en",
        })
        {
            var r = await Get(bad, cookie);
            Assert.True((int)r.Status is 400 or 403 or 404, $"{bad[..Math.Min(80, bad.Length)]}: {r.Status}");
            Assert.Contains("no-store", r.Raw.Headers.CacheControl?.ToString() ?? "");
            Clean(r.Body, bad);
        }
    }
}
