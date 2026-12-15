using System.Text;
using Hasm.Infrastructure.Receivables;
using Hasm.Infrastructure.Receivables.Reports;
using Hasm.Infrastructure.Reporting;

namespace Hasm.Infrastructure.Tests;

/// <summary>LW-M17 M-B: the open-items export document reproduces the listed rows exactly, never adds currencies, skips settled items, is deterministic and fails closed on an inconsistent row.</summary>
public class OpenItemsReportDocumentsTests
{
    private static readonly DateOnly Day = new(2026, 6, 30);
    private static readonly Guid P1 = Guid.Parse("00000000-0000-0000-0000-000000000001"), P2 = Guid.Parse("00000000-0000-0000-0000-000000000002"), Branch = Guid.NewGuid();

    private static async Task<List<ReportRow>> Collect(ReportDocument d)
    {
        var all = new List<ReportRow>();
        await foreach (var r in d.Rows(CancellationToken.None)) all.Add(r);
        return all;
    }

    private static OpenItem Item(Guid party, string cur, DateOnly? due, decimal amount, decimal allocated = 0m, string? number = "INV-1") =>
        new(Guid.NewGuid(), "sales_invoice", number, party, Branch, cur, new DateOnly(2026, 1, 1), due, amount, allocated);

    [Fact]
    public async Task Rows_are_ordered_deterministically_with_one_total_per_currency_and_no_cross_currency_sum()
    {
        var items = new[] { Item(P2, "USD", Day, 60m, 10m, "B"), Item(P1, "SAR", null, 3m, 0m, "C"), Item(P1, "SAR", Day.AddDays(5), 100m, 0m, "A"), Item(P1, "SAR", Day.AddDays(-5), 40.5m, 0m, "Z") };
        var doc = OpenItemsReportDocuments.Build(ReceivablesReadService.Receivable, Day, items);
        var rows = await Collect(doc);
        Assert.Equal(OpenItemsReportDocuments.ReceivablesOpenItemsId, doc.ReportId);
        Assert.Equal(doc.RowCount, rows.Count);
        Assert.All(rows, r => Assert.Equal(doc.Columns.Count, r.Cells.Count));
        Assert.Equal([ReportRowKind.Detail, ReportRowKind.Detail, ReportRowKind.Detail, ReportRowKind.Detail, ReportRowKind.Total, ReportRowKind.Total], rows.Select(r => r.Kind));
        Assert.Equal(["Z", "A", "C", "B"], rows.Take(4).Select(r => (string)r.Cells[1]!));      // due date ascending, none last, per party
        Assert.Equal("SAR", rows[4].Cells[5]);
        Assert.Equal(143.5m, rows[4].Cells[8]);
        Assert.Equal("USD", rows[5].Cells[5]);
        Assert.Equal(50m, rows[5].Cells[8]);
    }

    [Fact]
    public async Task Settled_items_are_not_listed_and_an_empty_list_is_an_empty_document()
    {
        var doc = OpenItemsReportDocuments.Build(ReceivablesReadService.Payable, Day, [Item(P1, "SAR", Day, 10m, 10m)]);
        Assert.Equal(OpenItemsReportDocuments.PayablesOpenItemsId, doc.ReportId);
        Assert.Equal(0, doc.RowCount);
        Assert.Empty(await Collect(doc));
    }

    [Fact]
    public void An_inconsistent_item_fails_closed_with_the_rule_code_and_an_unknown_kind_is_refused()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => OpenItemsReportDocuments.Build(ReceivablesReadService.Receivable, Day, [Item(P1, "SAR", Day, 10m, 11m)]));
        Assert.Equal(OpenItemRules.AllocationExceedsAmount, ex.Message);
        Assert.Throws<ArgumentException>(() => OpenItemsReportDocuments.Build("other", Day, []));
    }

    [Fact]
    public async Task Csv_neutralises_formula_text_and_has_arabic_titles_in_arabic()
    {
        var doc = OpenItemsReportDocuments.Build(ReceivablesReadService.Receivable, Day, [Item(P1, "SAR", Day, 10m, 0m, "=HYPERLINK(\"x\")")]);
        await using var en = new MemoryStream();
        await new CsvReportRenderer().RenderAsync(doc, [.. Enumerable.Range(0, doc.Columns.Count)], en, CancellationToken.None, "en");
        var textEn = Encoding.UTF8.GetString(en.ToArray());
        Assert.DoesNotContain(",=HYPERLINK", textEn);
        Assert.Contains("Document number", textEn);
        await using var ar = new MemoryStream();
        await new CsvReportRenderer().RenderAsync(doc, [.. Enumerable.Range(0, doc.Columns.Count)], ar, CancellationToken.None, "ar");
        Assert.Contains("رقم المستند", Encoding.UTF8.GetString(ar.ToArray()));
    }

    [Fact]
    public void As_of_is_accepted_only_for_today_and_the_header_says_current_at()
    {
        Assert.True(OpenItemsExportService.AsOfSupported(Day, Day));
        Assert.False(OpenItemsExportService.AsOfSupported(Day.AddDays(-1), Day));
        Assert.False(OpenItemsExportService.AsOfSupported(Day.AddDays(1), Day));
        var doc = OpenItemsReportDocuments.Build(ReceivablesReadService.Receivable, Day, []);
        Assert.Equal("Current at", doc.Header[0].LabelEn);
    }

    [Fact]
    public void Every_column_has_arabic_and_english_titles_and_unique_keys()
    {
        Assert.All(OpenItemsReportDocuments.Columns, c => { Assert.False(string.IsNullOrWhiteSpace(c.TitleAr)); Assert.False(string.IsNullOrWhiteSpace(c.TitleEn)); });
        Assert.Equal(OpenItemsReportDocuments.Columns.Count, OpenItemsReportDocuments.Columns.Select(c => c.Key).Distinct().Count());
    }
}
