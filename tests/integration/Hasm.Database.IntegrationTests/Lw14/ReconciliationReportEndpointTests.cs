using System.Globalization;
using System.Net;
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
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using Bi = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BankStatementImport;
using Bl = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BankStatementLine;
using Bm = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BankMatch;
using Bs = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BankReconciliationSession;
using Br = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Branch;
using Ca = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashAccount;
using Jl = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalLine;

namespace Hasm.Database.IntegrationTests;

/// <summary>Shared host of the LW-M14 M-E tests: the report endpoint mounted on a TestServer (Program.cs is not wired by this package) with a fake session lookup, the real engine, real PostgreSQL and the real shared exporter.</summary>
public abstract class ReconciliationReportTestBase : B6TestBase
{
    protected sealed class FakeAccess : IReconciliationAccess
    {
        public bool Enabled { get; set; } = true;
        public ReconciliationPrincipal? Principal { get; set; }
        public IResult? Failure { get; set; }
        public Task<(ReconciliationPrincipal?, IResult?)> ResolveAsync(HttpContext http) => Task.FromResult((Principal, Failure));
    }

    private sealed class MemoryStore : IStatementSourceStore
    {
        public Task<string> RetainAsync(Guid companyId, string sha256, byte[] source, short sourceFormat, string parserVersion, CancellationToken ct) => Task.FromResult(sha256);
    }

    private sealed class Principals : IReconciliationPrincipalSource { public ReconciliationPrincipal? Current { get; set; } }

    private sealed class AllowAll(IOptionsMonitor<AuthenticationSchemeOptions> o, ILoggerFactory l, UrlEncoder e) : AuthenticationHandler<AuthenticationSchemeOptions>(o, l, e)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync() => Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity("T")), "T")));
    }

    protected const string R = "/api/v1/company/bank-reconciliation";
    protected static readonly string[] Served = [ReconciliationPermissions.View, ReconciliationPermissions.Import, ReconciliationPermissions.Match, ReconciliationPermissions.Review, ReconciliationPermissions.AcknowledgeFlag];
    protected FakeAccess Access_ = null!;
    protected WebApplication App = null!;
    protected HttpClient Http = null!;
    protected BankReconciliationService Bank = null!;
    protected ReconciliationSessionManager Mgr = null!;
    private Principals Who = null!;
    protected Guid account;

    protected async Task Host()
    {
        await PrepareB6();
        account = await NewBankAccount("RP1");
        Bank = new BankReconciliationService(Resolver, Atx, Clock);
        Who = new Principals { Current = new ReconciliationPrincipal(Actor, Company.Id, new HashSet<string>(Served)) };
        Mgr = new ReconciliationSessionManager(new BankReconciliationServicePort(Bank), Who, new MemoryStore());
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
        builder.Services.AddSingleton<IReportRenderer, XlsxReportRenderer>();
        builder.Services.AddSingleton<IReportRenderer, PdfReportRenderer>();
        builder.Services.AddSingleton(sp => new ExportGate(sp.GetRequiredService<ReportOptions>(), Clock));
        builder.Services.AddSingleton(sp => new ReportExportService(Atx, sp.GetRequiredService<ReportOptions>(), sp.GetServices<IReportRenderer>()));
        builder.Services.AddHasmBankReconciliationApi();
        builder.Services.AddHasmBankReconciliationReport();
        builder.Services.AddSingleton<IReconciliationAccess>(Access_);
        App = builder.Build();
        App.UseAuthentication(); App.UseAuthorization();
        App.MapBankReconciliationReportEndpoints();
        await App.StartAsync();
        Http = App.GetTestClient();
    }

    protected async Task<Guid> NewBankAccount(string code)
    {
        var id = Guid.NewGuid();
        await Sql($"INSERT INTO {Ca.Table} ({Ca.Id}, {Ca.Kind}, {Ca.Code}, {Ca.NameEn}, {Ca.BranchId}, {Ca.AccountId}, {Ca.Currency}, {Ca.BankName}, {Ca.BankBranchName}, {Ca.NumberCipher}, {Ca.NumberKeyId}, {Ca.NumberTail}, {Ca.IsActive}, {Ca.Revision}, {Ca.CreatedBy}, {Ca.CreatedAtUtc}, {Ca.UpdatedAtUtc}) " +
            $"VALUES ('{id}', 2, '{code}', 'Bank', (SELECT {Br.Id} FROM {Br.Table} WHERE {Br.IsMain}), '{Cash.Id}', 'JOD', 'B', 'BB', '\\x00ff'::bytea, 'k1', '7519', true, 1, '{Guid.NewGuid()}', now(), now())");
        return id;
    }

    public override async Task DisposeAsync()
    {
        Http?.Dispose();
        if (App is not null) await App.DisposeAsync();
        await base.DisposeAsync();
    }

    protected async Task<(HttpStatusCode Status, JsonElement Json, byte[] Bytes, HttpResponseMessage Raw)> Get(string path, HttpMethod? method = null)
    {
        using var req = new HttpRequestMessage(method ?? HttpMethod.Get, path);
        var res = await Http.SendAsync(req);
        var bytes = await res.Content.ReadAsByteArrayAsync();
        JsonElement json = default;
        if (res.Content.Headers.ContentType?.MediaType == "application/json" && bytes.Length > 0) json = JsonDocument.Parse(bytes).RootElement.Clone();
        return (res.StatusCode, json, bytes, res);
    }

    protected static string Err(JsonElement j) => j.ValueKind == JsonValueKind.Object && j.TryGetProperty("error", out var e) ? e.GetString()! : "";

    /// <summary>Two statement lines (JOD 100 and 40) and two posted ledger lines on the bank GL account (JOD 100 and 7); the 100 pair is matched.</summary>
    protected async Task SeedAsync()
    {
        var csv = Encoding.UTF8.GetBytes("date,amount,currency,reference,statement_no\n2026-03-10,100,JOD,R1,ST-1\n2026-03-11,40,JOD,R2,ST-1\n");
        Ok(await Mgr.ImportStatementAsync(account, csv));
        var e1 = await Posted(Entry("2026-03-10", Dr(Cash.Id, 100m), Cr(Sales.Id, 100m)));
        await Posted(Entry("2026-03-11", Dr(Cash.Id, 7m), Cr(Sales.Id, 7m)));
        var line100 = await Sql<Guid>($"SELECT {Jl.Id} FROM {Jl.Table} WHERE {Jl.Entry} = '{e1.Header.Id}' AND {Jl.Account} = '{Cash.Id}'");
        var stmt100 = (await Bank.UnmatchedStatementLinesAsync(Company.Id, account)).Single(l => l.Amount == 100m && l.Currency == "JOD").Id;
        var session = Ok(await Mgr.OpenSessionAsync(account));
        Ok(await Mgr.MatchAsync(session.Id, stmt100, line100, 100m));
        SessionId = session.Id;
    }

    protected Guid SessionId;
}

public class ReconciliationReportEndpointTests : ReconciliationReportTestBase
{
    [PostgresFact]
    public async Task The_gate_the_permission_and_unknown_accounts_answer_before_any_report_is_built()
    {
        await Host();
        var url = $"{R}/accounts/{account}/report";
        Access_.Enabled = false;
        var off = await Get(url);
        Assert.Equal((HttpStatusCode.NotImplemented, "reconciliation_not_enabled"), (off.Status, Err(off.Json)));
        Access_.Enabled = true;
        Access_.Principal = null; Access_.Failure = Results.Json(new { error = "unauthenticated" }, statusCode: 401);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Get(url)).Status);
        Access_.Failure = null;
        Access_.Principal = new ReconciliationPrincipal(Actor, Company.Id, new HashSet<string>([ReconciliationPermissions.Match]));     // everything but view
        Assert.Equal(HttpStatusCode.Forbidden, (await Get(url)).Status);
        Access_.Principal = new ReconciliationPrincipal(Actor, Company.Id, new HashSet<string>(Served));
        var unknown = await Get($"{R}/accounts/{Guid.NewGuid()}/report");
        Assert.Equal((HttpStatusCode.NotFound, "bank_account_not_found"), (unknown.Status, Err(unknown.Json)));
        var notBank = await Get($"{R}/accounts/{Cash.Id}/report");                                                                      // a GL account id is not a bank account
        Assert.Equal(HttpStatusCode.NotFound, notBank.Status);
        var ok = await Get(url);
        Assert.Equal(HttpStatusCode.OK, ok.Status);
        Assert.Contains("no-store", ok.Raw.Headers.CacheControl!.ToString());
        Assert.Equal(0, ok.Json.GetProperty("currencies").GetArrayLength());
    }

    [PostgresFact]
    public async Task The_report_shows_exactly_the_engine_figures_one_section_per_currency_and_nothing_is_written()
    {
        await Host();
        await SeedAsync();
        var engine = Ok(await Mgr.DifferenceAsync(account)).OrderBy(d => d.Currency, StringComparer.Ordinal).ToList();
        Assert.Equal(["JOD"], engine.Select(d => d.Currency));              // the engine refuses a statement line in another currency than the account's (statement_currency_mismatch), so one section
        var rows0 = (await Sql<long>($"SELECT count(*) FROM {Bm.Table}"), await Sql<long>($"SELECT count(*) FROM {Bs.Table}"), await Sql<long>($"SELECT count(*) FROM {Bi.Table}"), await Sql<long>($"SELECT count(*) FROM {Bl.Table}"), await Sql<long>($"SELECT count(*) FROM {Jl.Table}"));
        var audit0 = await Sql<long>($"SELECT count(*) FROM {Audit_.Table}");

        var r = await Get($"{R}/accounts/{account}/report?sessionId={SessionId}");
        Assert.Equal(HttpStatusCode.OK, r.Status);
        var cur = r.Json.GetProperty("currencies").EnumerateArray().ToList();
        Assert.Equal(engine.Count, cur.Count);
        for (var i = 0; i < engine.Count; i++)
        {
            Assert.Equal(engine[i].Currency, cur[i].GetProperty("currency").GetString());
            Assert.Equal(engine[i].UnmatchedStatementNet, decimal.Parse(cur[i].GetProperty("unmatchedStatementNet").GetString()!, CultureInfo.InvariantCulture));
            Assert.Equal(engine[i].UnmatchedLedgerNet, decimal.Parse(cur[i].GetProperty("unmatchedLedgerNet").GetString()!, CultureInfo.InvariantCulture));
            Assert.Equal(engine[i].Difference, decimal.Parse(cur[i].GetProperty("difference").GetString()!, CultureInfo.InvariantCulture));
            Assert.Equal(engine[i].UnmatchedStatementLines, cur[i].GetProperty("unmatchedStatementLines").GetInt32());
            Assert.Equal(engine[i].UnmatchedLedgerLines, cur[i].GetProperty("unmatchedLedgerLines").GetInt32());
            Assert.Equal(engine[i].UnmatchedStatementLines, cur[i].GetProperty("statementLines").GetArrayLength());
            Assert.Equal(engine[i].UnmatchedLedgerLines, cur[i].GetProperty("ledgerLines").GetArrayLength());
        }
        Assert.Equal(33m, engine[0].Difference);                           // JOD: statement 40 minus ledger 7 (the 100 pair is matched)
        Assert.Equal("open", r.Json.GetProperty("sessionState").GetString());
        Assert.True(r.Json.GetProperty("matchesIncluded").GetBoolean());   // FIN-12: matches of the named session are listed (N-E-1 closed)
        Assert.Equal(await Sql<long>($"SELECT count(*) FROM {Bm.Table} WHERE {Bm.SessionId} = '{SessionId}' AND {Bm.VoidedAtUtc} IS NULL"), r.Json.GetProperty("matches").GetArrayLength());
        Assert.Equal(0, r.Json.GetProperty("openFlags").GetArrayLength());
        Assert.Equal(rows0, (await Sql<long>($"SELECT count(*) FROM {Bm.Table}"), await Sql<long>($"SELECT count(*) FROM {Bs.Table}"), await Sql<long>($"SELECT count(*) FROM {Bi.Table}"), await Sql<long>($"SELECT count(*) FROM {Bl.Table}"), await Sql<long>($"SELECT count(*) FROM {Jl.Table}")));
        Assert.Equal(audit0, await Sql<long>($"SELECT count(*) FROM {Audit_.Table}"));      // a JSON read audits nothing
        var again = await Get($"{R}/accounts/{account}/report?sessionId={SessionId}");
        Assert.Equal(r.Bytes, again.Bytes);                                // deterministic

        var badSession = await Get($"{R}/accounts/{account}/report?sessionId={Guid.NewGuid()}");
        Assert.Equal((HttpStatusCode.NotFound, "session_not_found"), (badSession.Status, Err(badSession.Json)));
    }

    [PostgresFact]
    public async Task Csv_xlsx_and_pdf_exports_carry_the_figures_are_audited_and_the_state_is_unchanged()
    {
        await Host();
        await SeedAsync();
        var statement40 = (await Bank.UnmatchedStatementLinesAsync(Company.Id, account)).Single(l => l.Amount == 40m).Id;
        var matches0 = await Sql<long>($"SELECT count(*) FROM {Bm.Table}");
        var audit0 = await Sql<long>($"SELECT count(*) FROM {Audit_.Table}");
        // C1b (D-638): csv/xlsx/pdf need company.reconciliation.export in addition to the view code; json does not.
        Assert.Equal(HttpStatusCode.OK, (await Get($"{R}/accounts/{account}/report")).Status);
        foreach (var f in new[] { "csv", "xlsx", "pdf" }) Assert.Equal(HttpStatusCode.Forbidden, (await Get($"{R}/accounts/{account}/report?format={f}")).Status);
        Access_.Principal = new ReconciliationPrincipal(Actor, Company.Id, new HashSet<string>([.. Served, "company.reconciliation.export"]));
        var csv = await Get($"{R}/accounts/{account}/report?format=csv");
        Assert.Equal(HttpStatusCode.OK, csv.Status);
        var text = Encoding.UTF8.GetString(csv.Bytes);
        Assert.Contains(statement40.ToString(), text);
        Assert.Contains("JOD", text);
        Assert.Contains("33", text);
        var xlsx = await Get($"{R}/accounts/{account}/report?format=xlsx&lang=ar");
        Assert.Equal(HttpStatusCode.OK, xlsx.Status);
        Assert.Equal("PK", Encoding.ASCII.GetString(xlsx.Bytes, 0, 2));
        var pdf = await Get($"{R}/accounts/{account}/report?format=pdf");
        Assert.Equal(HttpStatusCode.OK, pdf.Status);
        Assert.StartsWith("%PDF", Encoding.ASCII.GetString(pdf.Bytes, 0, 4));
        Assert.True(await Sql<long>($"SELECT count(*) FROM {Audit_.Table}") >= audit0 + 3);     // every export is audited by the shared exporter
        Assert.Equal(matches0, await Sql<long>($"SELECT count(*) FROM {Bm.Table}"));
        Assert.Equal(HttpStatusCode.BadRequest, (await Get($"{R}/accounts/{account}/report?format=txt")).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Get($"{R}/accounts/{account}/report?columns=currency")).Status);          // columns only with an export
    }
}

public class ReconciliationReportIsolationTests : ReconciliationReportTestBase
{
    [PostgresFact]
    public async Task Another_companys_session_cannot_read_this_accounts_report_and_hostile_requests_are_refused_cleanly()
    {
        await Host();
        await SeedAsync();
        // the same account id asked through a principal of ANOTHER company: not found, nothing of company A is visible
        var other = await ReadyCompany();
        Credentials.Set(other.Id, new Hasm.Infrastructure.CompanyDatabase.CompanyCredential(Hasm.Infrastructure.CompanyDatabase.CompanyRuntimeRole.NameFor(other.PhysicalDatabaseName), "unused-in-single-principal-tests"));
        Access_.Principal = new ReconciliationPrincipal(Actor, other.Id, new HashSet<string>(Served));
        var foreign = await Get($"{R}/accounts/{account}/report");
        Assert.Equal((HttpStatusCode.NotFound, "bank_account_not_found"), (foreign.Status, Err(foreign.Json)));
        Assert.DoesNotContain("JOD", Encoding.UTF8.GetString(foreign.Bytes));
        Access_.Principal = new ReconciliationPrincipal(Actor, Company.Id, new HashSet<string>(Served));

        var url = $"{R}/accounts/{account}/report";
        Assert.Equal(HttpStatusCode.BadRequest, (await Get(url + $"?companyId={Guid.NewGuid()}")).Status);                  // a company parameter is not accepted
        Assert.Equal(HttpStatusCode.BadRequest, (await Get(url + "?sessionId=not-a-guid")).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Get(url + $"?sessionId={Guid.Empty}")).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Get(url + $"?sessionId={Guid.NewGuid()}&sessionId={Guid.NewGuid()}")).Status);   // repeated key
        Assert.Equal(HttpStatusCode.BadRequest, (await Get(url + "?format=csv&format=pdf")).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Get(url + "?x=" + new string('a', 20000))).Status);                  // oversized unknown parameter
        Assert.Equal(HttpStatusCode.NotFound, (await Get($"{R}/accounts/not-a-guid/report")).Status);                       // route does not match
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await Get(url, HttpMethod.Post)).Status);
        var nul = await Get($"{R}/accounts/{Guid.Empty}/report");
        Assert.Equal(HttpStatusCode.BadRequest, nul.Status);
        foreach (var r in new[] { foreign, nul })
        {
            var body = Encoding.UTF8.GetString(r.Bytes);
            Assert.DoesNotContain("Npgsql", body); Assert.DoesNotContain("   at ", body); Assert.DoesNotContain("SELECT", body);
        }
    }
}
