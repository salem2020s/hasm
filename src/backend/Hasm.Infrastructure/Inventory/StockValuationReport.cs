using System.Globalization;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Reporting;

namespace Hasm.Infrastructure.Inventory;

/// <summary>
/// Phase 3.8E (LW-M1/P1): the stock valuation report as of a date, as an export document. It is the official book value of 3.8A
/// (<see cref="StockBalanceService.BalancesAsync"/>: quantity and value from the append-only costing entries by EFFECTIVE date, average cost derived for display only) in the shared export shape.
/// It adds NO accounting rule: there is no selling price, moving average or last purchase price column (blocked, see docs/PHASE-3.8E-READINESS-2026-12-12.md), and no posting.
/// </summary>
public static class StockValuationDocument
{
    public const string ReportId = "stock-valuation";
    private static readonly LocalizedText Total = new("الإجمالي", "TOTAL");

    public static readonly IReadOnlyList<ReportColumn> Columns =
    [
        new("itemCode", "رمز المادة", "Item code", ReportColumnType.Code, 14),
        new("itemNameAr", "اسم المادة بالعربية", "Item name (ar)", ReportColumnType.Text, 26), new("itemNameEn", "اسم المادة بالإنجليزية", "Item name (en)", ReportColumnType.Text, 26),
        new("warehouseCode", "رمز المستودع", "Warehouse code", ReportColumnType.Code, 12),
        new("warehouseNameAr", "اسم المستودع بالعربية", "Warehouse name (ar)", ReportColumnType.Text, 22, false), new("warehouseNameEn", "اسم المستودع بالإنجليزية", "Warehouse name (en)", ReportColumnType.Text, 22, false),
        new("unit", "الوحدة", "Unit", ReportColumnType.Code, 8),
        new("quantity", "الكمية", "Quantity", ReportColumnType.Exact), new("averageUnitCost", "متوسط التكلفة", "Average unit cost", ReportColumnType.Exact), new("value", "القيمة", "Value", ReportColumnType.Exact),
    ];

    /// <summary>One detail row per item and warehouse plus the grand total.</summary>
    public static long RowCountOf(long total) => total + 1;

    public static ReportDocument From(StockBalancePage page, DateOnly? asOf) =>
        Build(asOf, page.Total, page.TotalValue, _ => ToAsync(page.Items), null);

    /// <summary>Streams the rows from <paramref name="source"/>; <paramref name="total"/> and <paramref name="totalValue"/> were read first so a limit can refuse the export before any row is read.</summary>
    public static ReportDocument From(long total, decimal totalValue, Func<CancellationToken, IAsyncEnumerable<StockBalanceRow>> source, DateOnly? asOf, Func<ValueTask>? onDispose = null) =>
        Build(asOf, total, totalValue, source, onDispose);

    private static ReportDocument Build(DateOnly? asOf, long total, decimal totalValue, Func<CancellationToken, IAsyncEnumerable<StockBalanceRow>> source, Func<ValueTask>? onDispose)
    {
        async IAsyncEnumerable<ReportRow> Rows([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
        {
            await foreach (var r in source(ct).WithCancellation(ct))
                yield return new ReportRow(ReportRowKind.Detail, 0, [r.ItemCode, r.ItemNameAr, r.ItemNameEn, r.WarehouseCode, r.WarehouseNameAr, r.WarehouseNameEn, r.BaseUnitCode, r.Quantity, r.AverageUnitCost, r.Value]);
            // quantities of different base units are never summed: the total carries the value only
            yield return new ReportRow(ReportRowKind.Total, 0, [null, Total, null, null, null, null, null, null, null, totalValue]);
        }
        var asOfText = asOf is { } d ? d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "current";
        return new ReportDocument
        {
            ReportId = ReportId, TitleAr = "تقييم المخزون", TitleEn = "Stock valuation",
            Header = [new("بتاريخ", "As of", asOfText)],
            Columns = Columns, RowCount = RowCountOf(total), Rows = Rows, FiltersSummary = $"asOf={asOfText}", OnDispose = onDispose,
        };
    }

    private static async IAsyncEnumerable<StockBalanceRow> ToAsync(IReadOnlyList<StockBalanceRow> rows)
    {
        foreach (var r in rows) yield return r;
        await Task.CompletedTask;
    }
}

/// <summary>
/// Authorized entry point of the stock valuation export. The export is restricted INSIDE the query to the warehouses where the caller holds BOTH <c>company.stockbalance.view</c> and
/// <c>company.stockbalance.export</c> (the existing, preset-free export permission); none: forbidden. Rows are read in pages of the deterministic report order (item code, warehouse code) so none is held in memory;
/// the count, the total value and all pages are read from ONE repeatable-read snapshot (D-339, like the movement export), so the Total row equals the sum of the detail rows whatever is posted during the export; the document owns the snapshot and releases it when disposed.
/// </summary>
public sealed class StockValuationReportService(AccessService access, StockDocumentService documents, StockBalanceService balances, int pageSize = StockValuationReportService.PageSize)
{
    internal const int PageSize = 200;
    private static ConfigResult<T> Denied<T>() => ConfigResult<T>.Fail(ConfigStatus.Forbidden, "forbidden");

    public async Task<ConfigResult<ReportDocument>> ExportAsync(Guid user, Guid company, StockBalanceFilter filter, CancellationToken ct = default)
    {
        var eff = await access.GetEffectivePermissionsAsync(user, company, ct);
        var all = await documents.ListWarehousesAsync(company, ct);
        var allowed = all.Where(w => eff.Has(PermissionCatalog.Codes.StockBalanceView, ScopeTarget.Warehouse(w.Id)) && eff.Has(PermissionCatalog.Codes.StockBalanceExport, ScopeTarget.Warehouse(w.Id))).Select(w => w.Id).ToList();
        if (allowed.Count == 0) return Denied<ReportDocument>();
        var f = filter with { VisibleWarehouses = allowed, Offset = 0, Limit = 1 };
        // ONE repeatable-read snapshot for the count, the total value and every page of rows (D-339): the Total row always equals the sum of the detail rows and no row is skipped or duplicated, whatever is posted meanwhile
        var snap = await balances.OpenBalancesAsync(company, ct);
        try
        {
            var head = await snap.PageAsync(f, ct);
            async IAsyncEnumerable<StockBalanceRow> Stream([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken token)
            {
                for (var offset = 0; offset < head.Total; offset += pageSize)
                {
                    var page = await snap.PageAsync(f with { Offset = offset, Limit = pageSize }, token);
                    if (page.Items.Count == 0) yield break;
                    foreach (var r in page.Items) yield return r;
                }
            }
            return ConfigResult<ReportDocument>.Ok(StockValuationDocument.From(head.Total, head.TotalValue, Stream, filter.AsOf, snap.DisposeAsync));
        }
        catch { await snap.DisposeAsync(); throw; }
    }
}
