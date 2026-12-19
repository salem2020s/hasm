using Hasm.Infrastructure.Inventory.Reservations;

namespace Hasm.Infrastructure.Tests.Reservations;

public class ReservationExpiryPlannerTests
{
    private static readonly DateTimeOffset T = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
    private static StockReservation R(Guid id, ReservationStatus s = ReservationStatus.Active, int hours = -1) =>
        new(id, Guid.NewGuid(), Guid.NewGuid(), 1m, s, null, "r", Guid.NewGuid(), T.AddDays(-1), T.AddHours(hours), null, null, null, null, null, 1);
    private static Guid G(int n) => new(n, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);

    [Fact] public void Due_rows_ascending_by_id() { var p = ReservationExpiryPlanner.Plan([R(G(3)), R(G(1)), R(G(2))], T, 10); Assert.Equal([G(1), G(2), G(3)], p.ReservationIds); }
    [Fact] public void Boundary_equality_is_expired() { Assert.Single(ReservationExpiryPlanner.Plan([R(G(1), hours: 0)], T, 10).ReservationIds); }
    [Fact] public void Future_rows_not_planned() { Assert.Empty(ReservationExpiryPlanner.Plan([R(G(1), hours: 1)], T, 10).ReservationIds); }
    [Fact] public void Released_rows_never_touched() { Assert.Empty(ReservationExpiryPlanner.Plan([R(G(1), ReservationStatus.Released)], T, 10).ReservationIds); }
    [Fact] public void Batch_cap_reports_remainder() { var p = ReservationExpiryPlanner.Plan([R(G(1)), R(G(2)), R(G(3))], T, 2); Assert.Equal(2, p.ReservationIds.Count); Assert.Equal(1, p.Remainder); Assert.Equal(G(1), p.ReservationIds[0]); }
    [Fact]
    public void Idempotent_second_plan_over_result_is_empty()
    {
        var rows = new[] { R(G(1)), R(G(2)) };
        var p = ReservationExpiryPlanner.Plan(rows, T, 10);
        var after = rows.Select(r => p.ReservationIds.Contains(r.Id) ? r with { Status = ReservationStatus.Expired } : r).ToList();
        Assert.Empty(ReservationExpiryPlanner.Plan(after, T, 10).ReservationIds);
    }
    [Theory] [InlineData(0)] [InlineData(-1)] [InlineData(1001)]
    public void Batch_bounds_refused(int b) { Assert.Throws<ArgumentOutOfRangeException>(() => ReservationExpiryPlanner.Plan([], T, b)); }
}
