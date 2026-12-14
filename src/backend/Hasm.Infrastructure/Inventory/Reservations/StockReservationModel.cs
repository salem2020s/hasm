namespace Hasm.Infrastructure.Inventory.Reservations;

/// <summary>
/// Stock-allocation contract (PHASE-3.8C-RESERVATIONS-CONTRACT, D-257). Inert: gate default OFF, in-memory port only, no accounting effect,
/// no posting-guard change (the costing hook and the 0049-style schema are Cloud work, see MIGRATION-REQUEST-2). Defaults are the contract's fail-closed
/// defaults for Q-R2 (mandatory expiry, 24h default, 30d max), Q-R3 (tracked items refused), Q-R5 (one warehouse), Q-R7 (never override).
/// </summary>
public enum ReservationStatus { Active, Released, Expired, Consumed }

public sealed record StockReservation(
    Guid Id, Guid ItemId, Guid WarehouseId, decimal Quantity, ReservationStatus Status, string? PurposeRef, string Reason,
    Guid CreatedBy, DateTimeOffset CreatedAtUtc, DateTimeOffset ExpiresAtUtc, Guid? ReleasedBy, DateTimeOffset? ReleasedAtUtc, string? IdempotencyKey);

public sealed record ReservationRequest(Guid ItemId, Guid WarehouseId, decimal Quantity, string? PurposeRef, string? Reason, TimeSpan? Hours, string? IdempotencyKey);

public sealed record ItemFacts(bool Exists, bool IsActiveGoods, bool IsTracked, bool HasOpenNegativeObligation);

/// <summary>Persistence and facts port. Production adapter needs the position lock (FOR UPDATE) and a company migration; not provided.</summary>
public interface IReservationStore
{
    Task<ItemFacts> GetItemFactsAsync(Guid itemId, CancellationToken ct);
    Task<bool> WarehouseIsActiveAsync(Guid warehouseId, CancellationToken ct);
    Task<decimal> OnHandAsync(Guid itemId, Guid warehouseId, CancellationToken ct);
    Task<IReadOnlyList<StockReservation>> ListAsync(Guid itemId, Guid warehouseId, CancellationToken ct);
    Task<StockReservation?> GetAsync(Guid id, CancellationToken ct);
    Task<StockReservation?> FindByKeyAsync(string key, CancellationToken ct);
    Task SaveAsync(StockReservation row, CancellationToken ct);
}

public sealed record ReservationResult(bool Ok, string? Code, StockReservation? Reservation)
{
    public static ReservationResult Success(StockReservation r) => new(true, null, r);
    public static ReservationResult Fail(string code) => new(false, code, null);
}

public static class AvailableStock
{
    /// <summary>A reservation holds stock only while Active and ExpiresAt is strictly after the evaluation instant (derived expiry; boundary equality = expired).</summary>
    public static bool Holds(StockReservation r, DateTimeOffset now) => r.Status == ReservationStatus.Active && r.ExpiresAtUtc > now;

    public static decimal ActiveSum(IEnumerable<StockReservation> rows, DateTimeOffset now) => rows.Where(r => Holds(r, now)).Sum(r => r.Quantity);

    public static decimal Available(decimal onHand, IEnumerable<StockReservation> rows, DateTimeOffset now) => onHand - ActiveSum(rows, now);
}

public sealed class StockReservationService(IReservationStore store, TimeProvider clock, bool enabled = false)
{
    public static readonly TimeSpan DefaultHours = TimeSpan.FromHours(24), MaxHours = TimeSpan.FromDays(30);
    public const int MaxReason = 500;

    public async Task<ReservationResult> CreateAsync(ReservationRequest? req, Guid actor, CancellationToken ct)
    {
        if (!enabled) return ReservationResult.Fail("reservations_not_enabled");
        if (req is null) return ReservationResult.Fail("body_required");
        if (req.Quantity <= 0 || decimal.Round(req.Quantity, 10) != req.Quantity || req.Quantity >= 1e18m) return ReservationResult.Fail("quantity_invalid");
        var reason = req.Reason?.Trim();
        if (string.IsNullOrEmpty(reason)) return ReservationResult.Fail("reason_required");
        if (reason.Length > MaxReason) return ReservationResult.Fail("reason_too_long");
        var span = req.Hours ?? DefaultHours;
        if (span <= TimeSpan.Zero || span > MaxHours) return ReservationResult.Fail("expiry_invalid");

        if (!string.IsNullOrWhiteSpace(req.IdempotencyKey))
        {
            var prior = await store.FindByKeyAsync(req.IdempotencyKey, ct);
            if (prior is not null)
                return Same(prior, req, reason) ? ReservationResult.Success(prior) : ReservationResult.Fail("idempotency_key_reused");
        }

        var facts = await store.GetItemFactsAsync(req.ItemId, ct);
        if (!facts.Exists || !facts.IsActiveGoods) return ReservationResult.Fail("item_not_reservable");
        if (facts.IsTracked) return ReservationResult.Fail("tracking_reservation_not_supported");
        if (facts.HasOpenNegativeObligation) return ReservationResult.Fail("negative_obligation_open");
        if (!await store.WarehouseIsActiveAsync(req.WarehouseId, ct)) return ReservationResult.Fail("warehouse_not_active");

        var now = clock.GetUtcNow();
        var onHand = await store.OnHandAsync(req.ItemId, req.WarehouseId, ct);
        var rows = await store.ListAsync(req.ItemId, req.WarehouseId, ct);
        if (AvailableStock.Available(onHand, rows, now) < req.Quantity) return ReservationResult.Fail("insufficient_available_stock");

        var row = new StockReservation(Guid.NewGuid(), req.ItemId, req.WarehouseId, req.Quantity, ReservationStatus.Active,
            string.IsNullOrWhiteSpace(req.PurposeRef) ? null : req.PurposeRef.Trim(), reason, actor, now, now + span, null, null,
            string.IsNullOrWhiteSpace(req.IdempotencyKey) ? null : req.IdempotencyKey);
        await store.SaveAsync(row, ct);
        return ReservationResult.Success(row);
    }

    /// <summary>Idempotent: releasing a non-active reservation returns the stored state. Reason required; release only lowers the active sum.</summary>
    public async Task<ReservationResult> ReleaseAsync(Guid id, string? reason, Guid actor, CancellationToken ct)
    {
        if (!enabled) return ReservationResult.Fail("reservations_not_enabled");
        if (string.IsNullOrWhiteSpace(reason)) return ReservationResult.Fail("reason_required");
        var row = await store.GetAsync(id, ct);
        if (row is null) return ReservationResult.Fail("reservation_not_found");
        if (row.Status != ReservationStatus.Active) return ReservationResult.Success(row);
        var released = row with { Status = ReservationStatus.Released, ReleasedBy = actor, ReleasedAtUtc = clock.GetUtcNow() };
        await store.SaveAsync(released, ct);
        return ReservationResult.Success(released);
    }

    private static bool Same(StockReservation p, ReservationRequest r, string reason)
        => p.ItemId == r.ItemId && p.WarehouseId == r.WarehouseId && p.Quantity == r.Quantity && p.Reason == reason;
}

public sealed class InMemoryReservationStore : IReservationStore
{
    public ItemFacts Facts { get; set; } = new(true, true, false, false);
    public bool WarehouseActive { get; set; } = true;
    public decimal OnHand { get; set; }
    private readonly Dictionary<Guid, StockReservation> _rows = [];
    public Task<ItemFacts> GetItemFactsAsync(Guid itemId, CancellationToken ct) => Task.FromResult(Facts);
    public Task<bool> WarehouseIsActiveAsync(Guid warehouseId, CancellationToken ct) => Task.FromResult(WarehouseActive);
    public Task<decimal> OnHandAsync(Guid itemId, Guid warehouseId, CancellationToken ct) => Task.FromResult(OnHand);
    public Task<IReadOnlyList<StockReservation>> ListAsync(Guid itemId, Guid warehouseId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<StockReservation>>(_rows.Values.Where(r => r.ItemId == itemId && r.WarehouseId == warehouseId).ToList());
    public Task<StockReservation?> GetAsync(Guid id, CancellationToken ct) => Task.FromResult(_rows.GetValueOrDefault(id));
    public Task<StockReservation?> FindByKeyAsync(string key, CancellationToken ct) => Task.FromResult(_rows.Values.FirstOrDefault(r => r.IdempotencyKey == key));
    public Task SaveAsync(StockReservation row, CancellationToken ct) { _rows[row.Id] = row; return Task.CompletedTask; }
}
