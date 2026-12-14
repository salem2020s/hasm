using System.Globalization;
using System.Net;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Receivables;
using Hasm.Infrastructure.Reporting;
using Microsoft.Extensions.DependencyInjection;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using DD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentDueDate;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// LW-M6 / P3 (Phase 3.17 R2 / 3.23 d): the party statement and the ageing export over real HTTP. Authentication, company from the session, permission before validation (403 before 400), the fail-closed 501 while no statement
/// source is registered (production), a statement over a registered source equal to the builder, one currency per statement, and the ageing export equal to the wired ageing screen, branch-scoped and audited. Disposable cluster only.
/// </summary>
public class ReceivablesStatementEndpointTests : PurchaseTestBase
{
    private const string Base = "/api/v1/company/receivables";
    private static readonly Guid PartyOk = Guid.Parse("11111111-1111-1111-1111-111111111111"), PartyMixed = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private sealed class Types(IReadOnlyCollection<string> receivable, IReadOnlyCollection<string> payable) : IReceivableDocumentTypes
    {
        public IReadOnlyCollection<string> Receivable { get; } = receivable;
        public IReadOnlyCollection<string> Payable { get; } = payable;
    }

    /// <summary>A test-only statement source (production registers none): fixed movements per party.</summary>
    private sealed class FakeSource : IStatementEntrySource
    {
        public bool Available => true;
        public Task<ConfigResult<IReadOnlyList<StatementEntry>>> EntriesAsync(Guid userId, Guid companyId, string kind, Guid partyId, string currency, DateOnly to, CancellationToken ct = default)
        {
            IReadOnlyList<StatementEntry> list = partyId == PartyMixed
                ? [new(new DateOnly(2026, 2, 10), Guid.NewGuid(), "X-1", "USD", 5m)]
                : [new(new DateOnly(2026, 1, 5), Guid.NewGuid(), "INV-1", "JOD", 100m), new(new DateOnly(2026, 2, 10), Guid.NewGuid(), "RCPT-1", "JOD", -40m), new(new DateOnly(2026, 3, 1), Guid.NewGuid(), "INV-2", "JOD", 25.5m)];
            return Task.FromResult(ConfigResult<IReadOnlyList<StatementEntry>>.Ok(list));
        }
    }

    private async Task<string> Viewer(Guid? branch = null) => await SignIn(await PHolder([PermissionCatalog.Codes.ReceivablesView], branch is null ? ScopeKind.Company : ScopeKind.Branch, branch));
    private Task<long> Exports() => Sql<long>($"SELECT count(*) FROM {Audit_.Table} WHERE {Audit_.EventType} = {ReportAuditEvents.Exported}");
    private static decimal Dec(string s) => decimal.Parse(s, CultureInfo.InvariantCulture);

    private async Task StartWith(bool statementSource, bool types)
    {
        await StartApi(configure: b => b.ConfigureServices(s =>
        {
            RegisterTestType(s);
            if (statementSource) s.AddSingleton<IStatementEntrySource>(new FakeSource());
            if (types) s.AddSingleton<IReceivableDocumentTypes>(new Types([CommercialTestType.Name], [CommercialTestType.Other]));
        }));
        await ComposeAsync();
    }

    [PostgresFact]
    public async Task The_statement_needs_authentication_permission_first_valid_parameters_and_answers_501_while_production_registers_no_source()
    {
        await StartWith(statementSource: false, types: false);
        var q = $"kind=receivable&partyId={PartyOk}&currency=JOD&from=2026-02-01&to=2026-02-28";
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, $"{Base}/statement?{q}")).Status);
        Assert.Equal("company_not_selected", (await Send(HttpMethod.Get, $"{Base}/statement?{q}", cookie: await SignIn(Admin, selectCompany: false))).Error);
        var cheques = await SignIn(await PHolder([PermissionCatalog.Codes.ChequesView], ScopeKind.Company, null));
        foreach (var c in new[] { cheques, await SignIn(Admin) })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, $"{Base}/statement?{q}", cookie: c)).Status);
            Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, $"{Base}/statement?bogus=1", cookie: c)).Status);          // 403 before 400
            Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, $"{Base}/ageing/export?bogus=1", cookie: c)).Status);
        }
        var v = await Viewer();
        foreach (var bad in new[] { $"{q}&bogus=1", $"kind=other&partyId={PartyOk}&currency=JOD&from=2026-02-01&to=2026-02-28", "kind=receivable&currency=JOD&from=2026-02-01&to=2026-02-28",
                     $"kind=receivable&partyId={Guid.Empty}&currency=JOD&from=2026-02-01&to=2026-02-28", $"kind=receivable&partyId={PartyOk}&currency=JODX&from=2026-02-01&to=2026-02-28",
                     $"kind=receivable&partyId={PartyOk}&currency=JOD&to=2026-02-28", $"kind=receivable&partyId={PartyOk}&currency=JOD&from=2026-02-01&to=2026-02-30", $"{q}&lang=fr", $"{q}&companyId={Guid.NewGuid()}" })
            Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Get, $"{Base}/statement?{bad}", cookie: v)).Status);
        var inverted = await Send(HttpMethod.Get, $"{Base}/statement?kind=receivable&partyId={PartyOk}&currency=JOD&from=2026-03-01&to=2026-02-01", cookie: v);
        Assert.Equal((HttpStatusCode.BadRequest, "statement_period_invalid"), (inverted.Status, inverted.Error));
        var none = await Send(HttpMethod.Get, $"{Base}/statement?{q}", cookie: v);
        Assert.Equal((HttpStatusCode)501, none.Status);
        Assert.Equal("statement_source_not_registered", none.Error);
        Assert.Contains("no-store", none.Headers.CacheControl!.ToString());
        Assert.Equal((HttpStatusCode)501, (await Lw6Http.Get(client, $"{Base}/statement?{q}&format=csv", v)).Status);                       // the export fails closed too, no file
    }

    [PostgresFact]
    public async Task A_registered_source_gives_a_statement_equal_to_the_builder_in_json_csv_xlsx_and_pdf_one_currency_only()
    {
        await StartWith(statementSource: true, types: false);
        var v = await Viewer();
        var q = $"kind=receivable&partyId={PartyOk}&currency=jod&from=2026-02-01&to=2026-02-28";
        var r = await Send(HttpMethod.Get, $"{Base}/statement?{q}", cookie: v);
        Assert.Equal(HttpStatusCode.OK, r.Status);
        Assert.Contains("no-store", r.Headers.CacheControl!.ToString());
        Assert.Equal(("JOD", "100", "60"), (r.Json.GetProperty("currency").GetString(), r.Json.GetProperty("opening").GetString(), r.Json.GetProperty("closing").GetString()));
        var line = Assert.Single(r.Json.GetProperty("lines").EnumerateArray());
        Assert.Equal(("RCPT-1", "-40", "60", "2026-02-10"), (line.GetProperty("reference").GetString(), line.GetProperty("amount").GetString(), line.GetProperty("balance").GetString(), line.GetProperty("date").GetString()));
        var before = await Exports();
        var csv = await Lw6Http.Get(client, $"{Base}/statement?{q}&format=csv", v);
        Assert.Equal(HttpStatusCode.OK, csv.Status);
        Assert.Equal("receivable-statement-2026-02-01-2026-02-28.csv", csv.Disposition);
        var lines = Lw6Http.CsvRows(csv);
        Assert.Equal(new[] { "Date", "Reference", "Amount", "Balance" }, lines[0]);
        Assert.Equal(new[] { "2026-02-01", "Opening balance", "", "100.0000" }, lines[1]);
        Assert.Equal(new[] { "2026-02-10", "RCPT-1", "-40.0000", "60.0000" }, lines[2]);
        Assert.Equal(new[] { "2026-02-28", "Closing balance", "", "60.0000" }, lines[3]);
        Assert.Equal((HttpStatusCode.OK, "application/pdf"), ((await Lw6Http.Get(client, $"{Base}/statement?{q}&format=pdf&lang=ar", v)) is { } p ? (p.Status, p.ContentType!) : default));
        Assert.Equal(HttpStatusCode.OK, (await Lw6Http.Get(client, $"{Base}/statement?{q}&format=xlsx", v)).Status);
        Assert.Equal(before + 3, await Exports());
        // a source that returns another currency never produces a mixed statement
        var mixed = await Send(HttpMethod.Get, $"{Base}/statement?kind=receivable&partyId={PartyMixed}&currency=JOD&from=2026-02-01&to=2026-02-28", cookie: v);
        Assert.Equal((HttpStatusCode.Conflict, "statement_currency_mismatch"), (mixed.Status, mixed.Error));
        Assert.Equal(HttpStatusCode.Conflict, (await Lw6Http.Get(client, $"{Base}/statement?kind=receivable&partyId={PartyMixed}&currency=JOD&from=2026-02-01&to=2026-02-28&format=csv", v)).Status);
        Assert.Equal(before + 3, await Exports());
    }

    private Task SetSeal(string due, string terms) => Sql($@"CREATE OR REPLACE FUNCTION zz_seal() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN
            IF OLD.{CD.Status} = 2 AND NEW.{CD.Status} = 3 THEN NEW.{DD.DueDate} := {due.Replace("{Date}", "NEW." + CD.DocumentDate)}; NEW.{DD.TermsDaysSealed} := {terms}; END IF; RETURN NEW; END; $$;");

    [PostgresFact]
    public async Task The_ageing_export_equals_the_wired_screen_is_branch_scoped_needs_the_receivables_view_and_is_audited()
    {
        await StartWith(statementSource: false, types: true);
        var b1 = await NewBranchId("AG1"); var b2 = await NewBranchId("AG2"); var a = await NewCustomerId("AGA"); var b = await NewCustomerId("AGB");
        var (item, unit) = await NewItemAndUnit("AG1"); var approver = await NewApprover();
        await Sql($@"CREATE FUNCTION zz_seal() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RETURN NEW; END; $$;
            CREATE TRIGGER r_aa_zz_seal BEFORE UPDATE ON {CD.Table} FOR EACH ROW EXECUTE FUNCTION zz_seal();");
        await SetSeal("{Date} + 30", "30");
        var d1 = await NewApproved(b1, a, "ag-doc-0001", approver, CommercialTestType.Name, (item, unit, 2m));                        // due 2026-07-15
        await SetSeal("NULL", "NULL");
        var d2 = await NewApproved(b2, b, "ag-doc-0002", approver, CommercialTestType.Name, (item, unit, 5m));                        // no due date, the other branch
        await SetSeal("{Date} + 30", "30");
        await NewApproved(b2, b, "ag-doc-0003", approver, CommercialTestType.Other, (item, unit, 7m));                                // payable: not in the receivable ageing
        var all = await Viewer();
        const string Day = "asOf=2026-08-20";
        var screen = await Send(HttpMethod.Get, $"{Base}/ageing?kind=receivable&{Day}", cookie: all);
        Assert.Equal(HttpStatusCode.OK, screen.Status);
        var before = await Exports();
        var csv = await Lw6Http.Get(client, $"{Base}/ageing/export?kind=receivable&{Day}&format=csv", all);
        Assert.Equal(HttpStatusCode.OK, csv.Status);
        Assert.Contains("no-store", csv.CacheControl);
        Assert.Equal("receivable-ageing-2026-08-20.csv", csv.Disposition);
        var lines = Lw6Http.CsvRows(csv);
        Assert.Equal(new[] { "Party", "Currency", "Not yet due", "1-30 days past due", "31-60 days past due", "61-90 days past due", "Over 90 days past due", "No due date", "Total" }, lines[0]);
        var rows = screen.Json.GetProperty("rows").EnumerateArray().ToList();
        Assert.Equal(2, rows.Count);
        foreach (var row in rows)
        {
            var line = lines.Single(l => l[0] == row.GetProperty("partyId").GetGuid().ToString());
            Assert.Equal(row.GetProperty("buckets").EnumerateArray().Select(x => Dec(x.GetString()!)).Append(Dec(row.GetProperty("noDueDate").GetString()!)).Append(Dec(row.GetProperty("total").GetString()!)), line[2..].Select(Dec));   // exact same figures
        }
        var totals = screen.Json.GetProperty("currencyTotals").EnumerateArray().Single();
        Assert.Equal(Dec(totals.GetProperty("total").GetString()!), Dec(lines[^1][^1]));
        Assert.Equal(d1.TotalGross!.Value + d2.TotalGross!.Value, Dec(lines[^1][^1]));
        Assert.Equal(d1.TotalGross!.Value, Dec(lines.Single(l => l[0] == a.ToString())[4]));                                           // 36 days past due: the 31-60 band
        Assert.Equal(d2.TotalGross!.Value, Dec(lines.Single(l => l[0] == b.ToString())[7]));                                           // listed as no due date, never aged
        Assert.Equal(HttpStatusCode.OK, (await Lw6Http.Get(client, $"{Base}/ageing/export?kind=receivable&{Day}&format=xlsx&lang=ar", all)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Lw6Http.Get(client, $"{Base}/ageing/export?kind=receivable&{Day}&format=pdf", all)).Status);
        Assert.Equal(before + 3, await Exports());

        var only1 = Lw6Http.CsvRows(await Lw6Http.Get(client, $"{Base}/ageing/export?kind=receivable&{Day}&format=csv", await Viewer(b1)));
        Assert.Equal(3, only1.Count);                                                                                                  // header, the party of branch 1, the total: the hidden branch is never in a figure
        Assert.Equal(d1.TotalGross!.Value, Dec(only1[^1][^1]));
        Assert.Equal(HttpStatusCode.Forbidden, (await Lw6Http.Get(client, $"{Base}/ageing/export?kind=receivable&{Day}&format=csv", await SignIn(await PHolder([PermissionCatalog.Codes.ChequesView], ScopeKind.Company, null)))).Status);
        var pay = Lw6Http.CsvRows(await Lw6Http.Get(client, $"{Base}/ageing/export?kind=payable&{Day}&format=csv&columns=partyId,total", all));
        Assert.Equal(new[] { "Party", "Total" }, pay[0]);

        foreach (var bad in new[] { $"{Day}&format=csv", "kind=receivable&format=csv&bogus=1", "kind=receivable&format=csv&buckets=60,30", "kind=receivable&format=csv&buckets=x", "kind=receivable&format=csv&asOf=nope", "kind=receivable&format=csv&partyId=x", "kind=receivable", "kind=receivable&format=ods", "kind=receivable&format=csv&columns=partyId,secret", "kind=receivable&format=csv&lang=fr" })
            Assert.Equal(HttpStatusCode.BadRequest, (await Lw6Http.Get(client, $"{Base}/ageing/export?{bad}", all)).Status);
        Assert.Equal(before + 5, await Exports());                                                                                     // csv, xlsx, pdf, the branch-1 csv and the payable csv; the refused requests produced no file
    }
}
