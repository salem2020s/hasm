using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.Inventory.Reservations;
using SR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockReservation;
using WH = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Warehouse;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Part B M-1 (warehouse): warehouse deactivation versus reservation creation. LOCAL EVIDENCE, WRITTEN NOT RUN by the author (the lead runs it through scripts/test-pg/cloud-validate.sh). The reservation path reads the warehouse row FOR SHARE and the deactivation holds it
/// FOR UPDATE and refuses while an active reservation exists (contract 4.6), so the end state never has an active reservation on an inactive warehouse.
/// </summary>
public class MasterReservationWarehouseDeactivationRaceTests : NegativeStockTestBase
{
    private sealed class Access(params Guid[] warehouses) : IReservationAccess
    {
        public Task<IReadOnlySet<Guid>> WarehousesAsync(Guid user, Guid company, string permissionCode, CancellationToken ct) => Task.FromResult<IReadOnlySet<Guid>>(warehouses.ToHashSet());
    }

    private readonly Guid user = Guid.NewGuid();

    private async Task<(ReservationService Svc, CompanyWarehouseService Wh)> Build()
    {
        await PrepareNegative();
        await Receive(Fifo, 10m, 100m);
        var store = new SqlReservationStore(Company.Id, Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Cost);
        var svc = new ReservationService(store, new Access(W1.Id), new ConstantReservationPolicy(), new ReservationGate(true), store);
        return (svc, new CompanyWarehouseService(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), TrialEntitlementPolicy.Instance, Clock));
    }

    private ReservationRequest Req(string key) => new(Fifo.Id, W1.Id, 4m, "SO-1", "hold", null, key);
    private Task<long> ActiveOnWarehouse() => Sql<long>($"SELECT count(*) FROM {SR.Table} WHERE {SR.WarehouseId} = '{W1.Id}' AND {SR.Status} = 0");
    private Task<bool> WarehouseActive() => Sql<bool>($"SELECT {WH.IsActive} FROM {WH.Table} WHERE {WH.Id} = '{W1.Id}'");

    [PostgresFact]
    public async Task W01_deactivation_is_refused_while_an_active_reservation_exists_and_nothing_changes()
    {
        var (svc, wh) = await Build();
        Assert.True((await svc.CreateAsync(user, Company.Id, Req("w01"))).IsOk);
        var current = (await wh.GetAsync(Company.Id, W1.Id))!;
        var r = await wh.DeactivateAsync(Admin.Id, Company.Id, W1.Id, current.Revision);
        Assert.Equal((ConfigStatus.Conflict, "warehouse_has_active_reservations"), (r.Status, r.Code));
        Assert.True(await WarehouseActive());
        Assert.Equal(1L, await ActiveOnWarehouse());
    }

    [PostgresFact]
    public async Task W02_after_a_committed_deactivation_a_reservation_is_refused_as_warehouse_not_active()
    {
        var (svc, wh) = await Build();
        var current = (await wh.GetAsync(Company.Id, W1.Id))!;
        Assert.True((await wh.DeactivateAsync(Admin.Id, Company.Id, W1.Id, current.Revision)).IsOk);
        var r = await svc.CreateAsync(user, Company.Id, Req("w02"));
        Assert.Equal((ConfigStatus.Conflict, ReservationCodes.WarehouseNotActive), (r.Status, r.Code));
        Assert.Equal(0L, await ActiveOnWarehouse());
    }

    [PostgresFact]
    public async Task W03_concurrent_creation_and_deactivation_never_leave_an_active_reservation_on_an_inactive_warehouse()
    {
        var (svc, wh) = await Build();
        var current = (await wh.GetAsync(Company.Id, W1.Id))!;
        var gate = new TaskCompletionSource<bool>();
        var create = Task.Run(async () => { await gate.Task; return await svc.CreateAsync(user, Company.Id, Req("w03")); });
        var deactivate = Task.Run(async () => { await gate.Task; return await wh.DeactivateAsync(Admin.Id, Company.Id, W1.Id, current.Revision); });
        gate.SetResult(true);
        await Task.WhenAll(create, deactivate);
        var c = await create; var d = await deactivate;
        // exactly one side wins; the loser is refused with its stable code (or a serialization-style failure is never an accepted outcome)
        Assert.True(c.IsOk ^ d.IsOk, $"create={c.Status}/{c.Code} deactivate={d.Status}/{d.Code}");
        var warehouseActive = await WarehouseActive();
        var active = await ActiveOnWarehouse();
        Assert.False(!warehouseActive && active > 0, "an active reservation exists on an inactive warehouse");
        if (c.IsOk) { Assert.True(warehouseActive); Assert.Equal(1L, active); Assert.Equal("warehouse_has_active_reservations", d.Code); }
        else { Assert.False(warehouseActive); Assert.Equal(0L, active); Assert.Equal(ReservationCodes.WarehouseNotActive, c.Code); }
    }

    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(1500);
    private static async Task<bool> StillWaiting(Task t) => await Task.WhenAny(t, Task.Delay(Settle)) != t;

    /// <summary>Opens a second connection in its own transaction holding the warehouse row lock (FOR UPDATE = a deactivation in flight, FOR SHARE = a reservation creation in flight).</summary>
    private async Task<(Npgsql.NpgsqlConnection Conn, Npgsql.NpgsqlTransaction Tx)> HoldWarehouse(string mode)
    {
        var conn = await Resolver.OpenAsync(Company.Id, default);
        var tx = await conn.BeginTransactionAsync();
        await using var cmd = new Npgsql.NpgsqlCommand($"SELECT {WH.IsActive} FROM {WH.Table} WHERE {WH.Id} = @w FOR {mode}", conn, tx);
        cmd.Parameters.AddWithValue("w", W1.Id);
        await cmd.ExecuteScalarAsync();
        return (conn, tx);
    }

    [PostgresFact]
    public async Task W04_a_creation_WAITS_while_a_deactivation_holds_the_warehouse_row_and_is_then_refused_as_not_active()
    {
        var (svc, _) = await Build();
        var (conn, tx) = await HoldWarehouse("UPDATE");
        await using var _c = conn; await using var _t = tx;
        var create = Task.Run(() => svc.CreateAsync(user, Company.Id, Req("w04")));
        Assert.True(await StillWaiting(create), "the creation must block on the warehouse row lock held by the deactivation");
        await using (var off = new Npgsql.NpgsqlCommand($"UPDATE {WH.Table} SET {WH.IsActive} = false, {WH.ActivationEpoch} = {WH.ActivationEpoch} + 1, {WH.Revision} = {WH.Revision} + 1 WHERE {WH.Id} = @w", conn, tx)) { off.Parameters.AddWithValue("w", W1.Id); await off.ExecuteNonQueryAsync(); }
        await tx.CommitAsync();
        var r = await create.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal((ConfigStatus.Conflict, ReservationCodes.WarehouseNotActive), (r.Status, r.Code));
        Assert.Equal(0L, await ActiveOnWarehouse());
    }

    [PostgresFact]
    public async Task W05_a_deactivation_WAITS_while_a_creation_holds_the_warehouse_row_shared_and_succeeds_after_release()
    {
        var (_, wh) = await Build();
        var current = (await wh.GetAsync(Company.Id, W1.Id))!;
        var (conn, tx) = await HoldWarehouse("SHARE");
        await using var _c = conn; await using var _t = tx;
        var deactivate = Task.Run(() => wh.DeactivateAsync(Admin.Id, Company.Id, W1.Id, current.Revision));
        Assert.True(await StillWaiting(deactivate), "the deactivation must block on the share lock held by the in-flight creation");
        await tx.RollbackAsync();   // the creation ended without a reservation: nothing blocks the deactivation any more
        var r = await deactivate.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.True(r.IsOk, r.Code);
        Assert.False(await WarehouseActive());
    }

    [PostgresFact]
    public async Task W06_contract_4_6_deactivation_succeeds_after_the_only_active_reservation_is_released()
    {
        var (svc, wh) = await Build();
        var made = (await svc.CreateAsync(user, Company.Id, Req("w06"))).Value!;
        var current = (await wh.GetAsync(Company.Id, W1.Id))!;
        Assert.Equal("warehouse_has_active_reservations", (await wh.DeactivateAsync(Admin.Id, Company.Id, W1.Id, current.Revision)).Code);
        Assert.True((await svc.ReleaseAsync(user, Company.Id, made.Id, "done")).IsOk);
        var r = await wh.DeactivateAsync(Admin.Id, Company.Id, W1.Id, current.Revision);
        Assert.True(r.IsOk, r.Code);
        Assert.False(await WarehouseActive());
    }

    [PostgresFact]
    public async Task W07_an_expired_reservation_that_is_still_stored_as_active_does_not_block_deactivation()
    {
        var (svc, wh) = await Build();
        var made = (await svc.CreateAsync(user, Company.Id, Req("w07"))).Value!;
        Assert.Null(await InTx($"ALTER TABLE {SR.Table} DISABLE TRIGGER USER"));                    // owner-only fixture (as MasterReservationSqlStoreTests.S06): move the expiry into the past
        Assert.Null(await InTx($"UPDATE {SR.Table} SET {SR.ExpiresAtUtc} = {SR.CreatedAtUtc} - interval '30 minutes', {SR.CreatedAtUtc} = {SR.CreatedAtUtc} - interval '1 hour' WHERE {SR.Id} = '{made.Id}'"));
        Assert.Null(await InTx($"ALTER TABLE {SR.Table} ENABLE TRIGGER USER"));
        var current = (await wh.GetAsync(Company.Id, W1.Id))!;
        var r = await wh.DeactivateAsync(Admin.Id, Company.Id, W1.Id, current.Revision);
        Assert.True(r.IsOk, r.Code);   // the stored status is still Active but the active predicate (expiry at the transaction instant) is false
    }
}
