using Hasm.Infrastructure.Inventory.Reservations;

namespace Hasm.Infrastructure.Tests.Reservations;

public class ReservationSummaryProjectionTests
{
    private static readonly Guid I = Guid.NewGuid(), W = Guid.NewGuid();
    private static ReservationSummaryRow One(decimal onHand, decimal reserved, decimal? min) =>
        ReservationSummaryProjection.Project([new AvailableStockView(I, W, onHand, reserved, onHand - reserved)], (_, _) => min).Single();

    [Fact] public void Shape_carries_all_three_quantities() { var r = One(10m, 4m, 5m); Assert.Equal(10m, r.OnHand); Assert.Equal(4m, r.Reserved); Assert.Equal(6m, r.Available); }
    [Fact] public void Flag_on_onhand_below_minimum() { Assert.True(One(4m, 0m, 5m).LowStock); }
    [Fact] public void Flag_off_at_minimum() { Assert.False(One(5m, 0m, 5m).LowStock); }
    [Fact] public void Reservations_do_not_change_flag() { Assert.Equal(One(10m, 0m, 5m).LowStock, One(10m, 9m, 5m).LowStock); Assert.False(One(10m, 9m, 5m).LowStock); }
    [Fact] public void Mutation_proof_available_based_flag_would_differ() { var r = One(10m, 9m, 5m); Assert.True(r.Available < 5m); Assert.False(r.LowStock); }
    [Fact] public void Null_minimum_has_no_flag() { Assert.Null(One(0m, 0m, null).LowStock); }
    [Fact] public void Rows_ordered_deterministically() { var a = new Guid(1, 0, 0, new byte[8]); var b = new Guid(2, 0, 0, new byte[8]); var p = ReservationSummaryProjection.Project([new(b, W, 1, 0, 1), new(a, W, 1, 0, 1)], (_, _) => null); Assert.Equal(a, p[0].ItemId); }
}
