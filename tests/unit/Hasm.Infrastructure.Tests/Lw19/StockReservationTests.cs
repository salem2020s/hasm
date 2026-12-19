using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Inventory.Reservations;
using Hasm.Infrastructure.Tests.Reservations;
using Xunit;

namespace Hasm.Infrastructure.Tests.Lw19;

/// <summary>
/// Local V2 reservation scenarios (Lw19), adapted at integration to the Cloud reservation model (ReservationModel.cs, ReservationService, D-647/D-662):
/// the Local duplicate model was removed (CS0101), the intent of every Local test is kept and runs against the Cloud service with the Cloud test fakes.
/// Differences by design of the Cloud model: result type is ConfigResult, stable field codes replace the Local flat codes, release by another user needs the release code.
/// </summary>
public class StockReservationTests
{
    private static readonly Guid Item = Guid.NewGuid(), Wh = Guid.NewGuid(), U = Guid.NewGuid(), Company = Guid.NewGuid(), Other = Guid.NewGuid();
    private DateTimeOffset _now = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);
    private readonly FakeReservationStore _store;
    private readonly FakeAccess _access = new();

    public StockReservationTests()
    {
        _store = new FakeReservationStore(() => _now) { OnHand = 10m };
        _access.Grant(U, Wh, ReservationPermissions.View, ReservationPermissions.Create, ReservationPermissions.Release);
        _access.Grant(Other, Wh, ReservationPermissions.View, ReservationPermissions.Create, ReservationPermissions.Release);
    }

    private ReservationService Svc(bool on = true) => new(_store, _access, new ConstantReservationPolicy(), new ReservationGate(on));
    private static ReservationRequest Req(decimal q = 5, string? key = null, decimal? h = null) => new(Item, Wh, q, null, "hold", h, key);

    [Fact]
    public async Task Gate_defaults_off_and_fails_closed()
    {
        Assert.False(new ReservationGate().Enabled);
        Assert.Equal(ReservationCodes.NotEnabled, (await Svc(false).CreateAsync(U, Company, Req())).Code);
        Assert.Equal(ReservationCodes.NotEnabled, (await Svc(false).ReleaseAsync(U, Company, Guid.NewGuid(), "x")).Code);
    }

    [Fact]
    public async Task Never_oversubscribes_and_release_frees_stock()
    {
        var a = await Svc().CreateAsync(U, Company, Req(6));
        Assert.True(a.IsOk);
        Assert.Equal(ReservationCodes.InsufficientAvailable, (await Svc().CreateAsync(U, Company, Req(5))).Code);
        Assert.True((await Svc().CreateAsync(U, Company, Req(4))).IsOk);
        Assert.True((await Svc().ReleaseAsync(U, Company, a.Value!.Id, "done")).IsOk);
        Assert.True((await Svc().CreateAsync(U, Company, Req(6))).IsOk);
    }

    [Fact]
    public async Task Expiry_is_derived_with_boundary_equality_and_needs_no_job()
    {
        _store.OnHand = 5m;
        Assert.True((await Svc().CreateAsync(U, Company, Req(5, h: 1m))).IsOk);
        _now = _now.AddHours(1).AddTicks(-1);
        Assert.Equal(ReservationCodes.InsufficientAvailable, (await Svc().CreateAsync(U, Company, Req(1))).Code);
        _now = _now.AddTicks(1);   // boundary: expires_at > now is false
        Assert.True((await Svc().CreateAsync(U, Company, Req(5))).IsOk);
        Assert.Equal(2, _store.Rows.Count);
    }

    [Fact]
    public async Task Fail_closed_preconditions()
    {
        { var f = (await Svc().CreateAsync(U, Company, Req(0))).Fields![0]; Assert.Equal(("quantity", "invalid"), (f.Field, f.Code)); }
        { var f = (await Svc().CreateAsync(U, Company, Req(1, h: 31m * 24m))).Fields![0]; Assert.Equal(("hours", "expiry_invalid"), (f.Field, f.Code)); }
        { var f = (await Svc().CreateAsync(U, Company, Req() with { Reason = " " })).Fields![0]; Assert.Equal(("reason", "required"), (f.Field, f.Code)); }
        _store.Facts = new(true, true, true, false);
        Assert.Equal(ReservationCodes.TrackingNotSupported, (await Svc().CreateAsync(U, Company, Req())).Code);
        _store.Facts = new(true, true, false, true);
        Assert.Equal(ReservationCodes.NegativeObligationOpen, (await Svc().CreateAsync(U, Company, Req())).Code);
        _store.Facts = new(true, false, false, false);
        Assert.Equal(ReservationCodes.ItemNotReservable, (await Svc().CreateAsync(U, Company, Req())).Code);
        _store.Facts = new(true, true, false, false); _store.WarehouseActive = false;
        Assert.Equal(ReservationCodes.WarehouseNotActive, (await Svc().CreateAsync(U, Company, Req())).Code);
    }

    [Fact]
    public async Task Idempotency_replays_same_content_and_refuses_other()
    {
        var a = await Svc().CreateAsync(U, Company, Req(3, "k1"));
        var b = await Svc().CreateAsync(U, Company, Req(3, "k1"));
        Assert.Equal(a.Value!.Id, b.Value!.Id);
        Assert.Equal(ReservationCodes.IdempotencyKeyReused, (await Svc().CreateAsync(U, Company, Req(4, "k1"))).Code);
        Assert.Single(_store.Rows);
    }

    [Fact]
    public async Task Release_is_idempotent_and_requires_reason()
    {
        var a = (await Svc().CreateAsync(U, Company, Req())).Value!;
        { var f = (await Svc().ReleaseAsync(U, Company, a.Id, null)).Fields![0]; Assert.Equal(("reason", "required"), (f.Field, f.Code)); }
        var r1 = await Svc().ReleaseAsync(U, Company, a.Id, "x");
        var r2 = await Svc().ReleaseAsync(Other, Company, a.Id, "y");
        Assert.Equal(r1.Value!.ReleasedAtUtc, r2.Value!.ReleasedAtUtc);
        Assert.Equal(ReservationCodes.NotFound, (await Svc().ReleaseAsync(U, Company, Guid.NewGuid(), "x")).Code);
    }
}
