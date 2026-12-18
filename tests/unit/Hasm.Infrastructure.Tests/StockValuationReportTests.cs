using System.Text;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.Reporting;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 3.8E (LW-M1/P1): the stock valuation export document equals the as-of balances, keeps exact decimals and adds no permission.</summary>
public class StockValuationReportTests
{
    private static StockBalanceRow Row(string item, string wh, string unit, decimal qty, decimal value) =>
        new(Guid.NewGuid(), item, "ن" + item, "N" + item, Guid.NewGuid(), Guid.NewGuid(), wh, null, "WH " + wh, unit, 1, qty, value, qty == 0 ? 0 : decimal.Round(value / qty, 6, MidpointRounding.ToEven));

    private static async Task<List<ReportRow>> Collect(ReportDocument d)
    {
        var all = new List<ReportRow>();
        await foreach (var r in d.Rows(CancellationToken.None)) all.Add(r);
        return all;
    }

    [Fact]
    public async Task The_document_has_one_row_per_balance_and_a_value_only_grand_total_equal_to_the_page_total()
    {
        var rows = new[] { Row("I1", "W1", "PCS", 10, 100), Row("I2", "W1", "KG", 2.5m, 30.5m) };
        var doc = StockValuationDocument.From(new StockBalancePage(rows, 2, 130.5m, "2026-03-31"), new DateOnly(2026, 3, 31));
        var all = await Collect(doc);
        Assert.Equal(3, doc.RowCount);
        Assert.Equal(doc.RowCount, all.Count);
        Assert.Equal([ReportRowKind.Detail, ReportRowKind.Detail, ReportRowKind.Total], all.Select(r => r.Kind));
        Assert.All(all, r => Assert.Equal(doc.Columns.Count, r.Cells.Count));
        int Col(string k) => doc.Columns.ToList().FindIndex(c => c.Key == k);
        Assert.Equal(130.5m, all[2].Cells[Col("value")]);
        Assert.Equal(all.Where(r => r.Kind == ReportRowKind.Detail).Sum(r => (decimal)r.Cells[Col("value")]!), (decimal)all[2].Cells[Col("value")]!);
        Assert.Null(all[2].Cells[Col("quantity")]);      // mixed base units: no summed quantity
        Assert.Equal(10m, all[0].Cells[Col("quantity")]);
        Assert.Equal(10m, all[0].Cells[Col("averageUnitCost")]);
        Assert.Contains("asOf=2026-03-31", doc.FiltersSummary);
    }

    [Fact]
    public async Task An_empty_result_still_yields_the_total_row_and_a_consistent_count()
    {
        var doc = StockValuationDocument.From(new StockBalancePage([], 0, 0, null), null);
        var all = await Collect(doc);
        Assert.Equal(1, doc.RowCount);
        Assert.Single(all);
        Assert.Equal(ReportRowKind.Total, all[0].Kind);
        Assert.Contains("asOf=current", doc.FiltersSummary);
    }

    [Fact]
    public async Task The_streaming_overload_reads_rows_lazily_and_disposes_its_resource()
    {
        var disposed = false; var enumerated = false;
        async IAsyncEnumerable<StockBalanceRow> Src([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
        {
            enumerated = true; yield return Row("I1", "W1", "PCS", 1, 1); await Task.CompletedTask;
        }
        var doc = StockValuationDocument.From(1, 1, Src, null, () => { disposed = true; return ValueTask.CompletedTask; });
        Assert.False(enumerated);                         // nothing read before rendering
        Assert.Equal(2, doc.RowCount);
        await Collect(doc);
        Assert.True(enumerated);
        await doc.DisposeAsync();
        Assert.True(disposed);
    }

    [Fact]
    public async Task Quantities_and_costs_with_more_than_four_decimals_are_exact_in_csv()
    {
        var doc = StockValuationDocument.From(new StockBalancePage([Row("I1", "W1", "KG", 0.1234567891m, 12.345678m)], 1, 12.345678m, null), null);
        using var ms = new MemoryStream();
        await new CsvReportRenderer().RenderAsync(doc, Enumerable.Range(0, doc.Columns.Count).ToList(), ms, CancellationToken.None, "en");
        var csv = Encoding.UTF8.GetString(ms.ToArray());
        Assert.Contains("0.1234567891", csv);
        Assert.Contains("12.345678", csv);
        Assert.DoesNotContain("0.1235", csv);
    }

    [Fact]
    public void The_report_uses_the_existing_export_permission_which_stays_outside_every_preset()
    {
        Assert.DoesNotContain(LegacyPresets.Definitions, d => d.Value.Permissions.Contains(PermissionCatalog.Codes.StockBalanceExport));
        Assert.Equal("stock-valuation", StockValuationDocument.ReportId);
        Assert.Equal(StockValuationDocument.Columns.Count, StockValuationDocument.Columns.Select(c => c.Key).Distinct().Count());
    }
}
