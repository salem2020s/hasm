using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Inventory.Reservations;

namespace Hasm.Infrastructure.Tests.Reservations;

/// <summary>Programmable access: the warehouses a user may use per permission code (shared by the Master reservation flow tests).</summary>
internal sealed class MasterResAccess : IReservationAccess
{
    public readonly Dictionary<(Guid User, string Code), HashSet<Guid>> Grants = [];
    public void Grant(Guid user, string code, params Guid[] warehouses) { if (!Grants.TryGetValue((user, code), out var s)) Grants[(user, code)] = s = []; foreach (var w in warehouses) s.Add(w); }
    public Task<IReadOnlySet<Guid>> WarehousesAsync(Guid user, Guid company, string permissionCode, CancellationToken ct) =>
        Task.FromResult<IReadOnlySet<Guid>>(Grants.TryGetValue((user, permissionCode), out var s) ? new HashSet<Guid>(s) : new HashSet<Guid>());
}

/// <summary>M-RES-05: availability and summary read path over a programmable store (so an inconsistent store can be simulated).</summary>
public class MasterReservationReadModelTests
{
    private static readonly Guid Co = Guid.NewGuid(), U = Guid.NewGuid(), W1 = Guid.NewGuid(), W2 = Guid.NewGuid(), I1 = Guid.NewGuid(), I2 = Guid.NewGuid();

    private sealed class Store : IReservationStore
    {
        public readonly Dictionary<(Guid, Guid), AvailableStockView> Views = [];
        public readonly List<(Guid, Guid)> Reads = [];
        public Task<AvailableStockView> ReadAvailableAsync(Guid itemId, Guid warehouseId, CancellationToken ct) { lock (Reads) Reads.Add((itemId, warehouseId)); return Task.FromResult(Views[(itemId, warehouseId)]); }
        public Task<T> WithPositionLockAsync<T>(Guid itemId, Guid warehouseId, Func<IReservationPosition, Task<T>> work, CancellationToken ct) => throw new NotSupportedException();
        public Task<StockReservation?> GetAsync(Guid id, CancellationToken ct) => throw new NotSupportedException();
        public Task<ReservationPage> ListAsync(IReadOnlyCollection<Guid> v, Guid? i, Guid? w, bool a, int o, int l, CancellationToken ct) => throw new NotSupportedException();
        public Task<StockReservation?> ReleaseIfActiveAsync(Guid id, Guid actor, string reason, ReservationAuditEntry audit, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class Mins : IReservationMinimumSource
    {
        public readonly Dictionary<(Guid, Guid), decimal> Values = [];
        public Task<decimal?> MinimumAsync(Guid i, Guid w, CancellationToken ct) => Task.FromResult(Values.TryGetValue((i, w), out var v) ? v : (decimal?)null);
    }

    private readonly Store _store = new(); private readonly MasterResAccess _access = new(); private readonly Mins _mins = new();
    private MasterReservationReadModel Model(bool on = true) => new(_store, _access, _mins, new ReservationGate(on));

    public MasterReservationReadModelTests() { _access.Grant(U, ReservationPermissions.View, W1); }

    [Fact] public async Task Availability_keeps_exact_decimals_from_one_read()
    {
        _store.Views[(I1, W1)] = new(I1, W1, 10.1234567891m, 3.0000000001m, 7.1234567890m);
        var r = (await Model().AvailabilityAsync(U, Co, I1, W1)).Value!;
        Assert.Equal((10.1234567891m, 3.0000000001m, 7.1234567890m, false, false), (r.OnHand, r.Reserved, r.Available, r.R1Violated, r.TotalsInconsistent));
        Assert.Single(_store.Reads);
    }

    [Fact] public async Task A_store_that_oversubscribes_or_miscomputes_is_reported_not_concealed()
    {
        _store.Views[(I1, W1)] = new(I1, W1, 5m, 8m, -3m);   // R1 violated; the store's own available is negative
        var over = (await Model().AvailabilityAsync(U, Co, I1, W1)).Value!;
        Assert.True(over.R1Violated); Assert.Equal(0m, over.Available); Assert.Equal(5m, over.OnHand); Assert.Equal(8m, over.Reserved); Assert.False(over.TotalsInconsistent);
        _store.Views[(I2, W1)] = new(I2, W1, 10m, 2m, 9m);   // available disagrees with onhand - reserved
        var bad = (await Model().AvailabilityAsync(U, Co, I2, W1)).Value!;
        Assert.True(bad.TotalsInconsistent); Assert.Equal(8m, bad.Available);   // recomputed, flagged
    }

    [Fact] public async Task Gate_off_and_unviewable_warehouse_never_read_the_store()
    {
        _store.Views[(I1, W2)] = new(I1, W2, 1m, 0m, 1m);
        Assert.Equal(ReservationCodes.NotEnabled, (await Model(false).AvailabilityAsync(U, Co, I1, W1)).Code);
        Assert.Equal(ConfigStatus.Forbidden, (await Model().AvailabilityAsync(U, Co, I1, W2)).Status);
        Assert.Equal(ConfigStatus.Forbidden, (await Model().AvailabilityAsync(Guid.NewGuid(), Co, I1, W1)).Status);
        Assert.Empty(_store.Reads);
    }

    [Fact] public async Task Low_stock_is_judged_on_physical_on_hand_not_on_available()
    {
        _store.Views[(I1, W1)] = new(I1, W1, 10m, 8m, 2m); _mins.Values[(I1, W1)] = 5m;   // available 2 < 5, physical 10 >= 5: no flag
        _store.Views[(I2, W1)] = new(I2, W1, 4m, 0m, 4m); _mins.Values[(I2, W1)] = 5m;    // physical 4 < 5: flag
        var rows = (await Model().SummaryAsync(U, Co, [(I2, W1), (I1, W1)])).Value!;
        var a = rows.Single(r => r.ItemId == I1); var b = rows.Single(r => r.ItemId == I2);
        Assert.False(a.LowStock); Assert.Equal(2m, a.Available); Assert.True(b.LowStock);
        Assert.Equal(rows.OrderBy(r => r.ItemId).ThenBy(r => r.WarehouseId).Select(r => r.ItemId), rows.Select(r => r.ItemId));
    }

    [Fact] public async Task No_minimum_means_no_flag_and_unauthorized_pairs_are_absent_and_never_read()
    {
        _store.Views[(I1, W1)] = new(I1, W1, 1m, 0m, 1m); _store.Views[(I1, W2)] = new(I1, W2, 99m, 0m, 99m);
        var rows = (await Model().SummaryAsync(U, Co, [(I1, W1), (I1, W2), (I1, W1)])).Value!;
        Assert.Single(rows); Assert.Null(rows[0].LowStock);
        Assert.DoesNotContain((I1, W2), _store.Reads); Assert.Single(_store.Reads);   // duplicates collapse too
    }

    [Fact] public async Task Summary_is_bounded_and_flags_inconsistency_per_row()
    {
        var pairs = Enumerable.Range(0, MasterReservationReadModel.MaxPairs + 1).Select(_ => (Guid.NewGuid(), W1)).ToList();
        var big = await Model().SummaryAsync(U, Co, pairs);
        Assert.Equal(ConfigStatus.Invalid, big.Status); Assert.Equal(MasterReservationReadModel.TooManyPairs, big.Fields![0].Code);
        _store.Views[(I1, W1)] = new(I1, W1, 5m, 8m, -3m);
        var row = (await Model().SummaryAsync(U, Co, [(I1, W1)])).Value!.Single();
        Assert.True(row.R1Violated); Assert.Equal(0m, row.Available);
        Assert.Equal(ConfigStatus.Forbidden, (await Model().SummaryAsync(Guid.NewGuid(), Co, [(I1, W1)])).Status);
    }
}
