using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.Reporting;

namespace Hasm.Database.IntegrationTests;

/// <summary>LW-M1 review M-1 (Phase 3.8E, D-339): the valuation export reads count, total value and rows from ONE repeatable-read snapshot. WRITTEN, NOT RUN on the Cloud VM (registered for the isolated cluster).</summary>
public class StockValuationSnapshotTests : StockExportTestBase
{
    private static StockBalanceFilter F() => new(null, null, null, null, null, false, [], 0, 50);

    [PostgresFact]
    public async Task A_posting_after_the_export_is_opened_changes_neither_the_rows_nor_the_total_nor_the_count()
    {
        await PrepareBalances();
        Ok(await Post(await Approved(Receipt(W1, "2026-03-10", L(Fifo, Pcs, 10))), Amounts(100m)));
        var full = await Holder(View, Export, ScopeKind.Company, null);
        await using var doc = Ok(await new StockValuationReportService(Rbac, Docs, Balances).ExportAsync(full.Id, Company.Id, F()));
        Assert.Equal(2L, doc.RowCount);
        // a posting committed AFTER the snapshot was taken (a second balance row and a changed first row)
        Ok(await Post(await Approved(Receipt(W2, "2026-03-11", L(Fifo, Pcs, 4))), Amounts(40m)));
        Ok(await Post(await Approved(Receipt(W1, "2026-03-11", L(Fifo, Pcs, 1))), Amounts(10m)));
        var rows = new List<ReportRow>();
        await foreach (var r in doc.Rows(CancellationToken.None)) rows.Add(r);
        var value = doc.Columns.ToList().FindIndex(c => c.Key == "value");
        var details = rows.Where(r => r.Kind == ReportRowKind.Detail).ToList();
        Assert.Equal(doc.RowCount, rows.Count);
        Assert.Equal(100m, rows.Last().Cells[value]);
        Assert.Equal(rows.Last().Cells[value], details.Sum(r => (decimal)r.Cells[value]!));
    }

    /// <summary>L-B: the multi-page OFFSET path inside the snapshot (page size 1 over 3 balance rows) neither skips nor duplicates a row although postings commit between pages.</summary>
    [PostgresFact]
    public async Task Paging_inside_the_snapshot_neither_skips_nor_duplicates_rows_while_postings_commit_between_pages()
    {
        await PrepareBalances();
        Ok(await Post(await Approved(Receipt(W1, "2026-03-10", L(Fifo, Pcs, 10), L(Avg, Pcs, 4))), Amounts(100m, 40m)));
        var full = await Holder(View, Export, ScopeKind.Company, null);
        await using var doc = Ok(await new StockValuationReportService(Rbac, Docs, Balances, pageSize: 1).ExportAsync(full.Id, Company.Id, F()));
        Assert.Equal(3L, doc.RowCount);                                                                    // two detail rows and the total
        var rows = new List<ReportRow>();
        var first = true;
        await foreach (var r in doc.Rows(CancellationToken.None))
        {
            rows.Add(r);
            if (first) { first = false; Ok(await Post(await Approved(Receipt(W2, "2026-03-11", L(Fifo, Pcs, 4))), Amounts(40m))); }   // a new balance row between pages
        }
        var details = rows.Where(r => r.Kind == ReportRowKind.Detail).ToList();
        Assert.Equal(doc.RowCount, rows.Count);
        Assert.Equal(2, details.Count);
        Assert.Equal(details.Count, details.Select(r => string.Join('|', r.Cells.Take(3))).Distinct().Count());
        var value = doc.Columns.ToList().FindIndex(c => c.Key == "value");
        Assert.Equal(140m, rows.Last().Cells[value]);
    }
}
