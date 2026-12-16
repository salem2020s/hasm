using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory.Reservations;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using SR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockReservation;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// M2-RES-06 LOCAL EVIDENCE (real PostgreSQL, migration 0078): the Part B Master2ReservationWarehouseGuard over the REAL SqlReservationStore with a controlled clock. A reservation one tick before its stored expiry blocks warehouse deactivation,
/// at the expiry instant (boundary equality is expired) and after it does not; the pure expiry planner agrees at the same instants; a refusal writes nothing (D-672: expiry is derived, no audit event); a failing store refuses.
/// </summary>
public class Master2ReservationWarehouseBoundaryPgTests : NegativeStockTestBase
{
    private sealed class Access : IReservationAccess
    {
        public Task<IReadOnlySet<Guid>> WarehousesAsync(Guid user, Guid company, string permissionCode, CancellationToken ct) => Task.FromResult<IReadOnlySet<Guid>>(new HashSet<Guid>(Warehouses));
        public static Guid[] Warehouses = [];
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider { public override DateTimeOffset GetUtcNow() => now; }

    private sealed class FailingStore : IReservationStore
    {
        public Task<T> WithPositionLockAsync<T>(Guid i, Guid w, Func<IReservationPosition, Task<T>> work, CancellationToken ct) => throw new InvalidOperationException("boom");
        public Task<StockReservation?> GetAsync(Guid id, CancellationToken ct) => throw new InvalidOperationException("boom");
        public Task<AvailableStockView> ReadAvailableAsync(Guid i, Guid w, CancellationToken ct) => throw new InvalidOperationException("boom");
        public Task<ReservationPage> ListAsync(IReadOnlyCollection<Guid> v, Guid? i, Guid? w, bool a, int o, int l, CancellationToken ct) => throw new InvalidOperationException("boom");
        public Task<StockReservation?> ReleaseIfActiveAsync(Guid id, Guid actor, string reason, ReservationAuditEntry audit, CancellationToken ct) => throw new InvalidOperationException("boom");
    }

    private readonly Guid user = Guid.NewGuid();

    private async Task<(ReservationService Svc, SqlReservationStore Store, StockReservation Held)> Build()
    {
        await PrepareNegative();
        await Receive(Fifo, 10m, 100m);
        await Receive(Fifo, 5m, 50m, W2);
        Access.Warehouses = [W1.Id, W2.Id];
        var store = new SqlReservationStore(Company.Id, Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Cost);
        var svc = new ReservationService(store, new Access(), new ConstantReservationPolicy(), new ReservationGate(true), store);
        var made = await svc.CreateAsync(user, Company.Id, new ReservationRequest(Fifo.Id, W1.Id, 3m, "SO-1", "hold", 1m, "k1"));
        Assert.True(made.IsOk, made.Code);
        return (svc, store, (await store.GetAsync(made.Value!.Id, default))!);
    }

    private Task<long> Rows() => Sql<long>($"SELECT count(*) FROM {SR.Table}");
    private Task<long> AuditRows() => Sql<long>($"SELECT count(*) FROM {Audit_.Table}");
    private Task<long> Revisions() => Sql<long>($"SELECT coalesce(sum({SR.Revision}), 0)::bigint FROM {SR.Table}");

    [PostgresFact]
    public async Task B01_one_tick_before_expiry_blocks_deactivation_and_the_expiry_instant_and_after_do_not()
    {
        var (_, store, held) = await Build();
        var expiry = held.ExpiresAtUtc;
        var before = await new Master2ReservationWarehouseGuard(store, new FixedClock(expiry.AddTicks(-1))).CheckAsync(W1.Id);
        Assert.Equal((false, ReservationWarehouseDeactivationCheck.HasActiveReservations, 1), (before.Allowed, before.Code, before.HoldingCount));
        var at = await new Master2ReservationWarehouseGuard(store, new FixedClock(expiry)).CheckAsync(W1.Id);
        Assert.True(at.Allowed);
        var after = await new Master2ReservationWarehouseGuard(store, new FixedClock(expiry.AddTicks(1))).CheckAsync(W1.Id);
        Assert.True(after.Allowed);
    }

    [PostgresFact]
    public async Task B02_the_guard_and_the_expiry_planner_agree_at_the_boundary_instant()
    {
        var (_, store, held) = await Build();
        var rows = (await store.ListAsync([W1.Id], null, W1.Id, false, 0, 100, default)).Items;
        foreach (var offset in new long[] { -1, 0, 1 })
        {
            var instant = held.ExpiresAtUtc.AddTicks(offset);
            var verdict = await new Master2ReservationWarehouseGuard(store, new FixedClock(instant)).CheckAsync(W1.Id);
            var due = ReservationExpiryPlanner.Plan(rows, instant, 10).ReservationIds.Contains(held.Id);
            Assert.Equal(!verdict.Allowed, !due);   // blocked exactly while the planner does not consider it due
        }
    }

    [PostgresFact]
    public async Task B03_a_refusal_releases_and_reverses_nothing_and_writes_no_audit_event()
    {
        var (_, store, held) = await Build();
        var (rows, audits, revisions) = (await Rows(), await AuditRows(), await Revisions());
        var verdict = await new Master2ReservationWarehouseGuard(store, new FixedClock(held.ExpiresAtUtc.AddTicks(-1))).CheckAsync(W1.Id);
        Assert.False(verdict.Allowed);
        Assert.Equal((rows, audits, revisions), (await Rows(), await AuditRows(), await Revisions()));
        var read = (await store.GetAsync(held.Id, default))!;
        Assert.Equal((ReservationStatus.Active, 1L), (read.Status, read.Revision));
        // an allowed verdict at the boundary also writes nothing: expiry stays derived (D-672)
        Assert.True((await new Master2ReservationWarehouseGuard(store, new FixedClock(held.ExpiresAtUtc)).CheckAsync(W1.Id)).Allowed);
        Assert.Equal((rows, audits, revisions), (await Rows(), await AuditRows(), await Revisions()));
        Assert.Equal(ReservationStatus.Active, (await store.GetAsync(held.Id, default))!.Status);
    }

    [PostgresFact]
    public async Task B04_a_released_reservation_and_a_reservation_of_another_warehouse_do_not_block()
    {
        var (svc, store, held) = await Build();
        var now = held.CreatedAtUtc;   // well before expiry
        var guard = new Master2ReservationWarehouseGuard(store, new FixedClock(now));
        Assert.False((await guard.CheckAsync(W1.Id)).Allowed);
        Assert.True((await guard.CheckAsync(W2.Id)).Allowed);   // nothing held in W2
        Assert.True((await svc.ReleaseAsync(user, Company.Id, held.Id, "done")).IsOk);
        Assert.True((await guard.CheckAsync(W1.Id)).Allowed);
    }

    [PostgresFact]
    public async Task B05_a_failing_store_or_an_empty_warehouse_id_refuses_and_never_allows()
    {
        var (_, store, held) = await Build();
        var failing = await new Master2ReservationWarehouseGuard(new FailingStore(), new FixedClock(held.ExpiresAtUtc.AddDays(5))).CheckAsync(W1.Id);
        Assert.Equal((false, Master2ReservationWarehouseGuard.CheckUnavailable), (failing.Allowed, failing.Code));
        var empty = await new Master2ReservationWarehouseGuard(store, new FixedClock(held.ExpiresAtUtc.AddDays(5))).CheckAsync(Guid.Empty);
        Assert.Equal((false, Master2ReservationWarehouseGuard.CheckUnavailable), (empty.Allowed, empty.Code));
        using var cts = new CancellationTokenSource(); cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new Master2ReservationWarehouseGuard(store, new FixedClock(held.ExpiresAtUtc)).CheckAsync(W1.Id, cts.Token));
    }
}
