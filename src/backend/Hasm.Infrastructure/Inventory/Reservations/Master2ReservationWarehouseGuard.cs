namespace Hasm.Infrastructure.Inventory.Reservations;

/// <summary>
/// M2-RES-03: the store-backed warehouse deactivation guard over the pure <see cref="ReservationWarehouseDeactivationCheck"/> (contract 4.6, Q-R5). READ ONLY: it lists the reservations of ONE warehouse through
/// <see cref="IReservationStore.ListAsync"/> (the single warehouse is the whole visible set; every page is read, expired and released rows are included in the read and are then ignored by the pure check at the INJECTED instant) and
/// returns the verdict. Expired and released reservations do not block. Fail closed: a store failure, a malformed page or a listing too large to read completely REFUSES (<see cref="CheckUnavailable"/>), never allows.
/// Nothing is released, reversed or written. The enforcement of contract 4.6 now lives INSIDE the deactivation transaction (CompanyWarehouseService.DeactivateAsync holds the warehouse row FOR UPDATE and refuses with warehouse_has_active_reservations; the reservation path reads the row FOR SHARE), so this separate check-then-act guard is redundant for the route and, if ever called, is advisory only (it reads over separate connections and cannot serialize). Unwired.
/// </summary>
public sealed class Master2ReservationWarehouseGuard(IReservationStore store, TimeProvider clock)
{
    public const string CheckUnavailable = "warehouse_reservation_check_unavailable";
    public const int PageSize = ReservationQuerySpec.MaxLimit;
    public const int MaxPages = 500;

    public async Task<WarehouseDeactivationVerdict> CheckAsync(Guid warehouseId, CancellationToken ct = default)
    {
        if (warehouseId == Guid.Empty) return new(false, CheckUnavailable, 0);
        var instant = clock.GetUtcNow();
        try
        {
            var all = new List<StockReservation>();
            for (var page = 0; page < MaxPages; page++)
            {
                var p = await store.ListAsync([warehouseId], null, warehouseId, false, page * PageSize, PageSize, ct);
                if (p?.Items is null) return new(false, CheckUnavailable, 0);
                all.AddRange(p.Items);
                if (p.Items.Count == 0 || all.Count >= p.Total) return ReservationWarehouseDeactivationCheck.Check(warehouseId, all, instant);
            }
            return new(false, CheckUnavailable, 0);   // more rows than the bounded read: not provably free
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception) { return new(false, CheckUnavailable, 0); }   // never an exception text; a failing store never allows deactivation
    }
}
