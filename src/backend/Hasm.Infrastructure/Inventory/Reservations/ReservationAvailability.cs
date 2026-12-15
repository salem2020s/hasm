namespace Hasm.Infrastructure.Inventory.Reservations;

/// <summary>Result of the single available-stock expression. <see cref="R1Violated"/> is true when the holding sum exceeds on-hand; <see cref="Available"/> is then 0 (the read model never shows below zero).</summary>
public sealed record ReservationAvailabilityResult(decimal OnHand, decimal Reserved, decimal Available, bool R1Violated);

/// <summary>
/// B2-RES-1: the single pure available-stock expression of the reservation contract (sections 4.3 and 5, invariant R1, Q-R6).
/// available = onHand - sum(quantity of reservations that hold at the instant). The instant is the store transaction instant, never a clock.
/// INERT: no store, no I/O.
/// </summary>
public static class ReservationAvailability
{
    public static ReservationAvailabilityResult Compute(decimal onHand, IEnumerable<StockReservation> reservations, DateTimeOffset instant)
    {
        ArgumentNullException.ThrowIfNull(reservations);
        decimal reserved = 0m;
        foreach (var r in reservations) if (r.Holds(instant)) reserved += r.Quantity;
        var raw = onHand - reserved;
        return new ReservationAvailabilityResult(onHand, reserved, raw < 0m ? 0m : raw, reserved > onHand);
    }
}
