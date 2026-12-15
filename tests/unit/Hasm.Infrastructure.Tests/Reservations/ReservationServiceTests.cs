using System.Collections.Concurrent;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Inventory.Reservations;

namespace Hasm.Infrastructure.Tests.Reservations;

/// <summary>Test-only in-memory store: a per-(item,warehouse) semaphore stands in for the position lock; the real FOR UPDATE behaviour is the PostgreSQL facts (NOT RUN, see docs/api-contracts/reservations.md).</summary>
internal sealed class FakeReservationStore(Func<DateTimeOffset> clockFn) : IReservationStore
{
    internal DateTimeOffset Clock() => clockFn();
    public ItemFacts Facts = new(true, true, false, false);
    public bool WarehouseActive = true;
    public decimal OnHand;
    public readonly ConcurrentDictionary<Guid, StockReservation> Rows = new();
    public readonly List<ReservationAuditEntry> Audit = [];
    private readonly ConcurrentDictionary<(Guid, Guid), SemaphoreSlim> _locks = new();
    private readonly object _gate = new();

    private sealed class Pos(FakeReservationStore s, Guid item, Guid wh) : IReservationPosition
    {
        public DateTimeOffset NowUtc { get; } = s.Clock();
        public Task<ItemFacts> GetItemFactsAsync(CancellationToken ct) => Task.FromResult(s.Facts);
        public Task<bool> WarehouseIsActiveAsync(CancellationToken ct) => Task.FromResult(s.WarehouseActive);
        public Task<decimal> OnHandAsync(CancellationToken ct) => Task.FromResult(s.OnHand);
        public Task<decimal> ActiveSumAsync(CancellationToken ct) => Task.FromResult(s.Rows.Values.Where(r => r.ItemId == item && r.WarehouseId == wh && r.Holds(NowUtc)).Sum(r => r.Quantity));
        public Task<StockReservation?> FindByKeyAsync(Guid actor, string key, CancellationToken ct) => Task.FromResult(s.Rows.Values.FirstOrDefault(r => r.CreatedBy == actor && r.IdempotencyKey == key));
        public Task<bool> InsertAsync(StockReservation row, ReservationAuditEntry audit, CancellationToken ct)
        {
            lock (s._gate)
            {
                if (row.IdempotencyKey is not null && s.Rows.Values.Any(r => r.CreatedBy == row.CreatedBy && r.IdempotencyKey == row.IdempotencyKey)) return Task.FromResult(false);
                s.Rows[row.Id] = row; s.Audit.Add(audit);
            }
            return Task.FromResult(true);
        }
    }

    public async Task<T> WithPositionLockAsync<T>(Guid itemId, Guid warehouseId, Func<IReservationPosition, Task<T>> work, CancellationToken ct)
    {
        var l = _locks.GetOrAdd((itemId, warehouseId), _ => new SemaphoreSlim(1, 1));
        await l.WaitAsync(ct);
        try { return await work(new Pos(this, itemId, warehouseId)); } finally { l.Release(); }
    }

    public Task<StockReservation?> GetAsync(Guid id, CancellationToken ct) => Task.FromResult(Rows.GetValueOrDefault(id));

    public Task<AvailableStockView> ReadAvailableAsync(Guid itemId, Guid warehouseId, CancellationToken ct)
    {
        var now = Clock();
        var res = Rows.Values.Where(r => r.ItemId == itemId && r.WarehouseId == warehouseId && r.Holds(now)).Sum(r => r.Quantity);
        return Task.FromResult(new AvailableStockView(itemId, warehouseId, OnHand, res, OnHand - res));
    }

    public Task<ReservationPage> ListAsync(IReadOnlyCollection<Guid> visibleWarehouses, Guid? itemId, Guid? warehouseId, bool activeOnly, int offset, int limit, CancellationToken ct)
    {
        var now = Clock();
        var q = Rows.Values.Where(r => visibleWarehouses.Contains(r.WarehouseId) && (itemId is null || r.ItemId == itemId) && (warehouseId is null || r.WarehouseId == warehouseId) && (!activeOnly || r.Holds(now)))
            .OrderBy(r => r.CreatedAtUtc).ThenBy(r => r.Id).ToList();
        return Task.FromResult(new ReservationPage(q.Skip(offset).Take(limit).ToList(), q.Count));
    }

    public Task<StockReservation?> ReleaseIfActiveAsync(Guid id, Guid actor, string reason, ReservationAuditEntry audit, CancellationToken ct)
    {
        lock (_gate)
        {
            if (!Rows.TryGetValue(id, out var r) || r.Status != ReservationStatus.Active) return Task.FromResult<StockReservation?>(null);
            var n = r with { Status = ReservationStatus.Released, ReleasedBy = actor, ReleasedAtUtc = Clock(), ReleaseReason = reason, Revision = r.Revision + 1 };
            Rows[id] = n; Audit.Add(audit);
            return Task.FromResult<StockReservation?>(n);
        }
    }
}

internal sealed class FakeAccess : IReservationAccess
{
    public readonly Dictionary<(Guid User, string Code), HashSet<Guid>> Grants = [];
    public void Grant(Guid user, Guid wh, params string[] codes) { foreach (var c in codes) { if (!Grants.TryGetValue((user, c), out var s)) Grants[(user, c)] = s = []; s.Add(wh); } }
    public Task<IReadOnlySet<Guid>> WarehousesAsync(Guid user, Guid company, string code, CancellationToken ct) =>
        Task.FromResult<IReadOnlySet<Guid>>(Grants.TryGetValue((user, code), out var s) ? s : new HashSet<Guid>());
}

public class ReservationServiceTests
{
    private static readonly Guid Item = Guid.NewGuid(), Wh = Guid.NewGuid(), WhB = Guid.NewGuid(), Company = Guid.NewGuid(), U1 = Guid.NewGuid(), U2 = Guid.NewGuid();
    private DateTimeOffset _now = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
    private readonly FakeReservationStore _store;
    private readonly FakeAccess _access = new();

    public ReservationServiceTests()
    {
        _store = new FakeReservationStore(() => _now) { OnHand = 10m };
        _access.Grant(U1, Wh, ReservationPermissions.View, ReservationPermissions.Create, ReservationPermissions.Release);
    }

    private ReservationService Svc(bool enabled = true) => new(_store, _access, new ConstantReservationPolicy(), new ReservationGate(enabled));
    private static ReservationRequest Req(decimal qty = 1m, string? key = null, string? purpose = null, decimal? hours = null, string reason = "hold for order") => new(Item, Wh, qty, purpose, reason, hours, key);

    [Fact]
    public async Task Gate_defaults_off_and_policy_constants_are_the_contract_defaults()
    {
        Assert.False(new ReservationGate().Enabled);
        Assert.Equal(24m, new ConstantReservationPolicy().DefaultHours);
        Assert.Equal(720m, new ConstantReservationPolicy().MaxHours);
        var r = await Svc(false).CreateAsync(U1, Company, Req());
        Assert.Equal(ConfigStatus.Conflict, r.Status); Assert.Equal(ReservationCodes.NotEnabled, r.Code);
        Assert.Empty(_store.Rows);
    }

    [Fact]
    public async Task Create_sets_default_expiry_audits_and_reduces_available_not_onhand()
    {
        var r = await Svc().CreateAsync(U1, Company, Req(3m));
        Assert.True(r.IsOk);
        Assert.Equal(_now.AddHours(24), r.Value!.ExpiresAtUtc);
        Assert.Equal(ReservationAuditEvents.Created, Assert.Single(_store.Audit).EventType);
        var a = (await Svc().AvailableAsync(U1, Company, Item, Wh)).Value!;
        Assert.Equal((10m, 3m, 7m), (a.OnHand, a.Reserved, a.Available));
    }

    [Theory]
    [InlineData(0)] [InlineData(-1)] [InlineData(721)]
    public async Task Expiry_is_bounded_zero_negative_and_over_30_days_are_refused(double hours)
    {
        var r = await Svc().CreateAsync(U1, Company, Req(hours: (decimal)hours));
        Assert.Equal(ConfigStatus.Invalid, r.Status);
        Assert.Equal("hours", r.Fields![0].Field);
    }

    [Fact]
    public async Task Expiry_exactly_30_days_is_allowed_and_boundary_equality_is_expired()
    {
        var r = await Svc().CreateAsync(U1, Company, Req(10m, hours: 1m));
        Assert.True(r.IsOk);
        _now = r.Value!.ExpiresAtUtc.AddTicks(-1);
        Assert.Equal(0m, (await Svc().AvailableAsync(U1, Company, Item, Wh)).Value!.Available);
        _now = r.Value.ExpiresAtUtc;   // strictly after is required to hold
        Assert.Equal(10m, (await Svc().AvailableAsync(U1, Company, Item, Wh)).Value!.Available);
        Assert.True((await Svc().CreateAsync(U1, Company, Req(1m, hours: 720m))).IsOk);
    }

    [Fact]
    public async Task Oversubscription_is_refused_and_exact_fit_succeeds()
    {
        Assert.True((await Svc().CreateAsync(U1, Company, Req(10m))).IsOk);
        var r = await Svc().CreateAsync(U1, Company, Req(0.0000000001m));
        Assert.Equal(ReservationCodes.InsufficientAvailable, r.Code);
    }

    [Theory]
    [InlineData(0)] [InlineData(-5)]
    public async Task Quantity_must_be_positive(int q) => Assert.Equal("quantity", (await Svc().CreateAsync(U1, Company, Req(q))).Fields![0].Field);

    [Fact]
    public async Task Quantity_precision_over_ten_decimals_is_refused() =>
        Assert.Equal(ConfigStatus.Invalid, (await Svc().CreateAsync(U1, Company, Req(0.00000000011m))).Status);

    [Fact]
    public async Task Reason_is_required_and_bounded()
    {
        Assert.Equal("reason", (await Svc().CreateAsync(U1, Company, Req(reason: "  "))).Fields![0].Field);
        Assert.Equal("too_long", (await Svc().CreateAsync(U1, Company, Req(reason: new string('x', 501)))).Fields![0].Code);
    }

    [Fact]
    public async Task Tracked_items_negative_obligation_inactive_item_and_inactive_warehouse_are_refused_with_stable_codes()
    {
        _store.Facts = new(true, true, true, false);
        Assert.Equal(ReservationCodes.TrackingNotSupported, (await Svc().CreateAsync(U1, Company, Req())).Code);
        _store.Facts = new(true, true, false, true);
        Assert.Equal(ReservationCodes.NegativeObligationOpen, (await Svc().CreateAsync(U1, Company, Req())).Code);
        _store.Facts = new(true, false, false, false);
        Assert.Equal(ReservationCodes.ItemNotReservable, (await Svc().CreateAsync(U1, Company, Req())).Code);
        _store.Facts = new(false, false, false, false);
        Assert.Equal(ReservationCodes.ItemNotReservable, (await Svc().CreateAsync(U1, Company, Req())).Code);
        _store.Facts = new(true, true, false, false); _store.WarehouseActive = false;
        Assert.Equal(ReservationCodes.WarehouseNotActive, (await Svc().CreateAsync(U1, Company, Req())).Code);
        Assert.Empty(_store.Rows);
    }

    [Fact]
    public async Task Create_needs_the_create_code_on_that_warehouse()
    {
        _access.Grant(U2, Wh, ReservationPermissions.View);
        Assert.Equal(ConfigStatus.Forbidden, (await Svc().CreateAsync(U2, Company, Req())).Status);
        Assert.Equal(ConfigStatus.Forbidden, (await Svc().CreateAsync(U1, Company, Req() with { WarehouseId = WhB })).Status);
    }

    // ---- idempotency keyed on the FULL request (intake review L-1) ----

    [Fact]
    public async Task Same_key_and_same_request_replays_the_stored_row()
    {
        var a = await Svc().CreateAsync(U1, Company, Req(2m, "k1", "SO-1", 5m));
        var b = await Svc().CreateAsync(U1, Company, Req(2m, "k1", "SO-1", 5m));
        Assert.Equal(a.Value!.Id, b.Value!.Id);
        Assert.Single(_store.Rows);
    }

    [Theory]
    [InlineData("purpose")] [InlineData("hours")] [InlineData("quantity")] [InlineData("reason")] [InlineData("item")] [InlineData("warehouse")]
    public async Task Same_key_with_any_different_field_is_idempotency_key_reused(string field)
    {
        _access.Grant(U1, WhB, ReservationPermissions.View, ReservationPermissions.Create);
        await Svc().CreateAsync(U1, Company, Req(2m, "k1", "SO-1", 5m));
        var changed = field switch
        {
            "purpose" => Req(2m, "k1", "SO-2", 5m), "hours" => Req(2m, "k1", "SO-1", 6m), "quantity" => Req(3m, "k1", "SO-1", 5m),
            "reason" => Req(2m, "k1", "SO-1", 5m, "other"), "item" => Req(2m, "k1", "SO-1", 5m) with { ItemId = Guid.NewGuid() }, _ => Req(2m, "k1", "SO-1", 5m) with { WarehouseId = WhB },
        };
        var r = await Svc().CreateAsync(U1, Company, changed);
        Assert.Equal(ReservationCodes.IdempotencyKeyReused, r.Code);
        Assert.Single(_store.Rows);
    }

    [Fact]
    public async Task Replay_does_not_consume_availability_twice()
    {
        await Svc().CreateAsync(U1, Company, Req(10m, "k"));
        Assert.True((await Svc().CreateAsync(U1, Company, Req(10m, "k"))).IsOk);   // replay returns the row although nothing is available any more
    }

    [Fact]
    public async Task M1_idempotency_key_is_scoped_to_the_actor_no_cross_user_replay()
    {
        _access.Grant(U2, Wh, ReservationPermissions.Create);   // create without view
        var a = (await Svc().CreateAsync(U1, Company, Req(2m, "shared", "SO-1"))).Value!;
        var b = await Svc().CreateAsync(U2, Company, Req(2m, "shared", "SO-1"));
        Assert.True(b.IsOk);
        Assert.NotEqual(a.Id, b.Value!.Id);              // U2 never receives U1's row
        Assert.Equal(U2, b.Value.CreatedBy);
        Assert.Equal(2, _store.Rows.Count);
    }

    [Fact]
    public async Task M4_gate_off_blocks_the_api_only_existing_reservations_still_count_in_the_read_model()
    {
        await Svc().CreateAsync(U1, Company, Req(4m));
        Assert.Equal(ReservationCodes.NotEnabled, (await Svc(false).CreateAsync(U1, Company, Req(1m))).Code);
        Assert.Equal(4m, (await _store.ReadAvailableAsync(Item, Wh, default)).Reserved);   // R1 data is never ignored because the gate is off (the posting guard is gate-independent, see the guard spec)
    }

    [Fact]
    public async Task L1_hours_must_be_whole_minutes()
    {
        Assert.Equal("hours", (await Svc().CreateAsync(U1, Company, Req(hours: 1.00001m))).Fields![0].Field);
        Assert.True((await Svc().CreateAsync(U1, Company, Req(hours: 1.5m))).IsOk);
        var r = await Svc().CreateAsync(U1, Company, Req(hours: 0.0166667m));   // one minute: not a multiple of 3 minutes
        Assert.True(r.IsOk); Assert.Equal(r.Value!.CreatedAtUtc.AddMinutes(1), r.Value.ExpiresAtUtc);
    }

    // ---- concurrency (position lock stand-in) ----

    [Fact]
    public async Task Parallel_creations_never_oversubscribe_exactly_those_that_fit_succeed()
    {
        var svc = Svc();
        var results = await Task.WhenAll(Enumerable.Range(0, 40).Select(_ => Task.Run(() => svc.CreateAsync(U1, Company, Req(1m)))));
        Assert.Equal(10, results.Count(r => r.IsOk));
        Assert.Equal(30, results.Count(r => r.Code == ReservationCodes.InsufficientAvailable));
        Assert.Equal(10m, _store.Rows.Values.Sum(r => r.Quantity));
    }

    [Fact]
    public async Task Same_key_from_many_parallel_callers_yields_one_row()
    {
        var svc = Svc();
        var results = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(() => svc.CreateAsync(U1, Company, Req(1m, "same")))));
        Assert.All(results, r => Assert.True(r.IsOk));
        Assert.Single(_store.Rows);
    }

    // ---- release ----

    [Fact]
    public async Task Release_needs_a_reason_audits_frees_stock_and_is_idempotent()
    {
        var c = (await Svc().CreateAsync(U1, Company, Req(10m))).Value!;
        Assert.Equal("reason", (await Svc().ReleaseAsync(U1, Company, c.Id, " ")).Fields![0].Field);
        var r = await Svc().ReleaseAsync(U1, Company, c.Id, "order cancelled");
        Assert.Equal(ReservationStatus.Released, r.Value!.Status);
        Assert.Equal("order cancelled", r.Value.ReleaseReason);
        Assert.Equal(10m, (await Svc().AvailableAsync(U1, Company, Item, Wh)).Value!.Available);
        var again = await Svc().ReleaseAsync(U1, Company, c.Id, "x");
        Assert.True(again.IsOk); Assert.Equal(ReservationStatus.Released, again.Value!.Status);
        Assert.Equal(2, _store.Audit.Count);   // create + exactly one release
        Assert.Equal(ReservationAuditEvents.Released, _store.Audit[1].EventType);
    }

    [Fact]
    public async Task Release_of_another_users_reservation_needs_the_release_code_creator_may_release_own()
    {
        _access.Grant(U2, Wh, ReservationPermissions.View, ReservationPermissions.Create);
        var own = (await Svc().CreateAsync(U2, Company, Req(1m))).Value!;
        var byOther = (await Svc().CreateAsync(U1, Company, Req(1m))).Value!;
        Assert.Equal(ConfigStatus.Forbidden, (await Svc().ReleaseAsync(U2, Company, byOther.Id, "no")).Status);
        Assert.True((await Svc().ReleaseAsync(U2, Company, own.Id, "mine")).IsOk);
        Assert.True((await Svc().ReleaseAsync(U1, Company, own.Id, "again")).IsOk);   // U1 holds the release code
    }

    [Fact]
    public async Task Release_in_a_warehouse_the_caller_cannot_see_is_not_found_no_disclosure()
    {
        var c = (await Svc().CreateAsync(U1, Company, Req(1m))).Value!;
        Assert.Equal(ConfigStatus.NotFound, (await Svc().ReleaseAsync(U2, Company, c.Id, "x")).Status);
        Assert.Equal(ConfigStatus.NotFound, (await Svc().ReleaseAsync(U1, Company, Guid.NewGuid(), "x")).Status);
    }

    [Fact]
    public async Task Releasing_an_expired_row_returns_its_stored_state_without_a_second_audit()
    {
        var c = (await Svc().CreateAsync(U1, Company, Req(1m))).Value!;
        _store.Rows[c.Id] = c with { Status = ReservationStatus.Expired };
        var r = await Svc().ReleaseAsync(U1, Company, c.Id, "x");
        Assert.Equal(ReservationStatus.Expired, r.Value!.Status);
        Assert.Single(_store.Audit);
    }

    // ---- list / visibility ----

    [Fact]
    public async Task List_is_warehouse_scoped_inside_the_query_before_total_and_paging()
    {
        _access.Grant(U1, WhB, ReservationPermissions.Create);   // create without view reaches nothing in a list
        _access.Grant(U2, WhB, ReservationPermissions.View, ReservationPermissions.Create);
        await Svc().CreateAsync(U1, Company, Req(1m));
        await Svc().CreateAsync(U2, Company, Req(1m) with { WarehouseId = WhB });
        var p = (await Svc().ListAsync(U1, Company, null, null, false, 0, 50)).Value!;
        Assert.Equal(1, p.Total); Assert.All(p.Items, i => Assert.Equal(Wh, i.WarehouseId));
        Assert.Equal(0, (await Svc().ListAsync(U1, Company, null, WhB, false, 0, 50)).Value!.Total);   // requested but not visible: simply restricted
        Assert.Equal(ConfigStatus.Forbidden, (await Svc().ListAsync(Guid.NewGuid(), Company, null, null, false, 0, 50)).Status);
    }

    [Fact]
    public async Task Available_needs_view_on_that_warehouse_and_the_gate()
    {
        Assert.Equal(ConfigStatus.Forbidden, (await Svc().AvailableAsync(U2, Company, Item, Wh)).Status);
        Assert.Equal(ReservationCodes.NotEnabled, (await Svc(false).AvailableAsync(U1, Company, Item, Wh)).Code);
        Assert.Equal(ReservationCodes.NotEnabled, (await Svc(false).ListAsync(U1, Company, null, null, false, 0, 5)).Code);
        Assert.Equal(ReservationCodes.NotEnabled, (await Svc(false).ReleaseAsync(U1, Company, Guid.NewGuid(), "x")).Code);
    }

    [Fact]
    public async Task Active_only_list_hides_expired_and_released()
    {
        var a = (await Svc().CreateAsync(U1, Company, Req(1m, hours: 1m))).Value!;
        var b = (await Svc().CreateAsync(U1, Company, Req(1m))).Value!;
        await Svc().ReleaseAsync(U1, Company, b.Id, "x");
        _now = _now.AddHours(2);
        Assert.Equal(0, (await Svc().ListAsync(U1, Company, null, null, true, 0, 50)).Value!.Total);
        Assert.Equal(2, (await Svc().ListAsync(U1, Company, null, null, false, 0, 50)).Value!.Total);
        Assert.NotNull(a);
    }

    [Fact]
    public void Permission_codes_exist_in_the_catalogue_and_have_no_override_code()
    {
        var res = Hasm.Infrastructure.Access.PermissionCatalog.Default.Resources.Single(r => r.Key == "company.reservations");
        Assert.Equal(Hasm.Infrastructure.Access.ScopeKind.Warehouse, res.Scope);
        Assert.Equal(3, res.Actions.Count);   // View, Create, Release only: no Override action (Q-R7)
        Assert.DoesNotContain(Hasm.Infrastructure.Access.PermissionCatalog.Default.Resources, r => r.Key.StartsWith("company.reservations.", StringComparison.Ordinal));
    }

    [Fact]
    public void Audit_event_numbers_are_in_the_inventory_range_and_distinct_from_min_stock()
    {
        Assert.InRange(ReservationAuditEvents.Created, (short)1120, (short)1139);
        Assert.InRange(ReservationAuditEvents.Released, (short)1120, (short)1139);
        Assert.DoesNotContain(ReservationAuditEvents.Created, new[] { Hasm.Infrastructure.Inventory.MinStockAuditEvents.Set, Hasm.Infrastructure.Inventory.MinStockAuditEvents.Cleared });
    }
}
