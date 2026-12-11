using System.Globalization;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Inventory;

namespace Hasm.Infrastructure.Inbox;

/// <summary>
/// Low-stock alerts (S3, FR-NC-9): exactly the rows of <c>GET /api/v1/company/min-stock/low-stock</c> for the caller (the same <see cref="MinStockManagementService"/> call, so the same warehouse-scoped
/// <c>company.stockbalance.view</c> rule; a caller who may see no warehouse gets no alert, not an error). Derived on every request, nothing stored.
/// </summary>
public sealed class LowStockAlertSource(MinStockManagementService minStock) : IInboxAlertSource
{
    public string Key => InboxSources.LowStock;

    private static string Q(decimal v) => v.ToString(CultureInfo.InvariantCulture);

    public async Task<InboxSourceResult<InboxAlert>> AlertsAsync(Guid userId, Guid companyId, EffectivePermissions permissions, CancellationToken ct)
    {
        if (!InboxAdapter.HoldsAnywhere(permissions, PermissionCatalog.Codes.StockBalanceView)) return InboxSourceResult<InboxAlert>.Empty;
        var r = await minStock.LowStockAsync(userId, companyId, null, 0, InboxLimits.ScanPerSource, ct);
        if (!r.IsOk) return InboxSourceResult<InboxAlert>.Empty;
        var alerts = r.Value!.Items.Select(x => new InboxAlert(InboxSources.LowStock, $"{x.ItemId:N}:{x.WarehouseId:N}", "/inventory/stock-balances", new Dictionary<string, string?>
        {
            ["itemId"] = x.ItemId.ToString(), ["itemCode"] = x.ItemCode, ["itemNameAr"] = x.ItemNameAr, ["itemNameEn"] = x.ItemNameEn,
            ["warehouseId"] = x.WarehouseId.ToString(), ["warehouseCode"] = x.WarehouseCode, ["warehouseNameAr"] = x.WarehouseNameAr, ["warehouseNameEn"] = x.WarehouseNameEn,
            ["baseUnitCode"] = x.BaseUnitCode, ["minQuantity"] = Q(x.MinQuantity), ["onHandQuantity"] = Q(x.OnHandQuantity), ["shortfall"] = Q(x.Shortfall),
        })).ToList();
        return new(alerts, r.Value.Total > alerts.Count);
    }
}
