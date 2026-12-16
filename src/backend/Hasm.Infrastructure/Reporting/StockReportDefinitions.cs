using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Inventory;

namespace Hasm.Infrastructure.Reporting;

/// <summary>
/// B-1: report-definition metadata of the existing stock valuation export (<c>GET /api/v1/company/stock-balances/valuation</c>). The route and <see cref="StockValuationReportService"/> require BOTH
/// <see cref="PermissionCatalog.Codes.StockBalanceView"/> and <see cref="PermissionCatalog.Codes.StockBalanceExport"/> per warehouse; both are real catalogue codes, so this family satisfies the catalog lint.
/// It is registered in <see cref="ReportDefinitionCatalog.Families"/> (the only B-1 family that passes the lint).
/// </summary>
public static class StockReportDefinitions
{
    public const string Family = "stock";
    private static readonly string[] Formats = ["csv", "xlsx", "pdf"];

    public static readonly IReadOnlyList<ExtraReportEntry> All =
    [
        new(Family, new(StockValuationDocument.ReportId, "تقييم المخزون", "Stock valuation", PermissionCatalog.Codes.StockBalanceView, PermissionCatalog.Codes.StockBalanceExport,
            [new("asOf", "date", false, "بتاريخ", "As of"), new("itemId", "item", false, "المادة", "Item"), new("groupId", "item_group", false, "مجموعة المواد", "Item group"),
             new("warehouseId", "warehouse", false, "المستودع", "Warehouse"), new("search", "text", false, "بحث", "Search"), new("includeZero", "bool", false, "إظهار الأرصدة الصفرية", "Include zero rows")],
            StockValuationDocument.Columns, Formats, false, false), ReportUnavailableReason.None, "view and export are both required per warehouse"),
    ];

    public static ExtraReportEntry? Find(string? id) => All.FirstOrDefault(e => string.Equals(e.Definition.Id, id, StringComparison.OrdinalIgnoreCase));
}
