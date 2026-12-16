using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.Inventory.Reservations;
using Npgsql;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using SR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockReservation;
using RQ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReservationResolutionRequest;
using AP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReservationResolution;
using IT = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReservationResolutionItem;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// M-RES-06 LOCAL EVIDENCE (real PostgreSQL, company migration 0078): the reservation-resolution store and service run as the REAL per-company runtime role (the TODO L-1 of the owner-connection fact class): the frozen selected set, maker-checker, replay and
/// stale refusal, release kind 2 through the stored approval at the current revision, and D-667 atomicity: a failed or throwing controlled poster leaves the reservations, the approval and the audit unchanged. The mandatory-reversal source and the poster are TEST
/// doubles (no allow-list of reversal events and no accounting poster are in scope); nothing is posted and nothing is activated.
/// </summary>
public class MasterReservationResolutionSqlTests : NegativeStockTestBase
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

    /// <summary>The controlled test poster: the observable test effect is the list of approvals it was asked to post (a real poster would write the reversal in the same transaction).</summary>
    private sealed class Poster(Func<IReservationResolutionUnit, Task<bool>> post) : IReservationReversalPoster
    {
        public readonly List<Guid> Posted = [];
        public Task<bool> PostAsync(IReservationResolutionUnit unit, string reversalRef, Guid approvalId, Guid actor, CancellationToken ct) { Posted.Add(approvalId); return post(unit); }
    }

    private readonly Guid author = Guid.NewGuid(), maker = Guid.NewGuid(), checker = Guid.NewGuid(), checker2 = Guid.NewGuid();

    private async Task<(ReservationResolutionService Svc, Source Src, Poster Post)> Build(Func<IReservationResolutionUnit, Task<bool>>? post = null)
    {
        await PrepareNegative();
        await Receive(Fifo, 10m, 100m);
        await new CompanyRuntimeProvisioner(Configured(useRoleAdmin: true), Registry).GrantAsync(Company.Id);
        var runtime = RealResolver();
        var src = new Source { OnHandAfter = 4m };
        src.Known["REV-1"] = new ReversalFacts("REV-1", Fifo.Id, W1.Id, author);
        var store = new SqlReservationResolutionStore(Company.Id, runtime, new CompanyAuditedTransactions(runtime, Audit, Clock), Cost, src);
        var poster = new Poster(post ?? (_ => Task.FromResult(true)));
        return (new ReservationResolutionService(store, new Access(W1.Id), new ConstantReservationResolutionPolicy(), new ReservationResolutionGate(true), poster), src, poster);
    }

    private async Task<Guid> Reserve(decimal quantity)
    {
        var id = Guid.NewGuid();
        Assert.Null(await InTx($"INSERT INTO {SR.Table} ({SR.Id}, {SR.ItemId}, {SR.WarehouseId}, {SR.Quantity}, {SR.Status}, {SR.Reason}, {SR.CreatedBy}, {SR.CreatedAtUtc}, {SR.ExpiresAtUtc}, {SR.Revision}) " +
            $"VALUES ('{id}', '{Fifo.Id}', '{W1.Id}', {quantity.ToString(System.Globalization.CultureInfo.InvariantCulture)}, 0, 'hold', '{Guid.NewGuid()}', now(), now() + interval '1 day', 1)"));
        return id;
    }

    private Task<int> StatusOf(Guid id) => Sql<int>($"SELECT {SR.Status}::int FROM {SR.Table} WHERE {SR.Id} = '{id}'");
    private Task<long> Rows(string table) => Sql<long>($"SELECT count(*) FROM {table}");
    private static ResolutionRequest Req(params Guid[] ids) => new("REV-1", ids, "reversal of the receipt cannot wait");

    [PostgresRoleFact]
    public async Task D01_the_runtime_role_runs_request_and_approval_and_releases_through_kind_2_with_the_stored_approval()
    {
        var (svc, _, post) = await Build();
        var a = await Reserve(5m); var b = await Reserve(3m);                 // 8 reserved, 4 after the reversal: shortfall 4
        var req = Ok(await svc.RequestAsync(maker, Company.Id, Req(a, b)));
        Assert.Equal(2L, await Rows(IT.Table));                               // the frozen selection: one row per selected reservation
        var done = Ok(await svc.ApproveAsync(checker, Company.Id, req.Id));
        Assert.Equal((ResolutionStatus.Approved, checker), (done.Status, done.ApprovedBy));
        Assert.Equal(done.ApprovalId, Assert.Single(post.Posted));
        foreach (var id in new[] { a, b })
            Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {SR.Table} WHERE {SR.Id} = '{id}' AND {SR.Status} = 1 AND {SR.ReleaseKind} = 2 AND {SR.ResolutionRef} = '{done.ApprovalId}' AND {SR.Revision} = 2"));
        await using var conn = await RealResolver().OpenAsync(Company.Id);
        Assert.Empty(await CompanyRuntimePrivileges.FindViolationsAsync(conn, CompanyRuntimeRole.NameFor(Company.PhysicalDatabaseName)));
    }

    [PostgresRoleFact]
    public async Task D02_maker_checker_replay_and_a_selection_released_meanwhile_change_nothing()
    {
        var (svc, _, post) = await Build();
        var a = await Reserve(8m);
        var req = Ok(await svc.RequestAsync(maker, Company.Id, Req(a)));
        var auditBefore = await Rows(Audit_.Table);
        Assert.Equal(ReservationResolutionCodes.SameUser, (await svc.ApproveAsync(maker, Company.Id, req.Id)).Code);
        Assert.Equal(ReservationResolutionCodes.ReversalAuthor, (await svc.ApproveAsync(author, Company.Id, req.Id)).Code);
        Assert.Equal((0, auditBefore, 0), (await StatusOf(a), await Rows(Audit_.Table), post.Posted.Count));
        // a selected reservation released meanwhile: the approval is stale
        Assert.Null(await InTx($"UPDATE {SR.Table} SET {SR.Status} = 1, {SR.ReleasedBy} = '{Guid.NewGuid()}', {SR.ReleasedAtUtc} = now(), {SR.ReleaseKind} = 1, {SR.ReleaseReason} = 'ordinary', {SR.Revision} = 2 WHERE {SR.Id} = '{a}'"));
        var auditStale = await Rows(Audit_.Table);
        var stale = await svc.ApproveAsync(checker, Company.Id, req.Id);
        Assert.Equal((ConfigStatus.Conflict, ReservationResolutionCodes.Stale), (stale.Status, stale.Code));
        Assert.Equal((0L, auditStale), (await Rows(AP.Table), await Rows(Audit_.Table)));
    }

    [PostgresRoleFact]
    public async Task D03_a_poster_that_refuses_or_throws_leaves_reservations_approval_and_audit_unchanged_and_a_retry_then_succeeds()
    {
        var failing = true;
        var (svc, _, post) = await Build(_ => failing ? Task.FromResult(false) : Task.FromResult(true));
        var a = await Reserve(8m);
        var req = Ok(await svc.RequestAsync(maker, Company.Id, Req(a)));
        var auditBefore = await Rows(Audit_.Table);
        var refused = await svc.ApproveAsync(checker, Company.Id, req.Id);
        Assert.Equal((ConfigStatus.Conflict, ReservationResolutionCodes.ReversalNotPostable), (refused.Status, refused.Code));
        Assert.Equal((0L, 0, auditBefore), (await Rows(AP.Table), await StatusOf(a), await Rows(Audit_.Table)));
        var thrown = new Poster(_ => throw new InvalidOperationException("controlled poster failure"));
        var runtime = RealResolver();
        var src = new Source { OnHandAfter = 4m }; src.Known["REV-1"] = new ReversalFacts("REV-1", Fifo.Id, W1.Id, author);
        var boom = new ReservationResolutionService(new SqlReservationResolutionStore(Company.Id, runtime, new CompanyAuditedTransactions(runtime, Audit, Clock), Cost, src), new Access(W1.Id), new ConstantReservationResolutionPolicy(), new ReservationResolutionGate(true), thrown);
        await Assert.ThrowsAsync<InvalidOperationException>(() => boom.ApproveAsync(checker, Company.Id, req.Id));
        Assert.Equal((0L, 0, auditBefore), (await Rows(AP.Table), await StatusOf(a), await Rows(Audit_.Table)));
        failing = false;                                                      // the request is still pending: a retry executes once
        Ok(await svc.ApproveAsync(checker2, Company.Id, req.Id));
        Assert.Equal((1L, 1, 2), (await Rows(AP.Table), await StatusOf(a), post.Posted.Count));
    }

    [PostgresRoleFact]
    public async Task D04_the_selection_is_frozen_a_later_reservation_is_untouched_and_concurrent_approvals_execute_once()
    {
        var (svc, _, post) = await Build();
        var a = await Reserve(8m);
        var req = Ok(await svc.RequestAsync(maker, Company.Id, Req(a)));
        var later = await Reserve(1m);                                        // created after the request: not part of the frozen set
        var results = await Task.WhenAll(svc.ApproveAsync(checker, Company.Id, req.Id), svc.ApproveAsync(checker2, Company.Id, req.Id));
        Assert.Equal(1, results.Count(r => r.Status == ConfigStatus.Ok));
        Assert.Single(results, r => r.Status == ConfigStatus.Conflict && r.Code == ReservationResolutionCodes.NotPending);
        Assert.Equal((1, 0, 1L, 1), (await StatusOf(a), await StatusOf(later), await Rows(AP.Table), post.Posted.Count));
    }
}
