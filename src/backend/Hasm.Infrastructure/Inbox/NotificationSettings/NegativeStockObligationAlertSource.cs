using System.Globalization;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Inventory;

namespace Hasm.Infrastructure.Inbox.NotificationSettings;

/// <summary>The read the alert source needs: the OPEN negative-stock obligations visible to the caller (permission and warehouse scope are the reader's, never the source's).</summary>
public interface INegativeObligationReader
{
    Task<ConfigResult<IReadOnlyList<NegativeObligationView>>> OpenObligationsAsync(Guid userId, Guid companyId, CancellationToken ct);
}

/// <summary>Production reader: exactly <see cref="NegativeStockManagementService.ListObligationsAsync"/> with <c>openOnly</c> (warehouse scoped <c>company.stockdocs.view</c>; a caller who may see no warehouse is refused and gets no alert).</summary>
public sealed class NegativeStockManagementObligationReader(NegativeStockManagementService service) : INegativeObligationReader
{
    public Task<ConfigResult<IReadOnlyList<NegativeObligationView>>> OpenObligationsAsync(Guid userId, Guid companyId, CancellationToken ct) => service.ListObligationsAsync(userId, companyId, true, ct);
}

/// <summary>
/// LW-M17 M-D (T-CDF-004), the follow-up named in docs/api-contracts/notification-center.md ("negative-stock exceptions ... not yet covered by an adapter"): one alert per OPEN negative-stock obligation, derived on every request,
/// nothing stored, no write, no route. Inert: not registered in the inbox (Cloud registers it, see WIRING-REQUEST.md). The alert carries only fields the obligations list already returns to the same caller (FR-NC-2).
/// At most <see cref="InboxLimits.ScanPerSource"/> alerts are returned; beyond it the source reports <c>truncated</c>.
/// </summary>
public sealed class NegativeStockObligationAlertSource(INegativeObligationReader reader) : IInboxAlertSource
{
    public const string SourceKey = "negative_stock_obligation";
    public string Key => SourceKey;

    private static string Q(decimal v) => v.ToString(CultureInfo.InvariantCulture);

    public async Task<InboxSourceResult<InboxAlert>> AlertsAsync(Guid userId, Guid companyId, EffectivePermissions permissions, CancellationToken ct)
    {
        var r = await reader.OpenObligationsAsync(userId, companyId, ct);
        if (!r.IsOk) return InboxSourceResult<InboxAlert>.Empty;
        var all = r.Value!.Where(o => o.OpenQuantity > 0m).OrderByDescending(o => o.AgeDays).ThenBy(o => o.Seq).ToList();
        var alerts = all.Take(InboxLimits.ScanPerSource).Select(o => new InboxAlert(SourceKey, o.Id.ToString("N"), "/inventory/negative-stock", new Dictionary<string, string?>
        {
            ["obligationId"] = o.Id.ToString(), ["itemId"] = o.ItemId.ToString(), ["itemCode"] = o.ItemCode, ["itemNameAr"] = o.ItemNameAr, ["itemNameEn"] = o.ItemNameEn,
            ["warehouseId"] = o.WarehouseId.ToString(), ["documentId"] = o.DocumentId.ToString(), ["documentNumber"] = o.DocumentNumber, ["effectiveDate"] = o.EffectiveDate,
            ["openQuantity"] = Q(o.OpenQuantity), ["openProvisional"] = Q(o.OpenProvisional), ["ageDays"] = o.AgeDays.ToString(CultureInfo.InvariantCulture),
        })).ToList();
        return new(alerts, all.Count > alerts.Count);
    }
}
