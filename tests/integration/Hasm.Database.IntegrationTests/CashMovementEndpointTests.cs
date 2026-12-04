using System.Net;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Security;

namespace Hasm.Database.IntegrationTests;

/// <summary>Phase 3.14 slice S5 (RR-4), HTTP level: <c>GET /api/v1/company/reports/cash-movement</c> is authorized twice (cash account on the branch, ledger report), never reveals another branch's account, masks the bank number and writes nothing.</summary>
public class CashMovementEndpointTests : CashAccountTestBase
{
    private const string Url = "/api/v1/company/reports/cash-movement";
    private const string Full = "SA0380000000608010167519";
    private static readonly string[] Both = [PermissionCatalog.Codes.CashAccountsView, PermissionCatalog.Codes.LedgerReportsView];

    private static string Q(Guid? id, string from = "2026-03-01", string to = "2026-03-31") => $"{Url}?cashAccountId={id}&from={from}&to={to}";

    [PostgresFact]
    public async Task The_report_needs_both_permissions_answers_an_unheld_branch_like_an_unknown_id_and_writes_nothing()
    {
        await Start();
        var main = await MainBranch(); var b2 = (await Make("B2")).Id;
        var admin = await Manager();
        var idA = IdOf(await Create(admin, Cashbox("ca", main, await Gl("1101"))));
        var idB = IdOf(await Create(admin, Cashbox("cb", b2, await Gl("1102"))));
        var events = await Sql<long>("SELECT count(*) FROM " + CompanySchema_Audit());

        var both = await AsMember(Both, ScopeKind.Branch, main);
        var ok = await Send(HttpMethod.Get, Q(idA), cookie: both);
        Assert.Equal(HttpStatusCode.OK, ok.Status);
        Assert.Equal("CA", ok.Json.GetProperty("cashAccount").GetProperty("code").GetString());
        Assert.Equal("0.0000", ok.Json.GetProperty("closing").GetString());
        Assert.Equal(0, ok.Json.GetProperty("totalLines").GetInt32());
        var other = await Send(HttpMethod.Get, Q(idB), cookie: both);
        var unknown = await Send(HttpMethod.Get, Q(Guid.NewGuid()), cookie: both);
        Assert.Equal((HttpStatusCode.NotFound, "cash_account_not_found"), (other.Status, other.Error));
        Assert.Equal((other.Status, other.Error), (unknown.Status, unknown.Error));
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, Q(idA), cookie: await AsMember([PermissionCatalog.Codes.CashAccountsView]))).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, Q(idA), cookie: await AsMember([PermissionCatalog.Codes.LedgerReportsView]))).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, Q(idA), cookie: await AsMember([PermissionCatalog.Codes.WarehousesView]))).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Get, $"{Url}?from=2026-03-01&to=2026-03-31", cookie: both)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Get, Q(idA, "2026-03-31", "2026-03-01"), cookie: both)).Status);
        // viewing is not exporting
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, Q(idA) + "&format=csv", cookie: both)).Status);
        Assert.Equal(events, await Sql<long>("SELECT count(*) FROM " + CompanySchema_Audit()));
    }

    [PostgresFact]
    public async Task The_bank_number_is_masked_in_the_body_and_never_appears_in_the_export_even_for_a_sensitive_holder()
    {
        await Start();
        var main = await MainBranch();
        var id = IdOf(await Create(await Manager(), Bank("bk", main, await Gl("1101"), Full)));
        var holder = await AsMember([.. Both, PermissionCatalog.Codes.LedgerReportsExport, PermissionCatalog.Codes.CashAccountsSensitiveView]);
        var r = await Send(HttpMethod.Get, Q(id), cookie: holder);
        Assert.Equal(HttpStatusCode.OK, r.Status);
        Assert.StartsWith("****", r.Json.GetProperty("cashAccount").GetProperty("accountNumberMasked").GetString());
        Assert.DoesNotContain(Full, r.Body);
        Assert.DoesNotContain(Full[^6..], r.Body);
        Assert.Equal("no-store", r.Headers.CacheControl?.ToString());
        var csv = await Send(HttpMethod.Get, Q(id) + "&format=csv", cookie: holder);
        Assert.Equal(HttpStatusCode.OK, csv.Status);
        Assert.DoesNotContain(Full, csv.Body);
        Assert.DoesNotContain(Full[^6..], csv.Body);
    }

    private static string CompanySchema_Audit() => $"{Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit.Table}";
}
