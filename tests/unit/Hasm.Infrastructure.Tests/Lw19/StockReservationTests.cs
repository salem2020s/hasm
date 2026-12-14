using Hasm.Infrastructure.Inventory.Reservations;
using Xunit;

namespace Hasm.Infrastructure.Tests.Lw19;

public class StockReservationTests
{
    private sealed class Clock(DateTimeOffset t) : TimeProvider { public DateTimeOffset T = t; public override DateTimeOffset GetUtcNow() => T; }
    private static readonly Guid Item = Guid.NewGuid(), Wh = Guid.NewGuid(), U = Guid.NewGuid();
    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);
    private static ReservationRequest Req(decimal q = 5, string? key = null, TimeSpan? h = null) => new(Item, Wh, q, null, "hold", h, key);
    private static (StockReservationService s, InMemoryReservationStore st, Clock c) Make(bool on = true, decimal onHand = 10)
    {
        var st = new InMemoryReservationStore { OnHand = onHand }; var c = new Clock(T0);
        return (new StockReservationService(st, c, on), st, c);
    }

    [Fact]
    public async Task Gate_defaults_off_and_fails_closed()
    {
        var st = new InMemoryReservationStore { OnHand = 10 };
        var s = new StockReservationService(st, TimeProvider.System);
        Assert.Equal("reservations_not_enabled", (await s.CreateAsync(Req(), U, default)).Code);
        Assert.Equal("reservations_not_enabled", (await s.ReleaseAsync(Guid.NewGuid(), "x", U, default)).Code);
    }

    [Fact]
    public async Task Never_oversubscribes_and_release_frees_stock()
    {
        var (s, _, _) = Make();
        var a = await s.CreateAsync(Req(6), U, default);
        Assert.True(a.Ok);
        Assert.Equal("insufficient_available_stock", (await s.CreateAsync(Req(5), U, default)).Code);
        Assert.True((await s.CreateAsync(Req(4), U, default)).Ok);
        Assert.True((await s.ReleaseAsync(a.Reservation!.Id, "done", U, default)).Ok);
        Assert.True((await s.CreateAsync(Req(6), U, default)).Ok);
    }

    [Fact]
    public async Task Expiry_is_derived_with_boundary_equality_and_needs_no_job()
    {
        var (s, st, c) = Make(onHand: 5);
        Assert.True((await s.CreateAsync(Req(5, h: TimeSpan.FromHours(1)), U, default)).Ok);
        c.T = T0.AddHours(1).AddTicks(-1);
        Assert.Equal("insufficient_available_stock", (await s.CreateAsync(Req(1), U, default)).Code);
        c.T = T0.AddHours(1);   // boundary: expires_at > now is false
        Assert.True((await s.CreateAsync(Req(5), U, default)).Ok);
        Assert.Equal(2, (await st.ListAsync(Item, Wh, default)).Count);
    }

    [Fact]
    public async Task Fail_closed_preconditions()
    {
        var (s, st, _) = Make();
        Assert.Equal("quantity_invalid", (await s.CreateAsync(Req(0), U, default)).Code);
        Assert.Equal("expiry_invalid", (await s.CreateAsync(Req(1, h: TimeSpan.FromDays(31)), U, default)).Code);
        Assert.Equal("reason_required", (await s.CreateAsync(Req() with { Reason = " " }, U, default)).Code);
        st.Facts = new(true, true, true, false);
        Assert.Equal("tracking_reservation_not_supported", (await s.CreateAsync(Req(), U, default)).Code);
        st.Facts = new(true, true, false, true);
        Assert.Equal("negative_obligation_open", (await s.CreateAsync(Req(), U, default)).Code);
        st.Facts = new(true, false, false, false);
        Assert.Equal("item_not_reservable", (await s.CreateAsync(Req(), U, default)).Code);
        st.Facts = new(true, true, false, false); st.WarehouseActive = false;
        Assert.Equal("warehouse_not_active", (await s.CreateAsync(Req(), U, default)).Code);
    }

    [Fact]
    public async Task Idempotency_replays_same_content_and_refuses_other()
    {
        var (s, st, _) = Make();
        var a = await s.CreateAsync(Req(3, "k1"), U, default);
        var b = await s.CreateAsync(Req(3, "k1"), U, default);
        Assert.Equal(a.Reservation!.Id, b.Reservation!.Id);
        Assert.Equal("idempotency_key_reused", (await s.CreateAsync(Req(4, "k1"), U, default)).Code);
        Assert.Single(await st.ListAsync(Item, Wh, default));
    }

    [Fact]
    public async Task Release_is_idempotent_and_requires_reason()
    {
        var (s, _, _) = Make();
        var a = (await s.CreateAsync(Req(), U, default)).Reservation!;
        Assert.Equal("reason_required", (await s.ReleaseAsync(a.Id, null, U, default)).Code);
        var r1 = await s.ReleaseAsync(a.Id, "x", U, default);
        var r2 = await s.ReleaseAsync(a.Id, "y", Guid.NewGuid(), default);
        Assert.Equal(r1.Reservation!.ReleasedAtUtc, r2.Reservation!.ReleasedAtUtc);
        Assert.Equal("reservation_not_found", (await s.ReleaseAsync(Guid.NewGuid(), "x", U, default)).Code);
    }
}
