using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.Inventory.Reservations;
using Npgsql;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using PO = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostPosition;
using SR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockReservation;
using RQ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReservationResolutionRequest;
using AP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReservationResolution;
using IT = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReservationResolutionItem;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// The PostgreSQL store of the reservation-resolution service (SqlReservationResolutionStore, INERT, not registered) against real PostgreSQL with the company chain 0078 applied. NOT EXECUTED when authored (the authoring VM must not run
/// PostgreSQL facts): the lead runs them through scripts/test-pg/cloud-validate.sh. The mandatory-reversal source is a test double (GAP G-1/G-2 of the report: no allow-list exists); reservations are written as the OWNER of the disposable
/// database, every value a literal. Disposable cluster only.
/// TODO before ACTIVATION (review L-1): add a PostgresRoleFact that runs the store as the real runtime role (0078 protected patch D4-M1 grants SELECT, INSERT and the seven release columns); these facts run as the database owner and do not prove the grants.
/// </summary>
public class ReservationResolutionStoreFacts : NegativeStockTestBase
{
    private sealed class Source : IMandatoryReversalSource
    {
        public readonly Dictionary<string, ReversalFacts> Known = new();
        public decimal OnHandAfter;
        public Task<ReversalFacts?> FindAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction, string reversalRef, CancellationToken ct) => Task.FromResult(Known.TryGetValue(reversalRef, out var f) ? f : null);
        public Task<decimal?> OnHandAfterAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string reversalRef, ReversalFacts facts, CancellationToken ct) => Task.FromResult<decimal?>(OnHandAfter);
    }

    private sealed class Access(params Guid[] warehouses) : IReservationResolutionAccess
    {
        public Task<IReadOnlySet<Guid>> WarehousesAsync(Guid user, Guid company, string permissionCode, CancellationToken ct) => Task.FromResult<IReadOnlySet<Guid>>(warehouses.ToHashSet());
    }

    private sealed class Poster(Func<IReservationResolutionUnit, Task<bool>> post) : IReservationReversalPoster
    {
        public int Calls;
        public Task<bool> PostAsync(IReservationResolutionUnit unit, string reversalRef, Guid approvalId, Guid actor, CancellationToken ct) { Calls++; return post(unit); }
    }

    private readonly Guid author = Guid.NewGuid(), maker = Guid.NewGuid(), checker = Guid.NewGuid(), checker2 = Guid.NewGuid();

    private async Task<(ReservationResolutionService Svc, Source Src, Poster Post, SqlReservationResolutionStore Store)> Build(bool known = true, decimal onHandAfter = 4m, Func<IReservationResolutionUnit, Task<bool>>? post = null, bool withSource = true)
    {
        await PrepareNegative();
        await Receive(Fifo, 10m, 100m);
        var src = new Source { OnHandAfter = onHandAfter };
        if (known) src.Known["REV-1"] = new ReversalFacts("REV-1", Fifo.Id, W1.Id, author);
        var store = new SqlReservationResolutionStore(Company.Id, Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Cost, withSource ? src : null);
        var poster = new Poster(post ?? (_ => Task.FromResult(true)));
        return (new ReservationResolutionService(store, new Access(W1.Id), new ConstantReservationResolutionPolicy(), new ReservationResolutionGate(true), poster), src, poster, store);
    }

    private async Task<Guid> Reserve(decimal quantity, ItemView? item = null)
    {
        var id = Guid.NewGuid();
        Assert.Null(await InTx($"INSERT INTO {SR.Table} ({SR.Id}, {SR.ItemId}, {SR.WarehouseId}, {SR.Quantity}, {SR.Status}, {SR.Reason}, {SR.CreatedBy}, {SR.CreatedAtUtc}, {SR.ExpiresAtUtc}, {SR.Revision}) " +
            $"VALUES ('{id}', '{(item ?? Fifo).Id}', '{W1.Id}', {quantity.ToString(System.Globalization.CultureInfo.InvariantCulture)}, 0, 'hold', '{Guid.NewGuid()}', now(), now() + interval '1 day', 1)"));
        return id;
    }

    private Task<int> StatusOf(Guid id) => Sql<int>($"SELECT {SR.Status}::int FROM {SR.Table} WHERE {SR.Id} = '{id}'");
    private Task<long> Rows(string table) => Sql<long>($"SELECT count(*) FROM {table}");
    private Task<long> AuditCount(short type) => Sql<long>($"SELECT count(*) FROM {Audit_.Table} WHERE {Audit_.EventType} = {type}");

    private static ResolutionRequest Req(params Guid[] ids) => new("REV-1", ids, "reversal of the receipt cannot wait");

    // ---------------------------------------------------------------------------------------------------------------- request

    [PostgresFact]
    public async Task Request_stores_the_request_and_the_frozen_selection_with_database_time_and_one_audit_event()
    {
        var (svc, _, _, store) = await Build();
        var held = await Reserve(8m);                                    // on hand 10, after the reversal 4, reserved 8: shortfall 4
        var r = Ok(await svc.RequestAsync(maker, Company.Id, Req(held)));
        Assert.Equal((4m, maker), (r.ShortfallAtSelection, r.RequestedBy));
        Assert.Equal(ResolutionStatus.Pending, r.Status);
        Assert.Equal(1L, await Rows(RQ.Table)); Assert.Equal(1L, await Rows(IT.Table)); Assert.Equal(0L, await Rows(AP.Table));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {RQ.Table} WHERE {RQ.Id} = '{r.Id}' AND {RQ.RequestedBy} = '{maker}' AND {RQ.ReversalReference} = 'REV-1' AND {RQ.Shortfall} = 4"));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {IT.Table} WHERE {IT.RequestId} = '{r.Id}' AND {IT.ReservationId} = '{held}' AND {IT.RevisionAtSelection} = 1"));
        // the stored request time is the database transaction time, the instant the service saw as NowUtc
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {RQ.Table} WHERE {RQ.Id} = '{r.Id}' AND {RQ.RequestedAtUtc} = '{r.RequestedAtUtc.UtcDateTime:O}'::timestamptz"));
        Assert.Equal(1L, await AuditCount(ReservationResolutionAuditEvents.Requested));
        Assert.Equal(0, await StatusOf(held));                           // the reservation is untouched
        var found = await ((IReservationResolutionStore)store).FindResolutionAsync(r.Id, default);
        Assert.Equal(r.Id, found!.Id);
    }

    [PostgresFact]
    public async Task Refusals_write_nothing_no_conflict_unknown_reversal_other_position_and_the_default_fail_closed_source()
    {
        var (svc, src, _, _) = await Build();
        var held = await Reserve(3m);
        var before = (await Rows(RQ.Table), await Rows(IT.Table), await Rows(Audit_.Table), await Rows(PO.Table));
        src.OnHandAfter = 9m;                                            // 9 covers the 3 reserved: no conflict
        Fails(await svc.RequestAsync(maker, Company.Id, Req(held)), ConfigStatus.Conflict, ReservationResolutionCodes.NoConflict);
        src.OnHandAfter = 4m;
        Fails(await svc.RequestAsync(maker, Company.Id, new ResolutionRequest("REV-UNKNOWN", [held], "x")), ConfigStatus.NotFound, ReservationResolutionCodes.ReversalNotFound);
        src.OnHandAfter = 2m; var other = await Reserve(5m, Avg);       // 3 held against 2: a real shortfall, so the other-position reservation is reported as not found
        Fails(await svc.RequestAsync(maker, Company.Id, Req(other)), ConfigStatus.NotFound, ReservationResolutionCodes.ReservationNotFound);
        Assert.Equal(before, (await Rows(RQ.Table), await Rows(IT.Table), await Rows(Audit_.Table), await Rows(PO.Table)));
        // the default source knows no reversal: fail closed
        var store = new SqlReservationResolutionStore(Company.Id, Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Cost);
        var svc2 = new ReservationResolutionService(store, new Access(W1.Id), new ConstantReservationResolutionPolicy(), new ReservationResolutionGate(true), new Poster(_ => Task.FromResult(true)));
        Fails(await svc2.RequestAsync(maker, Company.Id, Req(held)), ConfigStatus.NotFound, ReservationResolutionCodes.ReversalNotFound);
        Assert.Equal(0L, await Rows(RQ.Table));
    }

    [PostgresFact]
    public async Task A_second_pending_request_for_the_same_reversal_is_refused_under_the_position_lock()
    {
        var (svc, _, _, _) = await Build();
        var held = await Reserve(8m);
        Ok(await svc.RequestAsync(maker, Company.Id, Req(held)));
        Fails(await svc.RequestAsync(maker, Company.Id, Req(held)), ConfigStatus.Conflict, ReservationResolutionCodes.AlreadyPending);
        Assert.Equal(1L, await Rows(RQ.Table));
    }

    // ---------------------------------------------------------------------------------------------------------------- approve

    [PostgresFact]
    public async Task Approve_inserts_the_approval_then_releases_through_release_kind_2_with_the_approval_id_and_audits_every_step()
    {
        var (svc, _, post, _) = await Build();
        var a = await Reserve(5m); var b = await Reserve(3m);            // 8 reserved, after the reversal 4: shortfall 4
        var req = Ok(await svc.RequestAsync(maker, Company.Id, Req(a, b)));
        var done = Ok(await svc.ApproveAsync(checker, Company.Id, req.Id));
        Assert.Equal((ResolutionStatus.Approved, checker), (done.Status, done.ApprovedBy));
        Assert.Equal(1, post.Calls);
        Assert.Equal(1L, await Rows(AP.Table));
        foreach (var id in new[] { a, b })
        {
            Assert.Equal(1, await StatusOf(id));
            Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {SR.Table} WHERE {SR.Id} = '{id}' AND {SR.ReleaseKind} = 2 AND {SR.ResolutionRef} = '{done.ApprovalId}' AND {SR.ReleasedBy} = '{checker}' AND {SR.Revision} = 2 AND {SR.ReleaseReason} = 'reversal of the receipt cannot wait'"));
        }
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {AP.Table} WHERE {AP.Id} = '{done.ApprovalId}' AND {AP.RequestId} = '{req.Id}' AND {AP.ApprovedBy} = '{checker}'"));
        Assert.Equal((1L, 2L), (await AuditCount(ReservationResolutionAuditEvents.Approved), await AuditCount(ReservationAuditEvents.Released)));
        var again = await svc.ApproveAsync(checker2, Company.Id, req.Id);
        Fails(again, ConfigStatus.Conflict, ReservationResolutionCodes.NotPending);
        Assert.Equal(1L, await Rows(AP.Table));
    }

    [PostgresFact]
    public async Task Requester_and_reversal_author_cannot_approve_and_nothing_changes()
    {
        var (svc, _, post, _) = await Build();
        var held = await Reserve(8m);
        var req = Ok(await svc.RequestAsync(maker, Company.Id, Req(held)));
        var before = (await Rows(AP.Table), await Rows(Audit_.Table));
        Fails(await svc.ApproveAsync(maker, Company.Id, req.Id), ConfigStatus.Conflict, ReservationResolutionCodes.SameUser);
        Fails(await svc.ApproveAsync(author, Company.Id, req.Id), ConfigStatus.Conflict, ReservationResolutionCodes.ReversalAuthor);
        Assert.Equal(before, (await Rows(AP.Table), await Rows(Audit_.Table)));
        Assert.Equal((0, 0), (await StatusOf(held), post.Calls));
    }

    [PostgresFact]
    public async Task A_reversal_that_cannot_be_posted_or_a_poster_that_throws_rolls_back_the_approval_the_releases_and_the_audit()
    {
        var (svc, _, post, _) = await Build(post: _ => Task.FromResult(false));
        var held = await Reserve(8m);
        var req = Ok(await svc.RequestAsync(maker, Company.Id, Req(held)));
        var auditBefore = await Rows(Audit_.Table);
        Fails(await svc.ApproveAsync(checker, Company.Id, req.Id), ConfigStatus.Conflict, ReservationResolutionCodes.ReversalNotPostable);
        Assert.Equal(1, post.Calls);
        Assert.Equal((0L, 0, auditBefore), (await Rows(AP.Table), await StatusOf(held), await Rows(Audit_.Table)));
        var boom = new ReservationResolutionService(new SqlReservationResolutionStore(Company.Id, Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Cost, new Source { OnHandAfter = 4m, Known = { ["REV-1"] = new ReversalFacts("REV-1", Fifo.Id, W1.Id, author) } }),
            new Access(W1.Id), new ConstantReservationResolutionPolicy(), new ReservationResolutionGate(true), new Poster(_ => throw new InvalidOperationException("poster failed")));
        await Assert.ThrowsAsync<InvalidOperationException>(() => boom.ApproveAsync(checker, Company.Id, req.Id));
        Assert.Equal((0L, 0, auditBefore), (await Rows(AP.Table), await StatusOf(held), await Rows(Audit_.Table)));
    }

    [PostgresFact]
    public async Task A_selected_reservation_released_meanwhile_makes_the_approval_stale_and_nothing_is_written()
    {
        var (svc, _, _, _) = await Build();
        var held = await Reserve(8m);
        var req = Ok(await svc.RequestAsync(maker, Company.Id, Req(held)));
        Assert.Null(await InTx($"UPDATE {SR.Table} SET {SR.Status} = 1, {SR.ReleasedBy} = '{Guid.NewGuid()}', {SR.ReleasedAtUtc} = now(), {SR.ReleaseKind} = 1, {SR.ReleaseReason} = 'ordinary', {SR.Revision} = 2 WHERE {SR.Id} = '{held}'"));
        var auditBefore = await Rows(Audit_.Table);
        Fails(await svc.ApproveAsync(checker, Company.Id, req.Id), ConfigStatus.Conflict, ReservationResolutionCodes.Stale);
        Assert.Equal((0L, auditBefore), (await Rows(AP.Table), await Rows(Audit_.Table)));
    }

    [PostgresFact]
    public async Task Two_concurrent_approvals_serialize_on_the_position_lock_exactly_one_executes()
    {
        var (svc, _, post, _) = await Build();
        var held = await Reserve(8m);
        var req = Ok(await svc.RequestAsync(maker, Company.Id, Req(held)));
        var results = await Task.WhenAll(svc.ApproveAsync(checker, Company.Id, req.Id), svc.ApproveAsync(checker2, Company.Id, req.Id));
        Assert.Equal(1, results.Count(r => r.Status == ConfigStatus.Ok));
        Assert.Single(results, r => r.Status == ConfigStatus.Conflict && r.Code == ReservationResolutionCodes.NotPending);
        Assert.Equal((1L, 1, 1), (await Rows(AP.Table), await StatusOf(held), post.Calls));
    }

    // ---------------------------------------------------------------------------------------------------------------- lock

    [PostgresFact]
    public async Task The_store_waits_for_the_costing_engines_position_row_lock_before_it_reads_anything()
    {
        var (svc, _, _, _) = await Build();
        var held = await Reserve(8m);
        await using var owner = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await owner.OpenAsync();
        await using var tx = await owner.BeginTransactionAsync();
        await using (var lk = new NpgsqlCommand($"SELECT 1 FROM {PO.Table} WHERE {PO.ItemId} = '{Fifo.Id}' AND {PO.WarehouseId} = '{W1.Id}' FOR UPDATE", owner, tx)) await lk.ExecuteScalarAsync();
        var pending = svc.RequestAsync(maker, Company.Id, Req(held));
        await Task.Delay(1500);
        Assert.False(pending.IsCompleted, "the request must wait for the position row lock held by the other transaction");
        await tx.CommitAsync();
        Ok(await pending);
    }

    [PostgresFact]
    public async Task A_new_request_for_the_same_reversal_is_accepted_after_the_first_was_approved()
    {
        var (svc, src, _, _) = await Build();
        var a = await Reserve(7m); var b = await Reserve(3m);             // 10 reserved, after the reversal 4: shortfall 6, a alone covers it
        var first = Ok(await svc.RequestAsync(maker, Company.Id, Req(a)));
        Ok(await svc.ApproveAsync(checker, Company.Id, first.Id));
        src.OnHandAfter = 1m;                                             // 3 still reserved against 1: a new shortfall of 2
        var second = Ok(await svc.RequestAsync(maker, Company.Id, Req(b)));
        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(2L, await Rows(RQ.Table));
    }

    [PostgresFact]
    public async Task An_expired_reservation_never_counts_toward_the_shortfall_like_the_posting_guard()
    {
        var (svc, _, _, _) = await Build();
        var expired = Guid.NewGuid();
        Assert.Null(await InTx($"ALTER TABLE {SR.Table} DISABLE TRIGGER {SR.TrRow}",
            $"INSERT INTO {SR.Table} ({SR.Id}, {SR.ItemId}, {SR.WarehouseId}, {SR.Quantity}, {SR.Status}, {SR.Reason}, {SR.CreatedBy}, {SR.CreatedAtUtc}, {SR.ExpiresAtUtc}, {SR.Revision}) VALUES ('{expired}', '{Fifo.Id}', '{W1.Id}', 9, 0, 'old', '{Guid.NewGuid()}', now() - interval '2 days', now() - interval '1 hour', 1)",
            $"ALTER TABLE {SR.Table} ENABLE TRIGGER {SR.TrRow}"));
        var held = await Reserve(3m);                                     // active 3 against 4 after the reversal: no shortfall although 9 expired are stored
        Fails(await svc.RequestAsync(maker, Company.Id, Req(held)), ConfigStatus.Conflict, ReservationResolutionCodes.NoConflict);
        Assert.Equal(0L, await Rows(RQ.Table));
    }
}
