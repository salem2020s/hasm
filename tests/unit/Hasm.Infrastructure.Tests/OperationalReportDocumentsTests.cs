using System.Text;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Reporting;
using Hasm.Infrastructure.Taxes;

namespace Hasm.Infrastructure.Tests;

/// <summary>LW-M1/P2 (Phase 3.23): neutral export documents of the branch, cost-centre and tax reports reproduce the engine views exactly.</summary>
public class OperationalReportDocumentsTests
{
    private static readonly DateOnly From = new(2026, 1, 1), To = new(2026, 3, 31);

    private static async Task<List<ReportRow>> Collect(ReportDocument d)
    {
        var all = new List<ReportRow>();
        await foreach (var r in d.Rows(CancellationToken.None)) all.Add(r);
        return all;
    }

    private static DimensionSummaryView View(string dim, params DimensionSummaryRow[] rows) =>
        new(dim, From, To, "SAR", rows, rows.Sum(r => r.OpeningBalance), rows.Sum(r => r.PeriodDebit), rows.Sum(r => r.PeriodCredit), rows.Sum(r => r.ClosingBalance));

    private static DimensionSummaryRow R(string code, decimal o, decimal d, decimal c) => new(Guid.NewGuid(), code, "ع" + code, "N" + code, o, d, c, o + d - c);

    [Fact]
    public async Task Branch_summary_document_has_one_row_per_branch_and_a_total_equal_to_the_view_total()
    {
        var v = View("branch", R("B1", 10, 100, 40), R("B2", -5, 20, 50));
        var doc = OperationalReportDocuments.Dimension(v);
        var all = await Collect(doc);
        Assert.Equal(OperationalReportDocuments.BranchSummaryId, doc.ReportId);
        Assert.Equal(3, doc.RowCount);
        Assert.Equal(doc.RowCount, all.Count);
        Assert.All(all, r => Assert.Equal(doc.Columns.Count, r.Cells.Count));
        Assert.Equal([ReportRowKind.Detail, ReportRowKind.Detail, ReportRowKind.Total], all.Select(r => r.Kind));
        int Col(string k) => doc.Columns.ToList().FindIndex(c => c.Key == k);
        foreach (var k in new[] { "opening", "debit", "credit", "closing" })
            Assert.Equal(all.Where(r => r.Kind == ReportRowKind.Detail).Sum(r => (decimal)r.Cells[Col(k)]!), (decimal)all[2].Cells[Col(k)]!);
        Assert.Equal("SAR", doc.BaseCurrency);
    }

    [Fact]
    public async Task Cost_centre_summary_uses_its_own_identity_and_an_empty_view_still_yields_the_total_row()
    {
        var doc = OperationalReportDocuments.Dimension(View("cost_center"), costCenterId: Guid.Empty);
        var all = await Collect(doc);
        Assert.Equal(OperationalReportDocuments.CostCenterSummaryId, doc.ReportId);
        Assert.Single(all);
        Assert.Equal(ReportRowKind.Total, all[0].Kind);
        Assert.Contains("from=2026-01-01", doc.FiltersSummary);
    }

    [Fact]
    public async Task Tax_document_lists_groups_then_one_total_per_type_and_currency_and_never_adds_currencies()
    {
        var t1 = Guid.NewGuid();
        var v = new TaxReportView(From, To,
            [new("sales_invoice", "SAR", t1, "VAT15", TaxTreatment.Standard, 15m, 2, 200m, 30m), new("sales_invoice", "USD", t1, "VAT15", TaxTreatment.Standard, 15m, 1, 100m, 15m)],
            [new("sales_invoice", "SAR", 2, 200m, 30m, 230m), new("sales_invoice", "USD", 1, 100m, 15m, 115m)], 3, []);
        var doc = OperationalReportDocuments.Tax(v);
        var all = await Collect(doc);
        Assert.Equal(4, doc.RowCount);
        Assert.Equal([ReportRowKind.Detail, ReportRowKind.Detail, ReportRowKind.Subtotal, ReportRowKind.Subtotal], all.Select(r => r.Kind));
        Assert.All(all, r => Assert.Equal(doc.Columns.Count, r.Cells.Count));
        Assert.Empty(doc.Notices);
        Assert.Equal(["SAR", "USD", "SAR", "USD"], all.Select(r => (string)r.Cells[1]!));     // no row mixes currencies
        Assert.Equal(30m, all[2].Cells[doc.Columns.ToList().FindIndex(c => c.Key == "amount")]);
    }

    [Fact]
    public void Excluded_snapshots_are_announced_by_count_only_and_never_by_id()
    {
        var bad = Guid.NewGuid();
        var doc = OperationalReportDocuments.Tax(new TaxReportView(From, To, [], [], 0, [bad]));
        var n = Assert.Single(doc.Notices);
        Assert.Equal("tax_snapshot_excluded", n.Code);
        Assert.DoesNotContain(bad.ToString(), n.TextEn + n.TextAr + doc.FiltersSummary);
        Assert.Contains("excluded=1", doc.FiltersSummary);
    }

    [Fact]
    public async Task The_csv_has_a_header_one_line_per_row_and_the_branch_code()
    {
        var doc = OperationalReportDocuments.Dimension(View("branch", R("B1", 0, 12.5m, 0)));
        using var ms = new MemoryStream();
        await new CsvReportRenderer().RenderAsync(doc, Enumerable.Range(0, doc.Columns.Count).ToList(), ms, CancellationToken.None, "en");
        var csv = Encoding.UTF8.GetString(ms.ToArray());
        Assert.Contains("B1", csv);
        Assert.Equal(1 + doc.RowCount, csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length);
    }
}
