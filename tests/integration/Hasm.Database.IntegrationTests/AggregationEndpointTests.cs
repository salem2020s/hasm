using System.Net;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Companies;
using Hasm.Infrastructure.Identity;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Reporting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Mp = Hasm.Infrastructure.SystemDatabase.SystemSchema.MfaPolicy;
using Br = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Branch;
using Uca = Hasm.Infrastructure.SystemDatabase.SystemSchema.UserCompanyAccess;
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

    /// <summary>Company A (the fixture company, JOD, one posted 100.125 entry) and company B (JOD, one posted 40.25 entry) with their administrators.</summary>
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
        Assert.Equal("invalid_range", reversed.Error);   // QA-026: the stable code is the top-level error (was fields[0].code before the named mapping)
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
        // QA-026 (UI19 H-3): the refusal now NAMES the companies of the caller's OWN authorized selection (fields company:<id> / base_currency:<CUR>) so the screen can say which ones differ;
        // nothing else leaks: no amount, and an unauthorized company never appears (pinned in AggregationReportNamedErrorTests)
        Assert.Contains($"company:{usd.Id}", m.Body);
        Assert.Contains("base_currency:USD", m.Body);
        Assert.DoesNotContain(b.Id.ToString(), m.Body);
        Assert.DoesNotContain("100.1250", m.Body);
        Assert.Contains("no-store", m.Headers.CacheControl!.ToString());
    }

    private Task RequireMfaForAll(Guid company, UserRecord by) =>
        Exec($"INSERT INTO {Mp.Table} ({Mp.CompanyId}, {Mp.Policy}, {Mp.Revision}, {Mp.UpdatedAtUtc}, {Mp.UpdatedBy}) VALUES (@c, 2, 1, now(), @u)", ("c", company), ("u", by.Id));

    [PostgresFact]
    public async Task A_non_selected_company_whose_MFA_policy_the_session_does_not_satisfy_is_absent_and_the_answer_equals_that_for_an_A_only_caller()
    {
        var (b, adminB) = await Prepare();
        var both = await UserIn((Company, Admin, true), (b, adminB, true));
        var onlyA = await UserIn((Company, Admin, true));
        var before = await Get(Path + Range, await SignIn(both, selectCompany: false));
        Assert.Equal(2, before.Json.GetProperty("companies").GetArrayLength());                 // the probe is meaningful: B is served while its policy is off
        await RequireMfaForAll(b.Id, adminB);                                                    // B now requires MFA of everyone; these sessions carry no second factor
        var expected = await Get(Path + Range, await SignIn(onlyA, selectCompany: false));
        foreach (var selectA in new[] { false, true })                                           // nothing selected, and company A (policy-free) selected
        {
            var cookie = await SignIn(both, selectCompany: selectA);
            var r = await Get(Path + Range, cookie);
            Assert.Equal(HttpStatusCode.OK, r.Status);
            Assert.Equal(expected.Body, r.Body);                                                 // byte-identical: B (members' numbers) never leaves a trace
            Assert.DoesNotContain(b.Id.ToString(), r.Body);
            Assert.Equal("100.1250", r.Json.GetProperty("totals").GetProperty("debit").GetString());
        }
    }

    [PostgresFact]
    public async Task With_the_MFA_protected_company_selected_the_pipeline_refuses_the_whole_request_before_any_number_is_produced()
    {
        var (b, adminB) = await Prepare();
        var both = await UserIn((Company, Admin, true), (b, adminB, true));
        var cookie = await SignIn(both, selectCompany: false);
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Post, "/api/v1/session/company", new { companyId = b.Id }, cookie)).Status);   // selected while B's policy was still off
        await RequireMfaForAll(b.Id, adminB);
        var r = await Get(Path + Range, cookie);
        Assert.Equal(HttpStatusCode.Forbidden, r.Status);                                         // the user has no authenticator: they must enrol (a user WITH one would get 401 mfa_step_up_required)
        Assert.Equal("mfa_enrolment_required", r.Error);
        Assert.DoesNotContain("100.1250", r.Body);
        Assert.DoesNotContain(Company.Id.ToString(), r.Body);
    }

    [PostgresFact]
    public async Task Revoking_the_role_assignment_removes_the_company_on_the_next_call_and_the_route_is_authorized_in_the_route_table()
    {
        var (b, adminB) = await Prepare();
        // L6: the route is in the route table (it lives outside /api/v1/company/, so the company read matrix does not discover it) and carries authorization
        var route = factory!.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().Single(e => e.RoutePattern.RawText!.TrimStart('/') == "api/v1/aggregation/trial-balance");
        Assert.NotEmpty(route.Metadata.GetOrderedMetadata<IAuthorizeData>());
        var both = await UserIn((Company, Admin, true), (b, adminB, true));
        var cookie = await SignIn(both, selectCompany: false);
        Assert.Equal(2, (await Get(Path + Range, cookie)).Json.GetProperty("companies").GetArrayLength());
        foreach (var a in (await Access.ListAssignmentsAsync(adminB.Id, b.Id, both.Id)).Value!)
            Assert.True((await Access.RevokeAssignmentAsync(adminB.Id, b.Id, a.Id)).IsOk);
        var after = await Get(Path + Range, cookie);                                              // still a member of B, no longer allowed to report
        Assert.Equal(Company.Id.ToString(), CompanyIds(after));
        Assert.DoesNotContain(b.Id.ToString(), after.Body);
    }

    [PostgresFact]
    public async Task A_member_of_more_than_fifty_companies_who_may_report_on_two_gets_those_two_and_not_a_400()
    {
        var (b, adminB) = await Prepare();
        var user = await UserIn((Company, Admin, true), (b, adminB, true));
        // 49 further READY companies without a database or any permission for this user: the caller is a member of 51 companies in all, may report on only two (V-26 L2: filter first, then cap)
        for (var i = 0; i < 49; i++)
        {
            var extra = await Registry.RegisterPendingAsync();
            Assert.True(await Registry.TransitionAsync(extra.Id, ProvisioningState.Provisioning));
            Assert.True(await Registry.TransitionAsync(extra.Id, ProvisioningState.Ready));
            await Exec($"INSERT INTO {Uca.Table} ({Uca.UserId}, {Uca.CompanyId}, {Uca.GrantedAtUtc}) VALUES (@u, @c, now())", ("u", user.Id), ("c", extra.Id));
        }
        Assert.Equal(51, (await Access.ListAccessibleCompaniesAsync(user.Id)).Count);
        var r = await Get(Path + Range, await SignIn(user, selectCompany: false));
        Assert.Equal(HttpStatusCode.OK, r.Status);
        Assert.Equal(2, r.Json.GetProperty("companies").GetArrayLength());
        Assert.Equal("140.3750", r.Json.GetProperty("totals").GetProperty("debit").GetString());
    }

    [PostgresFact]
    public async Task A_busy_export_gate_refuses_with_429_and_retry_after_before_any_company_is_read()
    {
        var (b, adminB) = await Prepare();
        var user = await UserIn((Company, Admin, true), (b, adminB, true));
        var cookie = await SignIn(user, selectCompany: false);
        var gate = factory!.Services.GetRequiredService<ExportGate>();
        var held = new List<IDisposable>();
        try
        {
            while (true) { var (_, slot, _) = gate.TryEnter(user.Id); if (slot is null) break; held.Add(slot); }
            Assert.NotEmpty(held);
            var r = await Get(Path + Range, cookie);
            Assert.Equal(HttpStatusCode.TooManyRequests, r.Status);
            Assert.Contains(r.Error, new[] { "export_busy", "export_rate_limited" });
            Assert.True(r.Headers.TryGetValues("Retry-After", out var ra) && int.Parse(ra.Single(), System.Globalization.CultureInfo.InvariantCulture) >= 1);
            Assert.DoesNotContain("100.1250", r.Body);
            Assert.Contains("no-store", r.Headers.CacheControl!.ToString());
        }
        finally { foreach (var h in held) h.Dispose(); }
    }

    [PostgresFact]
    public async Task A_company_database_that_is_gone_is_a_translated_503_and_nothing_partial_is_returned()
    {
        var (b, adminB) = await Prepare();
        var user = await UserIn((Company, Admin, true), (b, adminB, true));
        var cookie = await SignIn(user, selectCompany: false);
        Assert.Equal(HttpStatusCode.OK, (await Get(Path + Range, cookie)).Status);
        await TestDatabaseDrop.ExecuteAsync(Options.BuildMaintenanceConnectionString(), b.PhysicalDatabaseName);
        var r = await Get(Path + Range, cookie);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, r.Status);
        Assert.Equal("company_database_unavailable", r.Error);
        Assert.DoesNotContain("100.1250", r.Body);                                                  // A's figures are not returned as a partial total
        Assert.DoesNotContain(b.Id.ToString(), r.Body);
    }

    [PostgresFact]
    public async Task Amounts_of_a_hidden_branch_are_excluded_from_a_branch_limited_total_and_the_opening_and_closing_balances_are_exact()
    {
        await Prepare();
        // the debit line of this entry is in the second branch, the credit line in the main branch: a caller limited to the main branch sees only the credit (non-zero opening/closing balances)
        var b2 = Guid.NewGuid();
        await Sql($"INSERT INTO {Br.Table} ({Br.Id}, {Br.Code}, {Br.NameEn}, {Br.IsActive}, {Br.IsMain}, {Br.ActivationEpoch}, {Br.Revision}, {Br.CreatedAtUtc}, {Br.UpdatedAtUtc}) VALUES ('{b2}', 'B2', 'Second', true, false, 1, 1, now(), now())");
        await PostIn(Company.Id, new JournalInput(DateOnly.Parse("2026-05-02"), "cross branch", Main, [Dr(Cash.Id, 100m, null, b2), Cr(Sales.Id, 100m, null, Main)], null));
        var (limited, _) = await Member([View], ScopeKind.Branch, Main);
        var lim = await Get(Path + Range, await SignIn(limited, selectCompany: false));
        Assert.Equal(HttpStatusCode.OK, lim.Status);
        Assert.True(lim.Json.GetProperty("hasPartialScope").GetBoolean());
        var lt = lim.Json.GetProperty("totals");
        Assert.Equal("100.1250", lt.GetProperty("debit").GetString());      // the 100.0000 debit of the hidden branch is NOT in it
        Assert.Equal("200.1250", lt.GetProperty("credit").GetString());
        Assert.Equal("-100.0000", lt.GetProperty("closing").GetString());
        var viewer = await UserIn((Company, Admin, true));
        var full = await Get(Path + Range, await SignIn(viewer, selectCompany: false));
        Assert.Equal(("200.1250", "200.1250", "0.0000"), (full.Json.GetProperty("totals").GetProperty("debit").GetString(), full.Json.GetProperty("totals").GetProperty("credit").GetString(), full.Json.GetProperty("totals").GetProperty("closing").GetString()));
        // a later period: everything before it is the opening balance, exact and non-zero for the limited caller
        var later = await Get(Path + "?from=2026-07-01&to=2026-12-31", await SignIn(limited, selectCompany: false));
        var t = later.Json.GetProperty("totals");
        Assert.Equal(("-100.0000", "0.0000", "0.0000", "-100.0000"), (t.GetProperty("opening").GetString(), t.GetProperty("debit").GetString(), t.GetProperty("credit").GetString(), t.GetProperty("closing").GetString()));
    }
}
