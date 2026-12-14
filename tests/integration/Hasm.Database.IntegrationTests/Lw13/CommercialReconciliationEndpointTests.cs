using System.Net;
using Hasm.Api.Company;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Commercial;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;

namespace Hasm.Database.IntegrationTests;

/// <summary>Pure tests (no database) of the reconciliation body mapping and of the query parser.</summary>
public class CommercialReconciliationBodyTests
{
    private static readonly DateOnly Today = new(2026, 12, 14);

    [Fact]
    public void The_body_carries_the_domain_fields_unrenamed_and_the_computed_flags()
    {
        var sample = Guid.NewGuid();
        var report = new CommercialReconciliationReport(new DateOnly(2026, 6, 30), [
            new ReconciliationSection(CommercialReconciliationSections.StockValuation, true, [new ReconciliationFinding("inventory_valuation_differences", 0, [])]),
            new ReconciliationSection(CommercialReconciliationSections.PhysicalTrack, true, [new ReconciliationFinding("x", 2, [sample])]),
            new ReconciliationSection(CommercialReconciliationSections.CommercialAccounting, false, [], "commercial_accounting_track_not_built")]);
        var json = System.Text.Json.JsonSerializer.SerializeToElement(CommercialReconciliationEndpoints.Body(report));
        Assert.Equal("2026-06-30", json.GetProperty("asOf").GetString());
        Assert.False(json.GetProperty("complete").GetBoolean());                               // a not implemented section: never complete
        Assert.False(json.GetProperty("clean").GetBoolean());                                  // and never clean
        var sections = json.GetProperty("sections").EnumerateArray().ToArray();
        Assert.Equal(["stock_valuation", "physical_track", "commercial_accounting"], sections.Select(s => s.GetProperty("name").GetString()));
        Assert.True(sections[0].GetProperty("isEmpty").GetBoolean());
        Assert.False(sections[1].GetProperty("isEmpty").GetBoolean());
        Assert.False(sections[2].GetProperty("implemented").GetBoolean());
        Assert.Equal("commercial_accounting_track_not_built", sections[2].GetProperty("unavailableReason").GetString());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, sections[0].GetProperty("unavailableReason").ValueKind);
        var finding = sections[1].GetProperty("findings")[0];
        Assert.Equal(2, finding.GetProperty("count").GetInt64());
        Assert.Equal(sample, finding.GetProperty("sample")[0].GetGuid());
        Assert.Equal("x", finding.GetProperty("check").GetString());
    }

    [Fact]
    public void A_complete_report_with_zero_findings_is_clean_and_with_one_finding_is_not()
    {
        ReconciliationSection[] Sections(long n) => [.. CommercialReconciliationSections.All.Select(name => new ReconciliationSection(name, true, [new ReconciliationFinding("c", n, [])]))];
        var clean = System.Text.Json.JsonSerializer.SerializeToElement(CommercialReconciliationEndpoints.Body(new(Today, Sections(0))));
        Assert.True(clean.GetProperty("complete").GetBoolean()); Assert.True(clean.GetProperty("clean").GetBoolean());
        var dirty = System.Text.Json.JsonSerializer.SerializeToElement(CommercialReconciliationEndpoints.Body(new(Today, Sections(1))));
        Assert.True(dirty.GetProperty("complete").GetBoolean()); Assert.False(dirty.GetProperty("clean").GetBoolean());
    }

    private static (DateOnly? AsOf, string? Bad) Parse(params (string Key, string[] Values)[] q) =>
        CommercialReconciliationEndpoints.ParseQuery(new QueryCollection(q.ToDictionary(x => x.Key, x => new StringValues(x.Values))), Today);

    [Fact]
    public void The_query_is_strict_absent_means_today_and_everything_else_is_refused_not_dropped()
    {
        Assert.Equal((Today, (string?)null), Parse());
        Assert.Equal((new DateOnly(2026, 2, 28), (string?)null), Parse(("asOf", ["2026-02-28"])));
        foreach (var bad in new[] { "", " ", "2026-02-30", "2026-13-01", "26-01-01", "2026-1-1", "20260101", "2026-01-01T00:00:00", " 2026-01-01", "2026-01-01 ", "x", "../../etc", "2026-01-01\n", "9999-99-99", new string('9', 5000) })
            Assert.Equal("asOf", Parse(("asOf", [bad])).Bad);
        Assert.Equal("asOf", Parse(("asOf", ["2026-01-01", "2026-01-02"])).Bad);                 // repeated key
        Assert.Equal("ASOF", Parse(("ASOF", ["2026-01-01"])).Bad);                               // case variants are other keys: refused
        Assert.Equal("other", Parse(("other", ["1"])).Bad);
        Assert.Equal("query", Parse(("bad key", ["1"])).Bad);                                    // an unusual key name is not echoed
    }
}

/// <summary>GET /api/v1/company/commercial-reconciliation over real HTTP and PostgreSQL (the routes are mounted by the test host, see <see cref="Lw13MountFilter"/>).</summary>
public class CommercialReconciliationEndpointTests : Lw13HttpTestBase
{
    private const string Url = CommercialReconciliationEndpoints.Root;
    private static readonly string[] Code = [PermissionCatalog.Codes.ReconciliationView];

    private Task StartRecon() => StartLw13(s => s.AddHasmCommercialReconciliation(), b => b.MapCommercialReconciliationEndpoints());

    [PostgresFact]
    public async Task It_needs_a_session_a_selected_company_and_the_company_wide_permission()
    {
        await StartRecon();
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, Url)).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, Url, cookie: "forged")).Status);
        var noCompany = await Send(HttpMethod.Get, Url, cookie: await SignIn(Admin, selectCompany: false));
        Assert.Equal(HttpStatusCode.Conflict, noCompany.Status); Assert.Equal("company_not_selected", noCompany.Error);

        var admin = await Send(HttpMethod.Get, Url, cookie: await SignIn(Admin));                                   // the administrator preset holds no reconciliation code
        Assert.Equal(HttpStatusCode.Forbidden, admin.Status); Assert.Equal("forbidden", admin.Error);
        Assert.Contains("no-store", admin.Headers.CacheControl!.ToString());

        var branch = await NewBranchId("RB1");
        var branchOnly = await Send(HttpMethod.Get, Url, cookie: await CookieOfDirect(Code, ScopeKind.Branch, branch));   // the report spans every branch: a branch grant is never enough
        Assert.Equal(HttpStatusCode.Forbidden, branchOnly.Status);
        var other = await Send(HttpMethod.Get, Url, cookie: await CookieOf([PermissionCatalog.Codes.LedgerReportsView]));
        Assert.Equal(HttpStatusCode.Forbidden, other.Status);                                                       // another read permission is not enough
        // the permission is judged before the parameter
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, Url + "?asOf=garbage", cookie: await SignIn(Admin))).Status);
    }

    [PostgresFact]
    public async Task A_holder_gets_the_report_of_an_empty_company_with_the_service_flags_and_nothing_is_written()
    {
        await StartRecon();
        var cookie = await CookieOfDirect(Code);
        var before = await Footprint();
        var r = await Send(HttpMethod.Get, Url + "?asOf=2026-06-30", cookie: cookie);
        Assert.True(r.Status == HttpStatusCode.OK, r.Body);
        Assert.Contains("no-store", r.Headers.CacheControl!.ToString());
        Assert.Equal("2026-06-30", r.Json.GetProperty("asOf").GetString());
        Assert.Equal(["stock_valuation", "physical_track", "commercial_accounting"], r.Json.GetProperty("sections").EnumerateArray().Select(s => s.GetProperty("name").GetString()));
        Assert.True(r.Json.GetProperty("complete").GetBoolean());                                                   // all three sections of the approved definition are implemented
        Assert.All(r.Json.GetProperty("sections").EnumerateArray(), s => Assert.True(s.GetProperty("implemented").GetBoolean()));
        var allEmpty = r.Json.GetProperty("sections").EnumerateArray().All(s => s.GetProperty("isEmpty").GetBoolean());
        Assert.Equal(allEmpty, r.Json.GetProperty("clean").GetBoolean());                                           // clean = complete and every finding zero, as the service computes it
        // default asOf = the operative date
        var dflt = await Send(HttpMethod.Get, Url, cookie: cookie);
        Assert.Equal(DateOnly.FromDateTime(Clock.GetUtcNow().UtcDateTime).ToString("yyyy-MM-dd"), dflt.Json.GetProperty("asOf").GetString());
        // repeatable: two calls are identical, and nothing was written
        var again = await Send(HttpMethod.Get, Url + "?asOf=2026-06-30", cookie: cookie);
        Assert.Equal(r.Body, again.Body);
        Assert.Equal(before, await Footprint());
    }

    [PostgresFact]
    public async Task A_bad_or_repeated_or_unknown_query_value_is_a_400_validation_failed_never_dropped()
    {
        await StartRecon();
        var cookie = await CookieOfDirect(Code);
        foreach (var q in new[] { "?asOf=2026-13-40", "?asOf=", "?asOf=x", "?asOf=2026-6-1", "?asOf=2026-06-30T00:00:00", "?asOf=2026-06-30&asOf=2026-06-29", "?asOf=" + new string('9', 3000) })
        {
            var r = await Send(HttpMethod.Get, Url + q, cookie: cookie);
            Assert.True(r.Status == HttpStatusCode.BadRequest, q + " " + r.Body);
            Assert.Equal("validation_failed", r.Error);
            Assert.Equal("asOf", r.Json.GetProperty("fields")[0].GetProperty("field").GetString());
            NoLeak(r.Body);
        }
        // a NUL is refused by the host-wide input guard (InputHardening.UseHasmNulCharacterGuard) before the endpoint: invalid_request / invalid_value, still a 400 naming the field
        var nul = await Send(HttpMethod.Get, Url + "?asOf=%00", cookie: cookie);
        Assert.Equal(HttpStatusCode.BadRequest, nul.Status); Assert.Equal("invalid_request", nul.Error);
        Assert.Equal("asOf", nul.Json.GetProperty("fields")[0].GetProperty("field").GetString());
        var unknown = await Send(HttpMethod.Get, Url + "?asOf=2026-06-30&branchId=" + Guid.NewGuid(), cookie: cookie);
        Assert.Equal(HttpStatusCode.BadRequest, unknown.Status); Assert.Equal("branchId", unknown.Json.GetProperty("fields")[0].GetProperty("field").GetString());
    }

    [PostgresFact]
    public async Task A_member_of_another_company_never_reads_this_company_and_the_report_names_no_foreign_id()
    {
        await StartRecon();
        var holder = await DirectHolder(Code);
        var otherCompany = await ReadyCompany();
        var otherAdmin = await NewAdminOf(otherCompany);
        Assert.True((await Access.GrantMembershipAsync(otherAdmin.Id, otherCompany.Id, holder.Login)).IsOk);   // a member there, holding nothing there
        var cookie = await SignIn(holder);
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Get, Url, cookie: cookie)).Status);                  // own company: allowed
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Post, "/api/v1/session/company", new { companyId = otherCompany.Id }, cookie)).Status);
        var foreign = await Send(HttpMethod.Get, Url, cookie: cookie);                                              // the session company decides, the grant of the first company is not carried over
        Assert.Equal(HttpStatusCode.Forbidden, foreign.Status);
        Assert.DoesNotContain(otherCompany.Id.ToString(), foreign.Body);
        // a company id in the query is an unknown key, never a company switch
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Get, Url + "?companyId=" + otherCompany.Id, cookie: await SignIn(holder))).Status);
        Assert.DoesNotContain(otherCompany.Id.ToString(), (await Send(HttpMethod.Get, Url, cookie: await SignIn(holder))).Body);
    }
}
