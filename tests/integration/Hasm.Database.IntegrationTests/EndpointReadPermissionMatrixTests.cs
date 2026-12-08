using System.Net;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Read-endpoint authorization matrix (audit F-142, roadmap B-2): every GET company route of the running API, discovered from the route table (so a new read route cannot ship without its
/// coverage), is checked for
/// <list type="bullet">
/// <item>401 without a session;</item>
/// <item>403 <c>forbidden</c> for a member of the company holding no permission at all (the explicitly listed <see cref="OpenToAnyMember"/> routes excepted, each with its reason);</item>
/// <item>no data for a signed-in user who is not a member of the company (their company selection is refused, so every read is refused, never 200).</item>
/// </list>
/// The stock-tracking read routes (balances, traces, settings) are asserted to be discovered and covered. Disposable cluster only.
/// </summary>
public class EndpointReadPermissionMatrixTests : JournalTestBase
{
    private const string Prefix = "/api/v1/company/";

    private const string Cap = "capabilities: answers the caller's own flags (all false without a grant); carries no company data";

    /// <summary>GET company routes that deliberately answer a member without any permission (each with its reason).</summary>
    public static readonly IReadOnlyDictionary<string, string> OpenToAnyMember = new Dictionary<string, string>
    {
        ["GET /api/v1/company/attachment-retention/capabilities"] = Cap,
        ["GET /api/v1/company/attachments/capabilities"] = Cap,
        ["GET /api/v1/company/inventory/capabilities"] = Cap,
        ["GET /api/v1/company/parties/capabilities"] = Cap,
        ["GET /api/v1/company/stock-documents/capabilities"] = Cap,
        ["GET /api/v1/company/stocktakes/capabilities"] = Cap,
        ["GET /api/v1/company/reports/definitions"] = "the catalogue of reports the caller may open: empty without a grant (filtered per permission), no company data",
    };

    /// <summary>
    /// The minimal valid query of routes that validate their parameters BEFORE authorizing (a 400 hides the permission check from the probe); with it the request reaches the authorization.
    /// Validating first is not a data leak (the 400 carries no data), recorded as an observation in the PR.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string> Query = new Dictionary<string, string>
    {
        ["/api/v1/company/attachments/"] = "?subjectKind=local_party&subjectId=00000000-0000-4000-8000-000000000001",
        ["/api/v1/company/exchange-rates/resolve"] = "?date=2026-03-10&currency=USD",
        ["/api/v1/company/negative-stock/close-report"] = "?periodEnd=2026-03-31",
        ["/api/v1/company/reports/cash-movement"] = "?cashAccountId=00000000-0000-4000-8000-000000000001&from=2026-03-01&to=2026-03-31",
        ["/api/v1/company/reports/general-ledger"] = "?accountId=00000000-0000-4000-8000-000000000001&from=2026-03-01&to=2026-03-31",
        ["/api/v1/company/reports/reconciliation"] = "?from=2026-03-01&to=2026-03-31",
        ["/api/v1/company/reports/trial-balance"] = "?from=2026-03-01&to=2026-03-31",
        ["/api/v1/company/statements/{kind}"] = "?from=2026-03-01&to=2026-03-31",
        ["/api/v1/company/stock-balances/ledger"] = "?itemId=00000000-0000-4000-8000-000000000001&warehouseId=00000000-0000-4000-8000-000000000002",
        ["/api/v1/company/stock-balances/movement"] = "?from=2026-03-01&to=2026-03-31",
        ["/api/v1/company/stock-balances/reconciliation"] = "?asOf=2026-03-31",
        ["/api/v1/company/taxes/resolve"] = "?documentType=sales_invoice&operation=sale&taxDate=2026-03-10",
    };

    private static string PathOf(string route)
    {
        var pattern = route[4..];
        return Fill(pattern) + (Query.TryGetValue(pattern, out var q) ? q : "");
    }

    /// <summary>Every GET company route of the route table as "GET /pattern".</summary>
    private IReadOnlyList<string> DiscoveredGets() =>
    [.. factory!.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
        .Where(e => e.RoutePattern.RawText is { } t && EndpointPermissionMatrixTests.Normalise(t).StartsWith(Prefix, StringComparison.Ordinal))
        .SelectMany(e => (e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? []).Where(m => m is "GET").Select(m => $"{m} {EndpointPermissionMatrixTests.Normalise(e.RoutePattern.RawText!)}"))
        .Distinct().Order(StringComparer.Ordinal)];

    private static string Fill(string pattern) =>
        Regex.Replace(pattern, @"\{([a-zA-Z]+)(:[a-z]+)?\}", m => m.Groups[1].Value switch
        {
            "code" => "USD",
            "docType" => "journal",
            "adapter" => "inventory-units",
            "name" => "template-x",
            "kind" => "balance-sheet",
            _ => Guid.NewGuid().ToString(),
        });

    private async Task<ApiResponse> Get(string path, string? cookie)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("X-Hasm-Request", "1");
        if (cookie is not null) request.Headers.Add("Cookie", $"{CookieName}={cookie}");
        using var response = await client.SendAsync(request);
        return new ApiResponse(response.StatusCode, response.Headers, await response.Content.ReadAsStringAsync());
    }

    private static string Snip(ApiResponse r) => $"{(int)r.Status} {(r.Body.Length > 140 ? r.Body[..140] : r.Body)}";

    [PostgresFact]
    public async Task Every_company_GET_route_is_discovered_and_the_stock_tracking_read_routes_are_among_them()
    {
        await StartApi();
        var gets = DiscoveredGets();
        Assert.True(gets.Count > 100, $"the route table looks incomplete: {gets.Count} GET company routes");
        Assert.True(gets.Count(g => g.Contains("/company/stock-tracking/", StringComparison.Ordinal)) >= 3, "the stock-tracking read routes are not discovered:\n" + string.Join("\n", gets.Where(g => g.Contains("stock-tracking", StringComparison.Ordinal))));
        Assert.Empty(OpenToAnyMember.Keys.Except(gets));                                                                   // an exemption never outlives its route
    }

    [PostgresFact]
    public async Task Every_company_GET_route_answers_401_without_a_session()
    {
        await StartApi();
        var failures = new List<string>();
        foreach (var g in DiscoveredGets())
        {
            var path = PathOf(g);
            var res = await Get(path, null);
            if (res.Status != HttpStatusCode.Unauthorized) failures.Add($"{g} ({path}) -> {Snip(res)}");
        }
        Assert.True(failures.Count == 0, $"{failures.Count} GET route(s) did not answer 401 to an unauthenticated caller:\n" + string.Join("\n", failures));
    }

    [PostgresFact]
    public async Task A_member_without_any_permission_is_refused_403_on_every_company_GET_route()
    {
        await StartApi();
        var user = await NewUser("read-none");
        Assert.True((await Rbac.GrantMembershipAsync(Admin.Id, Company.Id, user.Login)).IsOk);
        Assert.Empty((await Rbac.GetEffectivePermissionsAsync(user.Id, Company.Id)).Grants);
        var cookie = await SignIn(user);
        var failures = new List<string>();
        foreach (var g in DiscoveredGets().Where(g => !OpenToAnyMember.ContainsKey(g)))
        {
            var path = PathOf(g);
            var res = await Get(path, cookie);
            if (res.Status != HttpStatusCode.Forbidden || EndpointPermissionMatrixTests.ErrorOf(res) != "forbidden") failures.Add($"{g} ({path}) -> {Snip(res)}");
        }
        Assert.True(failures.Count == 0, $"{failures.Count} GET route(s) did not answer 403 forbidden to a member without permissions:\n" + string.Join("\n", failures));
    }

    [PostgresFact]
    public async Task A_signed_in_user_who_is_not_a_member_of_the_company_gets_no_data_from_any_company_GET_route()
    {
        await StartApi();
        var outsider = await NewUser("read-outsider");                                                                     // no membership of Company
        var cookie = await SignIn(outsider, selectCompany: false);
        var select = await Send(HttpMethod.Post, "/api/v1/session/company", new { companyId = Company.Id }, cookie);
        Assert.NotEqual(HttpStatusCode.OK, select.Status);                                                                 // the company cannot even be selected
        var failures = new List<string>();
        foreach (var g in DiscoveredGets())
        {
            var path = PathOf(g);
            var res = await Get(path, cookie);
            if ((int)res.Status < 400 || (int)res.Status >= 500) failures.Add($"{g} ({path}) -> {Snip(res)}");
        }
        Assert.True(failures.Count == 0, $"{failures.Count} GET route(s) answered a non-member with data or a server error:\n" + string.Join("\n", failures));
    }
}
