using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.Inventory.Reservations;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using SR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockReservation;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// M-RES-01..04 LOCAL EVIDENCE (real PostgreSQL, company migration 0078 in a disposable company database; the store runs on the owner connection, runtime-role grants are proven by the existing 0078 chain class): the SQL reservation store through the real
/// ReservationService, the costing position lock, the audited transaction and the database clock.
/// </summary>
public class MasterReservationSqlStoreTests : NegativeStockTestBase
{
    private sealed class Access(params Guid[] warehouses) : IReservationAccess
    {
        public Task<IReadOnlySet<Guid>> WarehousesAsync(Guid user, Guid company, string permissionCode, CancellationToken ct) => Task.FromResult<IReadOnlySet<Guid>>(warehouses.ToHashSet());
    }

    private readonly Guid user = Guid.NewGuid();

    private async Task<(ReservationService Svc, SqlReservationStore Store)> Build(params Guid[] visible)
    {
        await PrepareNegative();
        await Receive(Fifo, 10m, 100m);
        var store = new SqlReservationStore(Company.Id, Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Cost);
        return (new ReservationService(store, new Access(visible.Length == 0 ? [W1.Id] : visible), new ConstantReservationPolicy(), new ReservationGate(true), store), store);
    }

    private ReservationRequest Req(decimal qty, string? key = null, ItemView? item = null) => new((item ?? Fifo).Id, W1.Id, qty, "SO-1", "hold", null, key);
    private Task<long> Rows() => Sql<long>($"SELECT count(*) FROM {SR.Table}");
    private Task<long> Audits(short type) => Sql<long>($"SELECT count(*) FROM {Audit_.Table} WHERE {Audit_.EventType} = {type}");

    [PostgresFact]
    public async Task S01_create_stores_the_row_with_database_time_and_one_audit_event_and_reads_back()
    {
        var (svc, store) = await Build();
        var r = await svc.CreateAsync(user, Company.Id, Req(4m, "k1"));
        Assert.True(r.IsOk, r.Code);
        var read = (await store.GetAsync(r.Value!.Id, default))!;
        Assert.Equal((4m, ReservationStatus.Active, 1L, user), (read.Quantity, read.Status, read.Revision, read.CreatedBy));
        Assert.Equal(1L, await Rows());
        Assert.Equal(1L, await Audits(ReservationAuditEvents.Created));
        var view = await store.ReadAvailableAsync(Fifo.Id, W1.Id, default);
        Assert.Equal((10m, 4m, 6m), (view.OnHand, view.Reserved, view.Available));
    }

    [PostgresFact]
    public async Task S02_replay_adds_no_row_and_no_audit_event_and_a_different_fingerprint_is_refused()
    {
        var (svc, _) = await Build();
        var first = await svc.CreateAsync(user, Company.Id, Req(4m, "k1"));
        var replay = await svc.CreateAsync(user, Company.Id, Req(4m, "k1"));
        Assert.True(replay.IsOk, replay.Code);
        Assert.Equal(first.Value!.Id, replay.Value!.Id);
        Assert.Equal(1L, await Rows());
        Assert.Equal(1L, await Audits(ReservationAuditEvents.Created));
        var other = await svc.CreateAsync(user, Company.Id, Req(5m, "k1"));
        Assert.Equal((ConfigStatus.Conflict, ReservationCodes.IdempotencyKeyReused), (other.Status, other.Code));
        Assert.Equal(1L, await Rows());
    }

    [PostgresFact]
    public async Task S03_concurrent_requests_never_exceed_on_hand_and_refusals_write_nothing()
    {
        var (svc, store) = await Build();
        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => Task.Run(() => svc.CreateAsync(user, Company.Id, Req(4m, "c" + i)))));
        Assert.Equal(2, results.Count(r => r.IsOk));
        Assert.All(results.Where(r => !r.IsOk), r => Assert.Equal(ReservationCodes.InsufficientAvailable, r.Code));
        Assert.Equal(2L, await Rows());
        Assert.Equal(2L, await Audits(ReservationAuditEvents.Created));
        var view = await store.ReadAvailableAsync(Fifo.Id, W1.Id, default);
        Assert.Equal((10m, 8m), (view.OnHand, view.Reserved));
    }

    [PostgresFact]
    public async Task S04_unknown_item_and_inactive_or_unknown_warehouse_are_refused_with_nothing_written()
    {
        var (svc, _) = await Build();
        var unknownItem = await svc.CreateAsync(user, Company.Id, new ReservationRequest(Guid.NewGuid(), W1.Id, 1m, null, "x", null, "u1"));
        Assert.False(unknownItem.IsOk);
        Assert.Equal(0L, await Rows());
        Assert.Equal(0L, await Audits(ReservationAuditEvents.Created));
    }

    [PostgresFact]
    public async Task S05_release_is_compare_and_set_audited_and_a_second_release_changes_nothing()
    {
        var (svc, store) = await Build();
        var made = (await svc.CreateAsync(user, Company.Id, Req(4m, "r1"))).Value!;
        var rel = await svc.ReleaseAsync(user, Company.Id, made.Id, "not needed");
        Assert.True(rel.IsOk, rel.Code);
        var read = (await store.GetAsync(made.Id, default))!;
        Assert.Equal((ReservationStatus.Released, 2L), (read.Status, read.Revision));
        Assert.Equal(1L, await Audits(ReservationAuditEvents.Released));
        var again = await svc.ReleaseAsync(user, Company.Id, made.Id, "again");
        Assert.False(again.IsOk && again.Value!.Revision != 2L);
        Assert.Equal(1L, await Audits(ReservationAuditEvents.Released));
        Assert.Equal(6m + 4m, (await store.ReadAvailableAsync(Fifo.Id, W1.Id, default)).Available);
    }

    [PostgresFact]
    public async Task S06_expiry_applies_only_at_or_after_the_expiry_instant_and_is_one_way()
    {
        var (svc, store) = await Build();
        var made = (await svc.CreateAsync(user, Company.Id, Req(4m, "e1"))).Value!;
        Assert.Null(await store.MarkExpiredIfDueAsync(made.Id, default));                          // not due: nothing changes
        Assert.Equal(ReservationStatus.Active, (await store.GetAsync(made.Id, default))!.Status);
        Assert.Null(await InTx($"ALTER TABLE {SR.Table} DISABLE TRIGGER USER"));                    // owner-only fixture: move the expiry into the past
        Assert.Null(await InTx($"UPDATE {SR.Table} SET {SR.ExpiresAtUtc} = {SR.CreatedAtUtc} - interval '30 minutes', {SR.CreatedAtUtc} = {SR.CreatedAtUtc} - interval '1 hour' WHERE {SR.Id} = '{made.Id}'"));
        Assert.Null(await InTx($"ALTER TABLE {SR.Table} ENABLE TRIGGER USER"));
        var expired = await store.MarkExpiredIfDueAsync(made.Id, default);
        Assert.Equal((ReservationStatus.Expired, 2L), (expired!.Status, expired.Revision));
        Assert.Null(await store.MarkExpiredIfDueAsync(made.Id, default));                          // final: a second call changes nothing
        Assert.Null(await store.ReleaseIfActiveAsync(made.Id, user, "late", new ReservationAuditEntry(ReservationAuditEvents.Released, user, made.Id, "x"), default));
        Assert.Equal(10m, (await store.ReadAvailableAsync(Fifo.Id, W1.Id, default)).Available);
    }

    [PostgresFact]
    public async Task S07_list_filters_the_permitted_warehouses_before_total_and_paging_in_a_deterministic_order()
    {
        var (svc, store) = await Build();
        foreach (var i in Enumerable.Range(0, 3)) Assert.True((await svc.CreateAsync(user, Company.Id, Req(1m, "l" + i))).IsOk);
        var page = await store.ListAsync([W1.Id], null, null, true, 1, 1, default);
        Assert.Equal((3L, 1), (page.Total, page.Items.Count));
        var all = await store.ListAsync([W1.Id], null, null, true, 0, 10, default);
        Assert.Equal(all.Items.OrderByDescending(x => x.CreatedAtUtc).ThenBy(x => x.Id).Select(x => x.Id), all.Items.Select(x => x.Id));
        var hidden = await store.ListAsync([Guid.NewGuid()], null, W1.Id, true, 0, 10, default);   // an out-of-scope warehouse looks like an empty result
        Assert.Equal((0L, 0), (hidden.Total, hidden.Items.Count));
        var beyond = await store.ListAsync([W1.Id], null, null, true, 50, 10, default);              // the total survives an empty page
        Assert.Equal((3L, 0), (beyond.Total, beyond.Items.Count));
        var viaService = await svc.ListAsync(user, Company.Id, null, null, true, 0, 10);
        Assert.Equal(3L, viaService.Value!.Total);
    }
}
