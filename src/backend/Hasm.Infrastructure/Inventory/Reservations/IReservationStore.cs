namespace Hasm.Infrastructure.Inventory.Reservations;

/// <summary>
/// N3-T1 additions to the reservation store port (the base <see cref="IReservationStore"/> lives in ReservationModel.cs, outside this admission, and is not changed).
/// INERT: no registration, no SQL store (its SQL implementation SqlReservationStore on 0078 exists, M-RES-01, and is likewise inert and unregistered).
/// </summary>
public interface IReservationHousekeeping
{
    /// <summary>
    /// Optional housekeeping (0078 design A1: expiry is derived and needs no job): marks an Active row Expired when the store clock is at or after its expiry (0078 trigger: "marked expired at or after its expiry only").
    /// Returns null when the row is unknown, not Active, or not yet due.
    /// </summary>
    Task<StockReservation?> MarkExpiredIfDueAsync(Guid id, CancellationToken ct);
}

/// <summary>A write that the 0078 reservation trigger would refuse (the database raises an exception; the in-memory fake throws this one). Never carries user data.</summary>
public sealed class ReservationRuleViolationException(string rule) : InvalidOperationException(rule)
{
    public string Rule { get; } = rule;
}

/// <summary>Stable rule names of the 0078 reservation guard, one per refusal (mapped to the candidate's RAISE EXCEPTION branches).</summary>
public static class ReservationRules
{
    public const string StartsActiveRevisionOne = "starts_active_revision_1";
    public const string CreationNotInFuture = "creation_not_in_future";
    public const string AlreadyExpired = "already_expired_on_create";
    public const string OnlyActiveGoods = "only_active_goods";
    public const string TrackedNotReservable = "tracked_not_reservable";
    public const string WarehouseNotActive = "warehouse_not_active";
    public const string ImmutableColumns = "immutable_columns_changed";
    public const string RevisionAdvancesByOne = "revision_advances_by_one";
    public const string FinalState = "left_active_state_is_final";
    public const string ExpiredBeforeDue = "expired_before_expiry";
    public const string ReleaseTimeInvalid = "release_time_invalid";
    public const string OnlyReleaseOrExpire = "only_release_or_expire";
    public const string NeverDeleted = "never_deleted";
    public const string ShapeCheck = "row_check_constraint";
    public const string KeyNeedsFingerprint = "key_needs_fingerprint";
    public const string MaxThirtyDays = "expiry_max_30_days";
}
