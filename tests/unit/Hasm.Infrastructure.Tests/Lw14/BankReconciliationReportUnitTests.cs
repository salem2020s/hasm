using Hasm.Infrastructure.BankReconciliation;
using Hasm.Infrastructure.BankReconciliation.Reports;
using Hasm.Infrastructure.Reporting;
using StatementLine = Hasm.Infrastructure.BankReconciliation.StatementLine;

namespace Hasm.Infrastructure.Tests.Lw14;

public class BankReconciliationReportUnitTests
{
    private static readonly Guid Account = Guid.NewGuid();

    private static async Task<List<ReportRow>> Rows(ReportDocument d) { var l = new List<ReportRow>(); await foreach (var r in d.Rows(default)) l.Add(r); return l; }

    private static BankReconciliationReportView View(IReadOnlyList<StatementLine> s, IReadOnlyList<LedgerCandidate> l, IReadOnlyList<BankMatchFlagView>? flags = null) =>
        new(Account, null, null, false, ReconciliationDifference.Compute(s, l).OrderBy(d => d.Currency, StringComparer.Ordinal).ToList(), s, l, flags ?? []);

    [Fact]
    public async Task One_section_per_currency_with_engine_figures_and_no_cross_currency_total()
    {
        var s = new List<StatementLine> { new(Guid.NewGuid(), new DateOnly(2026, 3, 1), 40m, "JOD", "A"), new(Guid.NewGuid(), new DateOnly(2026, 3, 2), 5.5m, "USD", "B") };
        var l = new List<LedgerCandidate> { new(Guid.NewGuid(), new DateOnly(2026, 3, 1), 7m, "JOD", null) };
        var doc = BankReconciliationReportDocuments.Create(View(s, l));
        var rows = await Rows(doc);
        Assert.Equal(rows.Count, doc.RowCount);
        Assert.All(rows, r => Assert.Equal(BankReconciliationReportDocuments.Columns.Count, r.Cells.Count));
        var headers = rows.Where(r => r.Kind == ReportRowKind.GroupHeader).Select(r => (string)r.Cells[1]!).ToList();
        Assert.Equal(["JOD", "USD"], headers);
        var totals = rows.Where(r => r.Kind == ReportRowKind.Total).ToList();
        Assert.Equal(2, totals.Count);                                   // one difference row per currency, none across currencies
        Assert.Equal(33m, totals[0].Cells[5]);                           // JOD: statement 40 minus ledger 7
        Assert.Equal(5.5m, totals[1].Cells[5]);                          // USD: 5.5 minus 0
        Assert.Contains(doc.Notices, n => n.Code == "matches_not_listed");                       // no session named: matches not read
        Assert.DoesNotContain(doc.Notices, n => n.Code == "matches_not_in_export");
        var withMatches = BankReconciliationReportDocuments.Create(View(s, l) with { Matches = [] });
        Assert.DoesNotContain(withMatches.Notices, n => n.Code == "matches_not_listed");         // FIN-12 review M-1: never claim "not listed" when the JSON lists them
        Assert.Contains(withMatches.Notices, n => n.Code == "matches_not_in_export");
    }

    [Fact]
    public async Task Sections_come_in_order_header_statement_lines_ledger_lines_nets_difference_then_open_flags()
    {
        var s = new List<StatementLine> { new(Guid.NewGuid(), new DateOnly(2026, 3, 1), 10m, "JOD", null) };
        var l = new List<LedgerCandidate> { new(Guid.NewGuid(), new DateOnly(2026, 3, 1), 10m, "JOD", null) };
        var flag = new BankMatchFlagView(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), true, Guid.NewGuid(), DateTimeOffset.UtcNow, null, null, null);
        var rows = await Rows(BankReconciliationReportDocuments.Create(View(s, l, [flag])));
        Assert.Equal([ReportRowKind.GroupHeader, ReportRowKind.Detail, ReportRowKind.Detail, ReportRowKind.Subtotal, ReportRowKind.Subtotal, ReportRowKind.Total, ReportRowKind.Detail], rows.Select(r => r.Kind));
        Assert.Equal(flag.Id.ToString(), rows[^1].Cells[3]);
        Assert.Null(rows[^1].Cells[1]);                                   // a flag belongs to no currency
    }

    [Fact]
    public async Task An_account_with_nothing_unmatched_has_no_sections_and_the_definition_uses_the_view_permission()
    {
        var doc = BankReconciliationReportDocuments.Create(View([], []));
        Assert.Empty(await Rows(doc));
        Assert.Equal("company.reconciliation.view", BankReconciliationReportDefinitions.Statement.ViewPermission);
        Assert.Equal(BankReconciliationReportDefinitions.Statement.ViewPermission, BankReconciliationReportDefinitions.Statement.ExportPermission);
        Assert.DoesNotContain(BankReconciliationReportDefinitions.Statement, ReportDefinitions.All);
    }
}
