using System.Net;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Companies;
using Hasm.Infrastructure.Identity;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Br = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Branch;
using Cc = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompanyCurrency;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// GET /api/v1/aggregation/trial-balance (Phase 3.24 (a), D-217) over HTTP against two or three real company databases: the company list is the caller's OWN memberships read server-side (a client-supplied
/// company list is refused), a company the caller may not report on is absent exactly like a nonexistent one, the permission is re-read on every call, 403 precedes 400, mixed base currencies are refused, amounts
/// are exact decimal strings and the response is no-store. Disposable cluster only.
/// </summary>
public class AggregationEndpointTests : JournalTestBase
{
    private const string Path = "/api/v1/aggregation/trial-balance";
    private const string Range = "?from=2026-01-01&to=2026-12-31";
    private const string View = PermissionCatalog.Codes.LedgerReportsView;

    private async Task<ApiResponse> Get(string pathAndQuery, string? cookie)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, pathAndQuery);
        request.Headers.Add("X-Hasm-Request", "1");
        if (cookie is not null) request.Headers.Add("Cookie", $"{CookieName}={cookie}");
        using var response = await client.SendAsync(request);
        return new ApiResponse(response.StatusCode, response.Headers, await response.Content.ReadAsStringAsync());
    }

    /// <summary>Company A (the fixture company, JOD, one posted 100.125 entry) and company B (JOD, one posted 40.0005... no: 40.250 entry) with their administrators.</summary>
    private async Task<(CompanyRecord B, UserRecord AdminB)> Prepare()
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
        await PostIn(Company.Id, Entry("2026-03-10", Dr(Cash.Id, 100.125m), Cr(Sales.Id, 100.125m)));

        var b = await ReadyCompany();
        SinglePrincipalResolver(b);
        var adminB = await NewAdminOf(b);
        await InCompany(b.PhysicalDatabaseName, $"INSERT INTO {Cc.Table} ({Cc.Code}, {Cc.IsBase}, {Cc.Enabled}, {Cc.Revision}, {Cc.UpdatedAtUtc}) VALUES ('JOD', true, true, 1, now())");
        Ok(await MakeService(b).PutSettingsAsync(adminB.Id, b.Id, 0, new SettingsInput("en", "yyyy-MM-dd", "latin", "UTC")));
        Ok(await Cal.CreateYearAsync(adminB.Id, b.Id, new FiscalYearInput("FY2026", new DateOnly(2026, 1, 1), "monthly")));
        var cashB = Ok(await ChartDomain.CreateAsync(adminB.Id, b.Id, new AccountInput("1101", null, "صندوق", "Cash", "asset", null, false, null, null)));
        var salesB = Ok(await ChartDomain.CreateAsync(adminB.Id, b.Id, new AccountInput("4101", null, "مبيعات", "Sales", "revenue", null, false, null, null)));
        var mainB = await InCompany<Guid>(b.PhysicalDatabaseName, $"SELECT {Br.Id} FROM {Br.Table} WHERE {Br.IsMain}");
        var entry = new JournalInput(DateOnly.Parse("2026-04-01"), "company b entry", mainB, [Dr(cashB.Id, 40.25m), Cr(salesB.Id, 40.25m)], null);
        await PostIn(b.Id, entry);
        return (b, adminB);
    }

    private async Task PostIn(Guid company, JournalInput input)
    {
        var d = Ok(await Journal.CreateDraftAsync(Maker, company, input, false));
        var s = Ok(await Journal.SubmitAsync(Maker, company, d.Header.Id, d.Header.Revision));
        Ok(await Journal.PostAsync(Checker3, company, s.Header.Id, s.Header.Revision, false));
    }

    /// <summary>A new user holding ledger-report view in the given companies (company-wide), or a plain membership without any grant when <paramref name="viewIn"/> excludes it.</summary>
    private async Task<UserRecord> UserIn(params (CompanyRecord Company, UserRecord Admin, bool GrantView)[] memberships)
    {
        var user = await NewUser($"agg{Guid.NewGuid():N}"[..20]);
        foreach (var (c, admin, grant) in memberships)
        {
            Assert.True((await Access.GrantMembershipAsync(admin.Id, c.Id, user.Login)).IsOk);
            if (!grant) continue;
            var role = await Access.CreateRoleAsync(admin.Id, c.Id, $"aggview{Guid.NewGuid():N}", [View]);
            Assert.True(role.IsOk, role.Code);
            Assert.True((await Access.AssignRoleAsync(admin.Id, c.Id, user.Id, role.Value!.Id, ScopeKind.Company, null)).IsOk);
        }
        return user;
    }

    private static string CompanyIds(ApiResponse r) => string.Join(",", r.Json.GetProperty("companies").EnumerateArray().Select(c => c.GetProperty("companyId").GetGuid()).Order());

    [PostgresFact]
    public async Task A_user_in_both_companies_gets_the_exact_decimal_sums_of_both_and_the_response_is_no_store()
    {
        var (b, adminB) = await Prepare();
        var both = await UserIn((Company, Admin, true), (b, adminB, true));
        var r = await Get(Path + Range, await SignIn(both, selectCompany: false));
        Assert.Equal(HttpStatusCode.OK, r.Status);
        Assert.Contains("no-store", r.Headers.CacheControl!.ToString());
        Assert.Equal(new[] { Company.Id, b.Id }.Order().Select(x => x.ToString()).Aggregate((x, y) => x + "," + y), CompanyIds(r));
        Assert.Equal("JOD", r.Json.GetProperty("baseCurrency").GetString());
        var totals = r.Json.GetProperty("totals");
        Assert.Equal("140.3750", totals.GetProperty("debit").GetString());
        Assert.Equal("140.3750", totals.GetProperty("credit").GetString());
        Assert.False(r.Json.GetProperty("hasPartialScope").GetBoolean());
        var perCompany = r.Json.GetProperty("companies").EnumerateArray().ToDictionary(c => c.GetProperty("companyId").GetGuid(), c => c.GetProperty("totals").GetProperty("debit").GetString());
        Assert.Equal("100.1250", perCompany[Company.Id]);
        Assert.Equal("40.2500", perCompany[b.Id]);
    }

    [PostgresFact]
    public async Task A_company_the_caller_may_not_report_on_is_absent_exactly_like_a_nonexistent_one_and_nothing_leaks()
    {
        var (b, adminB) = await Prepare();
        var onlyA = await UserIn((Company, Admin, true));                                      // member of A only
        var aWithBareB = await UserIn((Company, Admin, true), (b, adminB, false));            // member of B without any report permission
        var rOnly = await Get(Path + Range, await SignIn(onlyA, selectCompany: false));
        var rBare = await Get(Path + Range, await SignIn(aWithBareB, selectCompany: false));
        Assert.Equal(HttpStatusCode.OK, rOnly.Status);
        Assert.Equal(rOnly.Body, rBare.Body);                                                    // byte-identical: B leaves no trace
        Assert.DoesNotContain(b.Id.ToString(), rBare.Body);
        Assert.Equal("100.1250", rBare.Json.GetProperty("totals").GetProperty("debit").GetString());
        // a client-supplied company list is never authority: it is refused outright, whether the id exists or not
        foreach (var id in new[] { b.Id, Guid.NewGuid() })
        {
            var r = await Get($"{Path}{Range}&companyIds={id}", await SignIn(onlyA, selectCompany: false));
            Assert.Equal(HttpStatusCode.BadRequest, r.Status);
            Assert.Equal("invalid_request", r.Error);
            Assert.DoesNotContain(id.ToString(), r.Body);
        }
    }

    [PostgresFact]
    public async Task No_permission_anywhere_is_403_before_any_400_and_a_non_member_gets_the_same_answer()
    {
        var (b, adminB) = await Prepare();
        var bare = await UserIn((Company, Admin, false), (b, adminB, false));
        var outsider = await NewUser($"agg{Guid.NewGuid():N}"[..20]);
        var cookieBare = await SignIn(bare, selectCompany: false);
        var cookieOut = await SignIn(outsider, selectCompany: false);
        var ok = await Get(Path + Range, cookieBare);
        var out1 = await Get(Path + Range, cookieOut);
        Assert.Equal(HttpStatusCode.Forbidden, ok.Status);
        Assert.Equal("forbidden", ok.Error);
        Assert.Equal(ok.Body, out1.Body);
        // 403 before 400: a reversed range with no permission is still 403
        Assert.Equal(HttpStatusCode.Forbidden, (await Get(Path + "?from=2026-12-31&to=2026-01-01", cookieBare)).Status);
        // a caller who may report gets the 400 for the same range, and for missing parameters
        var viewer = await UserIn((Company, Admin, true));
        var cookie = await SignIn(viewer, selectCompany: false);
        var reversed = await Get(Path + "?from=2026-12-31&to=2026-01-01", cookie);
        Assert.Equal(HttpStatusCode.BadRequest, reversed.Status);
        Assert.Equal("invalid_range", reversed.Json.GetProperty("fields")[0].GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await Get(Path, cookie)).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Get(Path + Range, null)).Status);
    }

    [PostgresFact]
    public async Task The_permission_and_membership_are_re_read_on_every_call()
    {
        var (b, adminB) = await Prepare();
        var both = await UserIn((Company, Admin, true), (b, adminB, true));
        var cookie = await SignIn(both, selectCompany: false);
        Assert.Equal(2, (await Get(Path + Range, cookie)).Json.GetProperty("companies").GetArrayLength());
        Assert.True((await Access.RevokeMembershipAsync(adminB.Id, b.Id, both.Id)).IsOk);   // same session, no re-login
        var after = await Get(Path + Range, cookie);
        Assert.Equal(HttpStatusCode.OK, after.Status);
        Assert.Equal(Company.Id.ToString(), CompanyIds(after));
        Assert.Equal("100.1250", after.Json.GetProperty("totals").GetProperty("debit").GetString());
        Assert.True((await Access.RevokeMembershipAsync(Admin.Id, Company.Id, both.Id)).IsOk);
        Assert.Equal(HttpStatusCode.Forbidden, (await Get(Path + Range, cookie)).Status);
    }

    [PostgresFact]
    public async Task A_branch_limited_grant_is_flagged_as_partial_and_mixed_base_currencies_are_refused_fail_closed()
    {
        var (b, adminB) = await Prepare();
        var (limited, _) = await Member([View], ScopeKind.Branch, Main);
        var r = await Get(Path + Range, await SignIn(limited, selectCompany: false));
        Assert.Equal(HttpStatusCode.OK, r.Status);
        Assert.True(r.Json.GetProperty("hasPartialScope").GetBoolean());
        Assert.True(r.Json.GetProperty("companies")[0].GetProperty("isPartialScope").GetBoolean());

        var usd = await ReadyCompany();
        SinglePrincipalResolver(usd);
        var adminUsd = await NewAdminOf(usd);
        await InCompany(usd.PhysicalDatabaseName, $"INSERT INTO {Cc.Table} ({Cc.Code}, {Cc.IsBase}, {Cc.Enabled}, {Cc.Revision}, {Cc.UpdatedAtUtc}) VALUES ('USD', true, true, 1, now())");
        var mixed = await UserIn((Company, Admin, true), (usd, adminUsd, true));
        var m = await Get(Path + Range, await SignIn(mixed, selectCompany: false));
        Assert.Equal(HttpStatusCode.Conflict, m.Status);
        Assert.Equal("mixed_base_currency", m.Error);
        Assert.DoesNotContain(usd.Id.ToString(), m.Body);
        Assert.DoesNotContain("100.1250", m.Body);
        Assert.Contains("no-store", m.Headers.CacheControl!.ToString());
    }
}
