using System.Globalization;
using Hasm.Infrastructure.Reporting;

namespace Hasm.Infrastructure.Inventory;

/// <summary>
/// The inventory movement report (RR-1) as a neutral <see cref="ReportDocument"/> for the shared export engine (Phase 3.8E, D-339). It carries exactly what the screen shows: one detail row per item and warehouse (opening, incoming,
/// outgoing, closing as quantity then value), the unit-aware subtotal of each item group after its rows (a quantity of mixed base units is left empty, like the dash on screen; values are always summed) and the grand total.
/// Quantities and values use the precision-preserving numeric column type, so no figure is rounded.
/// </summary>
public static class StockMovementDocument
{
    public const string ReportId = "stock-movement";
    private static readonly LocalizedText Total = new("الإجمالي", "TOTAL"), Subtotal = new("مجموع المجموعة", "Group subtotal");

    public static readonly IReadOnlyList<ReportColumn> Columns =
    [
        new("group", "المجموعة", "Group", ReportColumnType.Code, 12), new("itemCode", "رمز المادة", "Item code", ReportColumnType.Code, 14),
        new("itemNameAr", "اسم المادة بالعربية", "Item name (ar)", ReportColumnType.Text, 26), new("itemNameEn", "اسم المادة بالإنجليزية", "Item name (en)", ReportColumnType.Text, 26),
        new("warehouseCode", "رمز المستودع", "Warehouse code", ReportColumnType.Code, 12),
        new("warehouseNameAr", "اسم المستودع بالعربية", "Warehouse name (ar)", ReportColumnType.Text, 22, false), new("warehouseNameEn", "اسم المستودع بالإنجليزية", "Warehouse name (en)", ReportColumnType.Text, 22, false),
        new("unit", "الوحدة", "Unit", ReportColumnType.Code, 8),
        new("openingQuantity", "كمية افتتاحية", "Opening quantity", ReportColumnType.Exact), new("openingValue", "قيمة افتتاحية", "Opening value", ReportColumnType.Exact),
        new("inQuantity", "كمية واردة", "Incoming quantity", ReportColumnType.Exact), new("inValue", "قيمة واردة", "Incoming value", ReportColumnType.Exact),
        new("outQuantity", "كمية صادرة", "Outgoing quantity", ReportColumnType.Exact), new("outValue", "قيمة صادرة", "Outgoing value", ReportColumnType.Exact),
        new("closingQuantity", "كمية ختامية", "Closing quantity", ReportColumnType.Exact), new("closingValue", "قيمة ختامية", "Closing value", ReportColumnType.Exact),
    ];

    private static string D(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static object?[] Figures(StockMovementAmounts a, bool quantities) =>
        [quantities ? a.OpeningQuantity : null, a.OpeningValue, quantities ? a.InQuantity : null, a.InValue, quantities ? a.OutQuantity : null, a.OutValue, quantities ? a.ClosingQuantity : null, a.ClosingValue];

    /// <summary>The number of rows of the document: one per item and warehouse, one subtotal per group and the grand total.</summary>
    public static long RowCountOf(long total, int groups) => total + groups + 1;
    public static long RowCountOf(StockMovementPage p) => RowCountOf(p.Total, p.Groups.Count);

    /// <summary>From a page that holds every matching row (tests, small previews). Exports use the streaming overload.</summary>
    public static ReportDocument From(StockMovementPage p, StockMovementFilter f) =>
        Build(f, p.Total, p.Groups, p.Totals, p.TotalsUnitCode, _ => ToAsync(p.Rows), null);

    /// <summary>From an open snapshot: the count and subtotals are already known, the rows are streamed when the document is rendered, and the document owns the snapshot (released on dispose).</summary>
    public static ReportDocument From(StockBalanceService.MovementSnapshot snap, StockMovementFilter f) =>
        Build(f, snap.Total, snap.Groups, snap.Totals, snap.TotalsUnitCode, ct => snap.RowsAsync(null, 0, ct), snap.DisposeAsync);

    private static ReportDocument Build(StockMovementFilter f, long total, IReadOnlyList<StockMovementGroup> groupList, StockMovementAmounts totals, string? totalsUnit,
        Func<CancellationToken, IAsyncEnumerable<StockMovementRow>> source, Func<ValueTask>? onDispose)
    {
        async IAsyncEnumerable<ReportRow> Rows([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
        {
            var groups = groupList.ToDictionary(g => g.GroupId);
            Guid? current = null;
            ReportRow? Close() => current is { } gid && groups.TryGetValue(gid, out var g)
                ? new ReportRow(ReportRowKind.Subtotal, 0, [g.Code, Subtotal, null, null, null, null, null, g.UnitCode, .. Figures(g.Totals, g.UnitCode is not null)])
                : null;
            await foreach (var r in source(ct).WithCancellation(ct))
            {
                if (current is not null && current != r.GroupId && Close() is { } sub) yield return sub;
                current = r.GroupId;
                yield return new ReportRow(ReportRowKind.Detail, 0, [r.GroupCode, r.ItemCode, r.ItemNameAr, r.ItemNameEn, r.WarehouseCode, r.WarehouseNameAr, r.WarehouseNameEn, r.BaseUnitCode, .. Figures(r.Amounts, true)]);
            }
            if (Close() is { } last) yield return last;
            yield return new ReportRow(ReportRowKind.Total, 0, [null, Total, null, null, null, null, null, totalsUnit, .. Figures(totals, totalsUnit is not null || total == 0)]);
        }
        var filters = $"from={D(f.From)};to={D(f.To)};item={f.ItemId?.ToString() ?? "-"};group={f.GroupId?.ToString() ?? "-"};warehouse={f.WarehouseId?.ToString() ?? "-"};zero={(f.IncludeZero ? "yes" : "no")};search={(string.IsNullOrWhiteSpace(f.Search) ? "no" : "yes")}";
        return new ReportDocument
        {
            ReportId = ReportId, TitleAr = "حركة المخزون", TitleEn = "Stock movement",
            Header = [ReportRangeText.Line("الفترة", "Period", f.From, f.To)],
            Columns = Columns, RowCount = RowCountOf(total, groupList.Count), Rows = Rows, FiltersSummary = filters, OnDispose = onDispose,
        };
    }

    private static async IAsyncEnumerable<StockMovementRow> ToAsync(IReadOnlyList<StockMovementRow> rows)
    {
        foreach (var r in rows) yield return r;
        await Task.CompletedTask;
    }
}
