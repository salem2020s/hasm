using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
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

/// <summary>LW-M12 M-B phase 3.21 P2: the HTTP matrix of the recurring run management API over the REAL ledger service and PostgreSQL (TestServer host, fake access in place of the session lookup).</summary>
public class RecurringEndpointTests : B6TestBase
{
    private sealed class FakeAccess : IRecurringAccess
    {
        public bool Enabled { get; set; } = true;
        public RecurringApiPrincipal? Principal { get; set; }
        public IResult? Failure { get; set; }
        public Task<(RecurringApiPrincipal?, IResult?)> ResolveAsync(HttpContext http) => Task.FromResult((Principal, Failure));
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
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddAuthentication("T").AddScheme<AuthenticationSchemeOptions, AllowAll>("T", _ => { });
        builder.Services.AddAuthorization();
        builder.Services.AddSingleton(Resolver);
        builder.Services.AddSingleton(Atx);
        builder.Services.AddSingleton<TimeProvider>(Clock);
        builder.Services.AddHasmRecurringApi();
        builder.Services.AddSingleton<IRecurringAccess>(Access_);
        App = builder.Build();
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

    private async Task<(HttpStatusCode Status, JsonElement Json, HttpResponseMessage Raw)> Call(HttpMethod m, string path, object? body = null, string? ifMatch = null, string? rawBody = null)
    {
        using var req = new HttpRequestMessage(m, path);
        if (rawBody is not null) req.Content = new StringContent(rawBody, Encoding.UTF8, "application/json");
        else if (body is not null) req.Content = JsonContent.Create(body);
        if (ifMatch is not null) req.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        var res = await Http.SendAsync(req);
        var bytes = await res.Content.ReadAsByteArrayAsync();
        JsonElement json = default;
        if (res.Content.Headers.ContentType?.MediaType == "application/json" && bytes.Length > 0) json = JsonDocument.Parse(bytes).RootElement.Clone();
        return (res.StatusCode, json, res);
    }

    private static string Err(JsonElement j) => j.ValueKind == JsonValueKind.Object && j.TryGetProperty("error", out var e) ? e.GetString()! : "";
    private DateOnly Today => DateOnly.FromDateTime(Clock.GetUtcNow().UtcDateTime);

    private async Task<RecurringRunView> Claimed(Guid template, int cycle, DateOnly start)
    {
        var rule = new RecurrenceRule(RecurrenceUnit.Day, 1, start, null);
        var c = await Ledger.ClaimAsync(Actor, Company.Id, template, rule, cycle, Today);
        Assert.True(c.IsOk, c.Code);
        return c.Value!.Run;
    }

    private async Task<RecurringRunView> Failed(Guid template, int cycle, DateOnly start)
    {
        var run = await Claimed(template, cycle, start);
        var f = await Ledger.FailAsync(Actor, Company.Id, run.Id, run.Revision, "factory error");
        Assert.True(f.IsOk, f.Code);
        return f.Value!;
    }

    private static object Rule(DateOnly start, string unit = "day", int every = 1) => new { unit, every, start = start.ToString("yyyy-MM-dd") };

    [PostgresFact]
    public async Task Every_route_answers_501_recurring_not_enabled_while_permissions_are_unregistered_and_the_production_gate_is_closed()
    {
        await Host();
        Access_.Enabled = false;
        var id = Guid.NewGuid();
        var routes = new (HttpMethod, string)[] { (HttpMethod.Get, $"{B}/templates/{id}/runs"), (HttpMethod.Get, $"{B}/runs/{id}"), (HttpMethod.Post, $"{B}/runs/{id}/retry"), (HttpMethod.Post, $"{B}/templates/{id}/preview") };
        foreach (var (m, p) in routes)
        {
            var r = await Call(m, p);
            Assert.Equal(HttpStatusCode.NotImplemented, r.Status);
            Assert.Equal("recurring_not_enabled", Err(r.Json));
            Assert.Contains("no-store", r.Raw.Headers.CacheControl!.ToString());
        }
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Rr.Table}"));
        Assert.True(new SessionRecurringAccess(null!).Enabled);
        // LW-M12 intake: the real catalog now registers the codes (the gate is open), but NO preset role holds any of them: nobody can use the feature until a role is granted
        Assert.All(All, c => Assert.DoesNotContain(PresetHolders.Before0050, d => d.Value.Permissions.Contains(c)));
        Assert.All(All, PresetHolders.AssertHeldOnlyAsTheMatrixSays);   // system 0050 seeds the operational holders; the routes stay 501 behind their gate
    }

    [PostgresFact]
    public async Task Run_rows_are_listed_paged_filtered_read_with_an_etag_and_no_route_claims_or_produces()
    {
        await Host();
        var t = Guid.NewGuid();
        var start = Today.AddDays(-3);
        await Claimed(t, 0, start);
        var failed = await Failed(t, 1, start);
        await Claimed(Guid.NewGuid(), 0, start);                                    // another template: not listed
        var list = await Call(HttpMethod.Get, $"{B}/templates/{t}/runs");
        Assert.Equal(2, list.Json.GetProperty("total").GetInt32());
        Assert.Equal(new[] { 0, 1 }, list.Json.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("cycleIndex").GetInt32()).ToArray());
        Assert.Equal("failed", (await Call(HttpMethod.Get, $"{B}/templates/{t}/runs?status=failed")).Json.GetProperty("items")[0].GetProperty("status").GetString());
        Assert.Single((await Call(HttpMethod.Get, $"{B}/templates/{t}/runs?limit=1&offset=1")).Json.GetProperty("items").EnumerateArray());
        var one = await Call(HttpMethod.Get, $"{B}/runs/{failed.Id}");
        Assert.Equal("\"" + failed.Revision + "\"", one.Raw.Headers.ETag!.Tag);
        Assert.Equal("factory error", one.Json.GetProperty("failureReason").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await Call(HttpMethod.Get, $"{B}/runs/{Guid.NewGuid()}")).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(HttpMethod.Get, $"{B}/templates/{t}/runs?status=skipped")).Status);       // there is no skip status
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(HttpMethod.Get, $"{B}/templates/{t}/runs?companyId={Guid.NewGuid()}")).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(HttpMethod.Get, $"{B}/templates/{t}/runs?limit=9999")).Status);
        foreach (var (m, p) in new[] { (HttpMethod.Post, $"{B}/templates/{t}/runs"), (HttpMethod.Post, $"{B}/templates/{t}/claim"), (HttpMethod.Post, $"{B}/runs/{failed.Id}/skip"), (HttpMethod.Post, $"{B}/runs/{failed.Id}/produce"), (HttpMethod.Get, $"{B}/templates") })
            Assert.True((await Call(m, p)).Status is HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed);
        Assert.Equal(3L, await Sql<long>($"SELECT count(*) FROM {Rr.Table}"));
    }

    [PostgresFact]
    public async Task Retry_is_disabled_fail_closed_answers_501_and_writes_nothing_while_the_request_shape_is_still_validated()
    {
        await Host();
        var t = Guid.NewGuid();
        var failed = await Failed(t, 0, Today.AddDays(-1));
        var other = Guid.NewGuid();
        var before = (await Ledger.GetAsync(Company.Id, failed.Id))!;
        Access_.Principal = new RecurringApiPrincipal(other, Company.Id, new HashSet<string>(All));          // a different session user retries
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(HttpMethod.Post, $"{B}/runs/{failed.Id}/retry", new { reason = "x", userId = Guid.NewGuid() }, ifMatch: $"\"{failed.Revision}\"")).Status);   // no body, no forged actor
        var off = await Call(HttpMethod.Post, $"{B}/runs/{failed.Id}/retry", ifMatch: $"\"{failed.Revision}\"");
        Assert.Equal((HttpStatusCode.NotImplemented, "recurring_retry_not_available"), (off.Status, Err(off.Json)));
        Access_.Principal = new RecurringApiPrincipal(other, Company.Id, new HashSet<string> { RecurringApiPermissions.View });
        Assert.Equal(HttpStatusCode.Forbidden, (await Call(HttpMethod.Post, $"{B}/runs/{failed.Id}/retry", ifMatch: $"\"{failed.Revision}\"")).Status);
        var row = (await Ledger.GetAsync(Company.Id, failed.Id))!;
        Assert.Equal((before.Status, before.Attempt, before.Revision), (row.Status, row.Attempt, row.Revision));                                                               // still Failed, same attempt: the disabled route wrote nothing
        Assert.Equal(0L, await Events(RecurringAuditEvents.RunRetried));
    }

    [PostgresFact]
    public async Task Preview_lists_due_cycles_in_the_company_time_zone_excludes_run_cycles_applies_the_window_and_writes_nothing()
    {
        await Host();
        var t = Guid.NewGuid();
        var start = Today.AddDays(-4);
        await Claimed(t, 0, start);                                                    // cycle 0 already has a run
        var before = await Sql<long>($"SELECT count(*) FROM {Rr.Table}");
        var p0 = await Call(HttpMethod.Post, $"{B}/templates/{t}/preview", new { rule = Rule(start), timeZoneId = "UTC" });
        Assert.Equal(HttpStatusCode.OK, p0.Status);
        var c0 = p0.Json.GetProperty("cycles").EnumerateArray().ToArray();
        Assert.Equal(new[] { 1, 2, 3, 4 }, c0.Select(c => c.GetProperty("cycleIndex").GetInt32()).ToArray());
        Assert.Equal(new[] { "skipped_beyond_window", "skipped_beyond_window", "skipped_beyond_window", "due" }, c0.Select(c => c.GetProperty("disposition").GetString()).ToArray());   // default window 0 (N-321-2)
        var p2 = await Call(HttpMethod.Post, $"{B}/templates/{t}/preview", new { rule = Rule(start), timeZoneId = "UTC", catchUpWindowDays = 2, maxCycles = 2 });
        Assert.True(p2.Json.GetProperty("truncated").GetBoolean());
        Assert.Equal(2, p2.Json.GetProperty("cycles").GetArrayLength());
        Assert.Equal(before, await Sql<long>($"SELECT count(*) FROM {Rr.Table}"));
        Assert.Equal(0L, await Events(RecurringAuditEvents.RunClaimed) - 1);          // only the setup claim
    }

    [PostgresFact]
    public async Task Preview_refuses_hostile_and_invalid_input()
    {
        await Host();
        var t = Guid.NewGuid();
        var start = Today.AddDays(-1);
        string P = $"{B}/templates/{t}/preview";
        Assert.Equal("invalid_time_zone", (await Call(HttpMethod.Post, P, new { rule = Rule(start), timeZoneId = "Nowhere/Land" })).Json.GetProperty("fields")[0].GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(HttpMethod.Post, P, new { rule = Rule(start), timeZoneId = "UTC", extra = 1 })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(HttpMethod.Post, P, new { rule = new { unit = "day", every = 1, start = start.ToString("yyyy-MM-dd"), x = 1 }, timeZoneId = "UTC" })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(HttpMethod.Post, P, new { rule = Rule(start, "fortnight"), timeZoneId = "UTC" })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(HttpMethod.Post, P, new { rule = Rule(start, every: 0), timeZoneId = "UTC" })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(HttpMethod.Post, P, new { rule = Rule(start, every: 400), timeZoneId = "UTC" })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(HttpMethod.Post, P, new { rule = new { unit = "day", every = 1, start = "2026-13-40" }, timeZoneId = "UTC" })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(HttpMethod.Post, P, new { rule = Rule(start), timeZoneId = "UTC", catchUpWindowDays = -1 })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(HttpMethod.Post, P, new { rule = Rule(start), timeZoneId = "UTC", maxCycles = 5000 })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(HttpMethod.Post, P, new { rule = Rule(new DateOnly(1700, 1, 1)), timeZoneId = "UTC" })).Status);                 // scan limit: more than 100000 cycles behind
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(HttpMethod.Post, P, rawBody: "{\"rule\":1,\"timeZoneId\":\"UTC\"}")).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(HttpMethod.Post, P, rawBody: "{not json")).Status);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, (await Call(HttpMethod.Post, P, rawBody: "{\"timeZoneId\":\"" + new string('a', 20000) + "\"}")).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(HttpMethod.Post, P + "?x=1", new { rule = Rule(start), timeZoneId = "UTC" })).Status);
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Rr.Table}"));
    }

    [PostgresFact]
    public async Task Permission_matrix_unauthenticated_and_company_isolation()
    {
        await Host();
        var t = Guid.NewGuid();
        var failed = await Failed(t, 0, Today.AddDays(-1));
        var cases = new (string Perm, Func<Task<HttpStatusCode>> Run)[]
        {
            (RecurringApiPermissions.View, async () => (await Call(HttpMethod.Get, $"{B}/templates/{t}/runs")).Status),
            (RecurringApiPermissions.View, async () => (await Call(HttpMethod.Get, $"{B}/runs/{failed.Id}")).Status),
            (RecurringApiPermissions.View, async () => (await Call(HttpMethod.Post, $"{B}/templates/{t}/preview", new { rule = Rule(Today), timeZoneId = "UTC" })).Status),
            (RecurringApiPermissions.Retry, async () => (await Call(HttpMethod.Post, $"{B}/runs/{failed.Id}/retry", ifMatch: $"\"{failed.Revision}\"")).Status),
        };
        foreach (var (perm, run) in cases)
        {
            Access_.Principal = new RecurringApiPrincipal(Actor, Company.Id, All.Where(p => p != perm).ToHashSet());
            Assert.Equal(HttpStatusCode.Forbidden, await run());
        }
        Assert.Equal(3, (int)(await Ledger.GetAsync(Company.Id, failed.Id))!.Status);                                      // still Failed: refused calls wrote nothing
        Access_.Principal = new RecurringApiPrincipal(Actor, Guid.NewGuid(), new HashSet<string>(All));                    // another company: the resolver is bound to one database, so it fails closed
        await Assert.ThrowsAnyAsync<Exception>(async () => await Call(HttpMethod.Get, $"{B}/runs/{failed.Id}"));
        Access_.Principal = null; Access_.Failure = Results.Json(new { error = "unauthenticated" }, statusCode: 401);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Call(HttpMethod.Get, $"{B}/runs/{failed.Id}")).Status);
    }
}
