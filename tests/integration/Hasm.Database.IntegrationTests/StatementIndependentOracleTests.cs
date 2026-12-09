using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Reporting;
using Npgsql;
using Je = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using Jl = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalLine;
using Ac = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account;
using Br = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Branch;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// B-6 (audit F-313): INDEPENDENT checks of the trial balance, balance sheet and profit and loss. The existing statement tests compare figures that come from the same query (the statements read
/// <c>LedgerReportService.LinesSql</c>, the very selection the trial balance uses), so a defect in that selection cannot fail them. Here the expected figures come from a separate, deliberately simple oracle: one
/// plain SQL aggregate straight over the journal tables (status posted or reversed, entry date, base amounts) and plain C# grouping by account type, sharing no query text, helper or service with the product's reports.
/// The accounting equation (Assets = Liabilities + Equity) is checked on the product's figures AND on the oracle's, for the current and the comparative column. Mutation proofs show that the comparison fails when the
/// oracle input or a reported figure is perturbed. Disposable cluster only.
/// </summary>
public class StatementIndependentOracleTests : FiscalClosingTestBase
{
    private Dictionary<string, AccountView> Acc = null!;
    private LedgerReportService Rep = null!;
    private FinancialStatementManagementService Fin = null!;
    private static DateOnly D(string s) => DateOnly.Parse(s);

    private async Task Prepare()
    {
        await PrepareRbac();
        BuildChartFacade();
        BuildJournalFacade();
        Ok(await Svc.PutSettingsAsync(Admin.Id, Company.Id, 0, new SettingsInput("en", "yyyy-MM-dd", "latin", "UTC")));
        await InCompany(Company.PhysicalDatabaseName, $"INSERT INTO {CompanySchema.CompanyCurrency.Table} ({CompanySchema.CompanyCurrency.Code}, {CompanySchema.CompanyCurrency.IsBase}, {CompanySchema.CompanyCurrency.Enabled}, {CompanySchema.CompanyCurrency.Revision}, {CompanySchema.CompanyCurrency.UpdatedAtUtc}) VALUES ('JOD', true, true, 1, now())");
        await InCompany(Company.PhysicalDatabaseName, $"INSERT INTO {CompanySchema.CompanyCurrency.Table} ({CompanySchema.CompanyCurrency.Code}, {CompanySchema.CompanyCurrency.IsBase}, {CompanySchema.CompanyCurrency.Enabled}, {CompanySchema.CompanyCurrency.Revision}, {CompanySchema.CompanyCurrency.UpdatedAtUtc}) VALUES ('USD', false, true, 1, now())");
        var rates = new ExchangeRateService(Resolver, Tx, Clock);
        Year = Ok(await Cal.CreateYearAsync(Admin.Id, Company.Id, new FiscalYearInput("FY2026", new DateOnly(2026, 1, 1), "monthly")));
        Ok(await rates.EnterAsync(Admin.Id, Company.Id, 0, new ExchangeRateInput("USD", 0.71m, new DateOnly(2026, 1, 1), null)));              // 1 USD = 0.71 JOD
        Main = await MainBranch();
        B2 = Guid.NewGuid();
        await Sql($"INSERT INTO {Br.Table} ({Br.Id}, {Br.Code}, {Br.NameEn}, {Br.IsActive}, {Br.IsMain}, {Br.ActivationEpoch}, {Br.Revision}, {Br.CreatedAtUtc}, {Br.UpdatedAtUtc}) VALUES ('{B2}', 'B2', 'Second', true, false, 1, 1, now(), now())");
        Acc = Ok(await ChartDomain.ApplyTemplateAsync(Admin.Id, Company.Id, "retail")).ToDictionary(a => a.Code);
        var cash = Acc["1101"];                                                                                              // cash accepts any currency, so a foreign-currency line can be posted on it
        Ok(await ChartDomain.UpdateDetailsAsync(Admin.Id, Company.Id, cash.Id, cash.Revision, new AccountDetailsInput(cash.NameAr, cash.NameEn, null, null, "any", null)));
        Rep = new LedgerReportService(Resolver);
        var repMgmt = new LedgerReportManagementService(Rbac, Rep, Journal, new ReportOptions(), Cal);
        var map = new StatementMappingService(Resolver, Tx, Clock);
        Fin = new FinancialStatementManagementService(Rbac, repMgmt, new StatementDataReader(Resolver), map, new ReportOptions());
        Ok(await map.SaveAsync(Admin.Id, Company.Id, 0, new([.. (await map.ProposeDefaultAsync(Company.Id)).Select(x => new StatementMappingEntryInput(x.Key, StatementSections.Key(x.Value)))], "from template", "template")));
    }

    /// <summary>Several accounts and periods; one posted-then-reversed entry; a second branch; a draft that must never count; January final-closed; activity in 2027 for the previous-year comparison.</summary>
    private async Task Seed()
    {
        JournalLineInput Dr_(string c, decimal v, Guid? b = null) => Dr(Acc[c].Id, v, null, b);
        JournalLineInput Cr_(string c, decimal v, Guid? b = null) => Cr(Acc[c].Id, v, null, b);
        await Posted(Entry("2026-01-01", Dr_("1101", 5m), Cr_("4101", 5m)));                                                // first day of the year
        await Posted(Entry("2026-01-05", Dr_("1101", 10000m), Cr_("3101", 10000m)));
        await Posted(Entry("2026-01-10", Dr_("11201", 4000m), Cr_("2101", 4000m)));
        await Posted(Entry("2026-01-20", Dr_("1101", 800m), Cr_("4101", 800m)));
        var jan = Year.Periods[0];                                                                                         // a closed period: the figures of January stay in every later balance
        var soft = Ok(await Cal.SoftCloseAsync(Admin.Id, Company.Id, jan.Id, jan.Revision));
        Ok(await Cal.FinalCloseAsync(Admin.Id, Company.Id, jan.Id, soft.Revision));
        await Posted(Entry("2026-02-01", Dr_("1101", 30m), Cr_("4101", 30m)));                                              // first day of February
        await Posted(Entry("2026-02-03", Dr_("1101", 1500m), Cr_("4101", 1500m)));
        await Posted(Entry("2026-02-28", Dr_("1101", 100m), Cr_("4101", 100m)));                                            // ON the end date of February (comparative column of March)
        await Posted(Entry("2026-02-05", Dr_("5101", 600m), Cr_("11201", 600m)));
        await Posted(Entry("2026-03-01", Dr_("5202", 200m), Cr_("1101", 200m)));
        var doomed = await Posted(Entry("2026-03-10", Dr_("1101", 500m), Cr_("4101", 500m)));                              // posted, then reversed on 2026-03-20
        var rev = Ok(await Journal.ReverseAsync(Admin.Id, Company.Id, doomed.Header.Id, doomed.Header.Revision, new ReversalInput(D("2026-03-20"), null)));
        await PostYearEnd(rev.Header.Id);
        await Posted(Entry("2026-03-12", Dr_("5213", 10m), Cr_("1101", 10m)));
        await Posted(Entry("2026-03-15", Dr(Acc["1101"].Id, 1000m, "USD"), Cr_("4101", 710m)));                            // foreign currency: 1000 USD at 0.71 = 710 JOD; the base amount differs from the entered amount
        await Posted(Entry("2026-03-31", Dr_("5202", 50m), Cr_("1101", 50m)));                                              // ON the end date of March
        await Posted(Entry("2026-04-02", Dr_("1101", 20m), Cr_("4202", 20m)));
        await Posted(Entry("2026-04-05", Dr_("1101", 300m, B2), Cr_("4101", 300m, B2)));
        await Draft(Entry("2026-05-01", Dr_("1101", 77m), Cr_("4101", 77m)));                                               // a draft: in no report
        await Posted(Entry("2026-12-31", Dr_("1101", 40m), Cr_("4101", 40m)));                                              // ON the last day of 2026
        Year27 = Ok(await Cal.CreateYearAsync(Admin.Id, Company.Id, new FiscalYearInput("FY2027", new DateOnly(2027, 1, 1), "monthly")));
        await Posted(Entry("2027-01-01", Dr_("5202", 15m), Cr_("1101", 15m)));                                              // first day of 2027
        await Posted(Entry("2027-12-31", Dr_("1101", 25m), Cr_("4101", 25m)));                                              // ON the last day of 2027
        await Posted(Entry("2027-02-02", Dr_("1101", 300m), Cr_("4101", 300m)));
        await Posted(Entry("2027-02-03", Dr_("5101", 100m), Cr_("11201", 100m)));
        await Posted(Entry("2027-02-04", Dr_("2101", 400m), Cr_("1101", 400m)));
    }

    // ------------------------------------------------------------------------------------------------------------------------------ the oracle (plain SQL over the journal tables)

    private sealed record OAcc(Guid Id, string Code, short Type, decimal Opening, decimal Debit, decimal Credit)
    {
        public decimal Closing => Opening + Debit - Credit;
        public decimal Movement => Debit - Credit;
    }

    /// <summary>Per account: signed opening (before <paramref name="from"/>), debit and credit within [from, to], from posted (4) and reversed (5) entries by default. Parameters exist only so the mutation proofs can perturb them.</summary>
    private async Task<Dictionary<Guid, OAcc>> Oracle(string from, string to, short[]? statuses = null, bool flipSign = false)
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        var sql = $@"SELECT a.{Ac.Id}, a.{Ac.Code}, a.{Ac.Type},
              COALESCE(SUM(l.{Jl.BaseDebit} - l.{Jl.BaseCredit}) FILTER (WHERE e.{Je.Date} < @from), 0),
              COALESCE(SUM(l.{Jl.BaseDebit}) FILTER (WHERE e.{Je.Date} >= @from AND e.{Je.Date} <= @to), 0),
              COALESCE(SUM(l.{Jl.BaseCredit}) FILTER (WHERE e.{Je.Date} >= @from AND e.{Je.Date} <= @to), 0)
            FROM {Jl.Table} l JOIN {Je.Table} e ON e.{Je.Id} = l.{Jl.Entry} JOIN {CompanySchema.Account.Table} a ON a.{Ac.Id} = l.{Jl.Account}
            WHERE e.{Je.Status} = ANY(@st) AND e.{Je.Date} <= @to
            GROUP BY a.{Ac.Id}, a.{Ac.Code}, a.{Ac.Type}";
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("from", D(from));
        cmd.Parameters.AddWithValue("to", D(to));
        cmd.Parameters.AddWithValue("st", statuses ?? new short[] { 4, 5 });
        var result = new Dictionary<Guid, OAcc>();
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
        {
            var s = flipSign ? -1m : 1m;
            result[r.GetGuid(0)] = new OAcc(r.GetGuid(0), r.GetString(1), r.GetInt16(2), s * r.GetDecimal(3), s * r.GetDecimal(4), s * r.GetDecimal(5));
        }
        return result;
    }

    private static decimal SumType(Dictionary<Guid, OAcc> o, Func<OAcc, decimal> f, params short[] types) => o.Values.Where(a => types.Contains(a.Type)).Sum(f);

    /// <summary>Statement figures an accountant derives by hand: assets are debit balances, liabilities and equity credit balances, the not-yet-closed result is the negated sum of all revenue and expense balances.</summary>
    private sealed record Expected(decimal Assets, decimal Liabilities, decimal EquityAccounts, decimal Unclosed)
    {
        public decimal Equity => EquityAccounts + Unclosed;
    }
    private static Expected BalanceSheetOf(Dictionary<Guid, OAcc> asOf) =>
        new(SumType(asOf, a => a.Closing, 1), -SumType(asOf, a => a.Closing, 2), -SumType(asOf, a => a.Closing, 3), -SumType(asOf, a => a.Closing, 4, 5));

    // ------------------------------------------------------------------------------------------------------------------------------ comparisons (return the list of differences)

    private static List<string> TrialBalanceDiff(TrialBalanceView tb, Dictionary<Guid, OAcc> o)
    {
        var d = new List<string>();
        var leaves = tb.Rows.Where(r => !r.IsGroup).ToDictionary(r => r.AccountId);
        foreach (var a in o.Values)
        {
            if (!leaves.TryGetValue(a.Id, out var r)) { if (a.Opening != 0 || a.Debit != 0 || a.Credit != 0) d.Add($"missing row {a.Code}"); continue; }
            if (r.OpeningBalance != a.Opening) d.Add($"{a.Code} opening {r.OpeningBalance} vs {a.Opening}");
            if (r.PeriodDebit != a.Debit) d.Add($"{a.Code} debit {r.PeriodDebit} vs {a.Debit}");
            if (r.PeriodCredit != a.Credit) d.Add($"{a.Code} credit {r.PeriodCredit} vs {a.Credit}");
            if (r.ClosingBalance != a.Closing) d.Add($"{a.Code} closing {r.ClosingBalance} vs {a.Closing}");
        }
        foreach (var r in leaves.Values.Where(r => !o.ContainsKey(r.AccountId) && (r.OpeningBalance != 0 || r.PeriodDebit != 0 || r.PeriodCredit != 0 || r.ClosingBalance != 0))) d.Add($"unexpected row {r.Code}");
        var all = o.Values;
        if (tb.TotalOpening != all.Sum(a => a.Opening)) d.Add("total opening");
        if (tb.TotalDebit != all.Sum(a => a.Debit)) d.Add("total debit");
        if (tb.TotalCredit != all.Sum(a => a.Credit)) d.Add("total credit");
        if (tb.TotalClosing != all.Sum(a => a.Closing)) d.Add("total closing");
        return d;
    }

    private static decimal Line(StatementResult r, string key, bool comparative = false)
    {
        var l = r.Statement.Lines.Single(x => x.Key == key && x.Kind is "total" or "subtotal" or "account");
        return comparative ? l.Comparative!.Value : l.Current;
    }

    private static List<string> BalanceSheetDiff(StatementResult bs, Expected cur, Expected? cmp, Dictionary<Guid, OAcc> curO, Dictionary<Guid, OAcc>? cmpO = null)
    {
        var d = new List<string>();
        void One(string tag, bool c, Expected e)
        {
            if (Line(bs, "total_assets", c) != e.Assets) d.Add($"{tag} assets {Line(bs, "total_assets", c)} vs {e.Assets}");
            if (Line(bs, "total_liabilities", c) != e.Liabilities) d.Add($"{tag} liabilities");
            if (Line(bs, "total_equity", c) != e.Equity) d.Add($"{tag} equity {Line(bs, "total_equity", c)} vs {e.Equity}");
            if (Line(bs, "total_liabilities_and_equity", c) != e.Liabilities + e.Equity) d.Add($"{tag} liabilities and equity");
            // the equation, on the PRODUCT's own figures (independent of the oracle) ...
            if (Line(bs, "total_assets", c) != Line(bs, "total_liabilities", c) + Line(bs, "total_equity", c)) d.Add($"{tag} product equation broken");
            // ... and on the oracle's figures
            if (e.Assets != e.Liabilities + e.Equity) d.Add($"{tag} oracle equation broken");
        }
        One("current", false, cur);
        if (cmp is not null) One("comparative", true, cmp);
        // every account line of the current column equals the oracle balance (assets debit-positive, liabilities and equity credit-positive)
        foreach (var l in bs.Statement.Lines.Where(x => x.Kind == "account" && x.AccountId is not null && curO.TryGetValue(x.AccountId.Value, out var a) && a.Type <= 3))
        {
            var a = curO[l.AccountId!.Value];
            if (l.Current != (a.Type == 1 ? a.Closing : -a.Closing)) d.Add($"line {a.Code} {l.Current} vs {a.Closing}");
        }
        if (cmpO is not null)
            foreach (var l in bs.Statement.Lines.Where(x => x.Kind == "account" && x.AccountId is not null && cmpO.TryGetValue(x.AccountId.Value, out var a) && a.Type <= 3))
            {
                var a = cmpO[l.AccountId!.Value];
                if (l.Comparative != (a.Type == 1 ? a.Closing : -a.Closing)) d.Add($"comparative line {a.Code} {l.Comparative} vs {a.Closing}");
            }
        foreach (var a in curO.Values.Where(a => a.Type <= 3 && a.Closing != 0).Where(a => bs.Statement.Lines.All(l => l.AccountId != a.Id))) d.Add($"line {a.Code} missing");
        return d;
    }

    private static List<string> ProfitAndLossDiff(StatementResult pl, Dictionary<Guid, OAcc> cur, Dictionary<Guid, OAcc>? cmp)
    {
        var d = new List<string>();
        if (Line(pl, "net_result") != -SumType(cur, a => a.Movement, 4, 5)) d.Add($"net result {Line(pl, "net_result")} vs {-SumType(cur, a => a.Movement, 4, 5)}");
        if (cmp is not null && Line(pl, "net_result", true) != -SumType(cmp, a => a.Movement, 4, 5)) d.Add("comparative net result");
        // revenue and expense accounts: the lines of the statement carry the oracle movement (revenue credit-positive, expenses debit-positive)
        foreach (var l in pl.Statement.Lines.Where(x => x.Kind == "account" && x.AccountId is not null && cur.ContainsKey(x.AccountId.Value)))
        {
            var a = cur[l.AccountId!.Value];
            if (l.Current != (a.Type == 4 ? -a.Movement : a.Movement)) d.Add($"line {a.Code} {l.Current} vs {a.Movement}");
        }
        return d;
    }

    private Task<ConfigResult<StatementResult>> Get(StatementKind k, ReportPeriodRequest p) => Fin.StatementAsync(Admin.Id, Company.Id, k, p, null, null, null, false);

    // ------------------------------------------------------------------------------------------------------------------------------ tests

    private async Task<TrialBalanceView> Tb(string from, string to) => await Rep.TrialBalanceAsync(Company.Id, new ReportScope(D(from), D(to), null, null, null), false);

    [PostgresFact]
    public async Task The_trial_balance_and_the_statements_equal_an_independent_recomputation_from_the_journal_lines_including_the_comparative_columns()
    {
        await Prepare();
        await Seed();

        // 1. The whole of 2026. Hand-computed anchors protect the oracle itself (cash 10000+800+1500-200+500-500-10+20+300+5+30+100+710-50+40; sales 800+1500+500-500+300+5+30+100+710+40; result 3485+20-860).
        var o26 = await Oracle("2026-01-01", "2026-12-31");
        Assert.Equal((13245m, 3400m, -3485m, 2645m), (o26[Acc["1101"].Id].Closing, o26[Acc["11201"].Id].Closing, o26[Acc["4101"].Id].Closing, -SumType(o26, a => a.Movement, 4, 5)));
        Assert.Empty(TrialBalanceDiff(await Tb("2026-01-01", "2026-12-31"), o26));
        var bs26 = Ok(await Get(StatementKind.BalanceSheet, new ReportPeriodRequest(Year.Id, null, null, null, ComparisonMode.None)));
        Assert.Equal((16645m, 4000m, 12645m, 2645m), (BalanceSheetOf(o26).Assets, BalanceSheetOf(o26).Liabilities, BalanceSheetOf(o26).Equity, BalanceSheetOf(o26).Unclosed));
        Assert.Empty(BalanceSheetDiff(bs26, BalanceSheetOf(o26), null, o26));
        var pl26 = Ok(await Get(StatementKind.ProfitAndLoss, new ReportPeriodRequest(Year.Id, null, null, null, ComparisonMode.None)));
        Assert.Empty(ProfitAndLossDiff(pl26, o26, null));

        // 2. March 2026 against the previous period (February): opening balances, a reversed entry and a closed January are inside the cumulative figures.
        var mar = new ReportPeriodRequest(null, Year.Periods[2].Id, null, null, ComparisonMode.PreviousPeriod);
        var bsMar = Ok(await Get(StatementKind.BalanceSheet, mar));
        Assert.Equal((D("2026-03-01"), D("2026-03-31"), D("2026-02-01"), D("2026-02-28")), (bsMar.Period.Current.From, bsMar.Period.Current.To, bsMar.Period.Comparative!.From, bsMar.Period.Comparative.To));
        var oMar = await Oracle("2026-03-01", "2026-03-31");
        var oFeb = await Oracle("2026-02-01", "2026-02-28");
        Assert.Empty(TrialBalanceDiff(await Tb("2026-03-01", "2026-03-31"), oMar));
        Assert.Empty(TrialBalanceDiff(await Tb("2026-02-01", "2026-02-28"), oFeb));
        Assert.Empty(BalanceSheetDiff(bsMar, BalanceSheetOf(oMar), BalanceSheetOf(oFeb), oMar, oFeb));
        var plMar = Ok(await Get(StatementKind.ProfitAndLoss, mar));
        Assert.Empty(ProfitAndLossDiff(plMar, oMar, oFeb));
        Assert.Equal(450m, -SumType(oMar, a => a.Movement, 4, 5));                                                           // March: sale and reversal net 0; foreign sale +710; rent 200, bank charge 10, 50 => 450

        // 3. 2027 against the previous YEAR (comparative column = 2026-12-31): the balance sheet equation holds in both columns without any year-end entry.
        var y27 = new ReportPeriodRequest(Year27.Id, null, null, null, ComparisonMode.PreviousYear);
        var bs27 = Ok(await Get(StatementKind.BalanceSheet, y27));
        Assert.Equal(D("2026-12-31"), bs27.Period.Comparative!.To);
        var o27 = await Oracle("2027-01-01", "2027-12-31");
        Assert.Empty(TrialBalanceDiff(await Tb("2027-01-01", "2027-12-31"), o27));
        var e27 = BalanceSheetOf(o27);
        Assert.Equal((16455m, 3600m, 12855m), (e27.Assets, e27.Liabilities, e27.Equity));
        Assert.Empty(BalanceSheetDiff(bs27, e27, BalanceSheetOf(o26), o27, o26));
        var pl27 = Ok(await Get(StatementKind.ProfitAndLoss, y27));
        Assert.Empty(ProfitAndLossDiff(pl27, o27, o26));
        Assert.All(new[] { bs26, bsMar, bs27 }, b => Assert.All(b.Statement.Checks, c => Assert.Equal("passed", c.Status)));
    }

    /// <summary>The comparison must be able to FAIL: every perturbation of the oracle input, of a reported figure or of the equation is detected by the same comparison code the main test uses.</summary>
    [PostgresFact]
    public async Task Mutation_proofs_the_independent_comparison_fails_when_the_oracle_input_or_a_reported_figure_is_perturbed()
    {
        await Prepare();
        await Seed();
        var tb = await Tb("2026-01-01", "2026-12-31");
        var bs = Ok(await Get(StatementKind.BalanceSheet, new ReportPeriodRequest(Year27.Id, null, null, null, ComparisonMode.PreviousYear)));
        var pl = Ok(await Get(StatementKind.ProfitAndLoss, new ReportPeriodRequest(Year.Id, null, null, null, ComparisonMode.None)));
        var good = await Oracle("2026-01-01", "2026-12-31");
        Assert.Empty(TrialBalanceDiff(tb, good));                                                                          // the unperturbed baseline passes ...
        Assert.Empty(ProfitAndLossDiff(pl, good, null));

        // ... and each perturbed ORACLE input is detected: a draft counted (status 1), the reversed original ignored, the date boundary moved a day, the sign flipped
        Assert.NotEmpty(TrialBalanceDiff(tb, await Oracle("2026-01-01", "2026-12-31", [1, 4, 5])));
        Assert.NotEmpty(TrialBalanceDiff(tb, await Oracle("2026-01-01", "2026-12-31", [4])));
        Assert.NotEmpty(TrialBalanceDiff(tb, await Oracle("2026-01-01", "2026-03-19")));
        Assert.NotEmpty(TrialBalanceDiff(tb, await Oracle("2026-01-01", "2026-12-31", flipSign: true)));
        Assert.NotEmpty(ProfitAndLossDiff(pl, await Oracle("2026-01-01", "2026-12-31", [1, 4, 5]), null));
        Assert.NotEmpty(ProfitAndLossDiff(pl, await Oracle("2026-01-21", "2026-12-31"), null));

        // a perturbed REPORT: one figure of the product's statements moved by 1 (as a defect in the report query would do)
        StatementResult Bump(StatementResult r, string key, bool comparative = false) => r with
        {
            Statement = r.Statement with { Lines = [.. r.Statement.Lines.Select(l => l.Key == key && l.Kind is "total" or "subtotal" ? (comparative ? l with { Comparative = l.Comparative + 1m } : l with { Current = l.Current + 1m }) : l)] }
        };
        var o27 = await Oracle("2027-01-01", "2027-12-31");
        var exp = BalanceSheetOf(o27);
        var comp = BalanceSheetOf(good);                                                                                   // the comparative column of 2027 is the position at 2026-12-31
        Assert.Empty(BalanceSheetDiff(bs, exp, comp, o27, good));
        Assert.NotEmpty(BalanceSheetDiff(Bump(bs, "total_assets"), exp, comp, o27, good));                                       // assets off by 1: figure and equation
        Assert.NotEmpty(BalanceSheetDiff(Bump(bs, "total_equity"), exp, comp, o27, good));
        Assert.NotEmpty(BalanceSheetDiff(Bump(bs, "total_liabilities"), exp, comp, o27, good));
        Assert.NotEmpty(BalanceSheetDiff(Bump(bs, "total_assets", comparative: true), exp, comp, o27, good));                    // the COMPARATIVE equation is checked too
        Assert.NotEmpty(BalanceSheetDiff(bs, exp with { Assets = exp.Assets + 1m }, comp, o27, good));                           // an oracle whose own equation is broken
        Assert.NotEmpty(ProfitAndLossDiff(Bump(pl, "net_result"), good, null));
    }
}
