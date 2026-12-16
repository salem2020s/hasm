using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Inventory.Reservations;

namespace Hasm.Infrastructure.Tests.Reservations;

internal sealed class ResClock(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;
    public override DateTimeOffset GetUtcNow() => Now;
}

/// <summary>M-RES-03: release and the optional, caller-driven expiry housekeeping through the real service over the reference in-memory store (boundary equality, final states, scope, bounded batches). No PostgreSQL claim (N-1).</summary>
public class MasterReservationLifecycleTests
{
    private static readonly Guid Co = Guid.NewGuid(), Owner = Guid.NewGuid(), Releaser = Guid.NewGuid(), Outsider = Guid.NewGuid(), W1 = Guid.NewGuid(), W2 = Guid.NewGuid(), I1 = Guid.NewGuid();
    private readonly ResClock _clock = new(new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero));
    private readonly InMemoryReservationStore _store;
    private readonly MasterResAccess _access = new();
    private readonly ReservationService _svc;

    public MasterReservationLifecycleTests()
    {
        _store = new InMemoryReservationStore(() => _clock.Now);
        foreach (var w in new[] { W1, W2 }) { _store.SetWarehouse(w, true); _store.SetOnHand(I1, w, 1000m); }
        _store.SetItem(I1, new ItemFacts(true, true, false, false));
        foreach (var w in new[] { W1, W2 }) { _access.Grant(Owner, ReservationPermissions.Create, w); _access.Grant(Owner, ReservationPermissions.View, w); }
        _access.Grant(Releaser, ReservationPermissions.Release, W1); _access.Grant(Releaser, ReservationPermissions.View, W1, W2);
        _svc = new ReservationService(_store, _access, new ConstantReservationPolicy(), new ReservationGate(true), _store, _clock);
    }

    private async Task<StockReservation> Make(Guid wh, decimal hours = 1m, decimal qty = 1m) =>
        (await _svc.CreateAsync(Owner, Co, new ReservationRequest(I1, wh, qty, null, "r", hours, null))).Value!;

    [Fact] public async Task Expiry_boundary_equality_is_expired_and_before_the_boundary_is_not()
    {
        var r = await Make(W1, 1m);
        _clock.Now = r.ExpiresAtUtc.AddTicks(-1);
        Assert.Empty((await _svc.ExpireDueAsync(Releaser, Co, 10)).Value!.Expired);
        Assert.Equal(ReservationStatus.Active, (await _store.GetAsync(r.Id, default))!.Status);
        _clock.Now = r.ExpiresAtUtc;   // equality
        Assert.Equal([r.Id], (await _svc.ExpireDueAsync(Releaser, Co, 10)).Value!.Expired);
        Assert.Equal(ReservationStatus.Expired, (await _store.GetAsync(r.Id, default))!.Status);
    }

    [Fact] public async Task A_final_state_never_changes_release_returns_the_stored_state_and_a_second_expiry_does_nothing()
    {
        var a = await Make(W1); var b = await Make(W1);
        await _svc.ReleaseAsync(Releaser, Co, a.Id, "no longer needed");
        _clock.Now = a.ExpiresAtUtc.AddMinutes(1);
        var res = (await _svc.ExpireDueAsync(Releaser, Co, 10)).Value!;
        Assert.Equal([b.Id], res.Expired);   // the released row is not touched
        Assert.Equal(ReservationStatus.Released, (await _store.GetAsync(a.Id, default))!.Status);
        Assert.Empty((await _svc.ExpireDueAsync(Releaser, Co, 10)).Value!.Expired);
        var again = await _svc.ReleaseAsync(Releaser, Co, b.Id, "late");   // Expired is final: release is a no-op answering the stored state
        Assert.Equal(ReservationStatus.Expired, again.Value!.Status);
    }

    [Fact] public async Task Expiry_is_closed_unless_a_housekeeping_port_exists_and_needs_the_release_permission()
    {
        var closed = new ReservationService(_store, _access, new ConstantReservationPolicy(), new ReservationGate(true), null, _clock);
        Assert.Equal(ReservationService.ExpiryNotEnabled, (await closed.ExpireDueAsync(Releaser, Co, 10)).Code);
        Assert.Equal(ConfigStatus.Forbidden, (await _svc.ExpireDueAsync(Owner, Co, 10)).Status);   // create+view only
        Assert.Equal(ReservationCodes.NotEnabled, (await new ReservationService(_store, _access, new ConstantReservationPolicy(), new ReservationGate(), _store, _clock).ExpireDueAsync(Releaser, Co, 10)).Code);
        foreach (var bad in new[] { 0, -1, ReservationExpiryPlanner.MaxBatch + 1 }) Assert.Equal(ConfigStatus.Invalid, (await _svc.ExpireDueAsync(Releaser, Co, bad)).Status);
    }

    [Fact] public async Task Only_warehouses_the_caller_may_release_in_are_touched()
    {
        var mine = await Make(W1); var theirs = await Make(W2);
        _clock.Now = mine.ExpiresAtUtc.AddHours(1);
        Assert.Equal([mine.Id], (await _svc.ExpireDueAsync(Releaser, Co, 10)).Value!.Expired);
        Assert.Equal(ReservationStatus.Active, (await _store.GetAsync(theirs.Id, default))!.Status);   // derived expiry still applies to reads; no write happened
    }

    [Fact] public async Task The_batch_is_bounded_ascending_by_id_and_reports_the_remainder()
    {
        var rows = new List<StockReservation>(); for (var i = 0; i < 5; i++) rows.Add(await Make(W1));
        _clock.Now = rows[0].ExpiresAtUtc.AddMinutes(5);
        var first = (await _svc.ExpireDueAsync(Releaser, Co, 3)).Value!;
        Assert.Equal(3, first.Expired.Count); Assert.Equal(2, first.Remainder); Assert.Equal(first.Expired.Order(), first.Expired);
        Assert.Equal(rows.Select(r => r.Id).Order().Take(3), first.Expired);
        var second = (await _svc.ExpireDueAsync(Releaser, Co, 3)).Value!;
        Assert.Equal(2, second.Expired.Count); Assert.Equal(0, second.Remainder); Assert.False(second.ScanTruncated);
    }

    [Fact] public async Task The_store_clock_is_authoritative_a_skewed_application_clock_cannot_expire_a_row_early()
    {
        var r = await Make(W1);
        var skewed = new ReservationService(_store, _access, new ConstantReservationPolicy(), new ReservationGate(true), _store, new ResClock(r.ExpiresAtUtc.AddDays(1)));   // app clock far ahead
        var res = (await skewed.ExpireDueAsync(Releaser, Co, 10)).Value!;
        Assert.Empty(res.Expired);   // planner selected it, the store (not due at ITS instant) refused
        Assert.Equal(ReservationStatus.Active, (await _store.GetAsync(r.Id, default))!.Status);
    }

    [Fact] public async Task Release_needs_a_reason_the_release_code_or_creator_rights_and_hides_foreign_warehouses()
    {
        var r = await Make(W1);
        Assert.Equal(ConfigStatus.Invalid, (await _svc.ReleaseAsync(Releaser, Co, r.Id, " ")).Status);
        Assert.Equal(ConfigStatus.NotFound, (await _svc.ReleaseAsync(Outsider, Co, r.Id, "x")).Status);
        var by = (await _svc.ReleaseAsync(Owner, Co, r.Id, "mine")).Value!;   // creator with the create code
        Assert.Equal(ReservationStatus.Released, by.Status); Assert.Equal(Owner, by.ReleasedBy);
        Assert.Equal(2, by.Revision);
    }
}
