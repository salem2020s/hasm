using Hasm.Infrastructure.Inventory;

namespace Hasm.Infrastructure.Inventory.TrackedReturns;

public enum TrackingKind { Lot = 1, Serial = 2 }

/// <summary>Where returned goods may go. Expired goods NEVER become saleable (Q-INV-003).</summary>
public enum ReturnDisposition { Saleable = 1, NotSaleable = 2 }

public static class TrackedReturnRefusal
{
    public const string LineageRequired = "tracking_lineage_required";
    public const string NotDispatchedToCustomer = "tracked_unit_not_dispatched_to_customer";
    public const string QuantityExceedsDispatched = "quantity_exceeds_dispatched";
    public const string SerialQuantityMustBeOne = "serial_quantity_must_be_one";
    public const string NonPositiveQuantity = "quantity_not_positive";
    /// <summary>Existing receipt refusal code (D-481, CQ-13): expired goods are not received back.</summary>
    public const string ReceiptExpired = "receipt_expired";
}

/// <summary>What the original issue recorded for the lot or serial: the customer it was dispatched to, the quantity, what was already returned and the expiry date (null: it does not expire).</summary>
public sealed record TrackedDispatchFact(Guid CustomerId, TrackingKind Kind, string Identifier, decimal DispatchedQuantity, decimal ReturnedQuantity, DateOnly? Expiry);

public sealed record TrackedReturnRequest(Guid CustomerId, TrackingKind Kind, string? Identifier, decimal Quantity, DateOnly ReturnDate, DateTime PostedAtUtc);

public sealed record TrackedReturnDecision(bool Accepted, string? RefusalCode, ReturnDisposition? Disposition);

/// <summary>
/// LW-M22 M-F / T-INV-002: PURE, INERT rule for the return of TRACKED goods (D-203 / CQ-13 lineage, Q-INV-003). The return must name the lot or serial that was dispatched to THAT customer (the server never picks one), cannot exceed what was
/// dispatched and not yet returned, a serial returns exactly one unit, and goods that are expired are refused at receipt (<c>receipt_expired</c>; D-256 CQ-3/CQ-13, D-481): stock is expired ON its expiry date, judged against the operative date (the later of the return's effective date and the UTC posting date, via TrackingExpiry; the posting instant is required, never defaulted). It moves no stock and
/// posts nothing; the stock path and any quarantine location are the posting package's.
/// </summary>
public static class TrackedReturnRule
{
    public static TrackedReturnDecision Decide(TrackedDispatchFact? fact, TrackedReturnRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.PostedAtUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("PostedAtUtc must be a UTC instant (D-481: the posting date is the UTC date of the application clock).", nameof(request));
        TrackedReturnDecision Refuse(string c) => new(false, c, null);
        if (request.Quantity <= 0m) return Refuse(TrackedReturnRefusal.NonPositiveQuantity);
        if (string.IsNullOrWhiteSpace(request.Identifier) || fact is null || fact.Kind != request.Kind
            || !string.Equals(fact.Identifier, request.Identifier.Trim(), StringComparison.Ordinal)) return Refuse(TrackedReturnRefusal.LineageRequired);
        if (fact.CustomerId != request.CustomerId) return Refuse(TrackedReturnRefusal.NotDispatchedToCustomer);
        if (request.Kind == TrackingKind.Serial && request.Quantity != 1m) return Refuse(TrackedReturnRefusal.SerialQuantityMustBeOne);
        if (fact.ReturnedQuantity < 0m || request.Quantity > fact.DispatchedQuantity - fact.ReturnedQuantity) return Refuse(TrackedReturnRefusal.QuantityExceedsDispatched);
        var operative = TrackingExpiry.OperativeDate(request.ReturnDate, request.PostedAtUtc);
        if (TrackingExpiry.IsExpired(fact.Expiry, operative)) return Refuse(TrackedReturnRefusal.ReceiptExpired);
        return new(true, null, ReturnDisposition.Saleable);
    }
}
