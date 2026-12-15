namespace Hasm.Infrastructure.Inventory.Reservations;

/// <summary>Validated query. <see cref="EffectiveWarehouses"/> is the caller permitted set already narrowed by the requested warehouse; apply it BEFORE paging and totals.</summary>
public sealed record ReservationQuery(IReadOnlySet<Guid> EffectiveWarehouses, Guid? ItemId, bool ActiveOnly, int Offset, int Limit)
{
    public bool IsEmpty => EffectiveWarehouses.Count == 0;
}

/// <summary>B2-RES-4: pure spec for reservation listing (contract section 7). An out-of-scope warehouse yields the same empty spec as a permitted empty one (no existence oracle).</summary>
public static class ReservationQuerySpec
{
    public const int MaxLimit = 200;
    public const string InvalidPaging = "reservation_query_invalid_paging";

    public static ReservationQuery Build(IReadOnlySet<Guid> permitted, Guid? warehouseId, Guid? itemId, bool activeOnly, int offset, int limit)
    {
        ArgumentNullException.ThrowIfNull(permitted);
        if (offset < 0 || limit < 1 || limit > MaxLimit) throw new ArgumentOutOfRangeException(nameof(limit), InvalidPaging);
        IReadOnlySet<Guid> eff = warehouseId is { } w
            ? (permitted.Contains(w) ? new HashSet<Guid> { w } : new HashSet<Guid>())
            : new HashSet<Guid>(permitted);
        return new ReservationQuery(eff, itemId, activeOnly, offset, limit);
    }

    /// <summary>Reference semantics of the order and the paging (created descending, then id); scope applies first, the total counts the scoped, filtered rows.</summary>
    public static ReservationPage Apply(ReservationQuery q, IEnumerable<StockReservation> rows, DateTimeOffset instant)
    {
        var f = rows.Where(r => q.EffectiveWarehouses.Contains(r.WarehouseId) && (q.ItemId is null || r.ItemId == q.ItemId) && (!q.ActiveOnly || r.Holds(instant)))
            .OrderByDescending(r => r.CreatedAtUtc).ThenBy(r => r.Id).ToList();
        return new ReservationPage(f.Skip(q.Offset).Take(q.Limit).ToList(), f.Count);
    }
}
