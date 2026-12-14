using System.Net;
using Hasm.Api.Company;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.InterBranch;
using Hasm.Infrastructure.InterBranch.Api;
using Hasm.Infrastructure.Ledger;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;

namespace Hasm.Database.IntegrationTests;

/// <summary>Pure tests (no database) of the clearing balance query parser and body mapping.</summary>
public class ClearingBalanceBodyTests
{
    private static readonly Guid A = Guid.NewGuid(), B = Guid.NewGuid();

    private static (InterBranchEndpoints.Query? Q, string? Field, string? Code) Parse(params (string Key, string[] Values)[] q) =>
        InterBranchEndpoints.ParseQuery(new QueryCollection(q.ToDictionary(x => x.Key, x => new StringValues(x.Values))));

    [Fact]
    public void A_valid_query_has_both_dates_and_one_or_more_canonical_guids()
    {
        var (q, f, c) = Parse(("from", ["2026-01-01"]), ("to", ["2026-12-31"]), ("accountIds", [A.ToString(), B.ToString()]));
        Assert.Null(f); Assert.Null(c);
        Assert.Equal(new DateOnly(2026, 1, 1), q!.From); Assert.Equal(new DateOnly(2026, 12, 31), q.To); Assert.Equal([A, B], q.AccountIds);
    }

    [Fact]
    public void Every_malformed_part_is_refused_with_its_field_and_nothing_is_dropped()
    {
        string[] ok = [A.ToString()];
        Assert.Equal(("from", "required"), Parse(("to", ["2026-12-31"]), ("accountIds", ok)) is { Field: var f1, Code: var c1 } ? (f1, c1) : default);
        Assert.Equal(("to", "required"), Parse(("from", ["2026-01-01"]), ("accountIds", ok)) is { Field: var f2, Code: var c2 } ? (f2, c2) : default);
        Assert.Equal(("accountIds", "required"), Parse(("from", ["2026-01-01"]), ("to", ["2026-12-31"])) is { Field: var f3, Code: var c3 } ? (f3, c3) : default);
        foreach (var bad in new[] { "", "2026-1-1", "2026-13-01", "x", "2026-01-01T00:00:00", " 2026-01-01", "20260101" })
        {
            Assert.Equal("from", Parse(("from", [bad]), ("to", ["2026-12-31"]), ("accountIds", ok)).Field);
            Assert.Equal("to", Parse(("from", ["2026-01-01"]), ("to", [bad]), ("accountIds", ok)).Field);
        }
        Assert.Equal("from", Parse(("from", ["2026-01-01", "2026-01-02"]), ("to", ["2026-12-31"]), ("accountIds", ok)).Field);   // repeated date key
        foreach (var bad in new[] { "", "x", "{" + A + "}", A.ToString("N"), A.ToString("P"), " " + A, A + " ", Guid.Empty.ToString().Replace('0', 'g'), "1,2" })
            Assert.Equal("accountIds", Parse(("from", ["2026-01-01"]), ("to", ["2026-12-31"]), ("accountIds", [A.ToString(), bad])).Field);
        Assert.Equal("accountIds", Parse(("from", ["2026-01-01"]), ("to", ["2026-12-31"]), ("accountIds", [.. Enumerable.Range(0, 201).Select(_ => Guid.NewGuid().ToString())])).Field);
        Assert.Equal("query", Parse(("from", ["2026-01-01"]), ("to", ["2026-12-31"]), ("accountIds", ok), ("branchId", [A.ToString()])).Field);
        Assert.Equal("query", Parse(("From", ["2026-01-01"]), ("to", ["2026-12-31"]), ("accountIds", ok)).Field);
    }

    [Fact]
    public void The_body_gives_exact_decimal_strings_with_four_places_and_a_null_netting_for_a_partial_scope()
    {
        var br = Guid.NewGuid();
        var view = new ClearingBalanceView(new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), true,
            [new ClearingBalanceAccountView(A, "JOD", -100.5m, null, [new ClearingBalance(A, br, "JOD", -100.5m)])], [B]);
        var j = System.Text.Json.JsonSerializer.SerializeToElement(InterBranchEndpoints.Body(view));
        Assert.True(j.GetProperty("partialScope").GetBoolean());
        var a = j.GetProperty("accounts")[0];
        Assert.Equal("-100.5000", a.GetProperty("total").GetString());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, a.GetProperty("netsToZero").ValueKind);
        Assert.Equal("-100.5000", a.GetProperty("byBranch")[0].GetProperty("net").GetString());
        Assert.Equal(br, a.GetProperty("byBranch")[0].GetProperty("branchId").GetGuid());
        Assert.Equal(B, j.GetProperty("noActivityAccounts")[0].GetGuid());
        Assert.Equal("2026-01-01", j.GetProperty("from").GetString());
    }
}

/// <summary>Plain route tests (no database): the route is mounted behind authentication.</summary>
public class ClearingBalanceRoutesNoDatabaseTests : IDisposable
{
    private readonly Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory = Lw13NoDb.Factory(s => s.AddHasmInterBranch(), app => app.MapInterBranchEndpoints());
    public void Dispose() => factory.Dispose();

    [Fact]
    public async Task Anonymous_and_forged_callers_get_401_and_a_wrong_method_is_405()
    {
        var c = Lw13NoDb.Client(factory);
        var url = InterBranchEndpoints.Root + "/clearing-balance?from=2026-01-01&to=2026-12-31&accountIds=" + Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.SendAsync(Lw13NoDb.Request(HttpMethod.Get, url))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.SendAsync(Lw13NoDb.Request(HttpMethod.Get, url, cookie: "forged"))).StatusCode);
        foreach (var m in new[] { HttpMethod.Post, HttpMethod.Put, HttpMethod.Delete })
            Assert.Equal(HttpStatusCode.MethodNotAllowed, (await c.SendAsync(Lw13NoDb.Request(m, url, "{}"))).StatusCode);
    }
}

/// <summary>GET /api/v1/company/inter-branch/clearing-balance over real HTTP and PostgreSQL, with balanced entries posted through the real journal service between two branches.</summary>
public class ClearingBalanceEndpointTests : Lw13JournalHttpTestBase
{
    private const string Url = InterBranchEndpoints.Root + "/clearing-balance";
    private static readonly string[] View = [PermissionCatalog.Codes.LedgerReportsView];
    private AccountView Clr = null!, Clr2 = null!;

    private Task StartClearing() => StartLw13Journal(s => s.AddHasmInterBranch(), b => b.MapInterBranchEndpoints());

    private async Task Fixtures()
    {
        Clr = await NewAccount("1301", "asset", policy: "any");
        Clr2 = await NewAccount("1302", "asset", policy: "any");
    }

    private string Q(string from, string to, params Guid[] accounts) => $"{Url}?from={from}&to={to}" + string.Concat(accounts.Select(a => "&accountIds=" + a));

    private async Task PostPair(string date, decimal amount, AccountView account, string? currency = null, decimal? baseCredit = null)
    {
        // branch Main: Dr Cash / Cr Clearing, branch B2: Dr Clearing / Cr Sales (the second leg may differ in amount, so the clearing does not net)
        await Posted(Entry(date, Dr(Cash.Id, amount, null, Main), Cr(account.Id, amount, null, Main)));
        await Posted(Entry(date, Dr(account.Id, baseCredit ?? amount, currency, B2), Cr(Sales.Id, baseCredit ?? amount, null, B2)));
    }

    [PostgresFact]
    public async Task It_needs_a_session_and_the_ledger_report_permission_and_judges_it_before_the_query()
    {
        await StartClearing(); await Fixtures();
        var q = Q("2026-01-01", "2026-12-31", Clr.Id);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, q)).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, q, cookie: "forged")).Status);
        var nc = await Send(HttpMethod.Get, q, cookie: await SignIn(Admin, selectCompany: false));
        Assert.Equal("company_not_selected", nc.Error);
        var none = await CookieOf([PermissionCatalog.Codes.ProfileView]);
        foreach (var path in new[] { q, Url, Url + "?from=garbage", Q("2026-01-01", "2026-12-31", Guid.NewGuid()) })
        {
            var r = await Send(HttpMethod.Get, path, cookie: none);
            Assert.Equal(HttpStatusCode.Forbidden, r.Status); Assert.Equal("forbidden", r.Error);
            Assert.Contains("no-store", r.Headers.CacheControl!.ToString());
        }
        var exportOnly = await CookieOf([PermissionCatalog.Codes.LedgerReportsExport]);                      // export is another permission
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, q, cookie: exportOnly)).Status);
    }

    [PostgresFact]
    public async Task Balanced_legs_net_to_zero_a_difference_is_shown_not_adjusted_reversals_net_out_and_drafts_never_count()
    {
        await StartClearing(); await Fixtures();
        var cookie = await CookieOf(View);
        await PostPair("2026-03-10", 100m, Clr);
        var r = await Send(HttpMethod.Get, Q("2026-01-01", "2026-12-31", Clr.Id), cookie: cookie);
        Assert.True(r.Status == HttpStatusCode.OK, r.Body);
        Assert.Contains("no-store", r.Headers.CacheControl!.ToString());
        Assert.False(r.Json.GetProperty("partialScope").GetBoolean());
        var acc = Assert.Single(r.Json.GetProperty("accounts").EnumerateArray());
        Assert.Equal("JOD", acc.GetProperty("currency").GetString());
        Assert.Equal("0.0000", acc.GetProperty("total").GetString()); Assert.True(acc.GetProperty("netsToZero").GetBoolean());
        var by = acc.GetProperty("byBranch").EnumerateArray().ToDictionary(b => b.GetProperty("branchId").GetGuid(), b => b.GetProperty("net").GetString());
        Assert.Equal("-100.0000", by[Main]); Assert.Equal("100.0000", by[B2]);

        // a second leg that differs: shown as is
        var extra = await Posted(Entry("2026-03-12", Dr(Clr.Id, 30m, null, B2), Cr(Sales.Id, 30m, null, B2)));
        var diff = (await Send(HttpMethod.Get, Q("2026-01-01", "2026-12-31", Clr.Id), cookie: cookie)).Json.GetProperty("accounts")[0];
        Assert.Equal("30.0000", diff.GetProperty("total").GetString()); Assert.False(diff.GetProperty("netsToZero").GetBoolean());

        // its reversal (a posted entry that nets it out) is counted once, not twice
        var rev = Ok(await Journal.ReverseAsync(Maker, Company.Id, extra.Header.Id, extra.Header.Revision, new ReversalInput(new DateOnly(2026, 4, 2), null)));
        var revPosted = Ok(await Journal.PostAsync(Maker, Company.Id, Ok(await Journal.SubmitAsync(Maker, Company.Id, rev.Header.Id, 1)).Header.Id, 1, false));
        Assert.Equal(JournalStatus.Posted, revPosted.Header.Status);
        var back = (await Send(HttpMethod.Get, Q("2026-01-01", "2026-12-31", Clr.Id), cookie: cookie)).Json.GetProperty("accounts")[0];
        Assert.Equal("0.0000", back.GetProperty("total").GetString()); Assert.True(back.GetProperty("netsToZero").GetBoolean());

        // a draft and a submitted (unposted) entry never count
        await Draft(Entry("2026-03-15", Dr(Clr.Id, 999m, null, B2), Cr(Sales.Id, 999m, null, B2)));
        await Submitted(Entry("2026-03-16", Dr(Clr.Id, 888m, null, B2), Cr(Sales.Id, 888m, null, B2)));
        var still = (await Send(HttpMethod.Get, Q("2026-01-01", "2026-12-31", Clr.Id), cookie: cookie)).Json.GetProperty("accounts")[0];
        Assert.Equal("0.0000", still.GetProperty("total").GetString());

        // the range limits by entry date: March only vs. a range without activity (the account is then listed as no activity)
        // the range is the MOVEMENT by entry date (contract): March holds the 100/100 pair and the 30 leg (12 March), but its reversal is dated 2 April, so March alone shows 30; March to April shows 0
        Assert.Equal("30.0000", (await Send(HttpMethod.Get, Q("2026-03-01", "2026-03-31", Clr.Id), cookie: cookie)).Json.GetProperty("accounts")[0].GetProperty("total").GetString());
        Assert.Equal("0.0000", (await Send(HttpMethod.Get, Q("2026-03-01", "2026-04-30", Clr.Id), cookie: cookie)).Json.GetProperty("accounts")[0].GetProperty("total").GetString());
        Assert.Equal("-30.0000", (await Send(HttpMethod.Get, Q("2026-04-01", "2026-04-30", Clr.Id), cookie: cookie)).Json.GetProperty("accounts")[0].GetProperty("total").GetString());   // the reversal alone
        var empty = await Send(HttpMethod.Get, Q("2026-07-01", "2026-07-31", Clr.Id), cookie: cookie);
        Assert.Equal(0, empty.Json.GetProperty("accounts").GetArrayLength());
        Assert.Equal([Clr.Id], empty.Json.GetProperty("noActivityAccounts").EnumerateArray().Select(x => x.GetGuid()));
    }

    [PostgresFact]
    public async Task Currencies_are_reported_separately_and_a_second_account_is_independent()
    {
        await StartClearing(); await Fixtures();
        var cookie = await CookieOf(View);
        await PostPair("2026-03-10", 100m, Clr);                                                                // JOD, nets
        await Posted(Entry("2026-03-11", Dr(Clr.Id, 50m, "USD", B2), Cr(Sales.Id, 35.5m, null, B2)));            // 50 USD (35.50 base): not offset by the JOD legs
        await Posted(Entry("2026-03-12", Dr(Clr2.Id, 7m, null, B2), Cr(Sales.Id, 7m, null, B2)));
        var r = await Send(HttpMethod.Get, Q("2026-01-01", "2026-12-31", Clr2.Id, Clr.Id), cookie: cookie);
        var accounts = r.Json.GetProperty("accounts").EnumerateArray().Select(a => (a.GetProperty("accountId").GetGuid(), a.GetProperty("currency").GetString(), a.GetProperty("total").GetString(), a.GetProperty("netsToZero").GetBoolean())).ToList();
        Assert.Contains((Clr.Id, "JOD", "0.0000", true), accounts);
        Assert.Contains((Clr.Id, "USD", "50.0000", false), accounts);                                              // the original currency amount, exact string
        Assert.Contains((Clr2.Id, "JOD", "7.0000", false), accounts);
        Assert.Equal(accounts.OrderBy(a => a.Item1).ThenBy(a => a.Item2, StringComparer.Ordinal).ToList(), accounts);   // deterministic order: account id, then currency
    }

    [PostgresFact]
    public async Task A_branch_scoped_caller_sees_only_their_branch_with_partialScope_and_no_netting_assertion()
    {
        await StartClearing(); await Fixtures();
        await PostPair("2026-03-10", 100m, Clr);
        var onlyMain = await CookieOf(View, ScopeKind.Branch, Main);
        var onlyB2 = await CookieOf(View, ScopeKind.Branch, B2);
        var all = await CookieOf(View);
        var m = (await Send(HttpMethod.Get, Q("2026-01-01", "2026-12-31", Clr.Id), cookie: onlyMain)).Json;
        Assert.True(m.GetProperty("partialScope").GetBoolean());
        var a = Assert.Single(m.GetProperty("accounts").EnumerateArray());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, a.GetProperty("netsToZero").ValueKind);                 // not asserted either way
        Assert.Equal("-100.0000", a.GetProperty("total").GetString());
        Assert.Equal([Main], a.GetProperty("byBranch").EnumerateArray().Select(b => b.GetProperty("branchId").GetGuid()));
        var b2 = (await Send(HttpMethod.Get, Q("2026-01-01", "2026-12-31", Clr.Id), cookie: onlyB2)).Json.GetProperty("accounts")[0];
        Assert.Equal("100.0000", b2.GetProperty("total").GetString()); Assert.Equal(System.Text.Json.JsonValueKind.Null, b2.GetProperty("netsToZero").ValueKind);
        var company = (await Send(HttpMethod.Get, Q("2026-01-01", "2026-12-31", Clr.Id), cookie: all)).Json;
        Assert.False(company.GetProperty("partialScope").GetBoolean()); Assert.True(company.GetProperty("accounts")[0].GetProperty("netsToZero").GetBoolean());
        Assert.DoesNotContain(B2.ToString(), (await Send(HttpMethod.Get, Q("2026-01-01", "2026-12-31", Clr.Id), cookie: onlyMain)).Body);   // the other branch is never named
    }

    [PostgresFact]
    public async Task Bad_ranges_and_account_lists_are_400_with_their_field_and_code_and_an_unknown_inactive_or_foreign_account_is_refused()
    {
        await StartClearing(); await Fixtures();
        var cookie = await CookieOf(View);
        var dead = await NewAccount("5102", "expense", deactivate: true);
        async Task<(string? Field, string? Code)> Fail(string path)
        {
            var r = await Send(HttpMethod.Get, path, cookie: cookie);
            Assert.True(r.Status == HttpStatusCode.BadRequest, path + " " + r.Status + " " + r.Body);
            Assert.Equal("validation_failed", r.Error);
            NoLeak(r.Body);
            var f = r.Json.GetProperty("fields")[0];
            return (f.GetProperty("field").GetString(), f.GetProperty("code").GetString());
        }
        Assert.Equal(("accountIds", "required"), await Fail($"{Url}?from=2026-01-01&to=2026-12-31"));
        Assert.Equal(("from", "required"), await Fail($"{Url}?to=2026-12-31&accountIds={Clr.Id}"));
        Assert.Equal(("from", "invalid"), await Fail($"{Url}?from=x&to=2026-12-31&accountIds={Clr.Id}"));
        Assert.Equal(("to", "invalid_range"), await Fail(Q("2026-12-31", "2026-01-01", Clr.Id)));                           // the range rule of the ledger reports
        Assert.Equal(("accountIds", "invalid"), await Fail($"{Url}?from=2026-01-01&to=2026-12-31&accountIds=not-a-guid"));
        Assert.Equal(("accountIds", "account_not_found"), await Fail(Q("2026-01-01", "2026-12-31", Guid.NewGuid())));         // unknown (and any other company's) id
        Assert.Equal(("accountIds", "account_not_found"), await Fail(Q("2026-01-01", "2026-12-31", Clr.Id, dead.Id)));      // one bad id refuses the whole request
        Assert.Equal(("accountIds", "account_not_found"), await Fail(Q("2026-01-01", "2026-12-31", Guid.Empty)));
        Assert.Equal(("accountIds", "duplicate"), await Fail(Q("2026-01-01", "2026-12-31", Clr.Id, Clr.Id)));
        Assert.Equal(("accountIds", "too_many"), await Fail(Q("2026-01-01", "2026-12-31", [.. Enumerable.Range(0, 21).Select(_ => Guid.NewGuid())])));
        Assert.Equal(("query", "invalid"), await Fail(Q("2026-01-01", "2026-12-31", Clr.Id) + "&branchId=" + Main));
        Assert.Equal(("query", "invalid"), await Fail(Q("2026-01-01", "2026-12-31", Clr.Id) + "&companyId=" + Company.Id));
        // exactly 20 existing accounts are accepted
        var twenty = new List<Guid> { Clr.Id, Clr2.Id };
        for (var i = 0; i < 18; i++) twenty.Add((await NewAccount("139" + i.ToString("00"), "asset", policy: "any")).Id);
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Get, Q("2026-01-01", "2026-12-31", [.. twenty]), cookie: cookie)).Status);
    }

    [PostgresFact]
    public async Task The_report_writes_nothing_is_repeatable_and_a_member_of_another_company_is_refused()
    {
        await StartClearing(); await Fixtures();
        await PostPair("2026-03-10", 100m, Clr);
        var cookie = await CookieOf(View);
        var before = await Footprint();
        var first = await Send(HttpMethod.Get, Q("2026-01-01", "2026-12-31", Clr.Id), cookie: cookie);
        var second = await Send(HttpMethod.Get, Q("2026-01-01", "2026-12-31", Clr.Id), cookie: cookie);
        Assert.Equal(first.Body, second.Body);
        Assert.Equal(before, await Footprint());

        var holder = await Member(View, ScopeKind.Company, null);
        var other = await ReadyCompany();
        var otherAdmin = await NewAdminOf(other);
        Assert.True((await Access.GrantMembershipAsync(otherAdmin.Id, other.Id, holder.User.Login)).IsOk);
        var c2 = await SignIn(holder.User);
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Post, "/api/v1/session/company", new { companyId = other.Id }, c2)).Status);
        var foreign = await Send(HttpMethod.Get, Q("2026-01-01", "2026-12-31", Clr.Id), cookie: c2);                      // the grant belongs to the first company only
        Assert.Equal(HttpStatusCode.Forbidden, foreign.Status);
        Assert.DoesNotContain(other.Id.ToString(), foreign.Body);
    }
}
