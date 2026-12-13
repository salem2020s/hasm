using System.Globalization;
using System.Net;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Cheques;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Reporting;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// LW-M6 / P4 (Phase 3.19 g, cheque half): GET /cheques/report over real HTTP and real register rows: authentication, permission before validation (403 before 400), branch-scoped callers, exact decimals, per direction and currency
/// totals, filters equal to the list screen, hostile text neutralised, the row limit and the audit record. Read-only: no cheque row changes. Disposable cluster only.
/// </summary>
public class ChequeReportEndpointTests : PurchaseTestBase
{
    private const string Base = "/api/v1/company/cheques";
    private ChequeRegisterService Reg = null!;
    private Guid b1, b2, partyA, partyB;
    private int seq, keyN;

    private async Task Seed(Action<Microsoft.AspNetCore.Hosting.IWebHostBuilder>? configure = null)
    {
        await StartApi(configure: b => { b.ConfigureServices(RegisterTestType); configure?.Invoke(b); });
        await ComposeAsync();
        Reg = new ChequeRegisterService(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Clock);
        b1 = await NewBranchId("CR1"); b2 = await NewBranchId("CR2"); partyA = await NewCustomerId("CRA"); partyB = await NewCustomerId("CRB");
    }

    private async Task<ChequeView> Cheque(Guid branch, Guid party, string due, decimal amount, ChequeDirection dir = ChequeDirection.Incoming, string cur = "JOD", string bank = "National Bank")
    {
        var n = ++seq;
        return Ok(await Reg.RegisterAsync(Admin.Id, Company.Id, new ChequeInput(dir, branch, bank, $"RP-{n:0000}", party, cur, amount, new DateOnly(2026, 1, 1), DateOnly.Parse(due), $"rp-reg-key-{n:0000}")));
    }

    private async Task<ChequeView> Move(ChequeView c, ChequeState s) => Ok(await Reg.TransitionAsync(Admin.Id, Company.Id, c.Id, c.Revision, new ChequeTransitionInput(s, null, $"rp-trn-key-{++keyN:0000}"))).Cheque;

    private async Task<string> Viewer(Guid? branch = null) => await SignIn(await PHolder([PermissionCatalog.Codes.ChequesView], branch is null ? ScopeKind.Company : ScopeKind.Branch, branch));
    private Task<long> Events(short type) => Sql<long>($"SELECT count(*) FROM {Audit_.Table} WHERE {Audit_.EventType} = {type}");
    private static decimal Dec(string s) => decimal.Parse(s, CultureInfo.InvariantCulture);

    [PostgresFact]
    public async Task Authentication_permission_and_parameters_are_enforced_in_that_order()
    {
        await Seed();
        await Cheque(b1, partyA, "2026-07-01", 10m);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, $"{Base}/report?format=csv")).Status);
        Assert.Equal("company_not_selected", (await Send(HttpMethod.Get, $"{Base}/report?format=csv", cookie: await SignIn(Admin, selectCompany: false))).Error);
        var other = await SignIn(await PHolder([PermissionCatalog.Codes.ReceivablesView], ScopeKind.Company, null));                       // another read permission is not enough
        foreach (var c in new[] { other, await SignIn(Admin) })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await Lw6Http.Get(client, $"{Base}/report?format=csv", c)).Status);
            Assert.Equal(HttpStatusCode.Forbidden, (await Lw6Http.Get(client, $"{Base}/report?bogus=1", c)).Status);                        // 403 before 400
        }
        var v = await Viewer();
        var ok = await Lw6Http.Get(client, $"{Base}/report?format=csv", v);
        Assert.Equal(HttpStatusCode.OK, ok.Status);
        Assert.Contains("no-store", ok.CacheControl);
        Assert.Matches(@"^cheque-register-\d{4}-\d{2}-\d{2}\.csv$", ok.Disposition!);
        foreach (var bad in new[] { "format=csv&bogus=1", "format=csv&state=lost", "format=csv&direction=sideways", "format=csv&branchId=x", "format=csv&partyId=x", "format=csv&dueFrom=2026-13-01", "format=csv&dueTo=soon", "format=csv&openOnly=maybe", "format=csv&lang=fr", $"format=csv&companyId={Guid.NewGuid()}", "format=csv&limit=5" })
            Assert.Equal(HttpStatusCode.BadRequest, (await Lw6Http.Get(client, $"{Base}/report?{bad}", v)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Lw6Http.Get(client, $"{Base}/report", v)).Status);                                // a file route: the screen is GET /cheques
        Assert.Equal(HttpStatusCode.BadRequest, (await Lw6Http.Get(client, $"{Base}/report?format=ods", v)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Lw6Http.Get(client, $"{Base}/report?format=csv&columns=chequeNumber,secret", v)).Status);
        var inverted = await Lw6Http.Get(client, $"{Base}/report?format=csv&dueFrom=2026-08-01&dueTo=2026-07-01", v);                         // the read service validates the window
        Assert.Equal(HttpStatusCode.BadRequest, inverted.Status);
    }

    [PostgresFact]
    public async Task The_report_equals_the_list_screen_with_exact_decimals_per_direction_and_currency_totals_and_neutralised_text()
    {
        await Seed();
        var c1 = await Cheque(b1, partyA, "2026-07-01", 10m, bank: "=cmd|' /C calc'!A0");
        var c2 = await Cheque(b1, partyA, "2026-07-02", 5.123456m);
        var c3 = await Cheque(b2, partyB, "2026-07-01", 7m, cur: "USD");
        var c4 = await Cheque(b1, partyA, "2026-07-05", 3m, ChequeDirection.Outgoing);
        await Move(c2, ChequeState.Deposited);
        var v = await Viewer();
        var before = await Events(ReportAuditEvents.Exported);
        const string Cols = "columns=chequeNumber,direction,state,currency,amount,dueDate,bankName";
        var csv = await Lw6Http.Get(client, $"{Base}/report?format=csv&{Cols}", v);
        Assert.Equal(HttpStatusCode.OK, csv.Status);
        var lines = Lw6Http.CsvRows(csv);
        Assert.Equal(new[] { "Cheque number", "Direction", "State", "Currency", "Amount", "Due date", "Bank" }, lines[0]);
        var screen = await Send(HttpMethod.Get, $"{Base}?limit=200", cookie: v);
        var items = screen.Json.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(4, items.Count);
        var detail = lines.Skip(1).Where(l => l[0].StartsWith("RP-", StringComparison.Ordinal)).ToList();
        Assert.Equal(items.Select(i => i.GetProperty("chequeNumber").GetString()), detail.Select(l => l[0]));                              // same rows in the same order (due date, number, id)
        for (var i = 0; i < items.Count; i++)
            Assert.Equal((Dec(items[i].GetProperty("amount").GetString()!), items[i].GetProperty("dueDate").GetString(), items[i].GetProperty("currency").GetString()), (Dec(detail[i][4]), detail[i][5], detail[i][3]));
        Assert.Equal(0.000000m, Dec(detail.Single(l => l[0] == c1.ChequeNumber)[4]) - 10m);                                                // exact
        Assert.Equal("5.123456", detail.Single(l => l[0] == c2.ChequeNumber)[4]);                                                          // six decimals, never rounded to four
        Assert.Equal("Deposited", detail.Single(l => l[0] == c2.ChequeNumber)[2]);
        var totals = lines.Skip(1).Where(l => l[0] == "TOTAL").Select(l => (l[1], l[3], Dec(l[4]))).ToList();
        Assert.Equal([("Incoming", "JOD", 15.123456m), ("Incoming", "USD", 7m), ("Outgoing", "JOD", 3m)], totals);                       // currencies are never added, directions are not mixed
        Assert.Contains("\"'=cmd", csv.Text);                                                                                              // hostile bank text is neutralised
        Assert.DoesNotContain(",=cmd", csv.Text);
        // filters equal the list screen
        foreach (var (query, listQuery) in new[] { ("direction=incoming", "direction=incoming"), ("state=deposited", "state=deposited"), ($"partyId={partyB}", $"partyId={partyB}"), ("openOnly=true&dueTo=2026-07-01", "openOnly=true&dueTo=2026-07-01"), ($"branchId={b2}", $"branchId={b2}") })
        {
            var rep = Lw6Http.CsvRows(await Lw6Http.Get(client, $"{Base}/report?format=csv&{Cols}&{query}", v)).Skip(1).Count(l => l[0].StartsWith("RP-", StringComparison.Ordinal));
            Assert.Equal((await Send(HttpMethod.Get, $"{Base}?{listQuery}&limit=200", cookie: v)).Json.GetProperty("total").GetInt64(), rep);
        }
        Assert.Equal(HttpStatusCode.OK, (await Lw6Http.Get(client, $"{Base}/report?format=xlsx&lang=ar", v)).Status);
        var pdf = await Lw6Http.Get(client, $"{Base}/report?format=pdf&lang=en", v);
        Assert.Equal((HttpStatusCode.OK, "application/pdf"), (pdf.Status, pdf.ContentType!));
        Assert.Equal(before + 1 + 5 + 2, await Events(ReportAuditEvents.Exported));                                                        // the first csv, the five filtered csv files, xlsx and pdf
        Assert.NotEqual(c3.Id, c4.Id);
    }

    [PostgresFact]
    public async Task A_branch_viewer_sees_only_the_granted_branch_in_rows_and_totals_and_the_report_writes_nothing()
    {
        await Seed();
        await Cheque(b1, partyA, "2026-07-01", 10m); await Cheque(b1, partyA, "2026-07-02", 4m); await Cheque(b2, partyB, "2026-07-01", 100m);
        var only1 = await Viewer(b1);
        var rowsBefore = await Sql<long>("SELECT count(*) FROM " + CompanySchema.Cheque.Table);
        var csv = Lw6Http.CsvRows(await Lw6Http.Get(client, $"{Base}/report?format=csv&columns=chequeNumber,currency,amount,branchId", only1));
        Assert.Equal(2, csv.Skip(1).Count(l => l[0].StartsWith("RP-", StringComparison.Ordinal)));
        Assert.Equal(14m, Dec(csv[^1][2]));                                                                                                // the total never includes the hidden branch (100)
        Assert.All(csv.Skip(1).Where(l => l[0].StartsWith("RP-", StringComparison.Ordinal)), l => Assert.Equal(b1.ToString(), l[3]));
        var hidden = Lw6Http.CsvRows(await Lw6Http.Get(client, $"{Base}/report?format=csv&columns=chequeNumber,amount&branchId={b2}", only1));
        Assert.Single(hidden);                                                                                                             // asking for the hidden branch yields nothing, never a refusal that reveals it
        Assert.DoesNotContain("100", string.Join("\n", hidden.Select(l => string.Join(",", l))));
        Assert.Equal(rowsBefore, await Sql<long>("SELECT count(*) FROM " + CompanySchema.Cheque.Table));
    }

    [PostgresFact]
    public async Task A_report_above_the_row_limit_is_refused_before_any_file_and_the_refusal_is_audited()
    {
        await Seed(b => b.UseSetting("Hasm:Reports:MaxExportRows", "3"));
        foreach (var (due, amount) in new[] { ("2026-07-01", 1m), ("2026-07-02", 2m), ("2026-07-03", 3m) }) await Cheque(b1, partyA, due, amount);     // 3 rows + 1 subtotal = 4 > 3
        var v = await Viewer();
        var exported = await Events(ReportAuditEvents.Exported);
        var refused = await Lw6Http.Get(client, $"{Base}/report?format=csv", v);
        Assert.Equal(HttpStatusCode.Conflict, refused.Status);
        Assert.Contains("export_too_large", refused.Text);
        Assert.Equal(exported, await Events(ReportAuditEvents.Exported));
        Assert.Equal(1L, await Events(ReportAuditEvents.ExportRefused));
        Assert.Equal(HttpStatusCode.OK, (await Lw6Http.Get(client, $"{Base}/report?format=csv&dueTo=2026-07-01", v)).Status);              // 1 row + 1 subtotal = 2: within the limit
    }
}
