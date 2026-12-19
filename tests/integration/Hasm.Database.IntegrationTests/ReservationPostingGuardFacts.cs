using System.Globalization;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Costing;
using Hasm.Infrastructure.Identity;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.Inventory.Reservations;
using Npgsql;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using CS = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostConsumption;
using EN = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostEntry;
using LY = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostLayer;
using OP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostOperation;
using PO = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostPosition;
using SR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockReservation;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Statements of the company 0078 reservation table as the OWNER of the disposable database (the reservations API has no store yet, so the tests write the rows the way the future store would; every value is a literal).
/// An EXPIRED reservation cannot be inserted while the insert guard is on (it refuses an expiry in the past, review L-4), so the fixture switches that one row trigger off for the length of the insert and on again, in the same transaction.
/// </summary>
internal static class ReservationGuardSql
{
    public static string Insert(Guid id, Guid item, Guid warehouse, decimal quantity, string created = "now()", string expires = "now() + interval '1 day'") =>
        $"INSERT INTO {SR.Table} ({SR.Id}, {SR.ItemId}, {SR.WarehouseId}, {SR.Quantity}, {SR.Status}, {SR.PurposeReference}, {SR.Reason}, {SR.IdempotencyKey}, {SR.RequestFingerprint}, {SR.CreatedBy}, {SR.CreatedAtUtc}, {SR.ExpiresAtUtc}, {SR.Revision}) " +
        $"VALUES ('{id}', '{item}', '{warehouse}', {quantity.ToString(CultureInfo.InvariantCulture)}, 0, NULL, 'hold', NULL, NULL, '{Guid.NewGuid()}', {created}, {expires}, 1)";

    /// <summary>Insert with the insert guard switched off for this transaction only (fixture of an already expired reservation and of the expiry boundary).</summary>
    public static string[] InsertUnguarded(Guid id, Guid item, Guid warehouse, decimal quantity, string created, string expires) =>
        [$"ALTER TABLE {SR.Table} DISABLE TRIGGER {SR.TrRow}", Insert(id, item, warehouse, quantity, created, expires), $"ALTER TABLE {SR.Table} ENABLE TRIGGER {SR.TrRow}"];

    /// <summary>The ordinary release (release kind 1, no resolution): status 1, revision 2.</summary>
    public static string Release(Guid id) =>
        $"UPDATE {SR.Table} SET {SR.Status} = 1, {SR.ReleasedBy} = '{Guid.NewGuid()}', {SR.ReleasedAtUtc} = now(), {SR.ReleaseKind} = 1, {SR.ReleaseReason} = 'done', {SR.Revision} = 2 WHERE {SR.Id} = '{id}'";

    /// <summary>The sum that holds stock, by the production predicate itself (status active and expiry strictly after the transaction instant).</summary>
    public static string ActiveSum(Guid item, Guid warehouse) =>
        $"SELECT coalesce(sum({SR.Quantity}), 0) FROM {SR.Table} WHERE {SR.ItemId} = '{item}' AND {SR.WarehouseId} = '{warehouse}' AND {SqlReservedStockReader.ActivePredicate}";
}

/// <summary>Shared plumbing of the Q-R7 posting guard facts on the full inventory harness (costing, document posting, reversal, adjustment, stocktake, negative stock). Disposable cluster only.</summary>
public abstract class ReservationGuardTestBase : NegativeStockTestBase
{
    /// <summary>An active reservation, committed on its own.</summary>
    protected async Task<Guid> Reserve(ItemView item, WarehouseView wh, decimal quantity)
    {
        var id = Guid.NewGuid();
        Assert.Null(await InTx(ReservationGuardSql.Insert(id, item.Id, wh.Id, quantity)));
        return id;
    }

    /// <summary>A reservation whose expiry is already in the past (it never holds stock).</summary>
    protected async Task<Guid> ReserveExpired(ItemView item, WarehouseView wh, decimal quantity)
    {
        var id = Guid.NewGuid();
        Assert.Null(await InTx(ReservationGuardSql.InsertUnguarded(id, item.Id, wh.Id, quantity, "now() - interval '2 days'", "now() - interval '1 hour'")));
        return id;
    }

    protected async Task ReleaseOrdinary(Guid reservation) => Assert.Null(await InTx(ReservationGuardSql.Release(reservation)));

    protected Task<decimal> ActiveSum(ItemView item, WarehouseView wh) => Sql<decimal>(ReservationGuardSql.ActiveSum(item.Id, wh.Id));

    /// <summary>What a refused posting must leave untouched in the costing ledger.</summary>
    protected async Task<(long Entries, long Operations, long Layers, long Consumptions, long Positions, long Audit)> Foot() =>
        (await Count(EN.Table), await Count(OP.Table), await Count(LY.Table), await Count(CS.Table), await Count(PO.Table), await Count(Audit_.Table));

    protected static void StockReserved<T>(ConfigResult<T> r) => Fails(r, ConfigStatus.Conflict, "stock_reserved");
}

/// <summary>
/// Further gaps (review L-3, tracked in the registry request): no fact for the stock-DOCUMENT transfer caller (StockPosting.cs:387; the engine helper Move is covered) and none for a quantity-changing back-dated issue plan.
/// Fixture note (review L-4): two facts (inflows: 5 reserved on an empty W2; M2 refusal: 6 reserved against 5) rely on over-reservation, which the 0078 insert trigger permits (no coverage check); a later database coverage rule would need those fixtures reworked.
/// Q-R7 posting guard (D-646, D-647, D-662; docs/strategy/RESERVATION-POSTING-GUARD-SPEC.md) against real PostgreSQL with the company chain 0078 applied: an outflow may not leave a position with less than its ACTIVE reservations
/// (status active and expiry strictly after the transaction instant); inflows are never guarded; the refusal is <c>stock_reserved</c> and writes nothing. NOT EXECUTED when authored (no PostgreSQL on the authoring VM): the lead runs them
/// through scripts/test-pg/cloud-validate.sh. Documented GAP (not a fact): the spec row "L-4 conservative refusal of an adjustment reversal whose receipt-back dips below the sum although the following issue-back would restore it" cannot be
/// built because a stocktake refuses a duplicate item (<c>duplicate_item</c>), so one adjustment never has a receipt-back and an issue-back on the same position; the atomic refusal of a mixed adjustment is covered by the facts below.
/// </summary>
public class ReservationPostingGuardFacts : ReservationGuardTestBase
{
    // ---------------------------------------------------------------------------------------------------------------- T2 engine paths

    [PostgresFact]
    public async Task T2_issue_fifo_refused_when_it_would_uncover_an_active_reservation()
    {
        await PrepareNegative();
        await Receive(Fifo, 10m, 100m);
        var held = await Reserve(Fifo, W1, 5m);
        var before = await Foot();
        var e = await Refused(() => IssueOf(Fifo, 6m));                               // leaves 4 < 5
        Assert.Equal("stock_reserved", e.Code);
        Assert.Contains(held.ToString(), e.Detail);
        Assert.Equal(before, await Foot());
        var p = await Pos(Fifo);
        Assert.Equal((10m, 100m, 1), (p.Quantity, p.Value, p.OpenLayers.Count));
        await IssueOf(Fifo, 5m);                                                       // leaves exactly 5: the reserved quantity itself is covered
        Assert.Equal(5m, (await Pos(Fifo)).Quantity);
        await AssertConsistent();
    }

    [PostgresFact]
    public async Task T2_issue_average_refused_when_it_would_uncover_an_active_reservation()
    {
        await PrepareNegative();
        await Receive(Avg, 10m, 100m);
        var held = await Reserve(Avg, W1, 5m);
        var before = await Foot();
        var e = await Refused(() => IssueOf(Avg, 6m));
        Assert.Equal("stock_reserved", e.Code);
        Assert.Contains(held.ToString(), e.Detail);
        Assert.Equal(before, await Foot());
        Assert.Equal((10m, 100m), ((await Pos(Avg)).Quantity, (await Pos(Avg)).Value));
        await IssueOf(Avg, 5m);
        Assert.Equal((5m, 50m), ((await Pos(Avg)).Quantity, (await Pos(Avg)).Value));
        await AssertConsistent();
    }

    [PostgresFact]
    public async Task T2_transfer_out_leg_refused_through_the_helper()
    {
        await PrepareNegative();
        await Receive(Fifo, 10m, 100m);
        await Reserve(Fifo, W1, 5m);
        var before = await Foot();
        Assert.Equal("stock_reserved", (await Refused(() => Move(Fifo, 6m))).Code);   // out leg of W1 leaves 4 < 5
        Assert.Equal(before, await Foot());
        Assert.Null(await Cost.GetPositionAsync(Company.Id, Fifo.Id, W2.Id));          // the destination is unaffected: nothing written, no position created
        await Move(Fifo, 5m);
        Assert.Equal((5m, 5m), ((await Pos(Fifo)).Quantity, (await Pos(Fifo, W2)).Quantity));
        await AssertConsistent();
    }

    // ---------------------------------------------------------------------------------------------------------------- T2 document paths

    [PostgresFact]
    public async Task T2_adjustment_shortage_refused()
    {
        await PrepareNegative();
        await Receive(Fifo, 10m, 100m);
        var held = await Reserve(Fifo, W1, 8m);
        var a = Ok(await Generate(await ApprovedTake(W1, C(Fifo, Pcs, 5m))));          // shortage 5 leaves 5 < 8
        var before = (await AdjCounts(), await Foot());
        StockReserved(await Adj.PostAsync(Admin.Id, Company.Id, a.Id, null));
        Assert.Equal(before, (await AdjCounts(), await Foot()));
        Assert.Equal(10m, (await Pos(Fifo)).Quantity);
        await ReleaseOrdinary(held);
        Ok(await Adj.PostAsync(Admin.Id, Company.Id, a.Id, null));                     // after the ordinary release the same posting succeeds
        Assert.Equal(5m, (await Pos(Fifo)).Quantity);
        await AssertConsistent();
    }

    [PostgresFact]
    public async Task T2_stocktake_shortage_with_a_surplus_line_is_refused_as_a_whole_through_the_adjustment_path()
    {
        await PrepareNegative();
        await Receive(Fifo, 10m, 100m);
        await Receive(Avg, 4m, 40m);
        await Reserve(Fifo, W1, 8m);
        var a = Ok(await Generate(await ApprovedTake(W1, C(Fifo, Pcs, 5m), C(Avg, Pcs, 6m))));   // line 1 shortage (reserved), line 2 surplus of 2
        var before = (await AdjCounts(), await Foot());
        StockReserved(await Adj.PostAsync(Admin.Id, Company.Id, a.Id, Values((2, 20m))));
        Assert.Equal(before, (await AdjCounts(), await Foot()));
        Assert.Equal((10m, 4m), ((await Pos(Fifo)).Quantity, (await Pos(Avg)).Quantity));          // neither the shortage nor the surplus moved
        await AssertConsistent();
    }

    [PostgresFact]
    public async Task T2_stock_document_issue_refused()
    {
        await PrepareNegative();
        await Receive(Fifo, 10m, 100m);
        var held = await Reserve(Fifo, W1, 5m);
        var doc = await Approved(Issue(W1, "2026-03-12", L(Fifo, Pcs, 6m)));
        var before = (await Counts(), await Foot());
        StockReserved(await Post(doc));
        Assert.Equal(before, (await Counts(), await Foot()));
        Assert.Equal(10m, (await Pos(Fifo)).Quantity);
        await ReleaseOrdinary(held);
        Ok(await Post(doc));
        Assert.Equal(4m, (await Pos(Fifo)).Quantity);
        await AssertConsistent();
    }

    [PostgresFact]
    public async Task T2_document_reversal_of_a_receipt_refused_row6()
    {
        await PrepareNegative();
        var doc = await Approved(Receipt(W1, "2026-03-10", L(Fifo, Pcs, 10m)));
        Ok(await Post(doc, Amounts(100m)));
        await Reserve(Fifo, W1, 5m);
        var before = (await Counts(), await Foot());
        StockReserved(await Reverse(doc));                                             // taking the receipt back leaves 0 < 5; D-662: refused until the resolution workflow exists
        Assert.Equal(before, (await Counts(), await Foot()));
        Assert.Equal((10m, 100m), ((await Pos(Fifo)).Quantity, (await Pos(Fifo)).Value));
        Assert.Null((await Posting.GetAsync(Company.Id, doc.Id))!.Reversal);
        await AssertConsistent();
    }

    [PostgresFact]
    public async Task T2_adjustment_reversal_of_a_receipt_type_refused()
    {
        await PrepareNegative();
        await Receive(Fifo, 10m, 100m);
        var a = Ok(await Generate(await ApprovedTake(W1, C(Fifo, Pcs, 14m))));        // surplus 4
        Ok(await Adj.PostAsync(Admin.Id, Company.Id, a.Id, Values((1, 40m))));
        Assert.Equal(14m, (await Pos(Fifo)).Quantity);
        await Reserve(Fifo, W1, 12m);                                                  // covered by 14, not by the 10 left after the receipt-back
        var before = (await AdjCounts(), await Foot());
        StockReserved(await Adj.ReverseAsync(Admin.Id, Company.Id, a.Id, new StockReverseInput("2026-03-20", "recount")));
        Assert.Equal(before, (await AdjCounts(), await Foot()));
        Assert.Equal(14m, (await Pos(Fifo)).Quantity);
        await AssertConsistent();
    }

    // ---------------------------------------------------------------------------------------------------------------- T2 boundaries and non-guarded paths

    [PostgresFact]
    public async Task T2_expired_or_released_reservation_does_not_block()
    {
        await PrepareNegative();
        await Receive(Fifo, 10m, 100m); await Receive(Avg, 10m, 100m); await Receive(Fifo2, 10m, 100m); await Receive(Avg2, 10m, 100m);
        await ReserveExpired(Fifo, W1, 8m);                                            // expired by the database clock
        await ReleaseOrdinary(await Reserve(Avg, W1, 8m));                             // released (status 1)
        Assert.Equal((0m, 0m), (await ActiveSum(Fifo, W1), await ActiveSum(Avg, W1)));
        await IssueOf(Fifo, 9m);
        await IssueOf(Avg, 9m);
        // control: the same fixture with a LIVE reservation is refused, so the two successes above are due to the expiry and the release
        await Reserve(Fifo2, W1, 8m);
        Assert.Equal("stock_reserved", (await Refused(() => IssueOf(Fifo2, 9m))).Code);
        // boundary, by the production predicate in ONE owner transaction (rolled back): an expiry equal to the transaction instant is expired, one microsecond later holds
        Assert.Equal(0m, await ProbeActiveSum(Avg2, "transaction_timestamp()"));
        Assert.Equal(8m, await ProbeActiveSum(Avg2, "transaction_timestamp() + interval '1 microsecond'"));
        await AssertConsistent();
    }

    private async Task<decimal> ProbeActiveSum(ItemView item, string expiresExpression)
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        foreach (var s in ReservationGuardSql.InsertUnguarded(Guid.NewGuid(), item.Id, W1.Id, 8m, "transaction_timestamp() - interval '1 day'", expiresExpression))
        { await using var cmd = new NpgsqlCommand(s, conn, tx); await cmd.ExecuteNonQueryAsync(); }
        await using var q = new NpgsqlCommand(ReservationGuardSql.ActiveSum(item.Id, W1.Id), conn, tx);
        var sum = (decimal)(await q.ExecuteScalarAsync())!;
        await tx.RollbackAsync();
        return sum;
    }

    /// <summary>The spec row "tracked items unaffected" as far as it is observable: a tracked item can hold no reservation (Q-R3, the database refuses it) and the engine refuses its movements on its own code before any reservation read; reservations never reach another item or another warehouse.</summary>
    [PostgresFact]
    public async Task T2_tracked_items_cannot_hold_reservations_and_other_positions_are_unaffected()
    {
        await PrepareNegative();
        var group = Ok(await Inv.CreateGroupAsync(Admin.Id, Company.Id, new ItemGroupInput("TRKG", "x", "Tracked", null, 1)));
        var lot = Ok(await Inv.CreateItemAsync(Admin.Id, Company.Id, new ItemInput("LOT1", null, "Lot", 1, group.Id, Pcs.Id, null, null, true, false, false, null, [])));
        Assert.Equal("P0001", await InTx(ReservationGuardSql.Insert(Guid.NewGuid(), lot.Id, W1.Id, 1m)));
        Assert.Equal(0L, await Count(SR.Table));
        Assert.Equal("tracked_item_not_supported_yet", (await Refused(() => IssueOf(lot, 1m))).Code);
        // isolation: a reservation of Fifo at W1 blocks neither Avg at W1 nor Fifo at W2
        await Receive(Fifo, 10m, 100m); await Receive(Fifo, 10m, 100m, W2); await Receive(Avg, 10m, 100m);
        await Reserve(Fifo, W1, 8m);
        await IssueOf(Fifo, 10m, W2);
        await IssueOf(Avg, 10m);
        Assert.Equal((10m, 0m, 0m), ((await Pos(Fifo)).Quantity, (await Pos(Fifo, W2)).Quantity, (await Pos(Avg)).Quantity));
        Assert.Equal("stock_reserved", (await Refused(() => IssueOf(Fifo, 3m))).Code);   // the reserved position itself is still guarded
        await AssertConsistent();
    }

    [PostgresFact]
    public async Task T2_inflows_never_guarded()
    {
        await PrepareNegative();
        await Receive(Fifo, 10m, 100m);
        await Reserve(Fifo, W1, 8m);
        await Receive(Fifo, 5m, 60m);                                                  // receipt
        await Reserve(Fifo, W2, 5m);                                                   // a reservation above the (empty) destination position
        await Move(Fifo, 3m);                                                          // out leg leaves 12 >= 8; the in leg raises W2 to 3 < 5 and is not guarded
        Assert.Equal((12m, 3m), ((await Pos(Fifo)).Quantity, (await Pos(Fifo, W2)).Quantity));
        await Receive(Avg, 10m, 100m);
        await Reserve(Avg, W1, 6m);
        var key = Key("i");
        await IssueOf(Avg, 4m, key: key);                                              // leaves 6: allowed
        await Undo(key);                                                               // reversing an issue is an inflow: allowed
        Assert.Equal(10m, (await Pos(Avg)).Quantity);
        await AssertConsistent();
    }

    // ---------------------------------------------------------------------------------------------------------------- T3 negative-stock exception

    [PostgresFact]
    public async Task T3_negative_stock_exception_covered_part_is_guarded()
    {
        await PrepareNegative();
        await ReceiveDoc(Avg, 3m, 15m, "2026-03-10");
        await Reserve(Avg, W1, 2m);
        var doc = await Exceptional(Avg, 10m, "2026-03-12");                           // 3 covered by stock, 7 uncovered
        var before = (await NegCounts(), await Foot());
        StockReserved(await Post(doc));                                                // the covered part would leave 0 < 2
        Assert.Equal(before, (await NegCounts(), await Foot()));
        Assert.Equal((3m, 15m), ((await Pos(Avg)).Quantity, (await Pos(Avg)).Value));
        Assert.Empty(await Obligations());
        await AssertConsistent();
    }

    [PostgresFact]
    public async Task T3_negative_stock_exception_uncovered_remainder_never_overrides_a_reservation()
    {
        await PrepareNegative();
        await ReceiveDoc(Avg, 3m, 15m, "2026-03-10");
        var held = await Reserve(Avg, W1, 3m);                                         // everything on hand is reserved
        var doc = await Exceptional(Avg, 10m, "2026-03-12");
        var before = (await NegCounts(), await Foot());
        StockReserved(await Post(doc));                                                // the exception does not turn reserved stock into the "covered" part
        Assert.Equal(before, (await NegCounts(), await Foot()));
        Assert.Equal((3m, 15m), ((await Pos(Avg)).Quantity, (await Pos(Avg)).Value));
        Assert.Equal(3m, await ActiveSum(Avg, W1));                                    // the reservation is intact
        Assert.Empty(await Obligations());                                             // no obligation was written for the remainder
        await ReleaseOrdinary(held);
        Ok(await Post(doc));                                                           // once released, the unchanged document posts under the exception
        Assert.Equal(7m, (await ObligationOf(doc)).OriginalQuantity);
        await AssertConsistent();
    }

    // ---------------------------------------------------------------------------------------------------------------- T4 D-662 (the resolution workflow is REQUIRED by D-662 and NOT built yet: until it exists a conflicting reversal is refused naming the reservations, and the ordinary release then retry succeeds; the spec's 4 resolution facts are tracked, see the registry request)

    [PostgresFact]
    public async Task T4_conflicting_reversal_is_refused_naming_the_reservations_and_changes_nothing()
    {
        await PrepareNegative();
        await Receive(Fifo, 10m, 100m, key: "recv-1");
        var a = await Reserve(Fifo, W1, 3m);
        var b = await Reserve(Fifo, W1, 4m);
        var before = await Foot();
        var e = await Refused(() => Undo("recv-1"));                                   // row 6: the receipt-back leaves 0 < 7
        Assert.Equal("stock_reserved", e.Code);
        Assert.Contains(a.ToString(), e.Detail); Assert.Contains(b.ToString(), e.Detail);
        Assert.Contains("after=0 reserved=7", e.Detail);
        Assert.Equal(before, await Foot());
        Assert.Equal((10m, 100m), ((await Pos(Fifo)).Quantity, (await Pos(Fifo)).Value));
        Assert.Equal((2L, 7m), (await Sql<long>($"SELECT count(*) FROM {SR.Table} WHERE {SR.Status} = 0 AND {SR.Revision} = 1"), await ActiveSum(Fifo, W1)));   // the reservations are untouched
        await AssertConsistent();
    }

    [PostgresFact]
    public async Task T4_after_the_ordinary_release_the_reversal_retried_succeeds()
    {
        await PrepareNegative();
        await Receive(Fifo, 10m, 100m, key: "recv-1");
        var a = await Reserve(Fifo, W1, 3m);
        var b = await Reserve(Fifo, W1, 4m);
        Assert.Equal("stock_reserved", (await Refused(() => Undo("recv-1"))).Code);
        await ReleaseOrdinary(a);
        Assert.Equal("stock_reserved", (await Refused(() => Undo("recv-1"))).Code);   // 4 still reserved against 0
        await ReleaseOrdinary(b);
        await Undo("recv-1");
        Assert.Equal((0m, 0m), ((await Pos(Fifo)).Quantity, (await Pos(Fifo)).Value));
        Assert.Equal(0m, await ActiveSum(Fifo, W1));
        await AssertConsistent();
    }

    // ---------------------------------------------------------------------------------------------------------------- T5 race

    /// <summary>
    /// A reservation creator as the future store port must be written (spec T5, review L-5), as a raw OWNER transaction: it takes the SAME position-row lock as the engine (SELECT ... FOR UPDATE on the cost position, which is what
    /// LockPositionsAsync does), then checks on hand minus the active sum, then inserts. It is not a business mutation, so it deliberately does not go through CompanyAuditedTransactions (which refuses a unit of work without an audit event,
    /// review H-1). The facts prove the ENGINE side of the protocol; they do not test a store that does not exist yet.
    /// </summary>
    private async Task<bool> CreateIfCoveredAsync(ItemView item, decimal quantity, Func<Task>? afterLock = null)
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        decimal onHand;
        await using (var lockRow = new NpgsqlCommand($"SELECT {PO.Quantity} FROM {PO.Table} WHERE {PO.ItemId} = '{item.Id}' AND {PO.WarehouseId} = '{W1.Id}' FOR UPDATE", conn, tx))
            onHand = (decimal)(await lockRow.ExecuteScalarAsync())!;
        if (afterLock is not null) await afterLock();
        decimal held;
        await using (var sum = new NpgsqlCommand(ReservationGuardSql.ActiveSum(item.Id, W1.Id), conn, tx))
            held = (decimal)(await sum.ExecuteScalarAsync())!;
        if (onHand - held < quantity) { await tx.RollbackAsync(); return false; }
        await using (var ins = new NpgsqlCommand(ReservationGuardSql.Insert(Guid.NewGuid(), item.Id, W1.Id, quantity), conn, tx)) await ins.ExecuteNonQueryAsync();
        await tx.CommitAsync();
        return true;
    }

    [PostgresFact]
    public async Task T5_create_racing_issue_never_both_succeed()
    {
        await PrepareNegative();
        var tx = new CompanyAuditedTransactions(Resolver, Audit, Clock);
        await Receive(Fifo, 10m, 100m); await Receive(Avg, 10m, 100m);
        var limit = TimeSpan.FromSeconds(60);

        // order 1: the engine's issue holds the position lock first (uncommitted); the creator queues behind it and then sees the 4 that are left
        var locked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var go = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var issuing = tx.ExecuteAsync(Company.Id, async work =>
        {
            // the ENGINE's own issue takes and holds the position lock (no test-side lock), and the transaction is held open until released
            await Cost.IssueAsync(work, Admin.Id, new CostingIssueRequest(Key(), D1, null, [new CostingIssueLine(Fifo.Id, W1.Id, 6m)]), default);
            locked.SetResult();
            await go.Task;
        });
        await locked.Task.WaitAsync(limit);
        var creating = CreateIfCoveredAsync(Fifo, 6m);
        await Task.Delay(500);
        Assert.False(creating.IsCompleted);                                            // the creator waits for the position lock
        go.SetResult();
        await issuing.WaitAsync(limit);
        Assert.False(await creating.WaitAsync(limit));                                 // 4 on hand cannot cover 6
        Assert.Equal((4m, 0m), ((await Pos(Fifo)).Quantity, await ActiveSum(Fifo, W1)));

        // order 2: the creator holds the lock first and commits the reservation; the issue then sees it and is refused
        var locked2 = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var go2 = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var creating2 = CreateIfCoveredAsync(Avg, 6m, async () => { locked2.SetResult(); await go2.Task; });
        await locked2.Task.WaitAsync(limit);
        var issuing2 = IssueOf(Avg, 6m);
        await Task.Delay(500);
        Assert.False(issuing2.IsCompleted);                                            // the issue waits for the position lock
        go2.SetResult();
        Assert.True(await creating2.WaitAsync(limit));
        Assert.Equal("stock_reserved", (await Refused(() => issuing2)).Code);
        Assert.Equal((10m, 6m), ((await Pos(Avg)).Quantity, await ActiveSum(Avg, W1)));
        await AssertConsistent();
    }

    // ---------------------------------------------------------------------------------------------------------------- T7 gate

    [PostgresFact]
    public async Task T7_table_exists_and_api_gate_off_issue_still_refused()
    {
        await PrepareNegative();
        Assert.False(new ReservationGate().Enabled);                                   // pins the DEFAULT of the API gate only (review L-2): the harness builds the engine without any gate, as production does, so this fact adds the pin of the default, not a wiring test
        await Receive(Fifo, 10m, 100m);
        await Reserve(Fifo, W1, 5m);
        var before = await Foot();
        Assert.Equal("stock_reserved", (await Refused(() => IssueOf(Fifo, 6m))).Code);
        Assert.Equal(before, await Foot());
        await AssertConsistent();
    }
}

/// <summary>
/// Q-R7 end-of-plan check of the compensation executor (review M-2) through the REAL runtime role (which needs the SELECT row on the reservation table that the 0078 patch adds, else every plan would fail closed with
/// <c>reservation_check_unavailable</c>). The scenario is the cost-only moving-average replay of CompensationPlanExecutorTests: receipt of 10 into W1, transfer of 5 to W2, a back-dated receipt event. The storno of the transfer's
/// in leg takes W2 from 5 to 0 in the middle of the plan and the rebook restores it. NOT EXECUTED when authored.
/// </summary>
public class ReservationPostingGuardCompensationFacts : CompensationPlanTestBase
{
    private sealed record Arranged(ItemView Item, StoredCompensationPlan Plan, UserRecord Executor, ReplayExecutionGrantInput Grant);

    private CompensationPlanExecutor Executor_() => new(RealResolver(), Rbac, RuntimeTx, new CostFlowSnapshotService(RealResolver(), Rbac, null), Cost, Posting, Clock);

    private async Task<Arranged> Arrange()
    {
        await PrepareRuntime(executorGrant: true);
        var item = Avg;
        await PostJournal(await ReceiveDoc(item, 10m, 100m, "2026-03-10"));
        Ok(await Post(await Approved(Transfer(W1, W2, "2026-03-12", L(item, Pcs, 5m)))));
        var doc = await Approved(Receipt(W1, "2026-03-11", L(item, Pcs, 10m)));
        var input = new CompensationPlanInput(item.Id, W1.Id, doc.Id, new ProposedFlowOperation(Guid.NewGuid(), new DateOnly(2026, 3, 11), CostOperationKind.Receipt, [new ProposedFlowLine(W1.Id, 10m, 200m)]));
        var creator = await PlanUser();
        var created = await Service().CreateAsync(creator.Id, Company.Id, input);
        Assert.True(created.IsOk, created.Code);
        var approved = await Approval().ApproveAsync((await ApproverUser()).Id, Company.Id, created.Value!.Id, created.Value.Revision);
        Assert.True(approved.IsOk, approved.Code);
        var executor = await PlanMember(PlannerPermissions, [Hasm.Infrastructure.Access.PermissionCatalog.Codes.CompensationPlansExecute]);
        var load = await new CostFlowSnapshotService(Resolver, Rbac).LoadAsync(Admin.Id, Company.Id, item.Id, [input.WarehouseId]);
        Assert.True(load.IsOk, load.Code);
        var snapshot = load.Value!;
        var schedule = EpochSchedule.Derive(snapshot, CostFlowComparison.Calculate(snapshot, input.Proposal));
        var content = EpochContent.Derive(snapshot, schedule);
        var digest = EpochText.Build(EpochText.FromEpoch(snapshot, schedule, content, approved.Value!.Id, executor.Id)).Digest;
        var g = await SignGrantAsync(approved.Value.Id, executor.Id, digest);
        return new Arranged(item, approved.Value, executor, new ReplayExecutionGrantInput(g.Id, g.KeyId, approved.Value.Id, executor.Id, g.Signer, g.NotBefore, g.NotAfter, g.Epoch, g.Attestation, g.Signature));
    }

    private async Task<Guid> ReserveAt(ItemView item, WarehouseView wh, decimal quantity)
    {
        var id = Guid.NewGuid();
        Assert.Null(await InTx(ReservationGuardSql.Insert(id, item.Id, wh.Id, quantity)));
        return id;
    }

    [PostgresRoleFact]
    public async Task M2_back_dated_receipt_with_reservations_succeeds()
    {
        var a = await Arrange();
        await ReserveAt(a.Item, W2, 5m);                                               // W2 holds 5 after the transfer: covered at the end of the plan, uncovered in the middle
        var view = await Executor_().ExecuteAsync(a.Executor.Id, Company.Id, a.Plan.Id, a.Grant);
        Assert.True(view.IsOk, $"{view.Status} {view.Code}");
        Assert.Equal(CompensationPlanStore.Executed, await PlanStatus(a.Plan.Id));
        Assert.Equal((5m, 75m), (await Sql<decimal>($"SELECT {PO.Quantity} FROM {PO.Table} WHERE {PO.ItemId} = '{a.Item.Id}' AND {PO.WarehouseId} = '{W2.Id}'"), await Sql<decimal>($"SELECT {PO.Value} FROM {PO.Table} WHERE {PO.ItemId} = '{a.Item.Id}' AND {PO.WarehouseId} = '{W2.Id}'")));
        Assert.Equal(5m, await Sql<decimal>(ReservationGuardSql.ActiveSum(a.Item.Id, W2.Id)));   // the reservation is untouched
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    [PostgresRoleFact]
    public async Task M2_plan_ending_with_a_position_below_its_reservations_is_refused_and_rolls_back_the_plan()
    {
        var a = await Arrange();
        await ReserveAt(a.Item, W2, 6m);                                               // more than the 5 W2 ends the plan with: the end-of-plan check refuses
        var before = (string.Join(",", await Footprint()), await Digest(PO.Table), await Digest(EN.Table), await PlanStatus(a.Plan.Id));   // Footprint() is a long[]: a tuple holding the array compares it by reference, so the array is joined to a string first
        var r = await Executor_().ExecuteAsync(a.Executor.Id, Company.Id, a.Plan.Id, a.Grant);
        Refused(r, ConfigStatus.Conflict, "stock_reserved");
        Assert.Equal(before, (string.Join(",", await Footprint()), await Digest(PO.Table), await Digest(EN.Table), await PlanStatus(a.Plan.Id)));   // no storno, event, rebook, execution or status change
        Assert.Equal(CompensationPlanStore.Approved, await PlanStatus(a.Plan.Id));
    }
}
