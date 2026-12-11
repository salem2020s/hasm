using System.Net;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Reporting;
using Microsoft.Extensions.DependencyInjection;

namespace Hasm.Database.IntegrationTests;

/// <summary>Security audit 5.2 SA-06 at the HTTP level: the export gate answers 429 with stable codes and Retry-After, and a slot is released after a successful and after a refused export (a slot that leaked would turn every later export into export_busy).</summary>
public class ExportGateEndpointTests : CashAccountTestBase
{
    private const string Url = "/api/v1/company/reports/cash-movement";
    private static readonly string[] Holder = [PermissionCatalog.Codes.CashAccountsView, PermissionCatalog.Codes.LedgerReportsView, PermissionCatalog.Codes.LedgerReportsExport];

    private static string Q(Guid id) => $"{Url}?cashAccountId={id}&from=2026-03-01&to=2026-03-31&format=csv";

    private async Task<(ExportGate Gate, Guid Account, string Cookie)> Setup(int total, int perMinute)
    {
        var gate = new ExportGate(new ReportOptions { MaxConcurrentExports = total, MaxConcurrentExportsPerUser = total, MaxExportsPerUserPerMinute = perMinute }, TimeProvider.System);
        await Start(extraServices: s => s.AddSingleton(gate));   // registered last: replaces the default gate
        var main = await MainBranch();
        var id = IdOf(await Create(await Manager(), Cashbox("ca", main, await Gl("1101"))));
        return (gate, id, await AsMember(Holder));
    }

    [PostgresFact]
    public async Task A_slot_is_released_after_every_successful_and_every_refused_export()
    {
        var (_, id, cookie) = await Setup(total: 1, perMinute: 1000);
        for (var i = 0; i < 5; i++) Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Get, Q(id), cookie: cookie)).Status);
        for (var i = 0; i < 3; i++)
        {
            var unknown = await Send(HttpMethod.Get, Q(Guid.NewGuid()), cookie: cookie);   // the build refuses: not found
            Assert.Equal(HttpStatusCode.NotFound, unknown.Status);
            Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Get, Q(id), cookie: cookie)).Status);
        }
    }

    [PostgresFact]
    public async Task A_busy_server_answers_429_export_busy_with_Retry_After_and_recovers_when_a_slot_frees()
    {
        var (gate, id, cookie) = await Setup(total: 1, perMinute: 1000);
        var held = gate.TryEnter(Guid.NewGuid()).Slot;
        Assert.NotNull(held);
        var busy = await Send(HttpMethod.Get, Q(id), cookie: cookie);
        Assert.Equal((HttpStatusCode.TooManyRequests, "export_busy"), (busy.Status, busy.Error));
        Assert.Equal("5", Assert.Single(busy.Headers.GetValues("Retry-After")));
        held!.Dispose();
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Get, Q(id), cookie: cookie)).Status);
    }

    [PostgresFact]
    public async Task The_per_user_rate_answers_429_export_rate_limited_with_Retry_After()
    {
        var (_, id, cookie) = await Setup(total: 4, perMinute: 3);
        for (var i = 0; i < 3; i++) Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Get, Q(id), cookie: cookie)).Status);
        var limited = await Send(HttpMethod.Get, Q(id), cookie: cookie);
        Assert.Equal((HttpStatusCode.TooManyRequests, "export_rate_limited"), (limited.Status, limited.Error));
        Assert.InRange(int.Parse(Assert.Single(limited.Headers.GetValues("Retry-After"))), 1, 60);
        // reading the report as JSON is not an export and is not gated
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Get, $"{Url}?cashAccountId={id}&from=2026-03-01&to=2026-03-31", cookie: cookie)).Status);
    }
}
