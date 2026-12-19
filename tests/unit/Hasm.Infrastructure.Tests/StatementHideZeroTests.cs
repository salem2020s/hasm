using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Reporting;

namespace Hasm.Infrastructure.Tests;

/// <summary>QA-033 (owner decision 2026-12-19): "hide zero rows" for statements. OFF lists every classified account, ON drops zero rows and empty groups only, OFF again restores everything; offsetting movements keep their row; totals never hide; the
/// statement is only presented differently (the same figures), and an export built from the statement equals the API lines for the same option.</summary>
public class StatementHideZeroTests
{
    private static StatementAccount Acc(string code, AccountType type, string en) => new(Guid.NewGuid(), code, null, en, null, type, ConfigurationValidation.DefaultNature(type), false, null);

    private static readonly StatementAccount Product = Acc("4101", AccountType.Revenue, "Product sales");
    private static readonly StatementAccount Service = Acc("4102", AccountType.Revenue, "Service revenue");
    private static readonly StatementAccount Rent = Acc("5101", AccountType.Expense, "Rent");
    private static readonly StatementAccount Power = Acc("5102", AccountType.Expense, "Electricity");
    private static readonly StatementAccount Offsetting = Acc("5103", AccountType.Expense, "Offsetting expense");
    private static readonly StatementAccount Unmapped = Acc("5199", AccountType.Expense, "Unmapped zero");
    private static readonly List<StatementAccount> Accounts = [Product, Service, Rent, Power, Offsetting, Unmapped];

    private static IReadOnlyDictionary<Guid, StatementSection?> Sections => new Dictionary<Guid, StatementSection?>
    {
        [Product.Id] = StatementSection.OperatingRevenue, [Service.Id] = StatementSection.OperatingRevenue, [Rent.Id] = StatementSection.OperatingExpenses, [Power.Id] = StatementSection.OperatingExpenses,
        [Offsetting.Id] = StatementSection.OperatingExpenses, [Unmapped.Id] = null,
    };

    // signed balances (debit minus credit): product sales 15,000 credit
    private static IReadOnlyDictionary<Guid, decimal> Figures(bool withOffsetting) => new Dictionary<Guid, decimal> { [Product.Id] = -15000m, [Offsetting.Id] = 0m };
    private static IReadOnlySet<Guid> Activity(bool withOffsetting) => withOffsetting ? new HashSet<Guid> { Product.Id, Offsetting.Id } : new HashSet<Guid> { Product.Id };

    private static FinancialStatement Pl(StatementZeroOptions? zero, bool offsetting = false)
    {
        var s = StatementBuilder.ProfitAndLoss(Accounts, Sections, Figures(offsetting), null, false, zero);
        return zero?.Activity is not null ? StatementZeroFilter.HideZeroRows(s) : s;
    }

    private static string[] Keys(FinancialStatement s) => [.. s.Lines.Select(l => l.Kind == "account" ? "acc:" + l.Code : l.Key)];

    [Fact]
    public void Without_the_option_the_statement_is_exactly_what_it_was_before()
    {
        var s = Pl(null);
        Assert.DoesNotContain("acc:4102", Keys(s));
        Assert.Contains("operating_expenses", Keys(s));          // empty sections were always emitted
        Assert.Equal(StatementBuilder.ProfitAndLoss(Accounts, Sections, Figures(false), null, false).Lines, s.Lines);
    }

    [Fact]
    public void Option_off_lists_every_classified_account_zeros_included_with_all_headers_and_subtotals_and_no_unclassified_noise()
    {
        var s = Pl(new StatementZeroOptions(true, null));
        var k = Keys(s);
        Assert.Contains("acc:4101", k); Assert.Contains("acc:4102", k); Assert.Contains("acc:5101", k); Assert.Contains("acc:5102", k);
        Assert.Contains("operating_expenses", k); Assert.Contains("total_operating_expenses", k);
        Assert.DoesNotContain("acc:5199", k);                      // an unclassified zero account is not listed and does not make the statement incomplete
        Assert.True(s.Complete);
        Assert.Equal(15000m, s.Lines.Single(l => l.Key == "net_result").Current);
    }

    [Fact]
    public void Option_on_hides_zero_rows_and_the_empty_expense_group_but_keeps_revenue_and_the_grand_totals()
    {
        var s = Pl(new StatementZeroOptions(false, Activity(false)));
        Assert.Equal(["operating_revenue", "acc:4101", "total_operating_revenue", "net_revenue", "operating_profit", "net_result"],
            Keys(s).Where(x => x is not ("revenue_reductions" or "total_revenue_reductions" or "cost_of_sales" or "total_cost_of_sales" or "direct_service_costs" or "total_direct_service_costs" or "other_income" or "total_other_income" or "finance_and_other_expenses" or "total_finance_and_other_expenses")).ToArray());
        Assert.Equal(15000m, s.Lines.Single(l => l.Key == "net_result").Current);
        Assert.Equal(15000m, s.Lines.Single(l => l.Key == "total_operating_revenue").Current);
    }

    [Fact]
    public void Switching_the_option_off_again_restores_every_row_and_no_figure_changed_in_between()
    {
        var off1 = Pl(new StatementZeroOptions(true, null)); var on = Pl(new StatementZeroOptions(false, Activity(false))); var off2 = Pl(new StatementZeroOptions(true, null));
        Assert.Equal(off1.Lines, off2.Lines);
        Assert.True(on.Lines.Count < off1.Lines.Count);
        Assert.Equal(off1.Lines.Single(l => l.Key == "net_result").Current, on.Lines.Single(l => l.Key == "net_result").Current);
        Assert.Equal(off1.Lines.Single(l => l.Key == "net_revenue").Current, on.Lines.Single(l => l.Key == "net_revenue").Current);
    }

    [Fact]
    public void A_row_with_offsetting_movements_and_a_zero_net_stays_visible_and_keeps_its_group_header_when_the_option_is_on()
    {
        var s = Pl(new StatementZeroOptions(false, Activity(true)), true);
        var k = Keys(s);
        Assert.Contains("acc:5103", k);
        Assert.Contains("operating_expenses", k); Assert.Contains("total_operating_expenses", k);   // nested nonzero content (movements) keeps the parent header
        Assert.DoesNotContain("acc:5101", k); Assert.DoesNotContain("acc:5102", k);                // plain zero rows still go
        Assert.Equal(0m, s.Lines.Single(l => l.Key == "acc" || l.Code == "5103").Current);
    }

    [Fact]
    public void An_all_zero_group_loses_its_header_and_zero_subtotal_but_a_group_with_a_nonzero_subtotal_never_does()
    {
        var lines = new List<StatementLine>
        {
            new("header", "g", null, null, null, null, 0, 0, null), new("subtotal", "total_g", null, null, null, null, 0, 0, null),
            new("header", "h", null, null, null, null, 0, 0, null), new("subtotal", "total_h", null, null, null, null, 0, 7m, null),
            new("total", "grand", null, null, null, null, 0, 0, null),
        };
        var s = new FinancialStatement(StatementKind.ProfitAndLoss, true, null, true, [], lines, []);
        Assert.Equal(["h", "total_h", "grand"], StatementZeroFilter.HideZeroRows(s).Lines.Select(l => l.Key).ToArray());
    }

    [Fact]
    public async Task The_export_document_has_exactly_the_api_lines_for_the_same_option()
    {
        var d = new DateOnly(2026, 1, 1);
        var period = new ResolvedPeriod(new ResolvedRange(d, new DateOnly(2026, 12, 31), null, null, "2026"), null, null);
        foreach (var zero in new StatementZeroOptions?[] { null, new(true, null), new(false, Activity(false)) })
        {
            var s = Pl(zero);
            var doc = StatementDocuments.From(new StatementResult(s, period, null, "JOD", false, false), null, null);
            var rows = new List<ReportRow>();
            await foreach (var r in doc.Rows(CancellationToken.None)) rows.Add(r);
            Assert.Equal(s.Lines.Count, doc.RowCount);
            Assert.Equal(s.Lines.Count, rows.Count);
            // the account rows of the export are the account lines of the screen, in order (cell 0 is the account code)
            Assert.Equal(s.Lines.Where(l => l.Kind == "account").Select(l => l.Code), rows.Where(r => r.Kind == ReportRowKind.Detail).Select(r => (string?)r.Cells[0]));
        }
    }
}
