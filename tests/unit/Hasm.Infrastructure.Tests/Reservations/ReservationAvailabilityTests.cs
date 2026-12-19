using Hasm.Infrastructure.Inventory.Reservations;

namespace Hasm.Infrastructure.Tests.Reservations;

public class ReservationAvailabilityTests
{
    private static readonly DateTimeOffset T = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
    private static StockReservation R(decimal q, ReservationStatus s = ReservationStatus.Active, int hours = 1) =>
        new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), q, s, null, "r", Guid.NewGuid(), T, T.AddHours(hours), null, null, null, null, null, 1);

    [Fact] public void No_reservations_available_equals_onhand() { var r = ReservationAvailability.Compute(10m, [], T); Assert.Equal(10m, r.Available); Assert.False(r.R1Violated); }
    [Fact] public void Holding_reservations_are_subtracted() { var r = ReservationAvailability.Compute(10m, [R(3m), R(2m)], T); Assert.Equal(5m, r.Available); Assert.Equal(5m, r.Reserved); }
    [Fact] public void Boundary_equality_is_expired() { var r = ReservationAvailability.Compute(10m, [R(3m, hours: 0)], T); Assert.Equal(0m, r.Reserved); Assert.Equal(10m, r.Available); }
    [Fact] public void Expired_by_time_is_excluded() { Assert.Equal(10m, ReservationAvailability.Compute(10m, [R(3m, hours: -1)], T).Available); }
    [Theory] [InlineData(ReservationStatus.Released)] [InlineData(ReservationStatus.Expired)] [InlineData(ReservationStatus.Consumed)]
    public void Non_active_rows_are_excluded(ReservationStatus s) { Assert.Equal(10m, ReservationAvailability.Compute(10m, [R(3m, s)], T).Available); }
    [Fact] public void R1_violation_is_flagged_and_available_is_zero() { var r = ReservationAvailability.Compute(2m, [R(3m)], T); Assert.True(r.R1Violated); Assert.Equal(0m, r.Available); Assert.Equal(3m, r.Reserved); }
    [Fact] public void Exact_equality_is_not_a_violation() { var r = ReservationAvailability.Compute(3m, [R(3m)], T); Assert.False(r.R1Violated); Assert.Equal(0m, r.Available); }
    [Fact] public void Precision_28_10_is_preserved() { var r = ReservationAvailability.Compute(1234567890.1234567891m, [R(0.0000000001m)], T); Assert.Equal(1234567890.1234567890m, r.Available); }
    [Fact] public void Null_reservations_refused() { Assert.Throws<ArgumentNullException>(() => ReservationAvailability.Compute(1m, null!, T)); }

    [Fact]
    public void Randomized_matches_naive_loop()
    {
        var rnd = new Random(20261215);
        for (var n = 0; n < 200; n++)
        {
            var rows = Enumerable.Range(0, rnd.Next(0, 12)).Select(_ => R(rnd.Next(1, 100000) / 1000m, (ReservationStatus)rnd.Next(0, 4), rnd.Next(-2, 3))).ToList();
            var onHand = rnd.Next(0, 300000) / 1000m;
            decimal sum = 0; foreach (var x in rows) if (x.Status == ReservationStatus.Active && x.ExpiresAtUtc > T) sum += x.Quantity;
            var res = ReservationAvailability.Compute(onHand, rows, T);
            Assert.Equal(Math.Max(0m, onHand - sum), res.Available);
            Assert.Equal(sum > onHand, res.R1Violated);
        }
    }
}
