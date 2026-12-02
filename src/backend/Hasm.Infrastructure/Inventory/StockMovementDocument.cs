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
        new("openingQuantity", "كمية افتتاحية", "Opening quantity", ReportColumnType.Money), new("openingValue", "قيمة افتتاحية", "Opening value", ReportColumnType.Money),
        new("inQuantity", "كمية واردة", "Incoming quantity", ReportColumnType.Money), new("inValue", "قيمة واردة", "Incoming value", ReportColumnType.Money),
        new("outQuantity", "كمية صادرة", "Outgoing quantity", ReportColumnType.Money), new("outValue", "قيمة صادرة", "Outgoing value", ReportColumnType.Money),
        new("closingQuantity", "كمية ختامية", "Closing quantity", ReportColumnType.Money), new("closingValue", "قيمة ختامية", "Closing value", ReportColumnType.Money),
    ];

    private static string D(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static object?[] Figures(StockMovementAmounts a, bool quantities) =>
        [quantities ? a.OpeningQuantity : null, a.OpeningValue, quantities ? a.InQuantity : null, a.InValue, quantities ? a.OutQuantity : null, a.OutValue, quantities ? a.ClosingQuantity : null, a.ClosingValue];

    /// <summary>The number of rows of the document for a page that holds every matching row: the rows, one subtotal per group and the grand total.</summary>
    public static long RowCountOf(StockMovementPage p) => p.Total + p.Groups.Count + 1;

    public static ReportDocument From(StockMovementPage p, StockMovementFilter f)
    {
        var rows = new List<ReportRow>(p.Rows.Count + p.Groups.Count + 1);
        var groups = p.Groups.ToDictionary(g => g.GroupId);
        for (var i = 0; i < p.Rows.Count;)
        {
            var gid = p.Rows[i].GroupId;
            for (; i < p.Rows.Count && p.Rows[i].GroupId == gid; i++)
            {
                var r = p.Rows[i];
                rows.Add(new ReportRow(ReportRowKind.Detail, 0, [r.GroupCode, r.ItemCode, r.ItemNameAr, r.ItemNameEn, r.WarehouseCode, r.WarehouseNameAr, r.WarehouseNameEn, r.BaseUnitCode, .. Figures(r.Amounts, true)]));
            }
            if (groups.TryGetValue(gid, out var g))
                rows.Add(new ReportRow(ReportRowKind.Subtotal, 0, [g.Code, Subtotal, null, null, null, null, null, g.UnitCode, .. Figures(g.Totals, g.UnitCode is not null)]));
        }
        rows.Add(new ReportRow(ReportRowKind.Total, 0, [null, Total, null, null, null, null, null, p.TotalsUnitCode, .. Figures(p.Totals, p.TotalsUnitCode is not null || p.Total == 0)]));
        var filters = $"from={D(f.From)};to={D(f.To)};item={f.ItemId?.ToString() ?? "-"};group={f.GroupId?.ToString() ?? "-"};warehouse={f.WarehouseId?.ToString() ?? "-"};zero={(f.IncludeZero ? "yes" : "no")};search={(string.IsNullOrWhiteSpace(f.Search) ? "no" : "yes")}";
        return new ReportDocument
        {
            ReportId = ReportId, TitleAr = "حركة المخزون", TitleEn = "Stock movement",
            Header = [ReportRangeText.Line("الفترة", "Period", f.From, f.To)],
            Columns = Columns, RowCount = RowCountOf(p), Rows = _ => ToAsync(rows), FiltersSummary = filters,
        };
    }

    private static async IAsyncEnumerable<ReportRow> ToAsync(IReadOnlyList<ReportRow> rows)
    {
        foreach (var r in rows) yield return r;
        await Task.CompletedTask;
    }
}
