namespace Hasm.Infrastructure.Inventory.Reservations;

public sealed record WarehouseDeactivationVerdict(bool Allowed, string? Code, int HoldingCount);

/// <summary>B2-RES-3 (contract 4.6, Q-R5): a warehouse cannot be deactivated while it has active holding reservations. Pure; wiring is a Cloud REQUEST.</summary>
public static class ReservationWarehouseDeactivationCheck
{
    public const string HasActiveReservations = "warehouse_has_active_reservations";

    public static WarehouseDeactivationVerdict Check(Guid warehouseId, IEnumerable<StockReservation> reservations, DateTimeOffset instant)
    {
        ArgumentNullException.ThrowIfNull(reservations);
        var n = reservations.Count(r => r.WarehouseId == warehouseId && r.Holds(instant));
        return n == 0 ? new(true, null, 0) : new(false, HasActiveReservations, n);
    }
}
