namespace Hasm.Infrastructure.Inventory.Reservations;

public sealed record ReservationSummaryRow(Guid ItemId, Guid WarehouseId, decimal OnHand, decimal Reserved, decimal Available, bool? LowStock);

/// <summary>B2-RES-6 (Q-R6 / D-300 b,d): the low-stock flag is computed on PHYSICAL on-hand only; available is displayed beside it and never feeds the alert. A null minimum yields no flag.</summary>
public static class ReservationSummaryProjection
{
    public static IReadOnlyList<ReservationSummaryRow> Project(IEnumerable<AvailableStockView> rows, Func<Guid, Guid, decimal?> minimumFor)
    {
        ArgumentNullException.ThrowIfNull(rows); ArgumentNullException.ThrowIfNull(minimumFor);
        return rows.OrderBy(r => r.ItemId).ThenBy(r => r.WarehouseId)
            .Select(r => { var min = minimumFor(r.ItemId, r.WarehouseId); return new ReservationSummaryRow(r.ItemId, r.WarehouseId, r.OnHand, r.Reserved, r.Available, min is null ? null : r.OnHand < min); })
            .ToList();
    }
}
