using Hasm.Infrastructure.Inventory.Reservations;

namespace Hasm.Infrastructure.Tests.Reservations;

/// <summary>N3-T3 (D-667): approval + release + reversal in ONE unit of work. Failure injected at every step leaves reservations unreleased, no approval row and no reversal. Fakes only; the real poster is Cloud.</summary>
public class ReservationApprovalAtomicityTests
{
    /// <summary>Test-only poster (production must not implement the interface): delegates to the D-667 sequence.</summary>
    private sealed class AtomicReservationReversalPoster(IAtomicReversalPort port) : IReservationReversalPoster
    {
        private readonly IAtomicReversalPort _p = port ?? throw new ArgumentNullException(nameof(port));
        public Task<bool> PostAsync(IReservationResolutionUnit unit, string reversalRef, Guid approvalId, Guid actor, CancellationToken ct) => AtomicReversalSequence.RunAsync(_p, unit, reversalRef, approvalId, actor, ct);
    }

    private readonly Guid _company = Guid.NewGuid(), _maker = Guid.NewGuid(), _checker = Guid.NewGuid();
    private readonly FakeResolutionStore _s = new();
    private readonly FakeResolutionAccess _a = new();
    private readonly FakeAtomicPort _port;

    public ReservationApprovalAtomicityTests() => _port = new FakeAtomicPort(_s);

    private ReservationResolutionService Svc(IAtomicReversalPort? port = null) =>
        new(_s, _a, new ConstantReservationResolutionPolicy(), new ReservationResolutionGate(true), new AtomicReservationReversalPoster(port ?? _port));

    private async Task<ReservationResolution> Pending()
    {
        _a.Grant(_maker, ReservationResolutionPermissions.Request, _s.Wh); _a.Grant(_checker, ReservationResolutionPermissions.Approve, _s.Wh);
        _s.OnHandAfter = 7; var a = _s.Add(6); var b = _s.Add(4);
        return (await Svc().RequestAsync(_maker, _company, new ResolutionRequest(_s.RevRef, [a.Id, b.Id], "need"))).Value!;
    }

    private void AssertNoHalfState(ReservationResolution p)
    {
        Assert.All(_s.Rows.Values, x => Assert.Equal(ReservationStatus.Active, x.Status));
        Assert.Null(_s.Resolutions[p.Id].ApprovalId);
        Assert.DoesNotContain(_s.Audit, x => x.EventType is ReservationAuditEvents.Released or ReservationResolutionAuditEvents.Approved);
        Assert.Equal(0, _port.Committed);   // no reversal written
    }

    [Fact] public async Task Happy_path_locks_all_positions_before_posting_in_engine_order()
    {
        var p = await Pending();
        var other = (Wh: Guid.NewGuid(), Item: Guid.NewGuid());
        _port.Planned = [new(_s.Wh, _s.Item), new(other.Wh, other.Item), new(_s.Wh, _s.Item)];   // duplicate
        var r = await Svc().ApproveAsync(_checker, _company, p.Id);
        Assert.True(r.IsOk);
        Assert.Equal(["plan", "lock", "post"], _port.Steps);
        Assert.Equal(ReversalLockOrder.Order(_port.Planned), _port.LockedOrder);
        Assert.Equal(2, _port.LockedOrder.Count);
        Assert.Equal(_port.LockedOrder.OrderBy(x => x.WarehouseId).ThenBy(x => x.ItemId).ToList(), _port.LockedOrder);
        Assert.Equal(1, _port.Committed);
        Assert.All(_s.Rows.Values, x => Assert.Equal(ReservationStatus.Released, x.Status));
    }

    [Fact] public async Task Plan_throws_leaves_no_half_state()
    {
        var p = await Pending(); _port.FailAt = "plan";
        await Assert.ThrowsAsync<InvalidOperationException>(() => Svc().ApproveAsync(_checker, _company, p.Id));
        AssertNoHalfState(p);
    }

    [Fact] public async Task Lock_throws_leaves_no_half_state()
    {
        var p = await Pending(); _port.FailAt = "lock";
        await Assert.ThrowsAsync<InvalidOperationException>(() => Svc().ApproveAsync(_checker, _company, p.Id));
        AssertNoHalfState(p); Assert.DoesNotContain("post", _port.Steps);
    }

    [Fact] public async Task Post_throws_after_releases_rolls_them_back()
    {
        var p = await Pending(); _port.FailAt = "post";
        await Assert.ThrowsAsync<InvalidOperationException>(() => Svc().ApproveAsync(_checker, _company, p.Id));
        AssertNoHalfState(p);
        Assert.Equal(["approval", "release", "release"], _s.Events);   // the writes did happen inside the unit and were then undone
    }

    [Fact] public async Task Post_reports_impossible_aborts_unit_with_stable_code()
    {
        var p = await Pending(); _port.PostResult = false;
        var r = await Svc().ApproveAsync(_checker, _company, p.Id);
        Assert.Equal(ReservationResolutionCodes.ReversalNotPostable, r.Code);
        AssertNoHalfState(p);
    }

    [Fact] public async Task Empty_plan_is_refused_without_locking_or_posting()
    {
        var p = await Pending(); _port.Planned = [];
        Assert.Equal(ReservationResolutionCodes.ReversalNotPostable, (await Svc().ApproveAsync(_checker, _company, p.Id)).Code);
        Assert.Equal(["plan"], _port.Steps); AssertNoHalfState(p);
    }

    [Fact] public async Task Writing_to_a_position_not_locked_up_front_aborts_the_unit()
    {
        var p = await Pending(); _port.TouchExtra = new ReversalPosition(Guid.NewGuid(), Guid.NewGuid());
        await Assert.ThrowsAsync<ReversalLockViolationException>(() => Svc().ApproveAsync(_checker, _company, p.Id));
        AssertNoHalfState(p);
    }

    [Fact] public async Task Null_port_result_aborts_the_unit()
    {
        var p = await Pending(); _port.NullResult = true;
        await Assert.ThrowsAsync<ReversalLockViolationException>(() => Svc().ApproveAsync(_checker, _company, p.Id));
        AssertNoHalfState(p);
    }

    [Theory]
    [InlineData(0)] [InlineData(1)]
    public async Task Release_failure_at_each_row_leaves_no_half_state_and_no_reversal(int failAfter)
    {
        var p = await Pending(); _s.FailReleaseAfter = failAfter;
        await Assert.ThrowsAsync<InvalidOperationException>(() => Svc().ApproveAsync(_checker, _company, p.Id));
        AssertNoHalfState(p); Assert.Empty(_port.Steps);   // the reversal is never planned before every release succeeded
    }

    [Fact] public async Task Retry_after_a_rolled_back_attempt_succeeds_exactly_once()
    {
        var p = await Pending(); _port.FailAt = "post";
        await Assert.ThrowsAsync<InvalidOperationException>(() => Svc().ApproveAsync(_checker, _company, p.Id));
        _port.FailAt = null;
        Assert.True((await Svc().ApproveAsync(_checker, _company, p.Id)).IsOk);
        Assert.Equal(1, _port.Committed);
        Assert.Equal(NotPendingCode, (await Svc().ApproveAsync(_checker, _company, p.Id)).Code);
        Assert.Equal(1, _port.Committed);   // the replay wrote no second reversal
    }

    private const string NotPendingCode = ReservationResolutionCodes.NotPending;

    [Fact] public void Missing_port_throws() => Assert.Throws<ArgumentNullException>(() => new AtomicReservationReversalPoster(null!));

    [Fact] public void Lock_order_is_warehouse_then_item_and_deduplicated()
    {
        var w1 = new Guid("00000000-0000-0000-0000-000000000001"); var w2 = new Guid("00000000-0000-0000-0000-000000000002");
        var i1 = new Guid("00000000-0000-0000-0000-00000000000a"); var i2 = new Guid("00000000-0000-0000-0000-00000000000b");
        var ordered = ReversalLockOrder.Order([new(w2, i1), new(w1, i2), new(w1, i1), new(w2, i1)]);
        Assert.Equal(new[] { new ReversalPosition(w1, i1), new ReversalPosition(w1, i2), new ReversalPosition(w2, i1) }, ordered.ToArray());
    }

    private sealed class FakeAtomicPort(FakeResolutionStore s) : IAtomicReversalPort
    {
        public List<string> Steps = []; public IReadOnlyList<ReversalPosition>? Planned; public IReadOnlyList<ReversalPosition> LockedOrder = [];
        public string? FailAt; public bool PostResult = true, NullResult; public ReversalPosition? TouchExtra; public int Committed;

        public Task<IReadOnlyList<ReversalPosition>> PlanPositionsAsync(IReservationResolutionUnit unit, string reversalRef, CancellationToken ct)
        {
            Steps.Add("plan"); if (FailAt == "plan") throw new InvalidOperationException("plan failed");
            return Task.FromResult(Planned ?? [new ReversalPosition(s.Wh, s.Item)]);
        }
        public Task LockPositionsAsync(IReservationResolutionUnit unit, IReadOnlyList<ReversalPosition> orderedPositions, CancellationToken ct)
        {
            Steps.Add("lock"); if (FailAt == "lock") throw new InvalidOperationException("lock failed");
            LockedOrder = orderedPositions; return Task.CompletedTask;
        }
        public Task<ReversalPostResult> PostReversalAsync(IReservationResolutionUnit unit, string reversalRef, Guid approvalId, Guid actor, CancellationToken ct)
        {
            Steps.Add("post"); if (FailAt == "post") throw new InvalidOperationException("post failed");
            if (NullResult) return Task.FromResult<ReversalPostResult>(null!);
            var touched = LockedOrder.ToList(); if (TouchExtra is { } x) touched.Add(x);
            if (PostResult && TouchExtra is null) Committed++;   // counted only when the whole unit can commit; rolled back units abort via exception below
            return Task.FromResult(new ReversalPostResult(PostResult, touched));
        }
    }
}
