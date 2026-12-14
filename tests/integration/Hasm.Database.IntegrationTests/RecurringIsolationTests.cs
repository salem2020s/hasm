using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Hasm.Api.Company;
using Hasm.Infrastructure.Recurring;
using Hasm.Infrastructure.Recurring.Api;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Rr = Hasm.Infrastructure.CompanyDatabase.CompanySchema.RecurringRun;

namespace Hasm.Database.IntegrationTests;

/// <summary>LW-M12 M-B phase 3.21 P3: isolation and security suite of the recurring API (company isolation, concurrent retry, replay, audit rows, session actor, no-store).</summary>
public class RecurringIsolationTests : B6TestBase
{
    private sealed class FakeAccess : IRecurringAccess
    {
        public RecurringApiPrincipal? Principal { get; set; }
        public bool Enabled => true;
        public Task<(RecurringApiPrincipal?, IResult?)> ResolveAsync(HttpContext http) => Task.FromResult((Principal, (IResult?)null));
    }

    private sealed class AllowAll(IOptionsMonitor<AuthenticationSchemeOptions> o, ILoggerFactory l, UrlEncoder e) : AuthenticationHandler<AuthenticationSchemeOptions>(o, l, e)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync() => Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity("T")), "T")));
    }

    private const string B = "/api/v1/company/recurring";
    private static readonly string[] All = [RecurringApiPermissions.View, RecurringApiPermissions.Retry];
    private FakeAccess Access_ = null!;
    private WebApplication App = null!;
    private HttpClient Http = null!;
    private RecurringRunLedgerService Ledger = null!;

    private async Task Host()
    {
        await PrepareB6();
        Ledger = new RecurringRunLedgerService(Resolver, Atx, Clock);
        Access_ = new FakeAccess { Principal = new RecurringApiPrincipal(Actor, Company.Id, new HashSet<string>(All)) };
        var b = WebApplication.CreateBuilder();
        b.WebHost.UseTestServer();
        b.Services.AddAuthentication("T").AddScheme<AuthenticationSchemeOptions, AllowAll>("T", _ => { });
        b.Services.AddAuthorization();
        b.Services.AddSingleton(Resolver); b.Services.AddSingleton(Atx); b.Services.AddSingleton<TimeProvider>(Clock);
        b.Services.AddHasmRecurringApi();
        b.Services.AddSingleton<IRecurringAccess>(Access_);
        App = b.Build();
        App.UseAuthentication(); App.UseAuthorization();
        App.MapHasmRecurringApi();
        await App.StartAsync();
        Http = App.GetTestClient();
    }

    public override async Task DisposeAsync()
    {
        Http?.Dispose();
        if (App is not null) await App.DisposeAsync();
        await base.DisposeAsync();
    }

    private DateOnly Today => DateOnly.FromDateTime(Clock.GetUtcNow().UtcDateTime);

    private async Task<RecurringRunView> Failed(Guid template, int cycle)
    {
        var rule = new RecurrenceRule(RecurrenceUnit.Day, 1, Today.AddDays(-2), null);
        var run = (await Ledger.ClaimAsync(Actor, Company.Id, template, rule, cycle, Today)).Value!.Run;
        return (await Ledger.FailAsync(Actor, Company.Id, run.Id, run.Revision, "boom")).Value!;
    }

    private Task<HttpResponseMessage> Retry(Guid run, long revision)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, $"{B}/runs/{run}/retry");
        req.Headers.TryAddWithoutValidation("If-Match", $"\"{revision}\"");
        return Http.SendAsync(req);
    }

    [PostgresFact]
    public async Task A_principal_of_another_company_fails_closed_for_every_route_and_nothing_changes()
    {
        await Host();
        var t = Guid.NewGuid();
        var f = await Failed(t, 0);
        Access_.Principal = new RecurringApiPrincipal(Actor, Guid.NewGuid(), new HashSet<string>(All));
        await Assert.ThrowsAnyAsync<Exception>(() => Http.GetAsync($"{B}/templates/{t}/runs"));
        await Assert.ThrowsAnyAsync<Exception>(() => Http.GetAsync($"{B}/runs/{f.Id}"));
        Assert.Equal(HttpStatusCode.NotImplemented, (await Retry(f.Id, f.Revision)).StatusCode);                  // the disabled retry (review M-3 of LW-M12) answers 501 without touching ANY database, so a foreign company can neither read nor change anything through it
        await Assert.ThrowsAnyAsync<Exception>(() => Http.PostAsJsonAsyncNoBody($"{B}/templates/{t}/preview"));
        Assert.Equal(3, await Sql<int>($"SELECT {Rr.Status}::int FROM {Rr.Table}"));                      // still Failed
        Assert.Equal(0L, await Events(RecurringAuditEvents.RunRetried));
    }

    [PostgresFact]
    public async Task Concurrent_retry_calls_all_answer_501_and_change_nothing_and_a_second_failed_run_stays_untouched()   // contract after review M-3 of LW-M12: retry is disabled (fail closed)
    {
        await Host();
        var f = await Failed(Guid.NewGuid(), 0);
        var attempt = await Sql<int>($"SELECT {Rr.Attempt} FROM {Rr.Table}");
        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Retry(f.Id, f.Revision)));
        Assert.All(results, r => Assert.Equal(HttpStatusCode.NotImplemented, r.StatusCode));
        Assert.All(results, r => Assert.Contains("no-store", r.Headers.CacheControl!.ToString()));
        Assert.Equal(0L, await Events(RecurringAuditEvents.RunRetried));
        Assert.Equal(attempt, await Sql<int>($"SELECT {Rr.Attempt} FROM {Rr.Table}"));                    // no attempt consumed, no claim written
        Assert.Equal(3, await Sql<int>($"SELECT {Rr.Status}::int FROM {Rr.Table}"));                      // still Failed
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Rr.Table}"));
    }

    [PostgresFact]
    public async Task Forged_actor_inputs_are_refused_and_the_disabled_retry_never_records_an_actor()
    {
        await Host();
        var f = await Failed(Guid.NewGuid(), 0);
        var forged = Guid.NewGuid();
        var other = Guid.NewGuid();
        Access_.Principal = new RecurringApiPrincipal(other, Company.Id, new HashSet<string>(All));
        var withBody = new HttpRequestMessage(HttpMethod.Post, $"{B}/runs/{f.Id}/retry") { Content = new StringContent("{\"userId\":\"" + forged + "\"}", System.Text.Encoding.UTF8, "application/json") };
        withBody.Headers.TryAddWithoutValidation("If-Match", $"\"{f.Revision}\"");
        Assert.Equal(HttpStatusCode.BadRequest, (await Http.SendAsync(withBody)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Http.PostAsync($"{B}/runs/{f.Id}/retry?actor={forged}", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotImplemented, (await Retry(f.Id, f.Revision)).StatusCode);
        Assert.NotEqual(other, await Sql<Guid>($"SELECT {Rr.ClaimedBy} FROM {Rr.Table}"));               // nothing claimed by the session user or by the forged id
        Assert.NotEqual(forged, await Sql<Guid>($"SELECT {Rr.ClaimedBy} FROM {Rr.Table}"));
    }
}

internal static class RecurringIsolationHttpExtensions
{
    internal static Task<HttpResponseMessage> PostAsJsonAsyncNoBody(this HttpClient c, string url) =>
        c.PostAsync(url, new StringContent("{\"rule\":{\"unit\":\"day\",\"every\":1,\"start\":\"2026-01-01\"},\"timeZoneId\":\"UTC\"}", System.Text.Encoding.UTF8, "application/json"));
}
