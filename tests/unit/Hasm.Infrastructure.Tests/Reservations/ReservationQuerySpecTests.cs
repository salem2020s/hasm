using Hasm.Infrastructure.Inventory.Reservations;

namespace Hasm.Infrastructure.Tests.Reservations;

public class ReservationQuerySpecTests
{
    private static readonly DateTimeOffset T = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
    private readonly Guid _a = Guid.NewGuid(), _b = Guid.NewGuid(), _c = Guid.NewGuid();
    private static StockReservation R(Guid wh, DateTimeOffset created, Guid? id = null, Guid? item = null, ReservationStatus s = ReservationStatus.Active) =>
        new(id ?? Guid.NewGuid(), item ?? Guid.NewGuid(), wh, 1m, s, null, "r", Guid.NewGuid(), created, T.AddDays(1), null, null, null, null, null, 1);

    [Fact] public void No_requested_warehouse_uses_permitted_set() { var q = ReservationQuerySpec.Build(new HashSet<Guid> { _a, _b }, null, null, false, 0, 10); Assert.Equal(2, q.EffectiveWarehouses.Count); }
    [Fact] public void Requested_inside_permitted_narrows() { var q = ReservationQuerySpec.Build(new HashSet<Guid> { _a, _b }, _a, null, false, 0, 10); Assert.Equal([_a], q.EffectiveWarehouses); }
    [Fact]
    public void Out_of_scope_warehouse_is_identical_to_empty_page()
    {
        var rows = new[] { R(_c, T) };
        var outside = ReservationQuerySpec.Apply(ReservationQuerySpec.Build(new HashSet<Guid> { _a }, _c, null, false, 0, 10), rows, T);
        var emptyPermitted = ReservationQuerySpec.Apply(ReservationQuerySpec.Build(new HashSet<Guid> { _a }, _a, null, false, 0, 10), rows, T);
        Assert.Empty(outside.Items); Assert.Equal(0, outside.Total); Assert.Equal(emptyPermitted.Total, outside.Total);
    }
    [Fact] public void Scope_applied_before_total() { var p = ReservationQuerySpec.Apply(ReservationQuerySpec.Build(new HashSet<Guid> { _a }, null, null, false, 0, 1), [R(_a, T), R(_b, T), R(_b, T)], T); Assert.Equal(1, p.Total); }
    [Fact] public void Order_created_descending_then_id()
    {
        var i1 = new Guid(1, 0, 0, new byte[8]); var i2 = new Guid(2, 0, 0, new byte[8]);
        var p = ReservationQuerySpec.Apply(ReservationQuerySpec.Build(new HashSet<Guid> { _a }, null, null, false, 0, 10), [R(_a, T, i2), R(_a, T.AddHours(1), Guid.NewGuid()), R(_a, T, i1)], T);
        Assert.Equal(i1, p.Items[1].Id); Assert.Equal(i2, p.Items[2].Id);
    }
    [Fact] public void Paging_window_with_stable_total() { var rows = Enumerable.Range(0, 5).Select(i => R(_a, T.AddMinutes(i))).ToList(); var p = ReservationQuerySpec.Apply(ReservationQuerySpec.Build(new HashSet<Guid> { _a }, null, null, false, 2, 2), rows, T); Assert.Equal(2, p.Items.Count); Assert.Equal(5, p.Total); }
    [Fact] public void Active_only_and_item_filters_compose() { var it = Guid.NewGuid(); var p = ReservationQuerySpec.Apply(ReservationQuerySpec.Build(new HashSet<Guid> { _a }, null, it, true, 0, 10), [R(_a, T, item: it), R(_a, T, item: it, s: ReservationStatus.Released), R(_a, T)], T); Assert.Equal(1, p.Total); }
    [Theory] [InlineData(-1, 10)] [InlineData(0, 0)] [InlineData(0, 201)]
    public void Bounds_refused(int off, int lim) { Assert.Throws<ArgumentOutOfRangeException>(() => ReservationQuerySpec.Build(new HashSet<Guid>(), null, null, false, off, lim)); }
    [Fact] public void Limit_max_accepted() { Assert.Equal(200, ReservationQuerySpec.Build(new HashSet<Guid>(), null, null, false, 0, 200).Limit); }
}
