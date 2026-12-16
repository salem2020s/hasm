namespace Hasm.Infrastructure.Inventory.Reservations;

/// <summary>The one call of the existing minimum-stock service this adapter needs (the same signature as <see cref="MinStockService.ListAsync(Guid, IReadOnlyCollection{Guid}, Guid?, Guid?, int, int, CancellationToken)"/>), so it can be faked at the service boundary.</summary>
public delegate Task<MinStockPage> MinStockLister(Guid companyId, IReadOnlyCollection<Guid> visibleWarehouses, Guid? itemId, Guid? warehouseId, int offset, int limit, CancellationToken ct);

/// <summary>
/// M2-RES-01: the production <see cref="IReservationMinimumSource"/> over the EXISTING minimum-stock service (D-300: the configured minimum judges PHYSICAL on-hand). Bound to ONE company at construction; each lookup is ONE
/// (item, warehouse) read that passes exactly the single requested warehouse to the service (no wider warehouse set), returns the configured minimum, or <c>null</c> when none is configured (never a fabricated zero).
/// An answer that cannot be trusted (more than one row for the pair, or a row for another pair) throws <see cref="InvalidOperationException"/>: fail closed, never a guessed value. It writes nothing and registers nothing; unwired.
/// </summary>
public sealed class Master2ReservationMinimumAdapter : IReservationMinimumSource
{
    public const string AmbiguousAnswer = "reservation_minimum_answer_ambiguous";
    private readonly MinStockLister _list;
    private readonly Guid _companyId;

    public Master2ReservationMinimumAdapter(Guid companyId, MinStockLister list)
    {
        _companyId = companyId == Guid.Empty ? throw new ArgumentException("a company is required", nameof(companyId)) : companyId;
        _list = list ?? throw new ArgumentNullException(nameof(list));
    }

    /// <summary>Composition over the real service.</summary>
    public static Master2ReservationMinimumAdapter Over(Guid companyId, MinStockService service)
    {
        ArgumentNullException.ThrowIfNull(service);
        return new(companyId, (c, vis, i, w, o, l, ct) => service.ListAsync(c, vis, i, w, o, l, ct));
    }

    public async Task<decimal?> MinimumAsync(Guid itemId, Guid warehouseId, CancellationToken ct)
    {
        if (itemId == Guid.Empty || warehouseId == Guid.Empty) return null;   // no pair, no minimum (not a zero)
        var page = await _list(_companyId, [warehouseId], itemId, warehouseId, 0, 2, ct);
        if (page is null || page.Items is null) throw new InvalidOperationException(AmbiguousAnswer);
        if (page.Items.Any(x => x.ItemId != itemId || x.WarehouseId != warehouseId) || page.Items.Count > 1 || page.Total > 1) throw new InvalidOperationException(AmbiguousAnswer);
        return page.Items.Count == 0 ? null : page.Items[0].MinQuantity;
    }
}
