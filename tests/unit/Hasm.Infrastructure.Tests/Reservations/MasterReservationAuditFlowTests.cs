using Hasm.Infrastructure.Inventory.Reservations;

namespace Hasm.Infrastructure.Tests.Reservations;

/// <summary>M-RES-07: the B2 audit-detail formatter inside the real service/transaction contract. Event numbers and the warehouse-scope suffix are unchanged.</summary>
public class MasterReservationAuditFlowTests
{
    private static readonly Guid Co = Guid.NewGuid(), U = Guid.NewGuid(), W = Guid.NewGuid(), I = Guid.NewGuid();
    private readonly DateTimeOffset _now = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
    private readonly InMemoryReservationStore _store;
    private readonly ReservationService _svc;

    public MasterReservationAuditFlowTests()
    {
        _store = new InMemoryReservationStore(() => _now);
        _store.SetWarehouse(W, true); _store.SetItem(I, new ItemFacts(true, true, false, false)); _store.SetOnHand(I, W, 100m);
        var access = new MasterResAccess(); foreach (var c in new[] { ReservationPermissions.Create, ReservationPermissions.View, ReservationPermissions.Release }) access.Grant(U, c, W);
        _svc = new ReservationService(_store, access, new ConstantReservationPolicy(), new ReservationGate(true));
    }

    [Fact] public async Task Event_numbers_are_the_established_ones()
    {
        Assert.Equal((short)1134, ReservationAuditEvents.Created); Assert.Equal((short)1135, ReservationAuditEvents.Released);
        Assert.Equal((short)1136, ReservationResolutionAuditEvents.Requested); Assert.Equal((short)1137, ReservationResolutionAuditEvents.Approved);
        await Task.CompletedTask;
    }

    [Fact] public async Task Create_writes_one_event_whose_detail_is_the_formatter_text_plus_the_scope_suffix()
    {
        var r = (await _svc.CreateAsync(U, Co, new ReservationRequest(I, W, 2.5m, null, "hold", 2m, null))).Value!;
        var e = Assert.Single(_store.AuditLog);
        Assert.Equal(ReservationAuditEvents.Created, e.EventType); Assert.Equal(U, e.ActorUserId); Assert.Equal(r.Id, e.SubjectId);
        Assert.Equal(ReservationAuditDetails.Created(I, W, 2.5m, r.ExpiresAtUtc) + $" (warehouse {W})", e.Detail);
        Assert.Contains($"item={I} warehouse={W} qty=2.5 expires=2026-12-15T12:00:00.0000000Z", e.Detail);
    }

    [Fact] public async Task Release_detail_is_deterministic_sanitised_and_bounded_and_carries_no_free_secret_channel()
    {
        var r = (await _svc.CreateAsync(U, Co, new ReservationRequest(I, W, 1m, null, "hold", null, null))).Value!;
        var evil = "done" + (char)0x202E + "evil" + (char)0x200B + "\n" + new string('x', 400);
        await _svc.ReleaseAsync(U, Co, r.Id, evil);
        var e = _store.AuditLog.Single(a => a.EventType == ReservationAuditEvents.Released);
        Assert.Equal(ReservationAuditDetails.Released(r.Id, W, evil) + $" (warehouse {W})", e.Detail);
        // ordinal on purpose: a culture-sensitive Contains treats these zero-weight characters as empty
        Assert.DoesNotContain(e.Detail, ch => ch is (char)0x202E or (char)0x200B or '\n' or '\r');
        Assert.True(e.Detail.Length < 400);   // the reason is capped at 200 characters
        Assert.Equal(e.Detail, ReservationAuditDetails.Released(r.Id, W, evil) + $" (warehouse {W})");   // same input, same text
    }

    [Fact] public async Task Replay_and_a_noop_release_add_no_second_event_and_a_failed_create_leaves_none()
    {
        var req = new ReservationRequest(I, W, 1m, null, "hold", null, "key-1");
        await _svc.CreateAsync(U, Co, req); await _svc.CreateAsync(U, Co, req);   // idempotent replay
        Assert.Single(_store.AuditLog); Assert.Equal(1, _store.RowCount);
        var id = _store.AuditLog[0].SubjectId;
        await _svc.ReleaseAsync(U, Co, id, "a"); await _svc.ReleaseAsync(U, Co, id, "b");
        Assert.Equal(2, _store.AuditLog.Count);
        var refused = await _svc.CreateAsync(U, Co, new ReservationRequest(I, W, 1000m, null, "too much", null, null));
        Assert.Equal(ReservationCodes.InsufficientAvailable, refused.Code);
        Assert.Equal(2, _store.AuditLog.Count); Assert.Equal(1, _store.RowCount);   // state and audit move together
    }

    [Fact] public async Task State_and_audit_roll_back_together_when_the_unit_throws()
    {
        var failing = new InMemoryReservationStore(() => _now);
        failing.SetWarehouse(W, true); failing.SetItem(I, new ItemFacts(true, true, false, false)); failing.SetOnHand(I, W, 100m);
        await Assert.ThrowsAsync<InvalidOperationException>(() => failing.WithPositionLockAsync<bool>(I, W, async pos =>
        {
            var row = new StockReservation(Guid.NewGuid(), I, W, 1m, ReservationStatus.Active, null, "r", U, pos.NowUtc, pos.NowUtc.AddHours(1), null, null, null, null, null, 1);
            await pos.InsertAsync(row, new ReservationAuditEntry(ReservationAuditEvents.Created, U, row.Id, "x"), default);
            throw new InvalidOperationException("boom");
        }, default));
        Assert.Equal(0, failing.RowCount); Assert.Empty(failing.AuditLog);
    }
}
