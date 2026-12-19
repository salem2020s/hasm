using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Hasm.Api.Company;
using Hasm.Infrastructure.BankReconciliation;
using Hasm.Infrastructure.Cash;
using Hasm.Infrastructure.Reporting;
using Hasm.Infrastructure.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Bi = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BankStatementImport;
using Br = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Branch;
using Ca = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashAccount;
using Jl = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalLine;
using Je = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// CLEARANCE-C2 section 13 contract requests R-1 (existingSessionId on session_already_open), R-2 (date and reference on report matches[]), R-4 (original import id and time on
/// statement_file_already_imported) and R-9 (remainingAmount on report statementLines[]) over the REAL engine and PostgreSQL, through the HTTP endpoints. No migration: every value is read
/// from persisted rows, company and bank account scoped. Refusal paths (permission, other account) are asserted next to the new fields.
/// </summary>
public class ReconciliationC2ContractTests : B6TestBase
{
    private sealed class FakeAccess : IReconciliationAccess
    {
        public bool Enabled { get; set; } = true;
        public ReconciliationPrincipal? Principal { get; set; }
        public Task<(ReconciliationPrincipal?, IResult?)> ResolveAsync(HttpContext http) => Task.FromResult((Principal, (IResult?)null));
    }
    private sealed class MemoryStore : IStatementSourceStore
    {
        public Task<string> RetainAsync(Guid companyId, string sha256, byte[] source, short sourceFormat, string parserVersion, CancellationToken ct) => Task.FromResult(sha256);
    }
    private sealed class AllowAll(IOptionsMonitor<AuthenticationSchemeOptions> o, ILoggerFactory l, UrlEncoder e) : AuthenticationHandler<AuthenticationSchemeOptions>(o, l, e)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync() => Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity("T")), "T")));
    }
    private sealed class Principals : IReconciliationPrincipalSource { public ReconciliationPrincipal? Current { get; set; } }

    private const string R = "/api/v1/company/bank-reconciliation";
    private static readonly string[] Served = [ReconciliationPermissions.View, ReconciliationPermissions.Import, ReconciliationPermissions.Match, ReconciliationPermissions.Review, ReconciliationPermissions.AcknowledgeFlag];
    private FakeAccess Access_ = null!;
    private WebApplication App = null!;
    private HttpClient Http = null!;
    private BankReconciliationService Bank = null!;
    private ReconciliationSessionManager Mgr = null!;
    private Guid accountA, accountB;

    private async Task<Guid> NewBankAccount(string code, Guid gl)
    {
        var id = Guid.NewGuid();
        await Sql($"INSERT INTO {Ca.Table} ({Ca.Id}, {Ca.Kind}, {Ca.Code}, {Ca.NameEn}, {Ca.BranchId}, {Ca.AccountId}, {Ca.Currency}, {Ca.BankName}, {Ca.BankBranchName}, {Ca.NumberCipher}, {Ca.NumberKeyId}, {Ca.NumberTail}, {Ca.IsActive}, {Ca.Revision}, {Ca.CreatedBy}, {Ca.CreatedAtUtc}, {Ca.UpdatedAtUtc}) " +
            $"VALUES ('{id}', 2, '{code}', 'Bank', (SELECT {Br.Id} FROM {Br.Table} WHERE {Br.IsMain}), '{gl}', 'JOD', 'B', 'BB', '\\x00ff'::bytea, 'k1', '7519', true, 1, '{Guid.NewGuid()}', now(), now())");
        return id;
    }

    private async Task Host()
    {
        await PrepareB6();
        accountA = await NewBankAccount("C2A", Cash.Id);
        accountB = await NewBankAccount("C2B", (await NewAccount("1190", "asset")).Id);
        Bank = new BankReconciliationService(Resolver, Atx, Clock);
        var who = new Principals { Current = new ReconciliationPrincipal(Actor, Company.Id, new HashSet<string>(Served)) };
        Mgr = new ReconciliationSessionManager(new BankReconciliationServicePort(Bank), who, new MemoryStore());
        Access_ = new FakeAccess { Principal = new ReconciliationPrincipal(Actor, Company.Id, new HashSet<string>(Served)) };
        var keys = new InMemoryKekRing("k1", TestIdentityKeys.Master);
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddAuthentication("T").AddScheme<AuthenticationSchemeOptions, AllowAll>("T", _ => { });
        builder.Services.AddAuthorization();
        builder.Services.AddSingleton(Resolver);
        builder.Services.AddSingleton(Atx);
        builder.Services.AddSingleton<TimeProvider>(Clock);
        builder.Services.AddSingleton(new CashAccountService(Resolver, Atx, new EnvelopeEncryptor(keys), new CashDocumentUsageProbe(), Clock));
        builder.Services.AddSingleton(new ReportOptions());
        builder.Services.AddSingleton<IReportRenderer, CsvReportRenderer>();
        builder.Services.AddSingleton(sp => new ExportGate(sp.GetRequiredService<ReportOptions>(), Clock));
        builder.Services.AddSingleton(sp => new ReportExportService(Atx, sp.GetRequiredService<ReportOptions>(), sp.GetServices<IReportRenderer>()));
        builder.Services.AddHasmBankReconciliationApi();
        builder.Services.AddHasmBankReconciliationReport();
        builder.Services.AddSingleton<IStatementSourceStore>(new MemoryStore());
        builder.Services.AddSingleton<IReconciliationAccess>(Access_);
        App = builder.Build();
        App.UseAuthentication(); App.UseAuthorization();
        App.MapHasmBankReconciliationApi();
        App.MapBankReconciliationReportEndpoints();
        await App.StartAsync();
        Http = App.GetTestClient();
    }

    public override async Task DisposeAsync()
    {
        Http?.Dispose();
        if (App is not null) await App.DisposeAsync();
        await base.DisposeAsync();
    }

    private void As(params string[] permissions) => Access_.Principal = new ReconciliationPrincipal(Actor, Company.Id, new HashSet<string>(permissions.Length == 0 ? Served : permissions));

    private async Task<(HttpStatusCode Status, JsonElement Json)> Send(HttpRequestMessage req)
    {
        var res = await Http.SendAsync(req);
        var bytes = await res.Content.ReadAsByteArrayAsync();
        JsonElement json = default;
        if (res.Content.Headers.ContentType?.MediaType == "application/json" && bytes.Length > 0) json = JsonDocument.Parse(bytes).RootElement.Clone();
        return (res.StatusCode, json);
    }
    private Task<(HttpStatusCode Status, JsonElement Json)> Get(string path) => Send(new HttpRequestMessage(HttpMethod.Get, path));
    private Task<(HttpStatusCode Status, JsonElement Json)> Post(string path) => Send(new HttpRequestMessage(HttpMethod.Post, path));
    private Task<(HttpStatusCode Status, JsonElement Json)> Upload(Guid account, byte[] bytes)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, $"{R}/accounts/{account}/statements") { Content = new ByteArrayContent(bytes) };
        req.Content.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        return Send(req);
    }
    private static string Err(JsonElement j) => j.ValueKind == JsonValueKind.Object && j.TryGetProperty("error", out var e) ? e.GetString()! : "";
    private static byte[] Csv(params string[] rows) => Encoding.UTF8.GetBytes("date,amount,currency,reference,statement_no\n" + string.Concat(rows.Select(r => r + ",ST-1\n")));

    private async Task<Guid> PostedBankLine(string date, decimal debit, decimal credit)
    {
        var e = await Posted(Entry(date, credit == 0 ? Dr(Cash.Id, debit) : Dr(Sales.Id, credit), credit == 0 ? Cr(Sales.Id, debit) : Cr(Cash.Id, credit)));
        return await Sql<Guid>($"SELECT {Jl.Id} FROM {Jl.Table} WHERE {Jl.Entry} = '{e.Header.Id}' AND {Jl.Account} = '{Cash.Id}'");
    }

    // R-4 ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------

    [PostgresFact]
    public async Task R4_a_repeated_file_names_the_original_import_of_the_same_account_only()
    {
        await Host();
        var file = Csv("2026-03-10,100,JOD,R1");
        var otherAccount = await Upload(accountB, file);                      // the identity is (bank account, file hash): another account may import the same bytes (imported FIRST, so a lookup without the account filter would find it)
        Assert.Equal(HttpStatusCode.Created, otherAccount.Status);
        var first = await Upload(accountA, file);
        Assert.Equal(HttpStatusCode.Created, first.Status);
        var importId = first.Json.GetProperty("importId").GetGuid();
        var again = await Upload(accountA, file);
        Assert.Equal(HttpStatusCode.Conflict, again.Status);
        Assert.Equal("statement_file_already_imported", Err(again.Json));
        Assert.Equal(importId, again.Json.GetProperty("importId").GetGuid());                                    // never the import of the other account
        Assert.NotEqual(otherAccount.Json.GetProperty("importId").GetGuid(), again.Json.GetProperty("importId").GetGuid());
        var stored = await Sql<DateTime>($"SELECT {Bi.ImportedAtUtc} FROM {Bi.Table} WHERE {Bi.Id} = '{importId}'");
        Assert.Equal(DateTime.SpecifyKind(stored, DateTimeKind.Utc), again.Json.GetProperty("importedAtUtc").GetDateTimeOffset().UtcDateTime);
        Assert.Equal(2L, await Sql<long>($"SELECT count(*) FROM {Bi.Table}"));                                  // the refusal wrote nothing
    }

    [PostgresFact]
    public async Task R4_the_permission_is_checked_before_the_original_import_is_named()
    {
        await Host();
        var file = Csv("2026-03-10,5,JOD,R1");
        Assert.Equal(HttpStatusCode.Created, (await Upload(accountA, file)).Status);
        As(ReconciliationPermissions.View, ReconciliationPermissions.Match);                                       // no import permission
        var denied = await Upload(accountA, file);
        Assert.Equal(HttpStatusCode.Forbidden, denied.Status);
        Assert.False(denied.Json.TryGetProperty("importId", out _));
        Assert.False(denied.Json.TryGetProperty("importedAtUtc", out _));
    }

    // R-1 ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------

    [PostgresFact]
    public async Task R1_session_already_open_names_the_open_session_of_that_account()
    {
        await Host();
        var openB = await Post($"{R}/accounts/{accountB}/sessions");           // B first: a lookup without the account filter would name B's session for A
        Assert.Equal(HttpStatusCode.Created, openB.Status);
        var idB = openB.Json.GetProperty("id").GetGuid();
        var openA = await Post($"{R}/accounts/{accountA}/sessions");
        Assert.Equal(HttpStatusCode.Created, openA.Status);
        var idA = openA.Json.GetProperty("id").GetGuid();
        var again = await Post($"{R}/accounts/{accountA}/sessions");
        Assert.Equal((HttpStatusCode.Conflict, "session_already_open"), (again.Status, Err(again.Json)));
        Assert.Equal(idA, again.Json.GetProperty("existingSessionId").GetGuid());
        Assert.NotEqual(idB, again.Json.GetProperty("existingSessionId").GetGuid());
        var againB = await Post($"{R}/accounts/{accountB}/sessions");
        Assert.Equal(idB, againB.Json.GetProperty("existingSessionId").GetGuid());
    }

    [PostgresFact]
    public async Task R1_without_the_match_permission_no_session_id_is_disclosed()
    {
        await Host();
        Assert.Equal(HttpStatusCode.Created, (await Post($"{R}/accounts/{accountA}/sessions")).Status);
        As(ReconciliationPermissions.View);
        var denied = await Post($"{R}/accounts/{accountA}/sessions");
        Assert.Equal(HttpStatusCode.Forbidden, denied.Status);
        Assert.False(denied.Json.TryGetProperty("existingSessionId", out _));
    }

    // R-9 and R-2 ------------------------------------------------------------------------------------------------------------------------------------------------------------------------

    [PostgresFact]
    public async Task R9_remaining_amount_is_the_persisted_remainder_in_exact_decimals_and_returns_after_a_void()
    {
        await Host();
        Assert.Equal(HttpStatusCode.Created, (await Upload(accountA, Csv("2026-03-10,0.3,JOD,R1", "2026-03-11,-250.5,JOD,R2"))).Status);
        await PostedBankLine("2026-03-01", 1000m, 0m);                                                              // funds, so the later credit is not refused
        var plus = await PostedBankLine("2026-03-10", 0.1m, 0m);
        var minus = await PostedBankLine("2026-03-11", 0m, 100.25m);
        var stmts = await Bank.UnmatchedStatementLinesAsync(Company.Id, accountA);
        var s03 = stmts.Single(l => l.Amount == 0.3m).Id; var sMinus = stmts.Single(l => l.Amount == -250.5m).Id;
        var session = Ok(await Mgr.OpenSessionAsync(accountA));

        var before = await Get($"{R}/accounts/{accountA}/report?sessionId={session.Id}");
        var linesBefore = before.Json.GetProperty("currencies")[0].GetProperty("statementLines").EnumerateArray().ToDictionary(x => x.GetProperty("id").GetGuid(), x => x.GetProperty("remainingAmount").GetString());
        Assert.Equal("0.3", linesBefore[s03]); Assert.Equal("-250.5", linesBefore[sMinus]);

        var m1 = Ok(await Mgr.MatchAsync(session.Id, s03, plus, 0.1m));
        Ok(await Mgr.MatchAsync(session.Id, sMinus, minus, 100.25m));
        var after = await Get($"{R}/accounts/{accountA}/report?sessionId={session.Id}");
        var rows = after.Json.GetProperty("currencies")[0].GetProperty("statementLines").EnumerateArray().ToDictionary(x => x.GetProperty("id").GetGuid());
        Assert.Equal("0.2", rows[s03].GetProperty("remainingAmount").GetString());                                // 0.3 - 0.1, no binary rounding
        Assert.Equal("-150.25", rows[sMinus].GetProperty("remainingAmount").GetString());                          // signed like the statement line
        Assert.Equal(rows[s03].GetProperty("amount").GetString(), rows[s03].GetProperty("remainingAmount").GetString());   // today's `amount` of this report IS the same remainder (recorded finding)

        Ok(await Mgr.UnmatchAsync(m1.Id));
        var voided = await Get($"{R}/accounts/{accountA}/report?sessionId={session.Id}");
        var restored = voided.Json.GetProperty("currencies")[0].GetProperty("statementLines").EnumerateArray().Single(x => x.GetProperty("id").GetGuid() == s03);
        Assert.Equal("0.3", restored.GetProperty("remainingAmount").GetString());                                  // a voided match no longer counts

        As(ReconciliationPermissions.Match);                                                                       // no view permission: no figure at all
        Assert.Equal(HttpStatusCode.Forbidden, (await Get($"{R}/accounts/{accountA}/report?sessionId={session.Id}")).Status);
    }

    [PostgresFact]
    public async Task R2_active_matches_carry_the_date_and_reference_of_both_lines_and_voided_ones_are_absent()
    {
        await Host();
        Assert.Equal(HttpStatusCode.Created, (await Upload(accountA, Csv("2026-03-10,100,JOD,INV-7", "2026-03-12,40,JOD,"))).Status);
        var entry = await Posted(Entry("2026-03-11", Dr(Cash.Id, 100m), Cr(Sales.Id, 100m)));
        var journalLine = await Sql<Guid>($"SELECT {Jl.Id} FROM {Jl.Table} WHERE {Jl.Entry} = '{entry.Header.Id}' AND {Jl.Account} = '{Cash.Id}'");
        var number = await Sql<string>($"SELECT {Je.Number} FROM {Je.Table} WHERE {Je.Id} = '{entry.Header.Id}'");
        var s100 = (await Bank.UnmatchedStatementLinesAsync(Company.Id, accountA)).Single(l => l.Amount == 100m).Id;
        var session = Ok(await Mgr.OpenSessionAsync(accountA));
        var match = Ok(await Mgr.MatchAsync(session.Id, s100, journalLine, 100m));

        var r = await Get($"{R}/accounts/{accountA}/report?sessionId={session.Id}");
        var m = r.Json.GetProperty("matches").EnumerateArray().Single();
        Assert.Equal(match.Id, m.GetProperty("id").GetGuid());
        Assert.Equal("2026-03-10", m.GetProperty("statementLineDate").GetString());
        Assert.Equal("INV-7", m.GetProperty("statementLineReference").GetString());
        Assert.Equal("2026-03-11", m.GetProperty("journalLineDate").GetString());
        Assert.Equal(number, m.GetProperty("journalLineReference").GetString());
        Assert.Equal("100", m.GetProperty("matchedAmount").GetString());

        var withoutSession = await Get($"{R}/accounts/{accountA}/report");                                          // no session: no matches, no details
        Assert.False(withoutSession.Json.GetProperty("matchesIncluded").GetBoolean());

        var otherSession = Ok(await Mgr.OpenSessionAsync(accountB));                                               // a session of another account is refused before any detail is read
        var cross = await Get($"{R}/accounts/{accountA}/report?sessionId={otherSession.Id}");
        Assert.Equal((HttpStatusCode.NotFound, "session_not_found"), (cross.Status, Err(cross.Json)));

        Ok(await Mgr.UnmatchAsync(match.Id));
        var after = await Get($"{R}/accounts/{accountA}/report?sessionId={session.Id}");
        Assert.Equal(0, after.Json.GetProperty("matches").GetArrayLength());
    }
}
