using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Inventory.Reservations;

namespace Hasm.Infrastructure.Tests.Reservations;

/// <summary>In-memory store: a unit of work snapshots state and restores it when the work throws (stands in for the transaction rollback).</summary>
internal sealed class FakeResolutionStore : IReservationResolutionStore
{
    public Guid Item = Guid.NewGuid(), Wh = Guid.NewGuid(), Author = Guid.NewGuid(); public string RevRef = "REV-" + Guid.NewGuid().ToString("N");
    public bool PostOk = true; public int PostCalls; public List<string> Events = [];
    /// <summary>Makes the under-lock reads differ from the lock-free reads (a misbehaving store): the position of the locked resolution / reversal changes.</summary>
    public bool LockedResolutionOtherWarehouse, LockedReversalOtherItem;
    public bool ReversalExists = true;
    public decimal OnHandAfter;
    public DateTimeOffset Now = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
    public Dictionary<Guid, StockReservation> Rows = new();
    public Dictionary<Guid, ReservationResolution> Resolutions = new();
    public List<ReservationAuditEntry> Audit = [];
    public int Units, FailReleaseAfter = int.MaxValue;
    /// <summary>When false the store's own compare-and-set ignores status/revision, so the service's pre-checks are the only defence under test; LoseCas simulates a lost race on one row.</summary>
    public bool CasStrict = true; public HashSet<Guid> LoseCas = [];
    public List<int> UnitIds = [];

    public StockReservation Add(decimal qty, long rev = 1, ReservationStatus st = ReservationStatus.Active, TimeSpan? ttl = null)
    {
        var r = new StockReservation(Guid.NewGuid(), Item, Wh, qty, st, null, "r", Guid.NewGuid(), Now, Now + (ttl ?? TimeSpan.FromHours(5)), null, null, null, null, null, rev);
        Rows[r.Id] = r; return r;
    }
    public ReversalFacts? Rev() => ReversalExists ? new(RevRef, Item, Wh, Author) : null;
    public Task<ReversalFacts?> FindReversalAsync(string reversalRef, CancellationToken ct) => Task.FromResult(reversalRef == RevRef ? Rev() : null);
    public Task<ReservationResolution?> FindResolutionAsync(Guid id, CancellationToken ct) => Task.FromResult(Resolutions.GetValueOrDefault(id));

    public async Task<T> WithPositionLockAsync<T>(Guid itemId, Guid warehouseId, Func<IReservationResolutionUnit, Task<T>> work, CancellationToken ct)
    {
        var rows = new Dictionary<Guid, StockReservation>(Rows); var res = new Dictionary<Guid, ReservationResolution>(Resolutions); var aud = new List<ReservationAuditEntry>(Audit);
        var id = ++Units; UnitIds.Add(id);
        try { return await work(new Unit(this, id)); }
        catch { Rows = rows; Resolutions = res; Audit = aud; throw; }
    }

    private sealed class Unit(FakeResolutionStore s, int id) : IReservationResolutionUnit
    {
        private int _released;
        public int UnitId => id;
        public DateTimeOffset NowUtc => s.Now;
        public Task<ReversalFacts?> GetReversalAsync(string r, CancellationToken ct) => Task.FromResult(r == s.RevRef ? (s.Rev() is { } f && s.LockedReversalOtherItem ? f with { ItemId = Guid.NewGuid() } : s.Rev()) : null);
        public Task<decimal> ShortfallAsync(string r, CancellationToken ct) => Task.FromResult(s.Rows.Values.Where(x => x.Holds(s.Now)).Sum(x => x.Quantity) - s.OnHandAfter);
        public Task<IReadOnlyList<StockReservation>> LockReservationsAsync(IReadOnlyList<Guid> ids, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<StockReservation>>(ids.Where(s.Rows.ContainsKey).Select(i => s.Rows[i]).ToList());
        public Task<ReservationResolution?> GetResolutionAsync(Guid rid, CancellationToken ct) => Task.FromResult(s.Resolutions.GetValueOrDefault(rid) is { } r && s.LockedResolutionOtherWarehouse ? r with { WarehouseId = Guid.NewGuid() } : s.Resolutions.GetValueOrDefault(rid));
        public Task<bool> PendingRequestExistsAsync(string r, CancellationToken ct) => Task.FromResult(s.Resolutions.Values.Any(x => x.ReversalRef == r && x.ApprovalId is null));
        public Task InsertRequestAsync(ReservationResolution r, ReservationAuditEntry a, CancellationToken ct) { s.Resolutions[r.Id] = r; s.Audit.Add(a); return Task.CompletedTask; }
        public Task<bool> InsertApprovalAsync(Guid reqId, Guid approvalId, Guid approver, ReservationAuditEntry a, CancellationToken ct)
        {
            var r = s.Resolutions[reqId]; if (r.ApprovalId is not null) return Task.FromResult(false);
            s.Resolutions[reqId] = r with { ApprovalId = approvalId, ApprovedBy = approver, ApprovedAtUtc = s.Now }; s.Audit.Add(a); s.Events.Add("approval"); return Task.FromResult(true);
        }
        public Task<bool> ReleaseForResolutionAsync(Guid rid, long rev, Guid approvalId, Guid actor, string reason, ReservationAuditEntry a, CancellationToken ct)
        {
            if (++_released > s.FailReleaseAfter) throw new InvalidOperationException("boom");
            // 0079: resolution_ref is a foreign key to an existing APPROVAL id (never the request id)
            if (!s.Resolutions.Values.Any(x => x.ApprovalId == approvalId)) return Task.FromResult(false);
            if (!s.Rows.TryGetValue(rid, out var r) || s.LoseCas.Contains(rid) || (s.CasStrict && (r.Status != ReservationStatus.Active || r.Revision != rev))) return Task.FromResult(false);
            s.Rows[rid] = r with { Status = ReservationStatus.Released, Revision = r.Revision + 1, ReleasedBy = actor, ReleasedAtUtc = s.Now, ReleaseReason = reason };
            s.Audit.Add(a); s.Events.Add("release"); return Task.FromResult(true);
        }
    }
}

internal sealed class FakePoster(FakeResolutionStore s) : IReservationReversalPoster
{
    public Task<bool> PostAsync(IReservationResolutionUnit unit, string reversalRef, Guid approvalId, Guid actor, CancellationToken ct)
    { s.PostCalls++; s.Events.Add("post"); return Task.FromResult(s.PostOk); }
}

internal sealed class ThrowingPoster : IReservationReversalPoster
{
    public Task<bool> PostAsync(IReservationResolutionUnit unit, string reversalRef, Guid approvalId, Guid actor, CancellationToken ct) => throw new InvalidOperationException("post failed");
}

internal sealed class FakeResolutionAccess : IReservationResolutionAccess
{
    public readonly Dictionary<(Guid, string), HashSet<Guid>> Grants = new();
    public void Grant(Guid user, string code, params Guid[] wh) => Grants[(user, code)] = [.. wh];
    public Task<IReadOnlySet<Guid>> WarehousesAsync(Guid user, Guid company, string code, CancellationToken ct) =>
        Task.FromResult<IReadOnlySet<Guid>>(Grants.TryGetValue((user, code), out var w) ? w : new HashSet<Guid>());
}

public class ReservationResolutionServiceTests
{
    private readonly Guid _company = Guid.NewGuid(), _maker = Guid.NewGuid(), _checker = Guid.NewGuid();
    private readonly FakeResolutionStore _s = new();
    private readonly FakeResolutionAccess _a = new();

    private ReservationResolutionService Svc(bool enabled = true) => new(_s, _a, new ConstantReservationResolutionPolicy(), new ReservationResolutionGate(enabled), new FakePoster(_s));
    private void Grants() { _a.Grant(_maker, ReservationResolutionPermissions.Request, _s.Wh); _a.Grant(_checker, ReservationResolutionPermissions.Approve, _s.Wh); }
    private ResolutionRequest Req(params StockReservation[] rs) => new(_s.RevRef, rs.Select(r => r.Id).ToList(), "need the stock back");
    // two reservations of 6 and 4, on hand 7 after the reversal: shortfall 3
    private (StockReservation, StockReservation) Setup() { Grants(); _s.OnHandAfter = 7; return (_s.Add(6), _s.Add(4)); }

    [Fact] public void Gate_defaults_off() => Assert.False(new ReservationResolutionGate().Enabled);
    [Fact] public void Codes_are_the_two_owner_decided_codes() { Assert.Equal("company.reservations.resolve.request", ReservationResolutionPermissions.Request); Assert.Equal("company.reservations.resolve.approve", ReservationResolutionPermissions.Approve); }

    [Fact] public void Missing_dependency_throws()
    {
        Assert.Throws<ArgumentNullException>(() => new ReservationResolutionService(null!, _a, new ConstantReservationResolutionPolicy(), new(true), new FakePoster(_s)));
        Assert.Throws<ArgumentNullException>(() => new ReservationResolutionService(_s, null!, new ConstantReservationResolutionPolicy(), new(true), new FakePoster(_s)));
        Assert.Throws<ArgumentNullException>(() => new ReservationResolutionService(_s, _a, null!, new(true), new FakePoster(_s)));
        Assert.Throws<ArgumentNullException>(() => new ReservationResolutionService(_s, _a, new ConstantReservationResolutionPolicy(), null!, new FakePoster(_s)));
        Assert.Throws<ArgumentNullException>(() => new ReservationResolutionService(_s, _a, new ConstantReservationResolutionPolicy(), new(true), null!));
    }

    [Fact] public async Task Disabled_gate_refuses_both_and_touches_nothing()
    {
        var (a, _) = Setup();
        var r = await Svc(false).RequestAsync(_maker, _company, Req(a));
        Assert.Equal(ReservationResolutionCodes.NotEnabled, r.Code);
        Assert.Equal(ReservationResolutionCodes.NotEnabled, (await Svc(false).ApproveAsync(_checker, _company, Guid.NewGuid())).Code);
        Assert.Equal(0, _s.Units);
    }

    [Fact] public async Task Request_without_permission_is_forbidden()
    {
        var (a, _) = Setup();
        var r = await Svc().RequestAsync(Guid.NewGuid(), _company, Req(a));
        Assert.Equal(ConfigStatus.Forbidden, r.Status);
        _a.Grant(_maker, ReservationResolutionPermissions.Approve, _s.Wh);   // the approve code does not allow requesting
        _a.Grants.Remove((_maker, ReservationResolutionPermissions.Request));
        Assert.Equal(ConfigStatus.Forbidden, (await Svc().RequestAsync(_maker, _company, Req(a))).Status);
        Assert.Equal(0, _s.Units);
    }

    [Fact] public async Task Request_stores_frozen_set_in_one_unit()
    {
        var (a, b) = Setup();
        var r = await Svc().RequestAsync(_maker, _company, Req(a, b));
        Assert.True(r.IsOk); Assert.Equal(ResolutionStatus.Pending, r.Value!.Status);
        Assert.Equal(3m, r.Value.ShortfallAtSelection); Assert.Equal(2, r.Value.Selected.Count);
        Assert.Equal(_maker, r.Value.RequestedBy);
        Assert.Contains(_s.Audit, x => x.EventType == ReservationResolutionAuditEvents.Requested);
        Assert.All(_s.Rows.Values, x => Assert.Equal(ReservationStatus.Active, x.Status));   // a request releases nothing
    }

    [Fact] public async Task Request_other_warehouse_scope_is_same_error_as_unknown_reversal()
    {
        var (a, _) = Setup();
        _a.Grant(_maker, ReservationResolutionPermissions.Request, Guid.NewGuid());   // a different warehouse only
        var hidden = await Svc().RequestAsync(_maker, _company, Req(a));
        _a.Grant(_maker, ReservationResolutionPermissions.Request, _s.Wh);
        var unknown = await Svc().RequestAsync(_maker, _company, Req(a) with { ReversalRef = "REV-unknown" });
        Assert.Equal(unknown, hidden);
        Assert.Equal(ReservationResolutionCodes.ReversalNotFound, hidden.Code);
    }

    [Fact] public async Task Request_unknown_expired_released_and_foreign_position_reservations_give_one_error()
    {
        var (a, _) = Setup();
        var other = new StockReservation(Guid.NewGuid(), Guid.NewGuid(), _s.Wh, 5, ReservationStatus.Active, null, "r", _maker, _s.Now, _s.Now.AddHours(5), null, null, null, null, null, 1);
        _s.Rows[other.Id] = other;
        var expired = _s.Add(1, ttl: TimeSpan.Zero); var released = _s.Add(1, st: ReservationStatus.Released);
        var codes = new List<ConfigResult<ReservationResolution>>();
        foreach (var bad in new[] { Guid.NewGuid(), other.Id, expired.Id, released.Id })
            codes.Add(await Svc().RequestAsync(_maker, _company, new ResolutionRequest(_s.RevRef, [a.Id, bad], "x")));
        Assert.All(codes, c => Assert.Equal(codes[0], c));
        Assert.Equal(ReservationResolutionCodes.ReservationNotFound, codes[0].Code);
    }

    [Fact] public async Task Request_without_conflict_or_with_insufficient_selection_is_refused()
    {
        var (a, _) = Setup();
        var small = _s.Add(1); _s.OnHandAfter = 9;   // shortfall 2, selected 1
        Assert.Equal(ReservationResolutionCodes.SelectionInsufficient, (await Svc().RequestAsync(_maker, _company, Req(small))).Code);
        _s.OnHandAfter = 100;
        Assert.Equal(ReservationResolutionCodes.NoConflict, (await Svc().RequestAsync(_maker, _company, Req(a))).Code);
    }

    [Fact] public async Task Request_validation_reasons_and_selection()
    {
        var (a, _) = Setup();
        Assert.Equal(ConfigStatus.Invalid, (await Svc().RequestAsync(_maker, _company, null)).Status);
        Assert.Equal(ConfigStatus.Invalid, (await Svc().RequestAsync(_maker, _company, Req(a) with { Reason = "  " })).Status);
        Assert.Equal(ConfigStatus.Invalid, (await Svc().RequestAsync(_maker, _company, Req(a) with { Reason = new string('x', 501) })).Status);
        Assert.Equal(ConfigStatus.Invalid, (await Svc().RequestAsync(_maker, _company, Req(a) with { ReservationIds = [] })).Status);
        Assert.Equal(ConfigStatus.Invalid, (await Svc().RequestAsync(_maker, _company, Req(a) with { ReservationIds = [a.Id, a.Id] })).Status);
        Assert.Equal(ConfigStatus.Invalid, (await Svc().RequestAsync(_maker, _company, Req(a) with { ReversalRef = " " })).Status);
        Assert.Equal(ConfigStatus.Invalid, (await Svc().RequestAsync(_maker, _company, Req(a) with { ReversalRef = " " + _s.RevRef })).Status);   // 0079 refuses btrim differences
        Assert.Equal(ConfigStatus.Invalid, (await Svc().RequestAsync(_maker, _company, Req(a) with { ReversalRef = _s.RevRef + "\t" })).Status);
        Assert.Equal(0, _s.Units);
    }

    [Fact] public async Task Second_pending_request_for_the_same_reversal_is_refused()
    {
        var (a, b) = Setup();
        Assert.True((await Svc().RequestAsync(_maker, _company, Req(a, b))).IsOk);
        Assert.Equal(ReservationResolutionCodes.AlreadyPending, (await Svc().RequestAsync(_maker, _company, Req(a, b))).Code);
    }

    private async Task<ReservationResolution> Pending()
    {
        var (a, b) = Setup();
        return (await Svc().RequestAsync(_maker, _company, Req(a, b))).Value!;
    }

    [Fact] public async Task Approve_records_approval_then_releases_then_posts_the_reversal_in_one_unit()
    {
        var p = await Pending();
        var r = await Svc().ApproveAsync(_checker, _company, p.Id);
        Assert.True(r.IsOk); Assert.Equal(ResolutionStatus.Approved, r.Value!.Status); Assert.Equal(_checker, r.Value.ApprovedBy); Assert.NotNull(r.Value.ApprovalId);
        Assert.Equal(2, _s.UnitIds.Count); Assert.NotEqual(_s.UnitIds[0], _s.UnitIds[1]);   // request and approval: different units
        Assert.Equal(["approval", "release", "release", "post"], _s.Events);              // approval BEFORE release; the reversal is posted in the same unit, after the releases
        Assert.Equal(1, _s.PostCalls);
        Assert.NotEqual(p.Id, r.Value.ApprovalId);   // the release carries the approval id (the fake refuses a request id)
        Assert.All(_s.Rows.Values, x => { Assert.Equal(ReservationStatus.Released, x.Status); Assert.Equal(_checker, x.ReleasedBy); });
        Assert.Equal(2, _s.Audit.Count(x => x.EventType == ReservationAuditEvents.Released));
        Assert.Single(_s.Audit, x => x.EventType == ReservationResolutionAuditEvents.Approved);
    }

    [Fact] public async Task Reversal_not_postable_releases_nothing_and_leaves_no_approval()
    {
        var p = await Pending();
        _s.PostOk = false;
        var r = await Svc().ApproveAsync(_checker, _company, p.Id);
        Assert.Equal(ReservationResolutionCodes.ReversalNotPostable, r.Code);
        Assert.Equal(1, _s.PostCalls);
        Assert.All(_s.Rows.Values, x => Assert.Equal(ReservationStatus.Active, x.Status));
        Assert.Null(_s.Resolutions[p.Id].ApprovalId);
        Assert.DoesNotContain(_s.Audit, x => x.EventType is ReservationAuditEvents.Released or ReservationResolutionAuditEvents.Approved);
    }

    [Fact] public async Task Poster_exception_rolls_everything_back()
    {
        var p = await Pending();
        var svc = new ReservationResolutionService(_s, _a, new ConstantReservationResolutionPolicy(), new(true), new ThrowingPoster());
        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.ApproveAsync(_checker, _company, p.Id));
        Assert.All(_s.Rows.Values, x => Assert.Equal(ReservationStatus.Active, x.Status));
        Assert.Null(_s.Resolutions[p.Id].ApprovalId);
    }

    [Fact] public async Task Approve_refuses_when_the_locked_resolution_is_of_another_position()
    {
        var p = await Pending();
        _s.LockedResolutionOtherWarehouse = true;
        Assert.Equal(ReservationResolutionCodes.NotFound, (await Svc().ApproveAsync(_checker, _company, p.Id)).Code);
        Assert.Equal(0, _s.PostCalls); Assert.All(_s.Rows.Values, x => Assert.Equal(ReservationStatus.Active, x.Status));
    }

    [Fact] public async Task Approve_refuses_when_the_locked_reversal_is_of_another_position()
    {
        var p = await Pending();
        _s.LockedReversalOtherItem = true;
        Assert.Equal(ReservationResolutionCodes.ReversalNotFound, (await Svc().ApproveAsync(_checker, _company, p.Id)).Code);
        Assert.Equal(0, _s.PostCalls); Assert.All(_s.Rows.Values, x => Assert.Equal(ReservationStatus.Active, x.Status));
    }

    [Fact] public async Task Request_refuses_when_the_locked_reversal_is_of_another_position()
    {
        var (a, b) = Setup();
        _s.LockedReversalOtherItem = true;
        Assert.Equal(ReservationResolutionCodes.ReversalNotFound, (await Svc().RequestAsync(_maker, _company, Req(a, b))).Code);
        Assert.Empty(_s.Resolutions);
    }

    [Fact] public async Task Approve_without_approve_permission_is_forbidden_and_request_code_is_not_enough()
    {
        var p = await Pending();
        _a.Grant(_maker, ReservationResolutionPermissions.Request, _s.Wh);
        Assert.Equal(ConfigStatus.Forbidden, (await Svc().ApproveAsync(_maker, _company, p.Id)).Status);
        Assert.Equal(ConfigStatus.Forbidden, (await Svc().ApproveAsync(Guid.NewGuid(), _company, p.Id)).Status);
        Assert.All(_s.Rows.Values, x => Assert.Equal(ReservationStatus.Active, x.Status));
    }

    [Fact] public async Task Requester_cannot_approve_even_with_both_codes()
    {
        var p = await Pending();
        _a.Grant(_maker, ReservationResolutionPermissions.Approve, _s.Wh);
        var r = await Svc().ApproveAsync(_maker, _company, p.Id);
        Assert.Equal(ReservationResolutionCodes.SameUser, r.Code);
        Assert.All(_s.Rows.Values, x => Assert.Equal(ReservationStatus.Active, x.Status));
    }

    [Fact] public async Task Reversal_author_cannot_approve()
    {
        var p = await Pending();
        _a.Grant(_s.Author, ReservationResolutionPermissions.Approve, _s.Wh);
        var r = await Svc().ApproveAsync(_s.Author, _company, p.Id);
        Assert.Equal(ReservationResolutionCodes.ReversalAuthor, r.Code);
        Assert.All(_s.Rows.Values, x => Assert.Equal(ReservationStatus.Active, x.Status));
    }

    [Fact] public async Task Approve_unknown_and_hidden_resolution_are_identical()
    {
        var p = await Pending();
        _a.Grant(_checker, ReservationResolutionPermissions.Approve, Guid.NewGuid());   // other warehouse only
        var hidden = await Svc().ApproveAsync(_checker, _company, p.Id);
        var unknown = await Svc().ApproveAsync(_checker, _company, Guid.NewGuid());
        Assert.Equal(unknown, hidden); Assert.Equal(ReservationResolutionCodes.NotFound, hidden.Code);
    }

    [Fact] public async Task Approve_twice_second_is_refused()
    {
        var p = await Pending();
        Assert.True((await Svc().ApproveAsync(_checker, _company, p.Id)).IsOk);
        Assert.Equal(ReservationResolutionCodes.NotPending, (await Svc().ApproveAsync(_checker, _company, p.Id)).Code);
    }

    [Fact] public async Task Stale_revision_refuses_and_releases_nothing()
    {
        var p = await Pending();
        var first = _s.Rows[p.Selected[0].ReservationId];
        _s.Rows[first.Id] = first with { Revision = first.Revision + 1 };
        var r = await Svc().ApproveAsync(_checker, _company, p.Id);
        Assert.Equal(ReservationResolutionCodes.Stale, r.Code);
        Assert.DoesNotContain(_s.Rows.Values, x => x.Status == ReservationStatus.Released);
        Assert.Equal(ResolutionStatus.Pending, _s.Resolutions[p.Id].Status);
    }

    [Fact] public async Task Selected_reservation_released_or_expired_since_request_is_stale()
    {
        var p = await Pending();
        _s.Now = _s.Now.AddHours(6);   // both expired
        Assert.Equal(ReservationResolutionCodes.Stale, (await Svc().ApproveAsync(_checker, _company, p.Id)).Code);
    }

    [Fact] public async Task Selection_no_longer_covering_recomputed_shortfall_is_stale()
    {
        var p = await Pending();
        _s.Add(8);   // a new reservation raises the shortfall above the selected quantity
        Assert.Equal(ReservationResolutionCodes.Stale, (await Svc().ApproveAsync(_checker, _company, p.Id)).Code);
        Assert.DoesNotContain(_s.Rows.Values, x => x.Status == ReservationStatus.Released);
    }

    [Fact] public async Task Failure_midway_rolls_everything_back()
    {
        var p = await Pending();
        _s.FailReleaseAfter = 1;   // the second release throws after the first succeeded
        await Assert.ThrowsAsync<InvalidOperationException>(() => Svc().ApproveAsync(_checker, _company, p.Id));
        Assert.All(_s.Rows.Values, x => Assert.Equal(ReservationStatus.Active, x.Status));
        Assert.Equal(ResolutionStatus.Pending, _s.Resolutions[p.Id].Status);
        Assert.DoesNotContain(_s.Audit, x => x.EventType is ReservationAuditEvents.Released or ReservationResolutionAuditEvents.Approved);
    }

    [Fact] public async Task Compare_and_set_loss_on_a_later_row_aborts_and_rolls_back_the_earlier_release()
    {
        var p = await Pending();
        _s.LoseCas.Add(p.Selected.OrderBy(x => x.ReservationId).Last().ReservationId);   // first release succeeds, second loses the race
        var r = await Svc().ApproveAsync(_checker, _company, p.Id);
        Assert.Equal(ReservationResolutionCodes.Stale, r.Code);
        Assert.All(_s.Rows.Values, x => Assert.Equal(ReservationStatus.Active, x.Status));
        Assert.Equal(ResolutionStatus.Pending, _s.Resolutions[p.Id].Status);
        Assert.DoesNotContain(_s.Audit, x => x.EventType is ReservationAuditEvents.Released or ReservationResolutionAuditEvents.Approved);
    }

    // The two tests below isolate the service's own pre-checks (the store's compare-and-set is made permissive).
    private async Task<(ReservationResolution, StockReservation)> ThreeSelected()
    {
        Grants(); _s.OnHandAfter = 5; _s.CasStrict = false;
        var a = _s.Add(6); var b = _s.Add(4); var c = _s.Add(10);   // shortfall 15, all three selected
        return ((await Svc().RequestAsync(_maker, _company, Req(a, b, c))).Value!, a);
    }

    [Fact] public async Task Stale_revision_is_refused_by_the_service_itself()
    {
        var (p, a) = await ThreeSelected();
        _s.Rows[a.Id] = _s.Rows[a.Id] with { Revision = 2 };
        Assert.Equal(ReservationResolutionCodes.Stale, (await Svc().ApproveAsync(_checker, _company, p.Id)).Code);
        Assert.DoesNotContain(_s.Rows.Values, x => x.Status == ReservationStatus.Released);
    }

    [Fact] public async Task Expired_selected_reservation_is_refused_by_the_service_itself()
    {
        var (p, a) = await ThreeSelected();
        _s.Rows[a.Id] = _s.Rows[a.Id] with { ExpiresAtUtc = _s.Now };   // boundary equality is expired; the remaining shortfall stays positive
        Assert.Equal(ReservationResolutionCodes.Stale, (await Svc().ApproveAsync(_checker, _company, p.Id)).Code);
        Assert.DoesNotContain(_s.Rows.Values, x => x.Status == ReservationStatus.Released);
    }
}
