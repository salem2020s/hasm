using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Inventory;

namespace Hasm.Infrastructure.Inventory.Reservations;

/// <summary>Production adapter of <see cref="IReservationAccess"/>: warehouses where the user holds the code AND company.stockbalance.view (contract section 7). Not registered anywhere yet (inert).</summary>
public sealed class AccessServiceReservationAccess(AccessService access, StockBalanceManagementService balances) : IReservationAccess
{
    public async Task<IReadOnlySet<Guid>> WarehousesAsync(Guid user, Guid company, string permissionCode, CancellationToken ct)
    {
        var eff = await access.GetEffectivePermissionsAsync(user, company, ct);
        var (visible, _) = await balances.VisibleAsync(user, company, ct);
        return visible.Where(w => eff.Has(permissionCode, ScopeTarget.Warehouse(w.Id))).Select(w => w.Id).ToHashSet();
    }
}
