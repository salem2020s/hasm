namespace Hasm.Infrastructure.Inventory.Reservations;

/// <summary>Expiry housekeeping plan: ids to mark expired (ascending, lock order), and how many due rows remain beyond the batch.</summary>
public sealed record ReservationExpiryPlan(IReadOnlyList<Guid> ReservationIds, int Remainder);

/// <summary>
/// B2-RES-2: pure planner of the OPTIONAL expiry housekeeping (contract 4.3 / section 6). Classification only: the 0078 candidate trigger permits status 2 only at or after expires_at, but
/// runtime privileges are not granted by the candidate (see docs/evidence/lb-next/n3b/PROGRESS.md), so this planner performs no write. Expiry is derived (<see cref="StockReservation.Holds"/>) and needs no job.
/// </summary>
public static class ReservationExpiryPlanner
{
    public const int MaxBatch = 1000;
    public const string InvalidBatch = "reservation_expiry_batch_invalid";

    public static ReservationExpiryPlan Plan(IEnumerable<StockReservation> reservations, DateTimeOffset instant, int batchSize)
    {
        ArgumentNullException.ThrowIfNull(reservations);
        if (batchSize < 1 || batchSize > MaxBatch) throw new ArgumentOutOfRangeException(nameof(batchSize), InvalidBatch);
        var due = reservations.Where(r => r.Status == ReservationStatus.Active && r.ExpiresAtUtc <= instant).Select(r => r.Id).OrderBy(i => i).ToList();
        return new ReservationExpiryPlan(due.Take(batchSize).ToList(), Math.Max(0, due.Count - batchSize));
    }
}
