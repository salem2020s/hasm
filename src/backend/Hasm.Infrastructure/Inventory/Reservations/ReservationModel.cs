using System.Globalization;

namespace Hasm.Infrastructure.Inventory.Reservations;

/// <summary>
/// Stock reservations (docs/PHASE-3.8C-RESERVATIONS-CONTRACT.md, owner decisions D-257 and D-646 Q-R1..Q-R9; D-647). INERT: the feature gate defaults OFF, no route is mapped, there is NO production store (no reservation table exists and no
/// migration is authorized), and nothing here touches costing or any ledger. A reservation has no accounting effect and never reduces on-hand (invariant R1: sum of active reservations is at most on-hand).
/// </summary>
public enum ReservationStatus { Active = 0, Released = 1, Expired = 2, Consumed = 3 }

/// <summary>Stable error codes of the reservation API (Q-R3 tracking, Q-R2 expiry, R1 oversubscription, Q-R7 guard code for postings is <see cref="StockReserved"/>).</summary>
public static class ReservationCodes
{
    public const string NotEnabled = "reservations_not_enabled";
    public const string InsufficientAvailable = "insufficient_available_stock";
    public const string TrackingNotSupported = "tracking_reservation_not_supported";
    public const string NegativeObligationOpen = "negative_obligation_open";
    public const string ItemNotReservable = "item_not_reservable";
    public const string WarehouseNotActive = "warehouse_not_active";
    public const string IdempotencyKeyReused = "idempotency_key_reused";
    public const string NotFound = "reservation_not_found";
    /// <summary>Reserved for the posting guard (design only, docs/strategy/RESERVATION-REVERSAL-CONFLICT-DESIGN.md); no code raises it yet.</summary>
    public const string StockReserved = "stock_reserved";
}

/// <summary>Permission codes (catalogue-only, D-639; warehouse scope like company.stockbalance; there is deliberately no override code, Q-R7).</summary>
public static class ReservationPermissions
{
    public const string View = "company.reservations.view", Create = "company.reservations.create", Release = "company.reservations.release", StockBalanceView = "company.stockbalance.view";
}

/// <summary>Business audit events, inside the inventory master-data range 1120-1139 (1132/1133 are min stock).</summary>
public static class ReservationAuditEvents
{
    public const short Created = 1134, Released = 1135;
}

public sealed record StockReservation(
    Guid Id, Guid ItemId, Guid WarehouseId, decimal Quantity, ReservationStatus Status, string? PurposeRef, string Reason,
    Guid CreatedBy, DateTimeOffset CreatedAtUtc, DateTimeOffset ExpiresAtUtc, Guid? ReleasedBy, DateTimeOffset? ReleasedAtUtc, string? ReleaseReason,
    string? IdempotencyKey, string? RequestFingerprint, long Revision)
{
    /// <summary>A reservation holds stock only while Active and ExpiresAt is strictly after the evaluation instant (boundary equality = expired). The instant is the store's transaction instant, never an application clock.</summary>
    public bool Holds(DateTimeOffset now) => Status == ReservationStatus.Active && ExpiresAtUtc > now;
}

/// <summary>Request. <c>Hours</c> is the expiry span in hours (null = company default). Idempotency is keyed on the FULL request (item, warehouse, quantity, purpose, reason, requested span).</summary>
public sealed record ReservationRequest(Guid ItemId, Guid WarehouseId, decimal Quantity, string? PurposeRef, string? Reason, decimal? Hours, string? IdempotencyKey)
{
    public string Fingerprint(Guid actor, string reason) =>
        string.Join('|', actor, ItemId, WarehouseId, Quantity.ToString("0.##########", CultureInfo.InvariantCulture), PurposeRef?.Trim() ?? "", reason, Hours?.ToString("0.##########", CultureInfo.InvariantCulture) ?? "default");
}

public sealed record ItemFacts(bool Exists, bool IsActiveGoods, bool IsTracked, bool HasOpenNegativeObligation);

public sealed record ReservationAuditEntry(short EventType, Guid ActorUserId, Guid SubjectId, string Detail);

/// <summary>The single read model: <c>available = onHand - active</c> (Q-R6: the low-stock alert stays on physical on-hand; this is displayed beside it).</summary>
public sealed record AvailableStockView(Guid ItemId, Guid WarehouseId, decimal OnHand, decimal Reserved, decimal Available);

public sealed record ReservationPage(IReadOnlyList<StockReservation> Items, long Total);

/// <summary>Company setting port (Q-R2). No settings table or migration exists for it: <see cref="ConstantReservationPolicy"/> serves the contract defaults until a company setting is allocated (schema need listed in docs/api-contracts/reservations.md).</summary>
public interface IReservationPolicy
{
    decimal DefaultHours { get; }
    decimal MaxHours { get; }
}

public sealed class ConstantReservationPolicy : IReservationPolicy
{
    public decimal DefaultHours => 24m;
    public decimal MaxHours => 30m * 24m;
}

/// <summary>Feature gate; default OFF (inert).</summary>
public sealed record ReservationGate(bool Enabled = false);

/// <summary>Who may do what, per warehouse (applied INSIDE queries before paging, like stock balances): warehouses where the user holds <paramref name="permissionCode"/> AND company.stockbalance.view.</summary>
public interface IReservationAccess
{
    Task<IReadOnlySet<Guid>> WarehousesAsync(Guid user, Guid company, string permissionCode, CancellationToken ct);
}

/// <summary>
/// Work done while the cost position (item, warehouse) is locked. Production implementation: a transaction that takes the position row <c>FOR UPDATE</c> through the same call the costing engine uses (its documented warehouse-then-item order),
/// reads on-hand and the active sum AFTER the lock, and commits the row and its audit event together. <see cref="NowUtc"/> is the database transaction instant (transaction_timestamp()), used for expiry on create and evaluation.
/// </summary>
public interface IReservationPosition
{
    DateTimeOffset NowUtc { get; }
    Task<ItemFacts> GetItemFactsAsync(CancellationToken ct);
    Task<bool> WarehouseIsActiveAsync(CancellationToken ct);
    Task<decimal> OnHandAsync(CancellationToken ct);
    Task<decimal> ActiveSumAsync(CancellationToken ct);
    /// <summary>The idempotency key is scoped to (company database, actor): a key of another user is invisible here (review M-1; unique index on created_by + key).</summary>
    Task<StockReservation?> FindByKeyAsync(Guid actor, string key, CancellationToken ct);
    /// <summary>Inserts the row and its audit event in the same transaction; false when the idempotency key already exists (unique index on (created_by, idempotency_key)), so a cross-pair race cannot create two rows.</summary>
    Task<bool> InsertAsync(StockReservation row, ReservationAuditEntry audit, CancellationToken ct);
}

public interface IReservationStore
{
    /// <summary>
    /// The production implementation MUST take the costing engine's own position row lock (the engine's position-lock helper in <c>InventoryCostingService</c>, creating the position when absent, warehouse then item order) inside the same
    /// company audited transaction; an advisory lock or a separate transaction would void the create-versus-issue serialization the Q-R7 posting guard relies on (review L-5).
    /// </summary>
    Task<T> WithPositionLockAsync<T>(Guid itemId, Guid warehouseId, Func<IReservationPosition, Task<T>> work, CancellationToken ct);
    Task<StockReservation?> GetAsync(Guid id, CancellationToken ct);
    /// <summary>Lock-free read of the single read model (never takes the position lock: display only).</summary>
    Task<AvailableStockView> ReadAvailableAsync(Guid itemId, Guid warehouseId, CancellationToken ct);
    /// <summary>Restriction to <paramref name="visibleWarehouses"/> is applied inside the query before paging and the total. <paramref name="activeOnly"/> keeps rows that currently hold stock.</summary>
    Task<ReservationPage> ListAsync(IReadOnlyCollection<Guid> visibleWarehouses, Guid? itemId, Guid? warehouseId, bool activeOnly, int offset, int limit, CancellationToken ct);
    /// <summary>Atomic compare-and-set Active to Released plus audit, no position lock (release only lowers the sum). Null when the row is not Active (the caller then returns the stored state).</summary>
    Task<StockReservation?> ReleaseIfActiveAsync(Guid id, Guid actor, string reason, ReservationAuditEntry audit, CancellationToken ct);
}
