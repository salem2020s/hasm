using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.Inventory.Reservations;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using SR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockReservation;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// M-QA-03 LOCAL EVIDENCE (real PostgreSQL, 0078 installed): reservation persistence invariants of SqlReservationStore: no oversubscription under concurrency, row and audit commit or roll back together (a failure after the insert leaves neither), release and its audit are
/// atomic, and a release through the resolution path (kind 2) without its stored approval is refused by the database (the frozen-resolution rule; the resolution store itself is covered by MasterReservationResolutionSqlTests).
/// </summary>
public class MasterReservationPersistenceInvariantTests : NegativeStockTestBase
{
    private sealed class Access(params Guid[] warehouses) : IReservationAccess
    {
        public Task<IReadOnlySet<Guid>> WarehousesAsync(Guid user, Guid company, string permissionCode, CancellationToken ct) => Task.FromResult<IReadOnlySet<Guid>>(warehouses.ToHashSet());
    }

    private readonly Guid user = Guid.NewGuid();

    private async Task<(ReservationService Svc, SqlReservationStore Store)> Build()
    {
        await PrepareNegative();
        await Receive(Fifo, 10m, 100m);
        var store = new SqlReservationStore(Company.Id, Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Cost);
        return (new ReservationService(store, new Access(W1.Id), new ConstantReservationPolicy(), new ReservationGate(true), store), store);
    }

    private Task<long> Rows() => Sql<long>($"SELECT count(*) FROM {SR.Table}");
    private Task<long> Audits() => Sql<long>($"SELECT count(*) FROM {Audit_.Table} WHERE {Audit_.EventType} IN ({ReservationAuditEvents.Created}, {ReservationAuditEvents.Released})");

    [PostgresFact]
    public async Task Q01_concurrent_requests_never_oversubscribe_the_position_and_every_row_has_exactly_one_audit_event()
    {
        var (svc, store) = await Build();
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => Task.Run(() => svc.CreateAsync(user, Company.Id, new ReservationRequest(Fifo.Id, W1.Id, 3m, "SO", "hold", null, "k" + i)))));
        var ok = results.Count(r => r.IsOk);
        Assert.Equal(3, ok);                                                  // 10 on hand, 3 each: exactly three fit
        Assert.True(await Sql<decimal>($"SELECT coalesce(sum({SR.Quantity}), 0) FROM {SR.Table} WHERE {SR.Status} = 0") <= 10m);
        Assert.Equal((3L, 3L), (await Rows(), await Audits()));
        var view = await store.ReadAvailableAsync(Fifo.Id, W1.Id, default);
        Assert.Equal((10m, 9m, 1m), (view.OnHand, view.Reserved, view.Available));
    }

    [PostgresFact]
    public async Task Q02_a_failure_after_the_insert_leaves_neither_the_row_nor_its_audit_event()
    {
        var (_, store) = await Build();
        var now = DateTimeOffset.UtcNow;
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.WithPositionLockAsync<int>(Fifo.Id, W1.Id, async pos =>
        {
            var row = new StockReservation(Guid.NewGuid(), Fifo.Id, W1.Id, 2m, ReservationStatus.Active, null, "hold", user, pos.NowUtc, pos.NowUtc.AddHours(1), null, null, null, "rb", "fp", 1);
            Assert.True(await pos.InsertAsync(row, new ReservationAuditEntry(ReservationAuditEvents.Created, user, row.Id, "d"), default));
            throw new InvalidOperationException("failure after the insert");
        }, default));
        Assert.Equal((0L, 0L), (await Rows(), await Audits()));
    }

    [PostgresFact]
    public async Task Q03_a_release_and_its_audit_commit_together_and_a_second_release_changes_nothing()
    {
        var (svc, store) = await Build();
        var made = (await svc.CreateAsync(user, Company.Id, new ReservationRequest(Fifo.Id, W1.Id, 4m, "SO", "hold", null, "r1"))).Value!;
        Assert.True((await svc.ReleaseAsync(user, Company.Id, made.Id, "done")).IsOk);
        Assert.Equal((2L, 1), (await Audits(), await Sql<int>($"SELECT {SR.Status}::int FROM {SR.Table} WHERE {SR.Id} = '{made.Id}'")));
        Assert.Null(await store.ReleaseIfActiveAsync(made.Id, user, "again", new ReservationAuditEntry(ReservationAuditEvents.Released, user, made.Id, "x"), default));
        Assert.Equal(2L, await Audits());                                     // the refused second release wrote no event
        Assert.Equal(2L, await Sql<long>($"SELECT {SR.Revision} FROM {SR.Table} WHERE {SR.Id} = '{made.Id}'"));
    }

    [PostgresFact]
    public async Task Q04_a_resolution_release_without_its_stored_approval_is_refused_by_the_database()
    {
        var (svc, _) = await Build();
        var made = (await svc.CreateAsync(user, Company.Id, new ReservationRequest(Fifo.Id, W1.Id, 4m, "SO", "hold", null, "q4"))).Value!;
        var forged = $"UPDATE {SR.Table} SET {SR.Status} = 1, {SR.ReleasedBy} = '{user}', {SR.ReleasedAtUtc} = now(), {SR.ReleaseKind} = 2, {SR.ReleaseReason} = 'forged', {SR.ResolutionRef} = '{Guid.NewGuid()}', {SR.Revision} = 2 WHERE {SR.Id} = '{made.Id}'";
        Assert.NotNull(await InTx(forged));
        Assert.Equal(0, await Sql<int>($"SELECT {SR.Status}::int FROM {SR.Table} WHERE {SR.Id} = '{made.Id}'"));
        // mutant (disposable database): with the row guard switched off a SECOND independent barrier still refuses the forged reference (the foreign key to the stored approval, 23503); the state stays active
        Assert.Equal("23503", await InTx($"ALTER TABLE {SR.Table} DISABLE TRIGGER {SR.TrRow}", forged, $"ALTER TABLE {SR.Table} ENABLE TRIGGER {SR.TrRow}"));
        Assert.Equal(0, await Sql<int>($"SELECT {SR.Status}::int FROM {SR.Table} WHERE {SR.Id} = '{made.Id}'"));
    }
}
