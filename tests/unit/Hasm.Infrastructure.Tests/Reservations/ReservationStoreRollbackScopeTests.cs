using Hasm.Infrastructure.Inventory.Reservations;

namespace Hasm.Infrastructure.Tests.Reservations;

/// <summary>Review M-1 (LB-NEXT Batch 1): a failing unit of work undoes only what that unit wrote, never another position's commit, release or audit entry committed meanwhile.</summary>
public class ReservationStoreRollbackScopeTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
    private readonly Guid _user = Guid.NewGuid(), _itemA = Guid.NewGuid(), _itemB = Guid.NewGuid(), _wh = Guid.NewGuid();
    private readonly InMemoryReservationStore _s;

    public ReservationStoreRollbackScopeTests()
    {
        _s = new InMemoryReservationStore(() => T0);
        _s.SetWarehouse(_wh, true);
        foreach (var i in new[] { _itemA, _itemB }) { _s.SetItem(i, new ItemFacts(true, true, false, false)); _s.SetOnHand(i, _wh, 10); }
    }

    private StockReservation Row(Guid item) => new(Guid.NewGuid(), item, _wh, 1, ReservationStatus.Active, null, "r", _user, T0, T0.AddHours(5), null, null, null, null, null, 1);
    private ReservationAuditEntry Audit(StockReservation r) => new(ReservationAuditEvents.Created, _user, r.Id, "x");

    [Fact] public async Task A_failing_unit_on_one_position_keeps_a_concurrent_commit_on_another_position()
    {
        var gate = new TaskCompletionSource(); var inA = new TaskCompletionSource();
        var own = Row(_itemA); var other = Row(_itemB);
        var failing = _s.WithPositionLockAsync<bool>(_itemA, _wh, async p =>
        {
            await p.InsertAsync(own, Audit(own), default);
            inA.SetResult(); await gate.Task;
            throw new InvalidOperationException("boom");
        }, default);
        await inA.Task;
        // the other position commits while A's unit is still open
        await _s.WithPositionLockAsync(_itemB, _wh, p => p.InsertAsync(other, Audit(other), default), default);
        gate.SetResult();
        await Assert.ThrowsAsync<InvalidOperationException>(() => failing);

        Assert.Null(await _s.GetAsync(own.Id, default));          // its own write is undone
        Assert.NotNull(await _s.GetAsync(other.Id, default));     // the other position's commit survives
        Assert.Equal(other.Id, Assert.Single(_s.AuditLog).SubjectId);
    }

    [Fact] public async Task A_failing_unit_keeps_a_release_committed_meanwhile()
    {
        var seeded = Row(_itemB);
        await _s.WithPositionLockAsync(_itemB, _wh, p => p.InsertAsync(seeded, Audit(seeded), default), default);
        var gate = new TaskCompletionSource(); var inA = new TaskCompletionSource();
        var failing = _s.WithPositionLockAsync<bool>(_itemA, _wh, async p => { inA.SetResult(); await gate.Task; throw new InvalidOperationException("boom"); }, default);
        await inA.Task;
        var released = await _s.ReleaseIfActiveAsync(seeded.Id, _user, "done", new ReservationAuditEntry(ReservationAuditEvents.Released, _user, seeded.Id, "x"), default);
        Assert.NotNull(released);
        gate.SetResult();
        await Assert.ThrowsAsync<InvalidOperationException>(() => failing);

        Assert.Equal(ReservationStatus.Released, (await _s.GetAsync(seeded.Id, default))!.Status);
        Assert.Equal(2, _s.AuditLog.Count);
    }

    [Fact] public async Task A_failing_unit_alone_still_leaves_nothing()
    {
        var r = Row(_itemA);
        await Assert.ThrowsAsync<InvalidOperationException>(() => _s.WithPositionLockAsync<bool>(_itemA, _wh, async p => { await p.InsertAsync(r, Audit(r), default); throw new InvalidOperationException(); }, default));
        Assert.Equal(0, _s.RowCount); Assert.Empty(_s.AuditLog);
    }
}
