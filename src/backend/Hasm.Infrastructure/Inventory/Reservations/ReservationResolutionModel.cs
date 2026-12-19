namespace Hasm.Infrastructure.Inventory.Reservations;

/// <summary>
/// Q-R7 reservation-reversal RESOLUTION workflow, application layer (docs/strategy/mig/RESERVATION-REVERSAL-RESOLUTION-DESIGN.md section 3; D-646 Q-R7, D-662, D-665, owner decision OWNER-2026-12-15-RESERVATION-RESOLVE-TWO-CODES).
/// INERT: the gate defaults OFF, no route is mapped, no DI registration activates it, there is no production store (no table, no migration authorized), and nothing here posts a reversal or touches costing.
/// </summary>
public static class ReservationResolutionPermissions
{
    // The ONE place the two codes are referenced. The catalogue entries (PermissionCatalog / PrivilegedAccess) are PENDING owner-authorized application
    // (docs/strategy/mig/RESERVATIONS-RESOLVE-CODE.patch.draft is NOT applied); until then no role holds either code, so every call is refused fail-closed by the access port.
    public const string Request = "company.reservations.resolve.request", Approve = "company.reservations.resolve.approve";
}

public static class ReservationResolutionCodes
{
    public const string NotEnabled = "resolution_not_enabled";
    public const string NotFound = "resolution_not_found";           // unknown OR hidden: one identical error (no existence oracle)
    public const string ReversalNotFound = "reversal_not_found";     // unknown OR hidden OR not an allow-listed mandatory reversal
    public const string ReservationNotFound = "reservation_not_found";
    public const string NoConflict = "resolution_not_needed";
    public const string SelectionInsufficient = "resolution_selection_insufficient";
    public const string AlreadyPending = "resolution_already_pending";
    public const string NotPending = "resolution_not_pending";
    public const string SameUser = "resolution_requester_is_approver";
    public const string ReversalAuthor = "resolution_approver_is_reversal_author";
    public const string Stale = "resolution_stale";
    /// <summary>The reversal could not be posted in the approval unit of work: nothing was released and no approval was recorded (design 4A; the controlled PENDING recovery state is a wiring item).</summary>
    public const string ReversalNotPostable = "reversal_not_postable";
}

/// <summary>Audit events in the inventory range 1120-1139 (1134/1135 reservation create/release; each released reservation also writes <see cref="ReservationAuditEvents.Released"/>).</summary>
public static class ReservationResolutionAuditEvents { public const short Requested = 1136, Approved = 1137; }

/// <summary>Derived, never stored in place (0079: the request table refuses every UPDATE): Approved exactly when an approval row exists.</summary>
public enum ResolutionStatus { Pending = 0, Approved = 1 }

/// <summary>A selected reservation frozen at request time: id, the revision it had, and its quantity.</summary>
public sealed record SelectedReservation(Guid ReservationId, long Revision, decimal Quantity);

public sealed record ReservationResolution(
    Guid Id, string ReversalRef, Guid ItemId, Guid WarehouseId, IReadOnlyList<SelectedReservation> Selected, decimal ShortfallAtSelection, string Reason,
    Guid RequestedBy, DateTimeOffset RequestedAtUtc, Guid? ApprovalId, Guid? ApprovedBy, DateTimeOffset? ApprovedAtUtc)
{
    public ResolutionStatus Status => ApprovalId is null ? ResolutionStatus.Pending : ResolutionStatus.Approved;
}

/// <summary>The mandatory reversal the resolution is for. The store returns null for an unknown id, an id outside the company, or a document that is not on the code allow-list of mandatory reversals (design section 2).</summary>
public sealed record ReversalFacts(string ReversalRef, Guid ItemId, Guid WarehouseId, Guid AuthorUserId);

public sealed record ResolutionRequest(string? ReversalRef, IReadOnlyList<Guid>? ReservationIds, string? Reason);

public interface IReservationResolutionPolicy { int MaxSelection { get; } int MaxReasonLength { get; } }

public sealed class ConstantReservationResolutionPolicy : IReservationResolutionPolicy { public int MaxSelection => 100; public int MaxReasonLength => 500; }

/// <summary>Feature gate; default OFF (inert).</summary>
public sealed record ReservationResolutionGate(bool Enabled = false);

/// <summary>Warehouses where the user holds <paramref name="permissionCode"/> (and stock-balance view). Production adapter: same shape as <see cref="AccessServiceReservationAccess"/>; none exists for the two codes until the catalogue entries are applied.</summary>
public interface IReservationResolutionAccess
{
    Task<IReadOnlySet<Guid>> WarehousesAsync(Guid user, Guid company, string permissionCode, CancellationToken ct);
}

/// <summary>Work done in ONE unit of work (one transaction) with the cost position locked. An exception thrown by the work MUST roll everything back (the service relies on it for atomicity).</summary>
public interface IReservationResolutionUnit
{
    DateTimeOffset NowUtc { get; }
    Task<ReversalFacts?> GetReversalAsync(string reversalRef, CancellationToken ct);
    /// <summary>Sum of holding (active, unexpired) reservations of the position minus on-hand after the reversal; greater than zero is a conflict.</summary>
    Task<decimal> ShortfallAsync(string reversalRef, CancellationToken ct);
    /// <summary>Locks and returns the rows of this position among <paramref name="ids"/> (ascending id order, contract 6.4); unknown ids and ids of other positions are simply absent.</summary>
    Task<IReadOnlyList<StockReservation>> LockReservationsAsync(IReadOnlyList<Guid> idsAscending, CancellationToken ct);
    Task<ReservationResolution?> GetResolutionAsync(Guid id, CancellationToken ct);
    /// <summary>True when a request for the reversal exists that has no approval row yet (application check under the position lock; 0079 has no unique index for it).</summary>
    Task<bool> PendingRequestExistsAsync(string reversalRef, CancellationToken ct);
    /// <summary>Inserts the request AND its selected-reservation rows (the frozen set with revisions; insert-only, never updated) and its audit event.</summary>
    Task InsertRequestAsync(ReservationResolution request, ReservationAuditEntry audit, CancellationToken ct);
    /// <summary>Inserts the approval row (insert-only, unique per request; false when one exists) BEFORE any release; the reservation's resolution_ref is the APPROVAL id.</summary>
    Task<bool> InsertApprovalAsync(Guid requestId, Guid approvalId, Guid approver, ReservationAuditEntry audit, CancellationToken ct);
    /// <summary>Compare-and-set Active at <paramref name="expectedRevision"/> to Released (release_kind 2, resolution_ref = <paramref name="approvalId"/>) plus audit; false when the row no longer matches.</summary>
    Task<bool> ReleaseForResolutionAsync(Guid reservationId, long expectedRevision, Guid approvalId, Guid actor, string reason, ReservationAuditEntry audit, CancellationToken ct);
}

public interface IReservationResolutionStore
{
    /// <summary>Lock-free lookups used only to find the position to lock; the unit re-reads under the lock.</summary>
    Task<ReversalFacts?> FindReversalAsync(string reversalRef, CancellationToken ct);
    Task<ReservationResolution?> FindResolutionAsync(Guid id, CancellationToken ct);
    /// <summary>Opens a NEW transaction (never joins another call), takes the costing engine's position lock (warehouse then item), runs the work, commits on normal return and rolls back on any exception.</summary>
    Task<T> WithPositionLockAsync<T>(Guid itemId, Guid warehouseId, Func<IReservationResolutionUnit, Task<T>> work, CancellationToken ct);
}

/// <summary>
/// Posts the mandatory reversal INSIDE the approval unit of work (design section 3 step 3; implemented later by the costing path through the same transaction). Returns false when the reversal is still impossible
/// (for example physical stock insufficient); the service then aborts the unit, so nothing is released and no approval remains (section 4A). No implementation exists; inert.
/// </summary>
public interface IReservationReversalPoster
{
    Task<bool> PostAsync(IReservationResolutionUnit unit, string reversalRef, Guid approvalId, Guid actor, CancellationToken ct);
}
