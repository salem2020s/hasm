using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Hasm.Api.Company;
using Hasm.Infrastructure.BankReconciliation;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Bi = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BankStatementImport;
using Bm = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BankMatch;
using Bs = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BankReconciliationSession;
using Br = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Branch;
using Ca = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashAccount;
using Jl = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalLine;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// LW-M12 M-B phase 3.20 P1: the HTTP matrix of the reconciliation API over the REAL manager and PostgreSQL. Program.cs is not wired by this package, so a TestServer host maps exactly
/// <c>MapHasmBankReconciliationApi</c> with a fake <see cref="IReconciliationAccess"/> (the session lookup) and an in-memory source store (production registers none: import answers 501).
/// </summary>
public class BankReconciliationEndpointTests : B6TestBase
{
    private sealed class FakeAccess : IReconciliationAccess
    {
        public bool Enabled { get; set; } = true;
        public ReconciliationPrincipal? Principal { get; set; }
        public IResult? Failure { get; set; }
        public Task<(ReconciliationPrincipal?, IResult?)> ResolveAsync(HttpContext http) => Task.FromResult((Principal, Failure));
    }

    private sealed class MemoryStore : IStatementSourceStore
    {
        public List<string> Kept { get; } = [];
        public Task<string> RetainAsync(Guid companyId, string sha256, byte[] source, short sourceFormat, string parserVersion, CancellationToken ct) { lock (Kept) Kept.Add(sha256); return Task.FromResult(sha256); }
    }

    private sealed class AllowAll(IOptionsMonitor<AuthenticationSchemeOptions> o, ILoggerFactory l, UrlEncoder e) : AuthenticationHandler<AuthenticationSchemeOptions>(o, l, e)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync() => Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity("T")), "T")));
    }

    private static readonly string[] Served = [ReconciliationPermissions.View, ReconciliationPermissions.Import, ReconciliationPermissions.Match, ReconciliationPermissions.Review, ReconciliationPermissions.AcknowledgeFlag];
    private static readonly Guid Reviewer = Guid.NewGuid();
    private const string R = "/api/v1/company/bank-reconciliation";

    private FakeAccess Access_ = null!;
    private MemoryStore Store = null!;
    private WebApplication App = null!;
    private HttpClient Http = null!;
    private Guid account;

    private async Task Host(bool withStore = true)
    {
        await PrepareB6();
        account = Guid.NewGuid();
        await Sql($"INSERT INTO {Ca.Table} ({Ca.Id}, {Ca.Kind}, {Ca.Code}, {Ca.NameEn}, {Ca.BranchId}, {Ca.AccountId}, {Ca.Currency}, {Ca.BankName}, {Ca.BankBranchName}, {Ca.NumberCipher}, {Ca.NumberKeyId}, {Ca.NumberTail}, {Ca.IsActive}, {Ca.Revision}, {Ca.CreatedBy}, {Ca.CreatedAtUtc}, {Ca.UpdatedAtUtc}) " +
            $"VALUES ('{account}', 2, 'EP1', 'Bank', (SELECT {Br.Id} FROM {Br.Table} WHERE {Br.IsMain}), '{Cash.Id}', 'JOD', 'B', 'BB', '\\x00ff'::bytea, 'k1', '7519', true, 1, '{Guid.NewGuid()}', now(), now())");
        Store = new MemoryStore();
        Access_ = new FakeAccess { Principal = new ReconciliationPrincipal(Actor, Company.Id, new HashSet<string>(Served)) };
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddAuthentication("T").AddScheme<AuthenticationSchemeOptions, AllowAll>("T", _ => { });
        builder.Services.AddAuthorization();
        builder.Services.AddSingleton(Resolver);
        builder.Services.AddSingleton(Atx);
        builder.Services.AddSingleton<TimeProvider>(Clock);
        builder.Services.AddHasmBankReconciliationApi();
        builder.Services.AddSingleton<IReconciliationAccess>(Access_);
        if (withStore) builder.Services.AddSingleton<IStatementSourceStore>(Store);
        App = builder.Build();
        App.UseAuthentication(); App.UseAuthorization();
        App.MapHasmBankReconciliationApi();
        await App.StartAsync();
        Http = App.GetTestClient();
    }

    public override async Task DisposeAsync()
    {
        Http?.Dispose();
        if (App is not null) await App.DisposeAsync();
        await base.DisposeAsync();
    }

    private void As(Guid user, params string[] permissions) => Access_.Principal = new ReconciliationPrincipal(user, Company.Id, new HashSet<string>(permissions.Length == 0 ? Served : permissions));

    private async Task<(HttpStatusCode Status, JsonElement Json, HttpResponseMessage Raw)> Call(HttpMethod m, string path, object? body = null, string? ifMatch = null, string? rawBody = null)
    {
        using var req = new HttpRequestMessage(m, path);
        if (rawBody is not null) req.Content = new StringContent(rawBody, Encoding.UTF8, "application/json");
        else if (body is not null) req.Content = JsonContent.Create(body);
        if (ifMatch is not null) req.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        return await Send(req);
    }

    private async Task<(HttpStatusCode, JsonElement, HttpResponseMessage)> Send(HttpRequestMessage req)
    {
        var res = await Http.SendAsync(req);
        var bytes = await res.Content.ReadAsByteArrayAsync();
        JsonElement json = default;
        if (res.Content.Headers.ContentType?.MediaType == "application/json" && bytes.Length > 0) json = JsonDocument.Parse(bytes).RootElement.Clone();
        return (res.StatusCode, json, res);
    }

    private async Task<(HttpStatusCode Status, JsonElement Json, HttpResponseMessage Raw)> Upload(byte[] bytes, string contentType = "text/csv")
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, $"{R}/accounts/{account}/statements") { Content = new ByteArrayContent(bytes) };
        req.Content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        return await Send(req);
    }

    private static string Err(JsonElement j) => j.ValueKind == JsonValueKind.Object && j.TryGetProperty("error", out var e) ? e.GetString()! : "";
    private static byte[] Csv(string no = "ST-1", decimal amount = 100m) => Encoding.UTF8.GetBytes($"date,amount,currency,reference,statement_no\n2026-03-10,{amount},JOD,R1,{no}\n");

    private async Task<Guid> PostedBankLine(decimal amount)
    {
        var e = await Posted(Entry("2026-03-10", Dr(Cash.Id, amount), Cr(Sales.Id, amount)));
        return await Sql<Guid>($"SELECT {Jl.Id} FROM {Jl.Table} WHERE {Jl.Entry} = '{e.Header.Id}' AND {Jl.Account} = '{Cash.Id}'");
    }

    [PostgresFact]
    public async Task Every_route_answers_501_reconciliation_not_enabled_while_permissions_are_unregistered_and_the_production_gate_is_closed()
    {
        await Host();
        Access_.Enabled = false;
        var id = Guid.NewGuid();
        var routes = new (HttpMethod, string)[]
        {
            (HttpMethod.Post, $"{R}/accounts/{id}/sessions"), (HttpMethod.Get, $"{R}/sessions/{id}"), (HttpMethod.Post, $"{R}/accounts/{id}/statements"), (HttpMethod.Get, $"{R}/accounts/{id}/statement-lines/unmatched"),
            (HttpMethod.Get, $"{R}/accounts/{id}/suggestions"), (HttpMethod.Get, $"{R}/accounts/{id}/difference"), (HttpMethod.Post, $"{R}/sessions/{id}/matches"), (HttpMethod.Post, $"{R}/matches/{id}/void"),
            (HttpMethod.Post, $"{R}/sessions/{id}/review"), (HttpMethod.Get, $"{R}/flags"), (HttpMethod.Post, $"{R}/flags/{id}/acknowledge"),
        };
        foreach (var (m, p) in routes)
        {
            var r = await Call(m, p);
            Assert.Equal(HttpStatusCode.NotImplemented, r.Status);
            Assert.Equal("reconciliation_not_enabled", Err(r.Json));
            Assert.Contains("no-store", r.Raw.Headers.CacheControl!.ToString());
        }
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Bs.Table}"));
        Assert.True(new SessionReconciliationAccess(null!).Enabled);
        // LW-M12 intake: the real catalog now registers the codes (the gate is open), but NO preset role holds any of them: nobody can use the feature until a role is granted
        Assert.All(Hasm.Infrastructure.BankReconciliation.Api.ReconciliationApiPermissions.MustBeRegistered, c => Assert.DoesNotContain(PresetHolders.Before0050, d => d.Value.Permissions.Contains(c)));
        Assert.All(Hasm.Infrastructure.BankReconciliation.Api.ReconciliationApiPermissions.MustBeRegistered, PresetHolders.AssertHeldOnlyAsTheMatrixSays);   // system 0050: reconciliation-preparer / reconciliation-reviewer, never both duties
    }

    [PostgresFact]
    public async Task There_is_no_close_decide_or_forced_route_and_close_is_never_in_the_served_permissions()
    {
        await Host();
        var sid = Guid.NewGuid();
        foreach (var p in new[] { $"{R}/sessions/{sid}/close", $"{R}/sessions/{sid}/decide", $"{R}/sessions/{sid}/force-close", $"{R}/lines/{sid}/decide" })
        {
            var r = await Call(HttpMethod.Post, p);
            Assert.True(r.Status is HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed);
        }
        Assert.DoesNotContain(ReconciliationPermissions.Close, Hasm.Infrastructure.BankReconciliation.Api.ReconciliationApiPermissions.Served);
        Assert.DoesNotContain(ReconciliationPermissions.DecideLine, Hasm.Infrastructure.BankReconciliation.Api.ReconciliationApiPermissions.Served);
    }

    [PostgresFact]
    public async Task Import_answers_501_when_no_source_store_is_registered_and_writes_nothing()
    {
        await Host(withStore: false);
        var r = await Upload(Csv());
        Assert.Equal(HttpStatusCode.NotImplemented, r.Status);
        Assert.Equal("statement_source_store_not_configured", Err(r.Json));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Bi.Table}"));
    }

    [PostgresFact]
    public async Task Full_lifecycle_import_match_review_by_another_identity_and_a_frozen_session_without_any_close()
    {
        await Host();
        var imp = await Upload(Csv());
        Assert.Equal(HttpStatusCode.Created, imp.Status);
        Assert.Equal(1, imp.Json.GetProperty("created").GetInt32());
        Assert.Single(Store.Kept);
        var ledger = await PostedBankLine(100m);

        var open = await Call(HttpMethod.Post, $"{R}/accounts/{account}/sessions");
        Assert.Equal(HttpStatusCode.Created, open.Status);
        Assert.Equal("open", open.Json.GetProperty("state").GetString());
        Assert.Equal(Actor, open.Json.GetProperty("openedBy").GetGuid());
        var sid = open.Json.GetProperty("id").GetGuid();
        var rev = open.Json.GetProperty("revision").GetInt64();

        var lines = await Call(HttpMethod.Get, $"{R}/accounts/{account}/statement-lines/unmatched");
        Assert.Equal(1, lines.Json.GetProperty("total").GetInt32());
        var lineId = lines.Json.GetProperty("items")[0].GetProperty("id").GetGuid();
        var sug = await Call(HttpMethod.Get, $"{R}/accounts/{account}/suggestions?dateWindowDays=5&maxGroupSize=2");
        Assert.Equal("onetoone", sug.Json.GetProperty("items")[0].GetProperty("kind").GetString());
        var diff = await Call(HttpMethod.Get, $"{R}/accounts/{account}/difference");
        Assert.False(diff.Json.GetProperty("items")[0].GetProperty("isFullyMatched").GetBoolean());

        var match = await Call(HttpMethod.Post, $"{R}/sessions/{sid}/matches", new { statementLineId = lineId, journalLineId = ledger, amount = 100m });
        Assert.Equal(HttpStatusCode.Created, match.Status);
        Assert.Empty((await Call(HttpMethod.Get, $"{R}/accounts/{account}/difference")).Json.GetProperty("items").EnumerateArray());

        // review: If-Match is required, the opener is refused, another identity succeeds
        Assert.Equal(HttpStatusCode.PreconditionRequired, (await Call(HttpMethod.Post, $"{R}/sessions/{sid}/review")).Status);
        var own = await Call(HttpMethod.Post, $"{R}/sessions/{sid}/review", ifMatch: $"\"{rev}\"");
        Assert.Equal((HttpStatusCode.Conflict, "reviewer_not_independent"), (own.Status, Err(own.Json)));
        As(Reviewer);
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await Call(HttpMethod.Post, $"{R}/sessions/{sid}/review", ifMatch: "\"999\"")).Status);
        var rv = await Call(HttpMethod.Post, $"{R}/sessions/{sid}/review", ifMatch: $"\"{rev}\"");
        Assert.Equal(HttpStatusCode.OK, rv.Status);
        Assert.Equal("reviewed", rv.Json.GetProperty("session").GetProperty("state").GetString());
        Assert.Equal(Reviewer, rv.Json.GetProperty("session").GetProperty("reviewedBy").GetGuid());

        // frozen
        var frozen = await Call(HttpMethod.Post, $"{R}/sessions/{sid}/matches", new { statementLineId = lineId, journalLineId = ledger, amount = 1m });
        Assert.Equal((HttpStatusCode.Conflict, "session_reviewed"), (frozen.Status, Err(frozen.Json)));
        var g = await Call(HttpMethod.Get, $"{R}/sessions/{sid}");
        Assert.Equal("reviewed", g.Json.GetProperty("state").GetString());
        Assert.True(await Sql<bool>($"SELECT {Bs.ClosedAtUtc} IS NULL FROM {Bs.Table}"));
        Assert.Equal(1L, await Events(BankReconciliationAuditEvents.SessionReviewed));
    }

    [PostgresFact]
    public async Task Void_match_and_flag_listing_and_acknowledge_work_and_unknown_ids_are_not_found()
    {
        await Host();
        await Upload(Csv());
        var ledger = await PostedBankLine(100m);
        var sid = (await Call(HttpMethod.Post, $"{R}/accounts/{account}/sessions")).Json.GetProperty("id").GetGuid();
        var lineId = (await Call(HttpMethod.Get, $"{R}/accounts/{account}/statement-lines/unmatched")).Json.GetProperty("items")[0].GetProperty("id").GetGuid();
        var mid = (await Call(HttpMethod.Post, $"{R}/sessions/{sid}/matches", new { statementLineId = lineId, journalLineId = ledger, amount = 100m })).Json.GetProperty("id").GetGuid();
        var voided = await Call(HttpMethod.Post, $"{R}/matches/{mid}/void");
        Assert.Equal(HttpStatusCode.OK, voided.Status);
        Assert.True(voided.Json.GetProperty("isVoided").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, (await Call(HttpMethod.Post, $"{R}/matches/{Guid.NewGuid()}/void")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await Call(HttpMethod.Get, $"{R}/sessions/{Guid.NewGuid()}")).Status);
        var flags = await Call(HttpMethod.Get, $"{R}/flags?bankAccountId={account}");
        Assert.Equal(0, flags.Json.GetProperty("total").GetInt32());
        var noFlag = await Call(HttpMethod.Post, $"{R}/flags/{Guid.NewGuid()}/acknowledge", new { note = "checked" });
        Assert.Equal(HttpStatusCode.PreconditionFailed, noFlag.Status);   // the engine's code for an unknown or not-open flag, mapped one to one
        Assert.Equal(0L, await Events(BankReconciliationAuditEvents.ReversalAcknowledged));
    }

    [PostgresFact]
    public async Task Permission_matrix_each_operation_needs_its_own_permission_and_a_refused_call_writes_nothing()
    {
        await Host();
        await Upload(Csv());
        var sid = (await Call(HttpMethod.Post, $"{R}/accounts/{account}/sessions")).Json.GetProperty("id").GetGuid();
        var cases = new (string Perm, Func<Task<HttpStatusCode>> Run)[]
        {
            (ReconciliationPermissions.Match, async () => (await Call(HttpMethod.Post, $"{R}/accounts/{account}/sessions")).Status),
            (ReconciliationPermissions.Import, async () => (await Upload(Csv("ST-2"))).Status),
            (ReconciliationPermissions.Match, async () => (await Call(HttpMethod.Post, $"{R}/sessions/{sid}/matches", new { statementLineId = Guid.NewGuid(), journalLineId = Guid.NewGuid(), amount = 1m })).Status),
            (ReconciliationPermissions.Match, async () => (await Call(HttpMethod.Post, $"{R}/matches/{Guid.NewGuid()}/void")).Status),
            (ReconciliationPermissions.Review, async () => (await Call(HttpMethod.Post, $"{R}/sessions/{sid}/review", ifMatch: "\"1\"")).Status),
            (ReconciliationPermissions.AcknowledgeFlag, async () => (await Call(HttpMethod.Post, $"{R}/flags/{Guid.NewGuid()}/acknowledge", new { note = "x" })).Status),
            (ReconciliationPermissions.View, async () => (await Call(HttpMethod.Get, $"{R}/sessions/{sid}")).Status),
            (ReconciliationPermissions.View, async () => (await Call(HttpMethod.Get, $"{R}/flags")).Status),
            (ReconciliationPermissions.View, async () => (await Call(HttpMethod.Get, $"{R}/accounts/{account}/suggestions")).Status),
            (ReconciliationPermissions.View, async () => (await Call(HttpMethod.Get, $"{R}/accounts/{account}/statement-lines/unmatched")).Status),
            (ReconciliationPermissions.View, async () => (await Call(HttpMethod.Get, $"{R}/accounts/{account}/difference")).Status),
        };
        foreach (var (perm, run) in cases)
        {
            As(Actor, Served.Where(p => p != perm).ToArray());
            Assert.Equal(HttpStatusCode.Forbidden, await run());
        }
        As(Actor, ReconciliationPermissions.Close);        // a close permission alone grants nothing here
        Assert.Equal(HttpStatusCode.Forbidden, (await Call(HttpMethod.Get, $"{R}/flags")).Status);
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Bi.Table}"));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Bs.Table}"));
    }

    [PostgresFact]
    public async Task Forged_actor_company_fields_unknown_properties_and_hostile_bodies_are_refused_and_the_actor_is_the_session_user()
    {
        await Host();
        var forged = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(HttpMethod.Post, $"{R}/accounts/{account}/sessions", new { userId = forged })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(HttpMethod.Post, $"{R}/accounts/{account}/sessions?companyId={forged}")).Status);
        var sid = (await Call(HttpMethod.Post, $"{R}/accounts/{account}/sessions")).Json.GetProperty("id").GetGuid();
        Assert.Equal(Actor, await Sql<Guid>($"SELECT {Bs.OpenedBy} FROM {Bs.Table}"));
        var sl = Guid.NewGuid(); var jl = Guid.NewGuid();
        Assert.Equal("unknown_property", (await Call(HttpMethod.Post, $"{R}/sessions/{sid}/matches", new { statementLineId = sl, journalLineId = jl, amount = 1m, userId = forged })).Json.GetProperty("fields")[0].GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(HttpMethod.Post, $"{R}/sessions/{sid}/matches", rawBody: $"{{\"statementLineId\":\"{sl}\",\"statementLineId\":\"{sl}\",\"journalLineId\":\"{jl}\",\"amount\":1}}")).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(HttpMethod.Post, $"{R}/sessions/{sid}/matches", rawBody: "[1]")).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(HttpMethod.Post, $"{R}/sessions/{sid}/matches", rawBody: "{bad")).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(HttpMethod.Post, $"{R}/sessions/{sid}/matches", new { statementLineId = sl, journalLineId = jl, amount = "1" })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(HttpMethod.Post, $"{R}/sessions/{sid}/matches", new { statementLineId = sl, journalLineId = jl, amount = -1m })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(HttpMethod.Post, $"{R}/flags/{Guid.NewGuid()}/acknowledge", new { note = "" })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(HttpMethod.Post, $"{R}/sessions/{sid}/review", new { x = 1 }, ifMatch: "\"1\"")).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(HttpMethod.Get, $"{R}/accounts/{account}/suggestions?maxGroupSize=9")).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(HttpMethod.Get, $"{R}/accounts/{account}/statement-lines/unmatched?limit=5000")).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(HttpMethod.Get, $"{R}/flags?x=1")).Status);
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Bm.Table}"));
    }

    [PostgresFact]
    public async Task Hostile_uploads_wrong_type_oversize_empty_garbage_replay_and_formula_cells()
    {
        await Host();
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, (await Upload(Csv(), "application/json")).Status);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, (await Upload(Csv(), "application/x-mt940")).Status);
        var big = await Upload(new byte[(int)ReconciliationSessionManager.MaxSourceBytes + 1]);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, big.Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload([])).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload([0xff, 0xfe, 0xfd, 0x00, 0x80])).Status);              // invalid UTF-8 / not a statement
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Bi.Table}"));
        Assert.Empty(Store.Kept);

        // BOM and a formula-like reference are accepted as plain text, never evaluated
        var bom = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes("date,amount,currency,reference,statement_no\n2026-03-10,5,JOD,=HYPERLINK(\"x\"),ST-7\n")).ToArray();
        var ok = await Upload(bom);
        Assert.True(ok.Status is HttpStatusCode.Created or HttpStatusCode.BadRequest);   // the parser decides; it must never be a 5xx
        // replay of the same bytes is refused by the hash identity
        var first = await Upload(Csv("ST-3", 7m));
        Assert.Equal(HttpStatusCode.Created, first.Status);
        var again = await Upload(Csv("ST-3", 7m));
        Assert.Equal((HttpStatusCode.Conflict, "statement_file_already_imported"), (again.Status, Err(again.Json)));
    }

    [PostgresFact]
    public async Task Unauthenticated_calls_are_refused_before_any_work()
    {
        await Host();
        Access_.Principal = null; Access_.Failure = Results.Json(new { error = "unauthenticated" }, statusCode: 401);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Call(HttpMethod.Get, $"{R}/flags")).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Upload(Csv())).Status);
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Bi.Table}"));
    }
}
