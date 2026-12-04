using System.Text;
using Hasm.Infrastructure.Identity;
using Npgsql;
using UglyToad.PdfPig;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Cash;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Reporting;
using Hasm.Infrastructure.Security;
using Hasm.Infrastructure.SystemDatabase;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.14 slice S5 (RR-4): the cash account movement report. Read-only over the ledger engine: no table, no migration, no permission of its own. Isolated PostgreSQL only.
/// </summary>
public class CashMovementReportTests : LedgerReportTestBase
{
    private const string FullNumber = "SA0380000000608010167519";
    private CashAccountService Accounts = null!;
    private CashMovementReportService Cm = null!;
    private Guid CashBox, Bank;
    private static readonly string[] View = [PermissionCatalog.Codes.CashAccountsView, PermissionCatalog.Codes.LedgerReportsView];
    private static readonly string[] Export = [PermissionCatalog.Codes.CashAccountsView, PermissionCatalog.Codes.LedgerReportsView, PermissionCatalog.Codes.LedgerReportsExport];

    private async Task Prepare_()
    {
        await PrepareReports();
        var keys = new InMemoryKekRing("k1", TestIdentityKeys.Master);
        Accounts = new CashAccountService(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), new EnvelopeEncryptor(keys), new SwitchableCashProbe(), Clock);
        Cm = new CashMovementReportService(Rbac, Accounts, RMg);
        var bankGl = await NewAccount("1190", "asset");
        CashBox = Ok(await Accounts.CreateAsync(Admin.Id, Company.Id, new CashAccountInput("cashbox", "box", "الصندوق", "Cashbox", Main, Cash.Id, null, null, null))).Id;
        Bank = Ok(await Accounts.CreateAsync(Admin.Id, Company.Id, new CashAccountInput("bank", "bk", "البنك", "The bank", Main, bankGl.Id, "Bank X", "Branch Y", FullNumber))).Id;
    }

    private async Task<CashAccountView> BankView() => (await Accounts.GetAsync(Company.Id, Bank))!;
    private static DateOnly D(string s) => DateOnly.Parse(s);

    private int holders;

    /// <summary>
    /// A member holding the permissions through a role the TEST creates. The Company Administrator preset does not hold the cash codes, so (as in <see cref="CashAccountTestBase"/>) the role is created with a permission the
    /// administrator holds and the real codes are added and the assignment made directly in the system database (test infrastructure only).
    /// </summary>
    private async Task<Hasm.Infrastructure.Identity.UserRecord> Who(string[] perms, ScopeKind scope = ScopeKind.Company, Guid? scopeId = null)
    {
        var n = Interlocked.Increment(ref holders);
        var user = await NewUser($"cmholder{n}");
        Assert.True((await Rbac.GrantMembershipAsync(Admin.Id, Company.Id, user.Login)).IsOk);
        var role = await Rbac.CreateRoleAsync(Admin.Id, Company.Id, $"cmrole{n}", [PermissionCatalog.Codes.ConfigView]);
        Assert.True(role.IsOk, role.Code);
        await using var conn = new NpgsqlConnection(Options.BuildSystemConnectionString(admin: true));
        await conn.OpenAsync();
        foreach (var code in perms)
        {
            await using var rp = new NpgsqlCommand($"INSERT INTO {SystemSchema.RolePermission.Table} ({SystemSchema.RolePermission.RoleId}, {SystemSchema.RolePermission.Permission}) VALUES (@r, @p)", conn);
            rp.Parameters.AddWithValue("r", role.Value!.Id); rp.Parameters.AddWithValue("p", code);
            await rp.ExecuteNonQueryAsync();
        }
        await using var ins = new NpgsqlCommand(
            $"INSERT INTO {SystemSchema.RoleAssignment.Table} ({SystemSchema.RoleAssignment.Id}, {SystemSchema.RoleAssignment.UserId}, {SystemSchema.RoleAssignment.CompanyId}, {SystemSchema.RoleAssignment.RoleId}, {SystemSchema.RoleAssignment.ScopeKind}, {SystemSchema.RoleAssignment.ScopeId}, " +
            $"{SystemSchema.RoleAssignment.ScopeEpoch}, {SystemSchema.RoleAssignment.GrantedAtUtc}, {SystemSchema.RoleAssignment.GrantedBy}) VALUES (@i, @u, @c, @r, @k, @s, @e, now(), @g)", conn);
        ins.Parameters.AddWithValue("i", Guid.NewGuid()); ins.Parameters.AddWithValue("u", user.Id); ins.Parameters.AddWithValue("c", Company.Id); ins.Parameters.AddWithValue("r", role.Value!.Id);
        ins.Parameters.AddWithValue("k", (short)scope); ins.Parameters.AddWithValue("s", (object?)scopeId ?? DBNull.Value); ins.Parameters.AddWithValue("e", scope == ScopeKind.Branch ? 1L : DBNull.Value); ins.Parameters.AddWithValue("g", Admin.Id);
        await ins.ExecuteNonQueryAsync();
        return user;
    }

    [PostgresFact]
    public async Task The_closing_balance_equals_the_ledger_and_trial_balance_figure_and_drafts_never_count()
    {
        await Prepare_();
        var wide = await Who(View);
        await Posted(Entry("2026-01-10", Dr(Cash.Id, 1000m), Cr(Sales.Id, 1000m)));
        await Posted(Entry("2026-02-05", Dr(Expense.Id, 300m), Cr(Cash.Id, 300m)));
        await Draft(Entry("2026-02-06", Dr(Expense.Id, 9999m), Cr(Cash.Id, 9999m)));
        var v = Ok(await Cm.MovementAsync(wide.Id, Company.Id, CashBox, D("2026-02-01"), D("2026-02-28"), null, null, 50, 0, false));
        Assert.Equal((1000m, 0m, 300m, 700m), (v.Ledger.OpeningBalance, v.Ledger.TotalDebit, v.Ledger.TotalCredit, v.Ledger.ClosingBalance));
        Assert.Equal(1, v.Ledger.TotalLines);
        Assert.Equal(300m, Assert.Single(v.Ledger.Lines).Credit);
        Assert.Equal(700m, v.Ledger.Lines[^1].RunningBalance);
        var tb = await Tb("2026-02-01", "2026-02-28");
        Assert.Equal(Row(tb, Cash.Id).ClosingBalance, v.Ledger.ClosingBalance);                         // reconciliation: the report IS the ledger
        Assert.Equal(CashBox, v.Account.Id);
        Assert.Equal(Cash.Id, v.Account.Data.AccountId);
        Assert.Equal("non_voucher", CashMovementSource.NonVoucher);                                        // every line is a non-voucher entry until voucher posting exists (plan I2)
    }

    [PostgresFact]
    public async Task Viewing_needs_both_the_cash_account_and_the_ledger_report_permission_and_exporting_needs_the_export_permission()
    {
        await Prepare_();
        var wide = await Who(View);
        await Posted(Entry("2026-03-10", Dr(Cash.Id, 5m), Cr(Sales.Id, 5m)));
        var from = D("2026-03-01"); var to = D("2026-03-31");
        var both = await Who(View); var cashOnly = await Who([PermissionCatalog.Codes.CashAccountsView]); var ledgerOnly = await Who([PermissionCatalog.Codes.LedgerReportsView]);
        var exporter = await Who(Export); var nobody = await NewUser("cmnobody");
        Assert.Equal(5m, Ok(await Cm.MovementAsync(both.Id, Company.Id, CashBox, from, to, null, null, 10, 0, false)).Ledger.TotalDebit);
        Assert.Equal(ConfigStatus.Forbidden, (await Cm.MovementAsync(cashOnly.Id, Company.Id, CashBox, from, to, null, null, 10, 0, false)).Status);
        Assert.Equal(ConfigStatus.Forbidden, (await Cm.MovementAsync(ledgerOnly.Id, Company.Id, CashBox, from, to, null, null, 10, 0, false)).Status);
        Assert.Equal(ConfigStatus.Forbidden, (await Cm.MovementAsync(nobody.Id, Company.Id, CashBox, from, to, null, null, 10, 0, false)).Status);
        Assert.Equal(ConfigStatus.Forbidden, (await Cm.DocumentAsync(both.Id, Company.Id, CashBox, from, to, null, null, false)).Status);       // viewing is not exporting
        Assert.Equal(ConfigStatus.Forbidden, (await Cm.DocumentAsync(ledgerOnly.Id, Company.Id, CashBox, from, to, null, null, false)).Status);
        await using var doc = Ok(await Cm.DocumentAsync(exporter.Id, Company.Id, CashBox, from, to, null, null, false));
        Assert.Equal("cash-movement", doc.ReportId);
        Assert.Equal(ConfigStatus.Invalid, (await Cm.MovementAsync(both.Id, Company.Id, CashBox, to, from, null, null, 10, 0, false)).Status);
    }

    [PostgresFact]
    public async Task A_cash_account_of_a_branch_the_caller_does_not_hold_answers_exactly_like_an_unknown_id()
    {
        await Prepare_();
        var wide = await Who(View);
        var b2Gl = await NewAccount("1191", "asset");
        var other = Ok(await Accounts.CreateAsync(Admin.Id, Company.Id, new CashAccountInput("cashbox", "b2box", "صندوق", "B2 box", B2, b2Gl.Id, null, null, null))).Id;
        await Posted(Entry("2026-03-10", Dr(b2Gl.Id, 9m, branch: B2), Cr(Sales.Id, 9m, branch: B2)));
        var from = D("2026-03-01"); var to = D("2026-03-31");
        var mainOnly = await Who(View, ScopeKind.Branch, Main);
        var a = await Cm.MovementAsync(mainOnly.Id, Company.Id, other, from, to, null, null, 10, 0, false);
        var u = await Cm.MovementAsync(mainOnly.Id, Company.Id, Guid.NewGuid(), from, to, null, null, 10, 0, false);
        Assert.Equal((ConfigStatus.NotFound, "cash_account_not_found"), (a.Status, a.Code));
        Assert.Equal((a.Status, a.Code), (u.Status, u.Code));                                                // no probing of other branches
        Assert.True((await Cm.MovementAsync(mainOnly.Id, Company.Id, CashBox, from, to, null, null, 10, 0, false)).IsOk);
        Assert.Equal(9m, Ok(await Cm.MovementAsync(wide.Id, Company.Id, other, from, to, null, null, 10, 0, false)).Ledger.TotalDebit);
        Assert.Equal(ConfigStatus.NotFound, (await Cm.DocumentAsync((await Who(Export, ScopeKind.Branch, Main)).Id, Company.Id, other, from, to, null, null, false)).Status);
    }

    [PostgresFact]
    public async Task The_ledger_branch_restriction_still_applies_inside_the_report_figures()
    {
        await Prepare_();
        var wide = await Who(View);
        await Posted(Entry("2026-03-10", Dr(Cash.Id, 100m, branch: B2), Cr(Sales.Id, 100m, branch: B2)));
        await Posted(Entry("2026-03-11", Dr(Cash.Id, 7m), Cr(Sales.Id, 7m)));
        var from = D("2026-03-01"); var to = D("2026-03-31");
        // the branch filter narrows the figures; a company-wide holder sees every branch
        Assert.Equal(7m, Ok(await Cm.MovementAsync(wide.Id, Company.Id, CashBox, from, to, Main, null, 10, 0, false)).Ledger.TotalDebit);
        Assert.Equal(107m, Ok(await Cm.MovementAsync(wide.Id, Company.Id, CashBox, from, to, null, null, 10, 0, false)).Ledger.TotalDebit);
        // a cash-account view on the main branch with a ledger-report grant on the main branch only: the account is visible but only main-branch lines are summed
        var mainOnly = await Who(View, ScopeKind.Branch, Main);
        var r = Ok(await Cm.MovementAsync(mainOnly.Id, Company.Id, CashBox, from, to, null, null, 10, 0, false));
        Assert.Equal(7m, r.Ledger.TotalDebit);
        Assert.Equal(7m, r.Ledger.ClosingBalance);
        Assert.Equal(ConfigStatus.Forbidden, (await Cm.MovementAsync(mainOnly.Id, Company.Id, CashBox, from, to, B2, null, 10, 0, false)).Status);
    }

    [PostgresFact]
    public async Task Another_company_never_resolves_the_account_and_the_bank_number_is_masked_in_the_view_and_the_export()
    {
        await Prepare_();
        var wide = await Who(View);
        await Posted(Entry("2026-03-10", Dr(Cash.Id, 5m), Cr(Sales.Id, 5m)));
        var bank = await BankView();
        Assert.NotNull(bank.MaskedNumber);
        Assert.DoesNotContain(FullNumber, bank.MaskedNumber!);
        var v = Ok(await Cm.MovementAsync(wide.Id, Company.Id, Bank, D("2026-03-01"), D("2026-03-31"), null, null, 10, 0, false));
        Assert.Equal(bank.MaskedNumber, v.Account.MaskedNumber);
        Assert.DoesNotContain(FullNumber, v.Account.MaskedNumber!);
        var holder = await Who(Export);                                                                        // even a holder of a sensitive permission gets the masked form: the report never reads the clear number
        await using var doc = Ok(await Cm.DocumentAsync(holder.Id, Company.Id, Bank, D("2026-03-01"), D("2026-03-31"), null, null, false));
        Assert.Contains(doc.Header, h => h.LabelEn.Contains("masked") && h.Value == bank.MaskedNumber);
        Assert.DoesNotContain(doc.Header, h => h.Value.Contains(FullNumber) || (h.ValueAr ?? "").Contains(FullNumber));
        Assert.DoesNotContain(FullNumber, doc.FiltersSummary);
        var csv = Encoding.UTF8.GetString(LedgerReportDocuments.ToCsv(doc));
        Assert.DoesNotContain(FullNumber, csv);
        Assert.DoesNotContain(FullNumber[^6..], csv);
        // a cash account id of another company is simply unknown here
        var foreign = await ReadyCompany();
        Assert.False((await Cm.MovementAsync(wide.Id, foreign.Id, Bank, D("2026-03-01"), D("2026-03-31"), null, null, 10, 0, false)).IsOk);
    }

    [PostgresFact]
    public async Task The_xlsx_and_pdf_exports_print_the_cash_account_with_the_masked_number_only_and_the_header_is_selected_by_value()
    {
        await Prepare_();
        await Posted(Entry("2026-03-10", Dr(Cash.Id, 5m), Cr(Sales.Id, 5m)));
        var bank = await BankView();
        var holder = await Who(Export);
        var export = new ReportExportService(Tx, new ReportOptions(), [new CsvReportRenderer(), new XlsxReportRenderer(), new PdfReportRenderer()]);
        await using var doc = Ok(await Cm.DocumentAsync(holder.Id, Company.Id, Bank, D("2026-03-01"), D("2026-03-31"), null, null, false));
        // the header: period and base currency kept, the bound general-ledger account id line replaced by the cash account (selection by value, not by the label "Account")
        Assert.Contains(doc.Header, h => h.LabelEn == "Period");
        Assert.Contains(doc.Header, h => h.LabelEn == "Base currency");
        Assert.DoesNotContain(doc.Header, h => h.Value == bank.Data.AccountId.ToString());
        Assert.Contains(doc.Header, h => h.LabelEn == "Cash account" && h.Value.StartsWith("BK"));

        await using var xlsx = Ok(await export.ExportAsync(new ReportExportRequest(Company.Id, holder.Id, doc, "xlsx", null, "cash", "en")));
        var cells = string.Join("\n", ExcelExportTests.ReadRows(xlsx.Content).SelectMany(r => r));
        Assert.Contains(bank.MaskedNumber!, cells);                                               // the header block IS printed in xlsx, masked
        Assert.DoesNotContain(FullNumber, cells);
        Assert.DoesNotContain(FullNumber[^6..], cells);
        Assert.DoesNotContain(bank.Data.AccountId.ToString(), cells);

        await using var doc2 = Ok(await Cm.DocumentAsync(holder.Id, Company.Id, Bank, D("2026-03-01"), D("2026-03-31"), null, null, false));
        await using var pdfFile = Ok(await export.ExportAsync(new ReportExportRequest(Company.Id, holder.Id, doc2, "pdf", null, "cash", "en")));
        var bytes = new MemoryStream(); await pdfFile.Content.CopyToAsync(bytes);
        using var pdf = PdfDocument.Open(bytes.ToArray());
        var text = string.Join(" ", Enumerable.Range(1, pdf.NumberOfPages).Select(p => pdf.GetPage(p).Text));
        Assert.Contains(bank.MaskedNumber!.Replace("*", ""), text);
        Assert.DoesNotContain(FullNumber, text.Replace(" ", ""));
        Assert.DoesNotContain(FullNumber[^6..], text.Replace(" ", ""));
    }

    [PostgresFact]
    public async Task The_report_definition_is_listed_only_for_a_caller_who_may_view_both_the_cash_accounts_and_the_ledger_reports()
    {
        await Prepare_();
        var both = await Who(View); var exporter = await Who(Export);
        var cashOnly = await Who([PermissionCatalog.Codes.CashAccountsView]); var ledgerOnly = await Who([PermissionCatalog.Codes.LedgerReportsView]);
        async Task<IReadOnlyList<(ReportDefinition Definition, bool CanExport)>> Defs(Hasm.Infrastructure.Identity.UserRecord u) => await RMg.DefinitionsAsync(u.Id, Company.Id);
        var viewOnly = await Defs(both);
        Assert.Contains(viewOnly, d => d.Definition.Id == "cash-movement" && !d.CanExport);
        Assert.Contains(await Defs(exporter), d => d.Definition.Id == "cash-movement" && d.CanExport);
        Assert.DoesNotContain(await Defs(cashOnly), d => d.Definition.Id == "cash-movement");
        Assert.DoesNotContain(await Defs(ledgerOnly), d => d.Definition.Id == "cash-movement");
        Assert.Contains(await Defs(ledgerOnly), d => d.Definition.Id == "general-ledger");            // the other reports are unaffected
        Assert.DoesNotContain(await RMg.DefinitionsAsync(Admin.Id, Company.Id), d => d.Definition.Id == "cash-movement");   // the administrator preset holds no cash code
        var def = ReportDefinitions.Find("cash-movement")!;
        Assert.Contains(def.Parameters, p => p.Name == "cashAccountId" && p.Required);
        Assert.DoesNotContain(def.Parameters, p => p.Name == "comparison");
        Assert.Equal(["csv", "xlsx", "pdf"], def.Formats);
        Assert.Equal(ReportDefinitions.GeneralLedgerColumns, def.Columns);
    }
}
