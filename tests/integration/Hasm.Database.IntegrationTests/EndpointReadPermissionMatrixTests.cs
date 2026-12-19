using System.Net;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Br = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Branch;
using Cc = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompanyCurrency;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Read-endpoint authorization matrix (audit F-142, roadmap B-2): every GET company route of the running API, discovered from the route table (so a new read route cannot ship without its
/// coverage), is checked for
/// <list type="bullet">
/// <item>401 without a session;</item>
/// <item>403 <c>forbidden</c> for a member of the company holding no permission at all (the explicitly listed <see cref="OpenToAnyMember"/> routes excepted, each with its reason);</item>
/// <item>no data for a signed-in user who is not a member of the company (their company selection is refused, so every read is refused, never 200).</item>
/// </list>
/// Cross-company and branch scope (roadmap B-2, second half): a record id of company B read through company A's route is answered like any unknown id (404, no data), both ways round;
/// a user whose grant is restricted to branch X is refused (403 <c>forbidden</c>, the same answer as for an unknown id, so nothing is revealed) a journal entry of branch Y and sees only branch X in the list.
/// Branch-scoped reads are asserted here for the journal over HTTP (records with a branch); the commercial documents are covered at service level by <c>CommercialBranchScopeTests</c>.
/// The stock-tracking read routes (balances, traces, settings) are asserted to be discovered and covered. Disposable cluster only.
/// </summary>
public class EndpointReadPermissionMatrixTests : JournalTestBase
{
    private const string Prefix = "/api/v1/company/";

    private const string Cap = "capabilities: answers the caller's own flags (all false without a grant); carries no company data";

    private const string Nc = "Notification Center (D-576): an aggregate of the sources the caller may view and decide, each read through the source's own permission-scoped list; empty (zero counts) without a grant, no company data";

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
        ["GET /api/v1/company/reports/discovery"] = "report discovery (M3 wiring): the reports the caller may open, filtered per permission and exercisable scope; empty without a grant, no company data",
        ["GET /api/v1/company/inbox/"] = Nc,
        ["GET /api/v1/company/inbox/alerts"] = Nc,
        ["GET /api/v1/company/inbox/my-requests"] = Nc,
        ["GET /api/v1/company/inbox/summary"] = Nc,
    };

    /// <summary>
    /// The minimal valid query of routes that validate their parameters BEFORE authorizing (a 400 hides the permission check from the probe); with it the request reaches the authorization.
    /// Validating first is not a data leak (the 400 carries no data), recorded as an observation in the PR.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string> Query = new Dictionary<string, string>
    {
        ["/api/v1/company/attachments/"] = "?subjectKind=local_party&subjectId=00000000-0000-4000-8000-000000000001",
        ["/api/v1/company/document-reports/daily-transactions"] = "?from=2026-03-01&to=2026-03-31",   // LW-M14 wiring (D-638): the query is validated first; authorization runs inside the service (403 for a member without view)
        ["/api/v1/company/document-reports/movement"] = "?family=sales&from=2026-03-01&to=2026-03-31",   // LW-M14 wiring (D-638): same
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
            "version" when m.Groups[2].Value == ":int" => "1",   // an int route constraint never matches a guid (the route would 404 before authorization)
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
        string[] lwm14 = ["/company/document-reports/movement", "/company/document-reports/daily-transactions", "/company/print/standard-templates/", "/company/print/standard-templates/{documentType}/{paper}/{language}", "/company/bank-reconciliation/accounts/{bankAccountId:guid}/report",
            "/company/receivables/allocation-suggestion", "/company/receivables/allocations/{id}", "/company/receivables/documents/{documentId}/allocations", "/company/stock-tracking/reports/balances", "/company/stock-tracking/reports/expiry-register",
            "/company/stock-tracking/reports/trace", "/company/numbering-register/", "/company/numbering-register/summary", "/company/commercial-documents/{id}/flow"];
        foreach (var route in lwm14) Assert.Contains(gets, g => g.StartsWith("GET /api/v1", StringComparison.Ordinal) && g.EndsWith(route, StringComparison.Ordinal));   // LW-M14 wiring (D-638): the 14 GET routes are mapped, hence covered by the 401, 403 and non-member checks below
        foreach (var route in new[] { "/company/lookup/{kind}", "/company/lookup/{kind}/labels" }) Assert.Contains(gets, g => g.StartsWith("GET /api/v1", StringComparison.Ordinal) && g.EndsWith(route, StringComparison.Ordinal));   // N-4b: the entity lookup routes are mapped, hence covered by the 401, 403 and non-member checks (kind=balance-sheet is an unknown kind: the uniform 403 forbidden for a member without permission)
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
        // 403 before 400: with an invalid or unknown query the cheque and receivables routes still answer 403 (permission precedes parameter validation)
        var badQueries = new[] { "/api/v1/company/lookup/item?q=a", "/api/v1/company/lookup/party?q=a", "/api/v1/company/lookup/branch/labels?ids=6f1d3c0a-0000-4000-8000-000000000001", "/api/v1/company/lookup/account/labels?ids=6f1d3c0a-0000-4000-8000-000000000001", $"/api/v1/company/lookup/item?scope=c:{Guid.NewGuid():N}", /* N-4b (review M-1): REAL kinds, a foreign company scope: the uniform 403 forbidden for a member without permission */ "/api/v1/company/receivables/allocation-suggestion?bogus=1", "/api/v1/company/receivables/allocations/not-a-guid", "/api/v1/company/receivables/documents/not-a-guid/allocations", "/api/v1/company/numbering-register?limit=-1&bogus=1", "/api/v1/company/numbering-register/summary?bogus=1", "/api/v1/company/stock-tracking/reports/balances?bogus=1", "/api/v1/company/stock-tracking/reports/trace?bogus=1", $"/api/v1/company/commercial-documents/{Guid.NewGuid()}/flow?bogus=1", /* L-2 (C1b review): LW-M14 routes that authorize before validating (a malformed id answers 403 without permission); the two allocation record routes check unknown query keys BEFORE authorization, so no bogus key is used there; movement and daily-transactions validate FIRST (400 before 403, L-1) and are therefore not listed */ "/api/v1/company/cheques?limit=-1&bogus=1", "/api/v1/company/cheques/due-soon?days=x&bogus=1", $"/api/v1/company/cheques/{Guid.NewGuid()}?bogus=1", "/api/v1/company/receivables/open-items?kind=nonsense&limit=-1&bogus=1", "/api/v1/company/receivables/ageing?asOf=nope&buckets=x&bogus=1" };
        var order = new List<string>();
        foreach (var path in badQueries)
        {
            var res = await Get(path, cookie);
            if (res.Status != HttpStatusCode.Forbidden || EndpointPermissionMatrixTests.ErrorOf(res) != "forbidden") order.Add($"{path} -> {Snip(res)}");
        }
        Assert.True(order.Count == 0, "permission must precede parameter validation (403, never 400):\n" + string.Join("\n", order));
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

    private async Task<(Guid Branch2, Guid EntryMain, Guid EntryB2)> PrepareLedger()
    {
        await StartApi();
        BuildChartFacade();
        BuildJournalFacade();
        Ok(await Svc.PutSettingsAsync(Admin.Id, Company.Id, 0, new SettingsInput("en", "yyyy-MM-dd", "latin", "UTC")));
        await InCompany(Company.PhysicalDatabaseName, $"INSERT INTO {Cc.Table} ({Cc.Code}, {Cc.IsBase}, {Cc.Enabled}, {Cc.Revision}, {Cc.UpdatedAtUtc}) VALUES ('JOD', true, true, 1, now())");
        Year = Ok(await Cal.CreateYearAsync(Admin.Id, Company.Id, new FiscalYearInput("FY2026", new DateOnly(2026, 1, 1), "monthly")));
        Cash = await NewAccount("1101", "asset");
        Sales = await NewAccount("4101", "revenue");
        Main = await MainBranch();
        B2 = Guid.NewGuid();
        await Sql($"INSERT INTO {Br.Table} ({Br.Id}, {Br.Code}, {Br.NameEn}, {Br.IsActive}, {Br.IsMain}, {Br.ActivationEpoch}, {Br.Revision}, {Br.CreatedAtUtc}, {Br.UpdatedAtUtc}) VALUES ('{B2}', 'B2', 'Second', true, false, 1, 1, now(), now())");
        var inMain = await Draft(Entry("2026-03-10", Dr(Cash.Id, 100m), Cr(Sales.Id, 100m)));
        var inB2 = await Draft(new JournalInput(DateOnly.Parse("2026-03-11"), "second branch entry", B2, [Dr(Cash.Id, 50m), Cr(Sales.Id, 50m)], null));
        return (B2, inMain.Header.Id, inB2.Header.Id);
    }

    [PostgresFact]
    public async Task A_record_id_of_another_company_read_through_this_companys_route_is_unknown_404_and_never_data_both_ways()
    {
        var (_, entryMain, _) = await PrepareLedger();
        var other = await ReadyCompany();
        SinglePrincipalResolver(other);                                                                                    // registers the other company's credential for the shared resolver
        var otherAdmin = await NewAdminOf(other);
        var otherCookie = await SignIn(otherAdmin, selectCompany: false);
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Post, "/api/v1/session/company", new { companyId = other.Id }, otherCookie)).Status);
        var cookieA = await SignIn(Admin);
        var mainA = Main;
        var mainB = await InCompany<Guid>(other.PhysicalDatabaseName, $"SELECT {Br.Id} FROM {Br.Table} WHERE {Br.IsMain}");
        Assert.NotEqual(mainA, mainB);

        // each administrator reads their own record (the probe is meaningful) ...
        Assert.Equal(HttpStatusCode.OK, (await Get($"/api/v1/company/branches/{mainA}", cookieA)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Get($"/api/v1/company/branches/{mainB}", otherCookie)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Get($"/api/v1/company/journal/{entryMain}", cookieA)).Status);
        // ... and the other company's id is simply unknown: 404, no data, in both directions
        var aReadsB = await Get($"/api/v1/company/branches/{mainB}", cookieA);
        Assert.Equal(HttpStatusCode.NotFound, aReadsB.Status);
        Assert.DoesNotContain(mainB.ToString(), aReadsB.Body);
        var bReadsA = await Get($"/api/v1/company/branches/{mainA}", otherCookie);
        Assert.Equal(HttpStatusCode.NotFound, bReadsA.Status);
        Assert.DoesNotContain(mainA.ToString(), bReadsA.Body);
        var journalCross = await Get($"/api/v1/company/journal/{entryMain}", otherCookie);
        Assert.Equal(HttpStatusCode.NotFound, journalCross.Status);
        Assert.Equal("journal_entry_not_found", EndpointPermissionMatrixTests.ErrorOf(journalCross));
        Assert.DoesNotContain(entryMain.ToString(), journalCross.Body);
        // lists never carry the other company's rows
        Assert.DoesNotContain(mainB.ToString(), (await Get("/api/v1/company/branches", cookieA)).Body);
        Assert.DoesNotContain(mainA.ToString(), (await Get("/api/v1/company/branches", otherCookie)).Body);
        Assert.DoesNotContain(entryMain.ToString(), (await Get("/api/v1/company/journal", otherCookie)).Body);
    }

    [PostgresFact]
    public async Task A_user_restricted_to_one_branch_cannot_read_the_journal_entries_of_another_branch_and_the_answer_equals_that_for_an_unknown_id()
    {
        var (b2, entryMain, entryB2) = await PrepareLedger();
        var (inMain, _) = await Member([PermissionCatalog.Codes.JournalView], ScopeKind.Branch, Main);
        var (inB2, _) = await Member([PermissionCatalog.Codes.JournalView], ScopeKind.Branch, b2);
        var mainCookie = await SignIn(inMain);
        var b2Cookie = await SignIn(inB2);

        Assert.Equal(HttpStatusCode.OK, (await Get($"/api/v1/company/journal/{entryMain}", mainCookie)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Get($"/api/v1/company/journal/{entryB2}", b2Cookie)).Status);
        foreach (var (cookie, foreignId) in new[] { (mainCookie, entryB2), (b2Cookie, entryMain) })
        {
            var denied = await Get($"/api/v1/company/journal/{foreignId}", cookie);
            Assert.Equal(HttpStatusCode.Forbidden, denied.Status);
            Assert.Equal("forbidden", EndpointPermissionMatrixTests.ErrorOf(denied));
            Assert.DoesNotContain(foreignId.ToString(), denied.Body);
            Assert.DoesNotContain("second branch entry", denied.Body);
            var unknown = await Get($"/api/v1/company/journal/{Guid.NewGuid()}", cookie);                                   // no existence probing: the same refusal
            Assert.Equal(denied.Status, unknown.Status);
            Assert.Equal(EndpointPermissionMatrixTests.ErrorOf(denied), EndpointPermissionMatrixTests.ErrorOf(unknown));
        }
        var listMain = (await Get("/api/v1/company/journal", mainCookie)).Body;                                              // the restriction runs inside the query
        Assert.Contains(entryMain.ToString(), listMain);
        Assert.DoesNotContain(entryB2.ToString(), listMain);
        var listB2 = (await Get("/api/v1/company/journal", b2Cookie)).Body;
        Assert.Contains(entryB2.ToString(), listB2);
        Assert.DoesNotContain(entryMain.ToString(), listB2);
        // a company-wide holder sees both
        var adminList = (await Get("/api/v1/company/journal", await SignIn(Admin))).Body;
        Assert.Contains(entryMain.ToString(), adminList);
        Assert.Contains(entryB2.ToString(), adminList);
    }
}
