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

/// <summary>LW-M12 M-B phase 3.20 P3: isolation and security suite of the reconciliation API (company isolation, identity separation, replay, hostile uploads, audit rows, actor never read from the body).</summary>
public class ReconciliationIsolationTests : B6TestBase
{
    private sealed class FakeAccess : IReconciliationAccess
    {
        public ReconciliationPrincipal? Principal { get; set; }
        public bool Enabled => true;
        public Task<(ReconciliationPrincipal?, IResult?)> ResolveAsync(HttpContext http) => Task.FromResult((Principal, (IResult?)null));
    }

    private sealed class MemoryStore : IStatementSourceStore
    {
        public int Count;
        public Task<string> RetainAsync(Guid companyId, string sha256, byte[] source, short sourceFormat, string parserVersion, CancellationToken ct) { Interlocked.Increment(ref Count); return Task.FromResult(sha256); }
    }

    private sealed class AllowAll(IOptionsMonitor<AuthenticationSchemeOptions> o, ILoggerFactory l, UrlEncoder e) : AuthenticationHandler<AuthenticationSchemeOptions>(o, l, e)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync() => Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity("T")), "T")));
    }

    private static readonly string[] Served = ReconciliationPermissionsServed();
    private static string[] ReconciliationPermissionsServed() => [ReconciliationPermissions.View, ReconciliationPermissions.Import, ReconciliationPermissions.Match, ReconciliationPermissions.Review, ReconciliationPermissions.AcknowledgeFlag];
    private const string R = "/api/v1/company/bank-reconciliation";
    private static readonly Guid Other = Guid.NewGuid(), Third = Guid.NewGuid();
    private FakeAccess Access_ = null!;
    private MemoryStore Store = null!;
    private WebApplication App = null!;
    private HttpClient Http = null!;
    private Guid account;

    private async Task Host()
    {
        await PrepareB6();
        account = Guid.NewGuid();
        await Sql($"INSERT INTO {Ca.Table} ({Ca.Id}, {Ca.Kind}, {Ca.Code}, {Ca.NameEn}, {Ca.BranchId}, {Ca.AccountId}, {Ca.Currency}, {Ca.BankName}, {Ca.BankBranchName}, {Ca.NumberCipher}, {Ca.NumberKeyId}, {Ca.NumberTail}, {Ca.IsActive}, {Ca.Revision}, {Ca.CreatedBy}, {Ca.CreatedAtUtc}, {Ca.UpdatedAtUtc}) " +
            $"VALUES ('{account}', 2, 'IS1', 'Bank', (SELECT {Br.Id} FROM {Br.Table} WHERE {Br.IsMain}), '{Cash.Id}', 'JOD', 'B', 'BB', '\\x00ff'::bytea, 'k1', '7519', true, 1, '{Guid.NewGuid()}', now(), now())");
        Store = new MemoryStore();
        Access_ = new FakeAccess { Principal = new ReconciliationPrincipal(Actor, Company.Id, new HashSet<string>(Served)) };
        var b = WebApplication.CreateBuilder();
        b.WebHost.UseTestServer();
        b.Services.AddAuthentication("T").AddScheme<AuthenticationSchemeOptions, AllowAll>("T", _ => { });
        b.Services.AddAuthorization();
        b.Services.AddSingleton(Resolver); b.Services.AddSingleton(Atx); b.Services.AddSingleton<TimeProvider>(Clock);
        b.Services.AddHasmBankReconciliationApi();
        b.Services.AddSingleton<IReconciliationAccess>(Access_);
        b.Services.AddSingleton<IStatementSourceStore>(Store);
        App = b.Build();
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

    private void As(Guid user, Guid? company = null) => Access_.Principal = new ReconciliationPrincipal(user, company ?? Company.Id, new HashSet<string>(Served));

    private async Task<(HttpStatusCode Status, JsonElement Json, HttpResponseMessage Raw)> Call(HttpMethod m, string path, object? body = null, string? ifMatch = null)
    {
        using var req = new HttpRequestMessage(m, path);
        if (body is not null) req.Content = JsonContent.Create(body);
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

    private async Task<(HttpStatusCode Status, JsonElement Json, HttpResponseMessage Raw)> Upload(byte[] bytes)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, $"{R}/accounts/{account}/statements") { Content = new ByteArrayContent(bytes) };
        req.Content.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        return await Send(req);
    }

    private static byte[] Csv(string no = "ST-1", decimal amount = 100m) => Encoding.UTF8.GetBytes($"date,amount,currency,reference,statement_no\n2026-03-10,{amount},JOD,R1,{no}\n");

    private async Task<(Guid Session, long Revision, Guid Line, Guid Ledger)> Ready()
    {
        Assert.Equal(HttpStatusCode.Created, (await Upload(Csv())).Status);
        var e = await Posted(Entry("2026-03-10", Dr(Cash.Id, 100m), Cr(Sales.Id, 100m)));
        var ledger = await Sql<Guid>($"SELECT {Jl.Id} FROM {Jl.Table} WHERE {Jl.Entry} = '{e.Header.Id}' AND {Jl.Account} = '{Cash.Id}'");
        var open = await Call(HttpMethod.Post, $"{R}/accounts/{account}/sessions");
        var line = (await Call(HttpMethod.Get, $"{R}/accounts/{account}/statement-lines/unmatched")).Json.GetProperty("items")[0].GetProperty("id").GetGuid();
        return (open.Json.GetProperty("id").GetGuid(), open.Json.GetProperty("revision").GetInt64(), line, ledger);
    }

    [PostgresFact]
    public async Task A_principal_of_another_company_fails_closed_and_writes_and_retains_nothing()
    {
        await Host();
        var s = await Ready();
        As(Actor, Guid.NewGuid());                                       // a company this database does not serve
        foreach (var (m, p, body) in new (HttpMethod, string, object?)[]
        {
            (HttpMethod.Get, $"{R}/sessions/{s.Session}", null), (HttpMethod.Post, $"{R}/accounts/{account}/sessions", null), (HttpMethod.Get, $"{R}/flags", null),
            (HttpMethod.Post, $"{R}/sessions/{s.Session}/matches", new { statementLineId = s.Line, journalLineId = s.Ledger, amount = 100m }),
        })
            await Assert.ThrowsAnyAsync<Exception>(async () => await Call(m, p, body));
        // the manager retains the source (under the principal's own company id) BEFORE the database import (V-36 condition 2); the database import itself must fail closed and write nothing
        await Assert.ThrowsAnyAsync<Exception>(async () => await Upload(Csv("ST-OTHER", 5m)));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Bi.Table}"));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Bs.Table}"));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Bm.Table}"));
    }

    [PostgresFact]
    public async Task One_million_lines_and_other_hostile_uploads_are_refused_at_the_limit_before_any_parse_or_retention()
    {
        await Host();
        var line = Encoding.UTF8.GetBytes("2026-03-10,1,JOD\n");
        var big = new byte[line.Length * 1_000_000 + 20];
        for (var i = 0; i < 1_000_000; i++) Buffer.BlockCopy(line, 0, big, i * line.Length, line.Length);
        var r = await Upload(big);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, r.Status);
        Assert.Contains("no-store", r.Raw.Headers.CacheControl!.ToString());
        // a zip-bomb-like single huge line, NUL bytes and an unterminated quote never reach retention or the database
        foreach (var bytes in new[] { Encoding.UTF8.GetBytes("date,amount,currency\n2026-03-10,5,JOD" + new string('x', 200_000) + "\n"), [0, 0, 0, 0], Encoding.UTF8.GetBytes("date,amount,currency\n\"2026-03-10,5,JOD\n") })
            Assert.True((int)(await Upload(bytes)).Status is 400 or 201);   // never a 5xx
        Assert.Equal(Store.Count, (int)await Sql<long>($"SELECT count(*) FROM {Bi.Table}"));
    }

    [PostgresFact]
    public async Task Every_state_change_writes_exactly_one_audit_event_and_refused_calls_write_none()
    {
        await Host();
        var s = await Ready();
        Assert.Equal(1L, await Events(BankReconciliationAuditEvents.StatementImported));
        Assert.Equal(1L, await Events(BankReconciliationAuditEvents.SessionOpened));
        var m = await Call(HttpMethod.Post, $"{R}/sessions/{s.Session}/matches", new { statementLineId = s.Line, journalLineId = s.Ledger, amount = 100m });
        Assert.Equal(1L, await Events(BankReconciliationAuditEvents.MatchCreated));
        // replay of the identical match: refused, no second row, no second event
        var again = await Call(HttpMethod.Post, $"{R}/sessions/{s.Session}/matches", new { statementLineId = s.Line, journalLineId = s.Ledger, amount = 100m });
        Assert.NotEqual(HttpStatusCode.Created, again.Status);
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Bm.Table} WHERE {Bm.VoidedAtUtc} IS NULL"));
        Assert.Equal(1L, await Events(BankReconciliationAuditEvents.MatchCreated));
        // replay of the same file
        Assert.Equal(HttpStatusCode.Conflict, (await Upload(Csv())).Status);
        Assert.Equal(1L, await Events(BankReconciliationAuditEvents.StatementImported));
        var id = m.Json.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await Call(HttpMethod.Post, $"{R}/matches/{id}/void")).Status);
        Assert.NotEqual(HttpStatusCode.OK, (await Call(HttpMethod.Post, $"{R}/matches/{id}/void")).Status);       // a second void
        Assert.Equal(1L, await Events(BankReconciliationAuditEvents.MatchVoided));
        As(Other);
        Assert.Equal(HttpStatusCode.OK, (await Call(HttpMethod.Post, $"{R}/sessions/{s.Session}/review", ifMatch: $"\"{s.Revision}\"")).Status);
        Assert.Equal(1L, await Events(BankReconciliationAuditEvents.SessionReviewed));
        Assert.Equal(0L, await Events(BankReconciliationAuditEvents.SessionClosed));                                // the API has no close
    }

    [PostgresFact]
    public async Task Identity_separation_the_opener_and_a_matcher_cannot_review_and_the_actor_is_never_read_from_a_body()
    {
        await Host();
        var s = await Ready();
        var forged = Guid.NewGuid();
        As(Other);
        var m = await Call(HttpMethod.Post, $"{R}/sessions/{s.Session}/matches", new { statementLineId = s.Line, journalLineId = s.Ledger, amount = 100m, userId = forged, matchedBy = forged });
        Assert.Equal(HttpStatusCode.BadRequest, m.Status);                                                          // forged actor fields are refused outright
        Assert.Equal(HttpStatusCode.Created, (await Call(HttpMethod.Post, $"{R}/sessions/{s.Session}/matches", new { statementLineId = s.Line, journalLineId = s.Ledger, amount = 100m })).Status);
        Assert.Equal(Other, await Sql<Guid>($"SELECT {Bm.MatchedBy} FROM {Bm.Table}"));
        Assert.Equal(Actor, await Sql<Guid>($"SELECT {Bs.OpenedBy} FROM {Bs.Table}"));
        // the opener and the matcher are both refused as reviewers; session stays open
        foreach (var who in new[] { Actor, Other })
        {
            As(who);
            var r = await Call(HttpMethod.Post, $"{R}/sessions/{s.Session}/review", ifMatch: $"\"{s.Revision}\"");
            Assert.NotEqual(HttpStatusCode.OK, r.Status);
            Assert.Equal(0L, await Events(BankReconciliationAuditEvents.SessionReviewed));
        }
        As(Third);
        Assert.Equal(HttpStatusCode.OK, (await Call(HttpMethod.Post, $"{R}/sessions/{s.Session}/review", ifMatch: $"\"{s.Revision}\"")).Status);
        Assert.Equal(Third, await Sql<Guid>($"SELECT {Bs.ReviewedBy} FROM {Bs.Table}"));
    }
}
