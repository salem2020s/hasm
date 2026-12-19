using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.Inventory.Reservations;
using SR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockReservation;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// M2-RES-05 LOCAL EVIDENCE (real PostgreSQL, migrations 0047/0078 in disposable company databases): MasterReservationReadModel over the REAL SqlReservationStore, the Part B Master2ReservationMinimumAdapter over the REAL MinStockService
/// and real stock balances (real receipts). Store and minimum reads are counted by transparent decorators so that "dropped before any read" is measured, not assumed.
/// </summary>
public class Master2ReservationAvailabilityPgTests : NegativeStockTestBase
{
    private sealed class Access(params Guid[] warehouses) : IReservationAccess
    {
        public Task<IReadOnlySet<Guid>> WarehousesAsync(Guid user, Guid company, string permissionCode, CancellationToken ct) => Task.FromResult<IReadOnlySet<Guid>>(warehouses.ToHashSet());
    }

    private sealed class CountingStore(IReservationStore inner) : IReservationStore
    {
        public readonly List<(Guid Item, Guid Warehouse)> AvailableReads = [];
        public Task<T> WithPositionLockAsync<T>(Guid i, Guid w, Func<IReservationPosition, Task<T>> work, CancellationToken ct) => inner.WithPositionLockAsync(i, w, work, ct);
        public Task<StockReservation?> GetAsync(Guid id, CancellationToken ct) => inner.GetAsync(id, ct);
        public Task<AvailableStockView> ReadAvailableAsync(Guid i, Guid w, CancellationToken ct) { lock (AvailableReads) AvailableReads.Add((i, w)); return inner.ReadAvailableAsync(i, w, ct); }
        public Task<ReservationPage> ListAsync(IReadOnlyCollection<Guid> v, Guid? i, Guid? w, bool a, int o, int l, CancellationToken ct) => inner.ListAsync(v, i, w, a, o, l, ct);
        public Task<StockReservation?> ReleaseIfActiveAsync(Guid id, Guid actor, string reason, ReservationAuditEntry audit, CancellationToken ct) => inner.ReleaseIfActiveAsync(id, actor, reason, audit, ct);
    }

    private sealed class CountingMinimums(IReservationMinimumSource inner) : IReservationMinimumSource
    {
        public readonly List<(Guid Item, Guid Warehouse)> Asked = [];
        public Task<decimal?> MinimumAsync(Guid i, Guid w, CancellationToken ct) { lock (Asked) Asked.Add((i, w)); return inner.MinimumAsync(i, w, ct); }
    }

    private readonly Guid user = Guid.NewGuid();
    private MinStockService MinSvc = null!;

    private async Task<(ReservationService Svc, SqlReservationStore Raw, CountingStore Store, CountingMinimums Mins, MasterReservationReadModel Model)> Build(bool bothWarehouses = false)
    {
        await PrepareNegative();
        await Receive(Fifo, 10m, 100m);
        await Receive(Fifo, 5m, 50m, W2);
        var raw = new SqlReservationStore(Company.Id, Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Cost);
        MinSvc = new MinStockService(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Clock);
        var access = new Access(bothWarehouses ? [W1.Id, W2.Id] : [W1.Id]);
        var svc = new ReservationService(raw, access, new ConstantReservationPolicy(), new ReservationGate(true), raw);
        var store = new CountingStore(raw);
        var mins = new CountingMinimums(Master2ReservationMinimumAdapter.Over(Company.Id, MinSvc));
        return (svc, raw, store, mins, new MasterReservationReadModel(store, access, mins, new ReservationGate(true)));
    }

    [PostgresFact]
    public async Task A01_availability_is_physical_minus_reserved_from_one_store_read()
    {
        var (svc, _, store, _, model) = await Build();
        Assert.True((await svc.CreateAsync(user, Company.Id, new ReservationRequest(Fifo.Id, W1.Id, 4m, "SO-1", "hold", null, "k1"))).IsOk);
        var r = await model.AvailabilityAsync(user, Company.Id, Fifo.Id, W1.Id);
        Assert.True(r.IsOk, r.Code);
        Assert.Equal((10m, 4m, 6m, false, false), (r.Value!.OnHand, r.Value.Reserved, r.Value.Available, r.Value.R1Violated, r.Value.TotalsInconsistent));
        Assert.Single(store.AvailableReads);
    }

    [PostgresFact]
    public async Task A02_an_r1_violation_is_reported_not_hidden_and_physical_on_hand_is_not_altered()
    {
        var (svc, _, _, _, model) = await Build();
        var made = (await svc.CreateAsync(user, Company.Id, new ReservationRequest(Fifo.Id, W1.Id, 4m, "SO-1", "hold", null, "k1"))).Value!;
        Assert.Null(await InTx($"ALTER TABLE {SR.Table} DISABLE TRIGGER USER"));   // owner-only fixture: corrupt the stored holding to exceed on-hand
        Assert.Null(await InTx($"UPDATE {SR.Table} SET {SR.Quantity} = 15 WHERE {SR.Id} = '{made.Id}'"));
        Assert.Null(await InTx($"ALTER TABLE {SR.Table} ENABLE TRIGGER USER"));
        var r = (await model.AvailabilityAsync(user, Company.Id, Fifo.Id, W1.Id)).Value!;
        Assert.True(r.R1Violated);
        Assert.Equal((10m, 15m, 0m), (r.OnHand, r.Reserved, r.Available));   // never negative, on-hand untouched
    }

    [PostgresFact]
    public async Task A03_unauthorized_warehouses_are_dropped_before_any_store_or_minimum_read()
    {
        var (svc, _, store, mins, model) = await Build();
        Assert.True((await svc.CreateAsync(user, Company.Id, new ReservationRequest(Fifo.Id, W1.Id, 2m, "SO-1", "hold", null, "k1"))).IsOk);
        var denied = await model.AvailabilityAsync(user, Company.Id, Fifo.Id, W2.Id);
        Assert.Equal(ConfigStatus.Forbidden, denied.Status);
        var sum = await model.SummaryAsync(user, Company.Id, [(Fifo.Id, W1.Id), (Fifo.Id, W2.Id)]);
        Assert.True(sum.IsOk, sum.Code + " " + sum.Status);
        var rows = sum.Value!;
        Assert.Equal([(Fifo.Id, W1.Id)], rows.Select(x => (x.ItemId, x.WarehouseId)));
        Assert.DoesNotContain(store.AvailableReads, x => x.Warehouse == W2.Id);
        Assert.DoesNotContain(mins.Asked, x => x.Warehouse == W2.Id);
    }

    [PostgresFact]
    public async Task A04_low_stock_is_judged_on_physical_on_hand_not_on_availability()
    {
        var (svc, _, _, _, model) = await Build();
        Assert.True((await svc.CreateAsync(user, Company.Id, new ReservationRequest(Fifo.Id, W1.Id, 4m, "SO-1", "hold", null, "k1"))).IsOk);
        var set = Ok(await MinSvc.SetAsync(Admin.Id, Company.Id, Fifo.Id, W1.Id, null, 8m));
        var row = (await model.SummaryAsync(user, Company.Id, [(Fifo.Id, W1.Id)])).Value!.Single();
        Assert.Equal((10m, 4m, 6m), (row.OnHand, row.Reserved, row.Available));   // available 6 < minimum 8, physical 10 >= 8
        Assert.False(row.LowStock);
        Ok(await MinSvc.SetAsync(Admin.Id, Company.Id, Fifo.Id, W1.Id, set.Revision, 12m));
        Assert.True((await model.SummaryAsync(user, Company.Id, [(Fifo.Id, W1.Id)])).Value!.Single().LowStock);
    }

    [PostgresFact]
    public async Task A05_a_missing_minimum_reads_null_and_the_low_stock_flag_is_unknown_never_zero_based()
    {
        var (_, _, _, _, model) = await Build(true);
        var adapter = Master2ReservationMinimumAdapter.Over(Company.Id, MinSvc);
        Assert.Null(await adapter.MinimumAsync(Fifo.Id, W2.Id, default));
        var sum = await model.SummaryAsync(user, Company.Id, [(Fifo.Id, W2.Id)]);
        Assert.True(sum.IsOk, sum.Code + " " + sum.Status);
        var row = sum.Value!.Single();
        Assert.Null(row.LowStock);
        Assert.Equal((5m, 0m, 5m), (row.OnHand, row.Reserved, row.Available));
    }

    [PostgresFact]
    public async Task A06_the_adapter_is_bound_to_one_company_and_another_company_never_yields_the_first_companys_minimum()
    {
        await Build();
        Ok(await MinSvc.SetAsync(Admin.Id, Company.Id, Fifo.Id, W1.Id, null, 8m));
        var seen = new List<Guid>();
        MinStockLister recording = (c, vis, i, w, o, l, ct) => { seen.Add(c); return MinSvc.ListAsync(c, vis, i, w, o, l, ct); };
        var adapterA = new Master2ReservationMinimumAdapter(Company.Id, recording);
        Assert.Equal(8m, await adapterA.MinimumAsync(Fifo.Id, W1.Id, default));
        Assert.Equal([Company.Id], seen.Distinct());
        // another company (same item and warehouse ids) never receives company A's figure: with no database for it the read fails closed (never a value, never zero)
        var adapterB = new Master2ReservationMinimumAdapter(Guid.NewGuid(), recording);
        await Assert.ThrowsAsync<CompanyDatabaseException>(() => adapterB.MinimumAsync(Fifo.Id, W1.Id, default));
        // LIMIT: a real second company database under the runtime role is composed in M2-QA-01 / M2-QA-05 (ChainPgTestBase fixtures)
    }
}
