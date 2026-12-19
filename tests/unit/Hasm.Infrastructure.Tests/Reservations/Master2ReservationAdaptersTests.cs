using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.Inventory.Reservations;

namespace Hasm.Infrastructure.Tests.Reservations;

/// <summary>M2-RES-01 and M2-RES-03 LOCAL EVIDENCE: read-only adapters over the existing minimum-stock service boundary and the reservation store port, tested with fakes at those boundaries. Nothing is wired or registered.</summary>
public class Master2ReservationAdaptersTests
{
    private static readonly Guid Co = Guid.NewGuid(), Item = Guid.NewGuid(), Wh = Guid.NewGuid();
    private static readonly DateTimeOffset T = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);

    private static MinStockView View(Guid item, Guid wh, decimal min) =>
        new(item, "I", wh, "W", "pcs", min, 1, T, T);

    private sealed class Lister(Func<IReadOnlyList<MinStockView>> rows, long? total = null)
    {
        public List<(Guid Company, Guid[] Visible, Guid? Item, Guid? Wh, int Offset, int Limit)> Calls = [];
        public Task<MinStockPage> List(Guid c, IReadOnlyCollection<Guid> vis, Guid? i, Guid? w, int o, int l, CancellationToken ct)
        {
            Calls.Add((c, [.. vis], i, w, o, l)); var r = rows();
            return Task.FromResult(new MinStockPage(r, total ?? r.Count));
        }
    }

    [Fact]
    public async Task Minimum_is_company_bound_one_pair_lookup_with_only_the_requested_warehouse()
    {
        var l = new Lister(() => [View(Item, Wh, 5m)]);
        var a = new Master2ReservationMinimumAdapter(Co, l.List);
        Assert.Equal(5m, await a.MinimumAsync(Item, Wh, default));
        var c = Assert.Single(l.Calls);
        Assert.Equal(Co, c.Company); Assert.Equal([Wh], c.Visible); Assert.Equal((Item, Wh), (c.Item, c.Wh));
    }

    [Fact]
    public async Task No_configured_minimum_is_null_never_a_fabricated_zero_and_no_lookup_for_an_empty_pair()
    {
        var l = new Lister(() => []);
        var a = new Master2ReservationMinimumAdapter(Co, l.List);
        Assert.Null(await a.MinimumAsync(Item, Wh, default));
        Assert.Null(await a.MinimumAsync(Guid.Empty, Wh, default));
        Assert.Null(await a.MinimumAsync(Item, Guid.Empty, default));
        Assert.Single(l.Calls);   // the two empty pairs never reached the service
    }

    [Fact]
    public async Task An_untrustworthy_answer_fails_closed()
    {
        var other = Guid.NewGuid();
        var a1 = new Master2ReservationMinimumAdapter(Co, new Lister(() => [View(other, Wh, 3m)]).List);                        // row of another item
        var a2 = new Master2ReservationMinimumAdapter(Co, new Lister(() => [View(Item, Wh, 3m), View(Item, Wh, 4m)]).List);     // two rows for one pair
        var a3 = new Master2ReservationMinimumAdapter(Co, new Lister(() => [View(Item, Wh, 3m)], total: 2).List);               // total says more
        foreach (var a in new[] { a1, a2, a3 })
            Assert.Equal(Master2ReservationMinimumAdapter.AmbiguousAnswer, (await Assert.ThrowsAsync<InvalidOperationException>(() => a.MinimumAsync(Item, Wh, default))).Message);
        Assert.Throws<ArgumentException>(() => new Master2ReservationMinimumAdapter(Guid.Empty, new Lister(() => []).List));
    }

    private sealed class Store(Func<int, ReservationPage> page) : IReservationStore
    {
        public List<(Guid[] Visible, Guid? Item, Guid? Wh, bool ActiveOnly, int Offset, int Limit)> Calls = [];
        public Task<ReservationPage> ListAsync(IReadOnlyCollection<Guid> v, Guid? i, Guid? w, bool a, int o, int l, CancellationToken ct) { Calls.Add(([.. v], i, w, a, o, l)); return Task.FromResult(page(Calls.Count - 1)); }
        public Task<T> WithPositionLockAsync<T>(Guid i, Guid w, Func<IReservationPosition, Task<T>> work, CancellationToken ct) => throw new NotSupportedException("write path");
        public Task<StockReservation?> GetAsync(Guid id, CancellationToken ct) => throw new NotSupportedException();
        public Task<AvailableStockView> ReadAvailableAsync(Guid i, Guid w, CancellationToken ct) => throw new NotSupportedException();
        public Task<StockReservation?> ReleaseIfActiveAsync(Guid id, Guid actor, string reason, ReservationAuditEntry audit, CancellationToken ct) => throw new NotSupportedException("write path");
    }

    private static StockReservation R(Guid wh, ReservationStatus s = ReservationStatus.Active, int hours = 1) =>
        new(Guid.NewGuid(), Guid.NewGuid(), wh, 1m, s, null, "r", Guid.NewGuid(), T.AddDays(-1), T.AddHours(hours), null, null, null, null, null, 1);

    private sealed class Clock(DateTimeOffset now) : TimeProvider { public override DateTimeOffset GetUtcNow() => now; }
    private static Master2ReservationWarehouseGuard Guard(IReservationStore s) => new(s, new Clock(T));

    [Fact]
    public async Task An_active_holding_reservation_refuses_with_code_and_count_and_only_that_warehouse_is_read()
    {
        var s = new Store(_ => new ReservationPage([R(Wh), R(Wh), R(Wh, ReservationStatus.Released)], 3));
        var v = await Guard(s).CheckAsync(Wh);
        Assert.False(v.Allowed); Assert.Equal(ReservationWarehouseDeactivationCheck.HasActiveReservations, v.Code); Assert.Equal(2, v.HoldingCount);
        var c = Assert.Single(s.Calls);
        Assert.Equal([Wh], c.Visible); Assert.Equal(Wh, c.Wh); Assert.False(c.ActiveOnly);   // all rows are read, the pure check applies the injected instant
    }

    [Fact]
    public async Task Expired_released_and_consumed_reservations_do_not_block_and_the_instant_is_the_injected_one()
    {
        var rows = new[] { R(Wh, hours: 0), R(Wh, hours: -3), R(Wh, ReservationStatus.Released), R(Wh, ReservationStatus.Expired), R(Wh, ReservationStatus.Consumed) };
        Assert.True((await Guard(new Store(_ => new ReservationPage(rows, rows.Length))).CheckAsync(Wh)).Allowed);
        var later = new Master2ReservationWarehouseGuard(new Store(_ => new ReservationPage([R(Wh, hours: 1)], 1)), new Clock(T.AddHours(2)));
        Assert.True((await later.CheckAsync(Wh)).Allowed);   // the same row has expired at the injected instant
        Assert.True((await Guard(new Store(_ => new ReservationPage([], 0))).CheckAsync(Wh)).Allowed);
    }

    [Fact]
    public async Task A_holding_reservation_on_a_later_page_is_found()
    {
        var first = Enumerable.Range(0, Master2ReservationWarehouseGuard.PageSize).Select(_ => R(Wh, ReservationStatus.Released)).ToList();
        var s = new Store(i => i == 0 ? new ReservationPage(first, first.Count + 1) : new ReservationPage([R(Wh)], first.Count + 1));
        var v = await Guard(s).CheckAsync(Wh);
        Assert.False(v.Allowed); Assert.Equal(1, v.HoldingCount); Assert.Equal(2, s.Calls.Count); Assert.Equal(Master2ReservationWarehouseGuard.PageSize, s.Calls[1].Offset);
    }

    [Fact]
    public async Task A_store_failure_a_malformed_page_an_unbounded_listing_or_an_empty_warehouse_id_refuses_and_never_allows()
    {
        var failing = new Store(_ => throw new InvalidOperationException("secret connection detail"));
        var v = await Guard(failing).CheckAsync(Wh);
        Assert.False(v.Allowed); Assert.Equal(Master2ReservationWarehouseGuard.CheckUnavailable, v.Code);
        Assert.False((await Guard(new Store(_ => new ReservationPage(null!, 0))).CheckAsync(Wh)).Allowed);
        var endless = new Store(_ => new ReservationPage([R(Wh, ReservationStatus.Released)], long.MaxValue));
        Assert.Equal(Master2ReservationWarehouseGuard.CheckUnavailable, (await Guard(endless).CheckAsync(Wh)).Code);
        Assert.Equal(Master2ReservationWarehouseGuard.MaxPages, endless.Calls.Count);
        Assert.False((await Guard(new Store(_ => new ReservationPage([], 0))).CheckAsync(Guid.Empty)).Allowed);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Guard(new Store(_ => throw new OperationCanceledException())).CheckAsync(Wh));
    }
}
