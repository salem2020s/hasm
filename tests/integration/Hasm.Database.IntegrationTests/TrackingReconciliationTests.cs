using System.Data;
using Hasm.Infrastructure.Companies;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Costing;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.SystemDatabase;
using Npgsql;
using CE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostEntry;
using CP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostPosition;
using I = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Item;
using ISR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemSerial;
using IT = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTracking;
using NF = Hasm.Infrastructure.CompanyDatabase.CompanySchema.NegativeStockItemFlag;
using SPo = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockPosting;
using TB = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingBalance;
using TE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingEntry;
using TL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingLine;
using TO = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingOff;
using TR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.TrackingReconcile;
using TG = Hasm.Infrastructure.CompanyDatabase.CompanySchema.TrackingGate;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Shared fixture of the Phase 3.8C slice S2b tests (company migration 0057; design 5.1, 5.2, 11 (T1, T9, T10), plan S2b): an item that already holds stock is flagged as tracked (the trigger of 0054 is switched off for that one owner
/// statement only, because it refuses switching a flag on with stock), then tracking rows are written that MATCH the cost position, or deliberately do not; the cost side is driven through the real engine with the S2.0 opt-in inside ONE audited
/// transaction together with raw tracking statements (what the writer of slice S2c will do). Everything is direct SQL or engine calls: nothing in the application writes the tracking tables before slice S2c.
/// </summary>
public abstract class TrackingReconciliationTestBase : TrackingLedgerTestBase
{
    /// <summary>The exact message of the comparison function of 0057 (every test asserts it exactly).</summary>
    protected const string Desync = "the tracked quantity of an item in a warehouse equals its cost position";
    protected const string OffRefused = "tracking_change_item_has_tracking_balance";
    private int stocked;

    protected async Task Flags(ItemView item, bool lot, bool serial, bool expiry)
    {
        // three separate commits: the item table has deferred constraint triggers of its own, and PostgreSQL refuses ALTER TABLE while an UPDATE of the table has pending trigger events
        await Sql($"ALTER TABLE {I.Table} DISABLE TRIGGER {CompanySchema.ItemTracking.TrRow}");
        await Sql($"UPDATE {I.Table} SET {I.IsLot} = {lot.ToString().ToLowerInvariant()}, {I.IsSerial} = {serial.ToString().ToLowerInvariant()}, {I.HasExpiry} = {expiry.ToString().ToLowerInvariant()}, {I.Revision} = {I.Revision} + 1 WHERE {I.Id} = '{item.Id}'");
        await Sql($"ALTER TABLE {I.Table} ENABLE TRIGGER {CompanySchema.ItemTracking.TrRow}");
    }

    /// <summary>An item received by an ordinary posting (position quantity <paramref name="qty"/> in W1), then flagged as tracked with no tracking rows (a legacy item of plan CQ-15); returns its receipt document and posting line parent.</summary>
    protected async Task<(ItemView Item, Guid Doc, Guid Posting)> Stocked(decimal qty, bool lot = false, bool serial = false, bool expiry = false)
    {
        var code = "SB" + Interlocked.Increment(ref stocked);
        var item = Ok(await Inv.CreateItemAsync(Admin.Id, Company.Id, new ItemInput(code, null, code, 1, Avg.GroupId, Pcs.Id, null, null, false, false, false, null, [])));
        var doc = await Approved(Receipt(W1, "2026-03-10", L(item, Pcs, qty)));
        Ok(await Post(doc, Amounts(qty * 10m)));
        await Flags(item, lot, serial, expiry);
        return (item, doc.Id, await Sql<Guid>($"SELECT {SPo.Id} FROM {SPo.Table} WHERE {SPo.DocumentId} = '{doc.Id}'"));
    }

    /// <summary>A lot item holding <paramref name="qty"/> in ONE lot with matching tracking rows (the state the writer of S2c leaves behind).</summary>
    protected async Task<(ItemView Item, Guid Doc, Guid Posting, Guid Lot)> StockedLot(decimal qty, string code = "L1", bool expiry = false)
    {
        var s = await Stocked(qty, lot: true, expiry: expiry);
        var lot = Guid.NewGuid();
        Assert.Null((await Err(LotRow(lot, s.Item.Id, code, s.Doc, expiry ? "2027-01-01" : null), BalanceRow(s.Item.Id, W1.Id, lot, qty), Entry(s.Posting, s.Item.Id, W1.Id, lot, null, 1, qty))).State);
        return (s.Item, s.Doc, s.Posting, lot);
    }

    protected static async Task Raw(CompanyAuditedWork w, params string[] statements)
    {
        foreach (var s in statements) { await using var c = new NpgsqlCommand(s, w.Connection, w.Transaction); await c.ExecuteNonQueryAsync(); }
    }

    /// <summary>One engine receipt WITH the S2.0 opt-in and raw tracking statements, in one audited transaction (commit decides).</summary>
    protected Task<CostingResult> ReceiveTracked(ItemView item, decimal qty, WarehouseView wh, params string[] tracking) =>
        Cost.RunAsync(Company.Id, async w =>
        {
            var r = await Cost.ReceiveAsync(w, Admin.Id, new CostingReceiptRequest(Key("r"), D1, null, [new CostingReceiptLine(item.Id, wh.Id, qty, qty * 10m)], TrackedItemsAccepted: true));
            await Raw(w, tracking);
            return r;
        });

    protected Task<CostingResult> IssueTracked(ItemView item, decimal qty, WarehouseView wh, params string[] tracking) =>
        Cost.RunAsync(Company.Id, async w =>
        {
            var r = await Cost.IssueAsync(w, Admin.Id, new CostingIssueRequest(Key("i"), D1, null, [new CostingIssueLine(item.Id, wh.Id, qty)], TrackedItemsAccepted: true));
            await Raw(w, tracking);
            return r;
        });

    protected Task<CostingResult> MoveTracked(ItemView item, decimal qty, WarehouseView from, WarehouseView to, params string[] tracking) =>
        Cost.RunAsync(Company.Id, async w =>
        {
            var r = await Cost.TransferAsync(w, Admin.Id, new CostingTransferRequest(Key("t"), D1, null, from.Id, to.Id, [new CostingTransferLine(item.Id, qty)], TrackedItemsAccepted: true));
            await Raw(w, tracking);
            return r;
        });

    protected static PostgresException? Pg(Exception? e)
    {
        for (; e is not null; e = e.InnerException) if (e is PostgresException p) return p;
        return null;
    }

    protected static async Task<PostgresException?> PgError(Func<Task> action) => Pg(await Record.ExceptionAsync(action));

    protected NpgsqlConnection Owner() => new(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));

    protected static async Task Run(NpgsqlConnection c, NpgsqlTransaction? tx, params string[] statements)
    {
        foreach (var s in statements) { await using var cmd = new NpgsqlCommand(s, c, tx); await cmd.ExecuteNonQueryAsync(); }
    }

    protected Task<decimal> Position(ItemView item, WarehouseView wh) => Sql<decimal>($"SELECT coalesce((SELECT {CP.Quantity} FROM {CP.Table} WHERE {CP.ItemId} = '{item.Id}' AND {CP.WarehouseId} = '{wh.Id}'), 0)");
}

/// <summary>
/// Phase 3.8C S2b (design T1 from BOTH sides, CT8, CT21 skeleton, inertness, T9): at commit the tracked quantity (lot balances plus serial numbers in stock) of every touched item and warehouse equals its cost position, whichever side wrote;
/// an untracked item is not compared; the extended <c>ReconcileAsync</c> reports the same. Real PostgreSQL, owner statements and the real costing engine with the S2.0 opt-in.
/// </summary>
public class TrackingReconciliationTests : TrackingReconciliationTestBase
{
    [PostgresFact]
    public async Task CT8_a_tracking_insert_that_makes_the_lots_differ_from_the_position_fails_at_commit_from_the_tracking_side_and_a_matching_one_passes()
    {
        await PrepareAdjustments();
        var s = await Stocked(5m, lot: true);
        var lot = Guid.NewGuid(); var lot2 = Guid.NewGuid();
        Assert.Null((await Err(LotRow(lot, s.Item.Id, "A", s.Doc), LotRow(lot2, s.Item.Id, "B", s.Doc))).State);
        // 4 of 5: the lots are short of the position
        Assert.Equal((Guard, Desync), await Err(BalanceRow(s.Item.Id, W1.Id, lot, 4m), Entry(s.Posting, s.Item.Id, W1.Id, lot, null, 1, 4m)));
        // 6 of 5: over it
        Assert.Equal((Guard, Desync), await Err(BalanceRow(s.Item.Id, W1.Id, lot, 6m), Entry(s.Posting, s.Item.Id, W1.Id, lot, null, 1, 6m)));
        // two lots that add up (3 + 2)
        Assert.Null((await Err(BalanceRow(s.Item.Id, W1.Id, lot, 3m), Entry(s.Posting, s.Item.Id, W1.Id, lot, null, 1, 3m), BalanceRow(s.Item.Id, W1.Id, lot2, 2m), Entry(s.Posting, s.Item.Id, W1.Id, lot2, null, 1, 2m))).State);
        Assert.Equal(5m, await Sql<decimal>($"SELECT sum({TB.Quantity}) FROM {TB.Table}"));
        // moving quantity between lots (net zero) is consistent; taking one out with no cost movement is not
        Assert.Null((await Err(BalanceSet(s.Item.Id, W1.Id, lot, 1m), Entry(s.Posting, s.Item.Id, W1.Id, lot, null, 2, 2m), BalanceSet(s.Item.Id, W1.Id, lot2, 4m), Entry(s.Posting, s.Item.Id, W1.Id, lot2, null, 1, 2m))).State);
        Assert.Equal((Guard, Desync), await Err(BalanceSet(s.Item.Id, W1.Id, lot, 0m), Entry(s.Posting, s.Item.Id, W1.Id, lot, null, 2, 1m)));
        // a warehouse that has no cost position counts as zero: a nonzero lot there fails, a net-zero one passes
        Assert.Equal((Guard, Desync), await Err(BalanceRow(s.Item.Id, W2.Id, lot, 2m), Entry(s.Posting, s.Item.Id, W2.Id, lot, null, 1, 2m)));
        Assert.Null((await Err(BalanceRow(s.Item.Id, W2.Id, lot, 0m), Entry(s.Posting, s.Item.Id, W2.Id, lot, null, 1, 2m), Entry(s.Posting, s.Item.Id, W2.Id, lot, null, 2, 2m))).State);
        Assert.Equal((5m, 0m), (await Sql<decimal>($"SELECT sum({TB.Quantity}) FROM {TB.Table} WHERE {TB.WarehouseId} = '{W1.Id}'"), await Sql<decimal>($"SELECT sum({TB.Quantity}) FROM {TB.Table} WHERE {TB.WarehouseId} = '{W2.Id}'")));
    }

    [PostgresFact]
    public async Task CT8_serial_entries_count_one_each_against_the_position_from_the_tracking_side()
    {
        await PrepareAdjustments();
        var s = await Stocked(2m, serial: true);
        var a = Guid.NewGuid(); var b = Guid.NewGuid(); var c = Guid.NewGuid();
        // one serial of two: short
        Assert.Equal((Guard, Desync), await Err(SerialRow(a, s.Item.Id, "SN-A", s.Doc, W1.Id), Entry(s.Posting, s.Item.Id, W1.Id, null, a, 1, 1m)));
        // three of two: over
        Assert.Equal((Guard, Desync), await Err(SerialRow(a, s.Item.Id, "SN-A", s.Doc, W1.Id), Entry(s.Posting, s.Item.Id, W1.Id, null, a, 1, 1m), SerialRow(b, s.Item.Id, "SN-B", s.Doc, W1.Id), Entry(s.Posting, s.Item.Id, W1.Id, null, b, 1, 1m),
                                                    SerialRow(c, s.Item.Id, "SN-C", s.Doc, W1.Id), Entry(s.Posting, s.Item.Id, W1.Id, null, c, 1, 1m)));
        Assert.Equal(0L, await Count(ISR.Table));
        // exactly two
        Assert.Null((await Err(SerialRow(a, s.Item.Id, "SN-A", s.Doc, W1.Id), Entry(s.Posting, s.Item.Id, W1.Id, null, a, 1, 1m), SerialRow(b, s.Item.Id, "SN-B", s.Doc, W1.Id), Entry(s.Posting, s.Item.Id, W1.Id, null, b, 1, 1m))).State);
        // one leaves with its state change and no cost movement: short again; a serial moved to another warehouse with no cost movement: both warehouses differ
        Assert.Equal((Guard, Desync), await Err(Entry(s.Posting, s.Item.Id, W1.Id, null, a, 2, 1m), SerialState(a, 2, null)));
        Assert.Equal((Guard, Desync), await Err(Entry(s.Posting, s.Item.Id, W1.Id, null, a, 2, 1m), Entry(s.Posting, s.Item.Id, W2.Id, null, a, 1, 1m), SerialState(a, 1, W2.Id)));
        Assert.Equal(2L, await Count(TE.Table));
    }

    [PostgresFact]
    public async Task CT8_a_cost_entry_of_a_tracked_item_with_no_tracking_row_fails_at_commit_from_the_cost_side_and_the_same_with_matching_tracking_passes()
    {
        await PrepareAdjustments();
        var t = await StockedLot(5m);
        var lot2 = Guid.NewGuid();
        var before = (await Count(CE.Table), await Position(t.Item, W1));
        // the engine (with the opt-in, as a future path would) receives 2 more and writes NO tracking: the commit is refused with the exact message and nothing is left
        var e = await PgError(() => ReceiveTracked(t.Item, 2m, W1));
        Assert.Equal((Guard, Desync), (e?.SqlState, e?.MessageText));
        Assert.Equal(before, (await Count(CE.Table), await Position(t.Item, W1)));
        // the issue side, the same
        e = await PgError(() => IssueTracked(t.Item, 1m, W1));
        Assert.Equal((Guard, Desync), (e?.SqlState, e?.MessageText));
        // tracking written for the wrong quantity (3 instead of 2): refused, from either side
        e = await PgError(() => ReceiveTracked(t.Item, 2m, W1, LotRow(lot2, t.Item.Id, "L2", t.Doc), BalanceRow(t.Item.Id, W1.Id, lot2, 3m), Entry(t.Posting, t.Item.Id, W1.Id, lot2, null, 1, 3m)));
        Assert.Equal((Guard, Desync), (e?.SqlState, e?.MessageText));
        Assert.Equal(before, (await Count(CE.Table), await Position(t.Item, W1)));
        // complete tracking in the same transaction: passes
        await ReceiveTracked(t.Item, 2m, W1, LotRow(lot2, t.Item.Id, "L2", t.Doc), BalanceRow(t.Item.Id, W1.Id, lot2, 2m), Entry(t.Posting, t.Item.Id, W1.Id, lot2, null, 1, 2m));
        Assert.Equal(7m, await Position(t.Item, W1));
        await IssueTracked(t.Item, 3m, W1, BalanceSet(t.Item.Id, W1.Id, t.Lot, 2m), Entry(t.Posting, t.Item.Id, W1.Id, t.Lot, null, 2, 3m));
        Assert.Equal((4m, 4m), (await Position(t.Item, W1), await Sql<decimal>($"SELECT sum({TB.Quantity}) FROM {TB.Table}")));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    [PostgresFact]
    public async Task CT8_a_transfer_of_a_tracked_item_is_checked_in_both_warehouses()
    {
        await PrepareAdjustments();
        var t = await StockedLot(5m);
        // the outflow is tracked, the inflow is not: the destination warehouse differs
        var e = await PgError(() => MoveTracked(t.Item, 2m, W1, W2, BalanceSet(t.Item.Id, W1.Id, t.Lot, 3m), Entry(t.Posting, t.Item.Id, W1.Id, t.Lot, null, 2, 2m)));
        Assert.Equal((Guard, Desync), (e?.SqlState, e?.MessageText));
        // the inflow is tracked, the outflow is not: the source warehouse differs
        e = await PgError(() => MoveTracked(t.Item, 2m, W1, W2, BalanceRow(t.Item.Id, W2.Id, t.Lot, 2m), Entry(t.Posting, t.Item.Id, W2.Id, t.Lot, null, 1, 2m)));
        Assert.Equal((Guard, Desync), (e?.SqlState, e?.MessageText));
        Assert.Equal((5m, 0m), (await Position(t.Item, W1), await Position(t.Item, W2)));
        // both sides, the same lot identity moves
        await MoveTracked(t.Item, 2m, W1, W2, BalanceSet(t.Item.Id, W1.Id, t.Lot, 3m), Entry(t.Posting, t.Item.Id, W1.Id, t.Lot, null, 2, 2m), BalanceRow(t.Item.Id, W2.Id, t.Lot, 2m), Entry(t.Posting, t.Item.Id, W2.Id, t.Lot, null, 1, 2m));
        Assert.Equal((3m, 2m), (await Position(t.Item, W1), await Position(t.Item, W2)));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    [PostgresFact]
    public async Task The_tracking_balance_trigger_alone_refuses_a_zero_balance_row_for_an_item_whose_tracked_quantity_already_differs_from_its_position()
    {
        await PrepareAdjustments();
        var s = await Stocked(5m, lot: true);               // a legacy tracked item holding stock with no tracking (CQ-15): tracked 0, position 5
        var lot = Guid.NewGuid();
        Assert.Null((await Err(LotRow(lot, s.Item.Id, "Z", s.Doc))).State);
        Assert.Equal((Guard, Desync), await Err(BalanceRow(s.Item.Id, W1.Id, lot, 0m)));      // no entry, no quantity: only the balance trigger sees the difference
        Assert.Equal(0L, await Count(TB.Table));
        // an UPDATE of a balance row (no quantity change, no entry) is checked too: a difference built while the triggers were off is found by the first touch of the row
        await Sql(TrackingGateTestSupport.DisableReconciliationSql);
        Assert.Null((await Err(BalanceRow(s.Item.Id, W1.Id, lot, 2m), Entry(s.Posting, s.Item.Id, W1.Id, lot, null, 1, 2m))).State);   // 2 of 5, written with the comparison off
        await Sql(TrackingGateTestSupport.EnableReconciliationSql);
        Assert.Equal((Guard, Desync), await Err($"UPDATE {TB.Table} SET {TB.UpdatedAtUtc} = now()"));
        Assert.Equal((Guard, Desync), await Err(Entry(s.Posting, s.Item.Id, W1.Id, lot, null, 1, 0.5m), BalanceSet(s.Item.Id, W1.Id, lot, 2.5m)));   // a further change on the already different item is refused as well
        Assert.Equal(2m, await Sql<decimal>($"SELECT {TB.Quantity} FROM {TB.Table}"));
    }

    [PostgresFact]
    public async Task An_untracked_item_is_never_compared_and_ordinary_postings_of_every_kind_commit_with_the_gate_off_and_the_tracking_tables_empty()
    {
        await PrepareAdjustments();
        Assert.False(await Sql<bool>($"SELECT {TG.Active} FROM {TG.Table}"));
        var rd = await Approved(Receipt(W1, "2026-03-10", L(Fifo, Pcs, 6), L(Avg, Pcs, 4)));
        Ok(await Post(rd, Amounts(60m, 40m)));
        var td = await Approved(Transfer(W1, W2, "2026-03-11", L(Fifo, Pcs, 2)));
        Ok(await Post(td));
        var id = await Approved(Issue(W2, "2026-03-12", L(Fifo, Pcs, 1)));
        Ok(await Post(id));
        var extra = await Receive(Avg2, 3, 30m);
        await Undo(extra.Key);
        Assert.Equal((0L, 0L, 0L, 0L), (await Count(TL.Table), await Count(TE.Table), await Count(TB.Table), await Count(ISR.Table)));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        // a tracked item is still refused by the services (behaviour unchanged) and nothing is written
        var tracked = Ok(await Inv.CreateItemAsync(Admin.Id, Company.Id, new ItemInput("TRY", null, "TRY", 1, Avg.GroupId, Pcs.Id, null, null, true, false, false, null, [])));
        var refused = await Docs.CreateAsync(Admin.Id, Company.Id, Receipt(W1, "2026-03-10", L(tracked, Pcs, 1)));
        Assert.Contains(refused.Fields ?? [], f => f.Code == "tracked_item_not_supported_yet");
        Assert.Equal((0L, 0L), (await Count(TE.Table), await Count(TB.Table)));
        // a raw cost-side pass: the trigger leaves an untracked item before any comparison even when tracking rows of ANOTHER item exist
        var t = await StockedLot(2m);
        await Receive(Avg, 1, 10m);
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        Assert.Equal(2m, await Sql<decimal>($"SELECT sum({TB.Quantity}) FROM {TB.Table}"));
        Assert.NotEqual(Guid.Empty, t.Lot);
    }

    [PostgresFact]
    public async Task ReconcileAsync_reports_a_tracked_item_whose_tracked_quantity_differs_from_its_position_per_item_and_warehouse_and_nothing_else()
    {
        await PrepareAdjustments();
        var consistent = await StockedLot(3m, "R1");
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));                                              // matching tracking: nothing
        var legacy = await Stocked(4m, lot: true);                                                        // CQ-15: tracked, stock, no tracking: reported
        var found = await Cost.ReconcileAsync(Company.Id);
        Assert.Equal([new CostDiscrepancy("tracking_equals_position", $"{legacy.Item.Id}/{W1.Id}")], found);
        // a desync the triggers would refuse is built by the owner with the three triggers switched off, and is reported from the tracking side as well
        await Sql(TrackingGateTestSupport.DisableReconciliationSql);
        var lot = Guid.NewGuid();
        Assert.Null((await Err(LotRow(lot, legacy.Item.Id, "R2", legacy.Doc), BalanceRow(legacy.Item.Id, W1.Id, lot, 1m), Entry(legacy.Posting, legacy.Item.Id, W1.Id, lot, null, 1, 1m))).State);
        Assert.Equal([new CostDiscrepancy("tracking_equals_position", $"{legacy.Item.Id}/{W1.Id}")], await Cost.ReconcileAsync(Company.Id));
        var lot2 = Guid.NewGuid();
        Assert.Null((await Err(LotRow(lot2, legacy.Item.Id, "R3", legacy.Doc), BalanceRow(legacy.Item.Id, W1.Id, lot2, 3m), Entry(legacy.Posting, legacy.Item.Id, W1.Id, lot2, null, 1, 3m))).State);
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));                                             // 1 + 3 = 4: consistent again
        // tracking rows in a warehouse with no position (and no flag on the item) are reported too
        Assert.Null((await Err(BalanceRow(consistent.Item.Id, W2.Id, consistent.Lot, 1m), Entry(consistent.Posting, consistent.Item.Id, W2.Id, consistent.Lot, null, 1, 1m))).State);
        Assert.Equal([new CostDiscrepancy("tracking_equals_position", $"{consistent.Item.Id}/{W2.Id}")], await Cost.ReconcileAsync(Company.Id));
    }

    [PostgresFact]
    public async Task ReconcileAsync_reports_an_item_without_any_tracking_flag_that_still_has_a_tracking_balance()
    {
        await PrepareAdjustments();
        var t = await StockedLot(2m, "U1");
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        // the flag-OFF trigger refuses this; the owner builds the state the trigger would have prevented (a REPEATABLE READ miss or a restore with triggers off)
        await Sql($"ALTER TABLE {I.Table} DISABLE TRIGGER {TO.TrGuard}");
        await Sql($"UPDATE {I.Table} SET {I.IsLot} = false, {I.Revision} = {I.Revision} + 1 WHERE {I.Id} = '{t.Item.Id}'");
        await Sql($"ALTER TABLE {I.Table} ENABLE TRIGGER {TO.TrGuard}");
        Assert.Equal([new CostDiscrepancy("untracked_item_with_tracking_balance", t.Item.Id.ToString())], await Cost.ReconcileAsync(Company.Id));
    }

    [PostgresFact]
    public async Task CT21_skeleton_a_deterministic_random_scenario_of_tracked_and_untracked_postings_keeps_the_tracked_quantity_equal_to_the_position_at_every_step()
    {
        await PrepareAdjustments();
        var rnd = new Random(20261207);
        var t = await StockedLot(10m, "S0");
        var lots = new List<Guid> { t.Lot };
        var qty = new Dictionary<Guid, decimal> { [t.Lot] = 10m };
        for (var step = 1; step <= 40; step++)
        {
            switch (rnd.Next(4))
            {
                case 0:                                                    // receive into a NEW lot
                {
                    var lot = Guid.NewGuid(); var q = rnd.Next(1, 6);
                    await ReceiveTracked(t.Item, q, W1, LotRow(lot, t.Item.Id, "S" + step, t.Doc), BalanceRow(t.Item.Id, W1.Id, lot, q), Entry(t.Posting, t.Item.Id, W1.Id, lot, null, 1, q));
                    lots.Add(lot); qty[lot] = q; break;
                }
                case 1:                                                    // receive into an EXISTING lot
                {
                    var lot = lots[rnd.Next(lots.Count)]; var q = rnd.Next(1, 6);
                    await ReceiveTracked(t.Item, q, W1, BalanceSet(t.Item.Id, W1.Id, lot, qty[lot] + q), Entry(t.Posting, t.Item.Id, W1.Id, lot, null, 1, q));
                    qty[lot] += q; break;
                }
                case 2:                                                    // issue from a lot that holds enough
                {
                    var lot = lots.FirstOrDefault(l => qty[l] >= 1);
                    if (lot == Guid.Empty) break;
                    var q = Math.Min(qty[lot], rnd.Next(1, 4));
                    await IssueTracked(t.Item, q, W1, BalanceSet(t.Item.Id, W1.Id, lot, qty[lot] - q), Entry(t.Posting, t.Item.Id, W1.Id, lot, null, 2, q));
                    qty[lot] -= q; break;
                }
                default:                                                   // an ordinary posting of an UNtracked item
                    await Receive(Avg, rnd.Next(1, 4), 10m); break;
            }
            Assert.Empty(await Cost.ReconcileAsync(Company.Id));
            Assert.Equal(qty.Values.Sum(), await Position(t.Item, W1));
            Assert.Equal(qty.Values.Sum(), await Sql<decimal>($"SELECT coalesce(sum({TB.Quantity}), 0) FROM {TB.Table} WHERE {TB.ItemId} = '{t.Item.Id}'"));
        }
    }

    [PostgresFact]
    public async Task CT13_the_existing_eligibility_rules_still_hold_beside_the_new_triggers_a_tracked_item_cannot_become_eligible_and_an_eligible_item_cannot_become_tracked()
    {
        await PrepareAdjustments();
        var t = await StockedLot(2m);
        var eligible = await Err($"INSERT INTO {NF.Table} ({NF.ItemId}, {NF.Eligible}, {NF.Note}, {NF.ChangedBy}, {NF.ChangedAtUtc}) VALUES ('{t.Item.Id}', true, 'n', '{Admin.Id}', now())");
        Assert.Equal((Guard, "negative_exception_item_not_eligible: only active goods without lot, serial or expiry tracking"), (eligible.State, eligible.Message));   // the trigger of 0020 refuses it, unchanged
        await Sql($"INSERT INTO {NF.Table} ({NF.ItemId}, {NF.Eligible}, {NF.Note}, {NF.ChangedBy}, {NF.ChangedAtUtc}) VALUES ('{Avg2.Id}', true, 'n', '{Admin.Id}', now())");
        Assert.Equal((Guard, "tracking_change_item_negative_eligible"), await Err($"UPDATE {I.Table} SET {I.IsLot} = true, {I.Revision} = {I.Revision} + 1 WHERE {I.Id} = '{Avg2.Id}'"));   // the trigger of 0054, unchanged
    }
}

/// <summary>Phase 3.8C S2b (T10, CT12): switching a tracking flag OFF is refused while a tracking balance exists, for every writer (the service with its stable code, the database trigger for raw SQL), per flag, and allowed once the balance is gone.</summary>
public class TrackingFlagOffRuleTests : TrackingReconciliationTestBase
{
    private ItemInput Same(ItemView i, bool? lot = null, bool? serial = null, bool? expiry = null, string? name = null) =>
        new(i.Code, i.NameAr, name ?? i.NameEn, i.ItemType, i.GroupId, i.BaseUnitId, i.PurchaseUnitId, i.SalesUnitId, lot ?? i.IsLot, serial ?? i.IsSerial, expiry ?? i.HasExpiry, i.Notes, [.. i.AlternateUnits.Select(a => new ItemUnitInput(a.UnitId, a.Factor))]);
    private async Task<ItemView> Fresh(ItemView i) => (await Inv.GetItemAsync(Company.Id, i.Id))!;
    private string Off(ItemView i, string column) => $"UPDATE {I.Table} SET {column} = false, {I.Revision} = {I.Revision} + 1 WHERE {I.Id} = '{i.Id}'";

    [PostgresFact]
    public async Task A_lot_flag_cannot_be_switched_off_while_a_lot_balance_exists_for_the_service_and_for_raw_sql_and_can_once_the_balance_is_zero()
    {
        await PrepareAdjustments();
        var t = await StockedLot(3m);
        Assert.Equal("P0001", (await Err(Off(t.Item, I.IsLot))).State);
        Assert.Equal(OffRefused, (await Err(Off(t.Item, I.IsLot))).Message);                                           // the database trigger, for raw SQL
        var item = await Fresh(t.Item);
        var r = await Inv.UpdateItemAsync(Admin.Id, Company.Id, item.Id, item.Revision, Same(item, lot: false));
        Assert.Equal((ConfigStatus.Conflict, TrackingFlagCodes.ChangeItemHasTrackingBalance), (r.Status, r.Code));       // the service, with the stable code
        Assert.True((await Fresh(t.Item)).IsLot);
        Ok(await Inv.UpdateItemAsync(Admin.Id, Company.Id, item.Id, item.Revision, Same(item, name: "Renamed")));       // an edit that switches no flag is not blocked
        // the quantity leaves (the engine and the ledger together): the balance row stays with quantity zero, the flag can go
        await IssueTracked(t.Item, 3m, W1, BalanceSet(t.Item.Id, W1.Id, t.Lot, 0m), Entry(t.Posting, t.Item.Id, W1.Id, t.Lot, null, 2, 3m));
        item = await Fresh(t.Item);
        Assert.False(Ok(await Inv.UpdateItemAsync(Admin.Id, Company.Id, item.Id, item.Revision, Same(item, lot: false))).IsLot);
        Assert.Equal(1L, await Count(TB.Table));                                                                          // the history stays
    }

    [PostgresFact]
    public async Task A_serial_flag_cannot_be_switched_off_while_a_serial_is_in_stock_and_can_once_every_serial_has_left()
    {
        await PrepareAdjustments();
        var s = await Stocked(2m, serial: true);
        var a = Guid.NewGuid(); var b = Guid.NewGuid();
        Assert.Null((await Err(SerialRow(a, s.Item.Id, "SN-1", s.Doc, W1.Id), Entry(s.Posting, s.Item.Id, W1.Id, null, a, 1, 1m), SerialRow(b, s.Item.Id, "SN-2", s.Doc, W1.Id), Entry(s.Posting, s.Item.Id, W1.Id, null, b, 1, 1m))).State);
        Assert.Equal(OffRefused, (await Err(Off(s.Item, I.IsSerial))).Message);
        await IssueTracked(s.Item, 1m, W1, Entry(s.Posting, s.Item.Id, W1.Id, null, a, 2, 1m), SerialState(a, 2, null));
        Assert.Equal(OffRefused, (await Err(Off(s.Item, I.IsSerial))).Message);                                          // one serial is still in stock
        var item = await Fresh(s.Item);
        var r = await Inv.UpdateItemAsync(Admin.Id, Company.Id, item.Id, item.Revision, Same(item, serial: false));
        Assert.Equal((ConfigStatus.Conflict, TrackingFlagCodes.ChangeItemHasTrackingBalance), (r.Status, r.Code));
        await IssueTracked(s.Item, 1m, W1, Entry(s.Posting, s.Item.Id, W1.Id, null, b, 2, 1m), SerialState(b, 2, null));
        Assert.Null((await Err(Off(s.Item, I.IsSerial))).State);                                                         // all serials have left: allowed (a serial that has left stays registered for all time)
        Assert.Equal(2L, await Count(ISR.Table));
    }

    [PostgresFact]
    public async Task The_expiry_flag_and_each_flag_of_an_item_with_several_flags_is_refused_while_any_tracking_balance_exists_and_flags_that_stay_on_are_not_a_switch()
    {
        await PrepareAdjustments();
        var t = await StockedLot(2m, "E1", expiry: true);                                  // a lot item with the expiry flag too (the lot carries an expiry date)
        Assert.Equal(OffRefused, (await Err(Off(t.Item, I.HasExpiry))).Message);
        Assert.Equal(OffRefused, (await Err(Off(t.Item, I.IsLot))).Message);
        Assert.Equal(OffRefused, (await Err($"UPDATE {I.Table} SET {I.IsLot} = false, {I.HasExpiry} = false, {I.Revision} = {I.Revision} + 1 WHERE {I.Id} = '{t.Item.Id}'")).Message);
        Assert.Null((await Err($"UPDATE {I.Table} SET {I.IsLot} = true, {I.HasExpiry} = true, {I.Revision} = {I.Revision} + 1 WHERE {I.Id} = '{t.Item.Id}'")).State);   // no flag goes from on to off: the trigger does not fire
        Assert.Null((await Err($"UPDATE {I.Table} SET {I.IsSerial} = false, {I.Revision} = {I.Revision} + 1 WHERE {I.Id} = '{t.Item.Id}'")).State);                                                         // a flag that was already off stays off
    }

    [PostgresFact]
    public async Task A_flag_switched_off_under_repeatable_read_after_a_posting_committed_since_its_snapshot_is_a_serialization_failure_not_a_missed_balance()
    {
        await PrepareAdjustments();
        var t = await Tracked(lot: true);                                                  // flagged, position row at zero, no tracking rows
        await using var one = Owner();
        await one.OpenAsync();
        await using var tx = await one.BeginTransactionAsync(IsolationLevel.RepeatableRead);
        await Run(one, tx, $"SELECT count(*) FROM {I.Table}");                          // the snapshot is taken here, before the other transaction commits
        var lot = Guid.NewGuid();
        await ReceiveTracked(t.Item, 3m, W1, LotRow(lot, t.Item.Id, "RR1", t.ReceiptDoc), BalanceRow(t.Item.Id, W1.Id, lot, 3m), Entry(t.Receipt, t.Item.Id, W1.Id, lot, null, 1, 3m));
        var e = await PgError(() => Run(one, tx, Off(t.Item, I.IsLot)));
        Assert.Equal("40001", e?.SqlState);
        Assert.True((await Fresh(t.Item)).IsLot);
    }
}

/// <summary>Phase 3.8C S2b (T1 serialisation, CT8 concurrency): the commit-time comparison takes the position row lock before it reads, in real parallel transactions and under REPEATABLE READ.</summary>
public class TrackingReconciliationConcurrencyTests : TrackingReconciliationTestBase
{
    [PostgresFact]
    public async Task The_commit_check_waits_for_a_transaction_that_holds_the_position_row_and_then_passes()
    {
        await PrepareAdjustments();
        var t = await StockedLot(5m);
        await using var holder = Owner(); await holder.OpenAsync();
        await using var holderTx = await holder.BeginTransactionAsync();
        await Run(holder, holderTx, $"SELECT 1 FROM {CP.Table} WHERE {CP.ItemId} = '{t.Item.Id}' AND {CP.WarehouseId} = '{W1.Id}' FOR NO KEY UPDATE");
        var lot = Guid.NewGuid();
        await using var other = Owner(); await other.OpenAsync();
        await using var otherTx = await other.BeginTransactionAsync();
        await Run(other, otherTx, "SET LOCAL lock_timeout = '400ms'", LotRow(lot, t.Item.Id, "W1", t.Doc), BalanceRow(t.Item.Id, W1.Id, lot, 0m));
        var e = await PgError(() => otherTx.CommitAsync());                              // the deferred check must queue behind the holder: it locks the position row before it reads
        Assert.Equal("55P03", e?.SqlState);
        await holderTx.RollbackAsync();
        var lot3 = Guid.NewGuid();
        Assert.Null((await Err(LotRow(lot3, t.Item.Id, "W3", t.Doc), BalanceRow(t.Item.Id, W1.Id, lot3, 0m))).State);   // free again: passes
    }

    [PostgresFact]
    public async Task A_tracking_change_checked_under_repeatable_read_after_a_concurrent_committed_posting_is_a_serialization_failure_not_a_pass_on_a_stale_snapshot()
    {
        await PrepareAdjustments();
        var t = await StockedLot(5m);
        await using var one = Owner(); await one.OpenAsync();
        await using var tx = await one.BeginTransactionAsync(IsolationLevel.RepeatableRead);
        await Run(one, tx, $"SELECT count(*) FROM {CP.Table}");                      // snapshot: position 5, lots 5
        var lot2 = Guid.NewGuid();
        await ReceiveTracked(t.Item, 2m, W1, LotRow(lot2, t.Item.Id, "RR2", t.Doc), BalanceRow(t.Item.Id, W1.Id, lot2, 2m), Entry(t.Posting, t.Item.Id, W1.Id, lot2, null, 1, 2m));   // commits: position 7, lots 7
        var lot3 = Guid.NewGuid();
        await Run(one, tx, LotRow(lot3, t.Item.Id, "RR3", t.Doc), BalanceRow(t.Item.Id, W1.Id, lot3, 0m));
        var e = await PgError(() => tx.CommitAsync());                                       // on the stale snapshot 5 = 5 would pass; the position lock refuses it
        Assert.Equal("40001", e?.SqlState);
        Assert.Equal(7m, await Position(t.Item, W1));
    }

    [PostgresFact]
    public async Task Sixteen_parallel_tracked_receipts_of_one_item_and_warehouse_all_commit_with_no_deadlock_and_the_ledgers_agree()
    {
        await PrepareAdjustments();
        var t = await StockedLot(1m);
        var tasks = Enumerable.Range(1, 16).Select(i => Task.Run(async () =>
        {
            var lot = Guid.NewGuid();
            await ReceiveTracked(t.Item, 2m, W1, LotRow(lot, t.Item.Id, "P" + i, t.Doc), BalanceRow(t.Item.Id, W1.Id, lot, 2m), Entry(t.Posting, t.Item.Id, W1.Id, lot, null, 1, 2m));
        })).ToList();
        await Task.WhenAll(tasks);
        Assert.Equal(33m, await Position(t.Item, W1));
        Assert.Equal(33m, await Sql<decimal>($"SELECT sum({TB.Quantity}) FROM {TB.Table} WHERE {TB.ItemId} = '{t.Item.Id}'"));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    [PostgresFact]
    public async Task Two_concurrent_transactions_that_each_fix_only_one_side_cannot_both_pass()
    {
        await PrepareAdjustments();
        var t = await StockedLot(5m);
        var lot2 = Guid.NewGuid();
        Assert.Null((await Err(LotRow(lot2, t.Item.Id, "C2", t.Doc))).State);
        // A writes only the tracking (+2), B writes only the cost (+2) and commits first; each alone is refused, and A does not pass on a stale position either
        await using var a = Owner(); await a.OpenAsync();
        await using var aTx = await a.BeginTransactionAsync();
        await Run(a, aTx, BalanceRow(t.Item.Id, W1.Id, lot2, 2m), Entry(t.Posting, t.Item.Id, W1.Id, lot2, null, 1, 2m));
        var b = await PgError(() => ReceiveTracked(t.Item, 2m, W1));
        Assert.Equal((Guard, Desync), (b?.SqlState, b?.MessageText));
        var e = await PgError(() => aTx.CommitAsync());
        Assert.Equal((Guard, Desync), (e?.SqlState, e?.MessageText));
        Assert.Equal((5m, 5m), (await Position(t.Item, W1), await Sql<decimal>($"SELECT sum({TB.Quantity}) FROM {TB.Table}")));
    }
}

/// <summary>
/// Phase 3.8C S2b (CT9-style) as the REAL per-company runtime role (role-capable disposable cluster only): the role cannot switch the new triggers off, replace their function or flip a flag around the balance rule, and its own writes meet
/// the commit-time comparison (also through COPY, with a chosen identity id, and with its needed privileges for the row lock).
/// </summary>
public class TrackingReconciliationRuntimeRoleTests : TrackingReconciliationTestBase
{
    protected override bool RolesRequired => true;

    private async Task<(string? State, string? Message)> Rt(NpgsqlConnectionStringBuilder cs, Func<NpgsqlConnection, NpgsqlTransaction, Task> body)
    {
        await using var conn = new NpgsqlConnection(cs.ConnectionString);
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        try { await body(conn, tx); await tx.CommitAsync(); return (null, null); }
        catch (PostgresException ex) { return (ex.SqlState, ex.MessageText); }
    }

    private Task<(string? State, string? Message)> Rt(NpgsqlConnectionStringBuilder cs, params string[] statements) => Rt(cs, (c, tx) => Run(c, tx, statements));

    [PostgresRoleFact]
    public async Task As_the_runtime_role_the_new_triggers_cannot_be_disabled_or_replaced_a_desync_is_refused_at_commit_also_by_copy_and_a_balance_cannot_be_hidden_by_switching_the_flag_off()
    {
        await PrepareAdjustments();
        var t = await StockedLot(5m);
        var u = await Stocked(2m, serial: true);
        var sa = Guid.NewGuid(); var sb = Guid.NewGuid();
        Assert.Null((await Err(SerialRow(sa, u.Item.Id, "RA", u.Doc, W1.Id), Entry(u.Posting, u.Item.Id, W1.Id, null, sa, 1, 1m), SerialRow(sb, u.Item.Id, "RB", u.Doc, W1.Id), Entry(u.Posting, u.Item.Id, W1.Id, null, sb, 1, 1m))).State);
        await new CompanyRuntimeProvisioner(Configured(useRoleAdmin: true), Registry).GrantAsync(Company.Id);
        var db = Company.PhysicalDatabaseName;
        var role = CompanyRuntimeRole.NameFor(db);
        var credential = (await new FileCompanyCredentialStore(CredentialDirectory).GetAsync(Company.Id))!;
        var cs = new NpgsqlConnectionStringBuilder(Configured().BuildCompanyRuntimeConnectionString(db, credential.Username, credential.Password)) { Pooling = false };
        await using (var rt = new NpgsqlConnection(cs.ConnectionString))
        {
            await rt.OpenAsync();
            Assert.Empty(await CompanyRuntimePrivileges.FindViolationsAsync(rt, role));                       // 0057 widened nothing: the catalog is unchanged
            Assert.True(await CompanyRuntimePrivileges.HasRequiredAccessAsync(rt, role));
        }

        // the role cannot switch a trigger off, replace the comparison, or leave the triggers behind a session setting
        Assert.Equal("42501", (await Rt(cs, $"ALTER TABLE {CE.Table} DISABLE TRIGGER {TR.TrCost}")).State);
        Assert.Equal("42501", (await Rt(cs, $"ALTER TABLE {TE.Table} DISABLE TRIGGER {TR.TrEntry}")).State);
        Assert.Equal("42501", (await Rt(cs, $"ALTER TABLE {TB.Table} DISABLE TRIGGER {TR.TrBalance}")).State);
        Assert.Equal("42501", (await Rt(cs, $"ALTER TABLE {I.Table} DISABLE TRIGGER {TO.TrGuard}")).State);
        Assert.Equal("42501", (await Rt(cs, $"ALTER TABLE {CE.Table} DISABLE TRIGGER ALL")).State);
        Assert.Equal("42501", (await Rt(cs, $"ALTER TABLE {CE.Table} DISABLE TRIGGER USER")).State);
        Assert.Equal("42501", (await Rt(cs, $"DROP TRIGGER {TR.TrCost} ON {CE.Table}")).State);
        Assert.Equal("42501", (await Rt(cs, $"CREATE OR REPLACE FUNCTION {TR.FnCore}(p_item uuid, p_warehouse uuid) RETURNS void LANGUAGE plpgsql AS $$ BEGIN END; $$")).State);
        Assert.Equal("42501", (await Rt(cs, $"CREATE OR REPLACE FUNCTION {TO.FnGuard}() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RETURN NEW; END; $$")).State);
        Assert.Equal("42501", (await Rt(cs, "SET session_replication_role = replica")).State);              // the setting that would skip every trigger needs a superuser
        Assert.Equal("42501", (await Rt(cs, $"TRUNCATE {CE.Table}")).State);

        // the role's consistent write passes (it holds the privileges the row lock needs): a net-zero lot movement in a warehouse with no position
        var lotA = Guid.NewGuid();
        Assert.Null((await Err(LotRow(lotA, t.Item.Id, "RA", t.Doc))).State);
        Assert.Null((await Rt(cs, BalanceRow(t.Item.Id, W2.Id, lotA, 0m), Entry(t.Posting, t.Item.Id, W2.Id, lotA, null, 1, 2m), Entry(t.Posting, t.Item.Id, W2.Id, lotA, null, 2, 2m))).State);
        // a desync by plain INSERT, with a chosen identity id (OVERRIDING SYSTEM VALUE) and by COPY: refused at commit with the original message (a serial, so no other deferred check answers first)
        var s1 = Guid.NewGuid(); var s2 = Guid.NewGuid(); var s3 = Guid.NewGuid();
        Assert.Equal((Guard, Desync), await Rt(cs, SerialRow(s1, u.Item.Id, "RS1", u.Doc, W1.Id), Entry(u.Posting, u.Item.Id, W1.Id, null, s1, 1, 1m)));
        Assert.Equal((Guard, Desync), await Rt(cs, SerialRow(s2, u.Item.Id, "RS2", u.Doc, W1.Id),
            $"INSERT INTO {TE.Table} ({TE.Id}, {TE.PostingId}, {TE.PostingLineNo}, {TE.ItemId}, {TE.WarehouseId}, {TE.SerialId}, {TE.Direction}, {TE.BaseQuantity}, {TE.EffectiveDate}, {TE.CreatedAtUtc}) OVERRIDING SYSTEM VALUE " +
            $"VALUES (9000000000000000001, '{u.Posting}', 1, '{u.Item.Id}', '{W1.Id}', '{s2}', 1, 1, DATE '2026-03-10', now())"));
        Assert.Equal((Guard, Desync), await Rt(cs, async (c, tx) =>
        {
            await Run(c, tx, SerialRow(s3, u.Item.Id, "RS3", u.Doc, W1.Id));
            await using var import = await c.BeginBinaryImportAsync($"COPY {TE.Table} ({TE.PostingId}, {TE.PostingLineNo}, {TE.ItemId}, {TE.WarehouseId}, {TE.SerialId}, {TE.Direction}, {TE.BaseQuantity}, {TE.EffectiveDate}, {TE.CreatedAtUtc}) FROM STDIN (FORMAT BINARY)");
            await import.StartRowAsync();
            await import.WriteAsync(u.Posting, NpgsqlTypes.NpgsqlDbType.Uuid); await import.WriteAsync(1, NpgsqlTypes.NpgsqlDbType.Integer); await import.WriteAsync(u.Item.Id, NpgsqlTypes.NpgsqlDbType.Uuid);
            await import.WriteAsync(W1.Id, NpgsqlTypes.NpgsqlDbType.Uuid); await import.WriteAsync(s3, NpgsqlTypes.NpgsqlDbType.Uuid); await import.WriteAsync((short)1, NpgsqlTypes.NpgsqlDbType.Smallint);
            await import.WriteAsync(1m, NpgsqlTypes.NpgsqlDbType.Numeric); await import.WriteAsync(new DateOnly(2026, 3, 10), NpgsqlTypes.NpgsqlDbType.Date); await import.WriteAsync(DateTime.UtcNow, NpgsqlTypes.NpgsqlDbType.TimestampTz);
            await import.CompleteAsync();
        }));
        Assert.Equal(2L, await Count(ISR.Table));                                                                                    // only the two serials the owner registered
        // the balance rule is not bypassed by the role: flipping the lot flag off with a balance, alone or among other columns, is refused with the stable code
        Assert.Equal((Guard, OffRefused), await Rt(cs, $"UPDATE {I.Table} SET {I.IsLot} = false, {I.Revision} = {I.Revision} + 1 WHERE {I.Id} = '{t.Item.Id}'"));
        Assert.Equal((Guard, OffRefused), await Rt(cs, $"UPDATE {I.Table} SET {I.IsLot} = false, {I.NameEn} = 'x', {I.Revision} = {I.Revision} + 1 WHERE {I.Id} = '{t.Item.Id}'"));
        Assert.True(await Sql<bool>($"SELECT {I.IsLot} FROM {I.Table} WHERE {I.Id} = '{t.Item.Id}'"));
        // L1 of the review of PR 593 (pre-existing, recorded in D-470): a raw UPDATE of a tracked item's cost POSITION with no cost entry fires no cost-entry trigger and commits; ReconcileAsync reports it
        Assert.Equal<(string?, string?)>((null, null), await Rt(cs, $"UPDATE {CP.Table} SET {CP.Quantity} = {CP.Quantity} + 1, {CP.LastSeq} = {CP.LastSeq} + 1, {CP.LastAverageQuantity} = {CP.Quantity} + 1, {CP.LastAverageValue} = {CP.Value} WHERE {CP.ItemId} = '{t.Item.Id}' AND {CP.WarehouseId} = '{W1.Id}'"));
        Assert.Contains(await Cost.ReconcileAsync(Company.Id), d => d.Check == "tracking_equals_position" && d.Detail == $"{t.Item.Id}/{W1.Id}");
        // a serial in stock: leaving with no cost movement is refused, and its flag cannot be switched off
        Assert.Equal((Guard, Desync), await Rt(cs, Entry(u.Posting, u.Item.Id, W1.Id, null, sa, 2, 1m), SerialState(sa, 2, null)));
        Assert.Equal((Guard, OffRefused), await Rt(cs, $"UPDATE {I.Table} SET {I.IsSerial} = false, {I.Revision} = {I.Revision} + 1 WHERE {I.Id} = '{u.Item.Id}'"));
    }
}

/// <summary>
/// The pre-merge DRILL for migration 0057 and the before/after CATALOG COMPARISON (CT15, T9): a POPULATED 0056 database (items, postings, registers, a legacy tracked item holding stock) upgrades with every old row unchanged, every existing function,
/// trigger, constraint, index and column byte-identical (the only additions are five functions and four triggers), nothing written, the rerun a no-op and the previous build refused.
/// </summary>
public class TrackingReconciliationMigrationDrillTests : TrackingReconciliationTestBase
{
    private List<MigrationScript>? scripts;
    protected override IReadOnlyList<MigrationScript>? CompanyScripts => scripts ??= [.. MigrationScript.LoadEmbeddedCompany().Where(s => s.Version <= 56)];
    private static IReadOnlyList<MigrationScript> UpTo(int v) => [.. MigrationScript.LoadEmbeddedCompany().Where(s => s.Version <= v)];

    /// <summary>The runtime-access check of this build requires the table of migration 0059, which this drill (0056 to 0057) never applies: it exists as an EMPTY placeholder throughout.</summary>
    protected override async Task OnCompanyProvisioned(CompanyRecord company)
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(company.PhysicalDatabaseName));
        await conn.OpenAsync();
        await using var create = new NpgsqlCommand($"CREATE TABLE {CompanySchema.ItemExpiryCorrection.Table} (placeholder integer)", conn);
        await create.ExecuteNonQueryAsync();
        await using var create2 = new NpgsqlCommand($"CREATE TABLE {CompanySchema.TrackingSettings.Table} (placeholder integer)", conn);
        await create2.ExecuteNonQueryAsync();
        foreach (var table in new[] { CompanySchema.TrackingReassignment.Table, CompanySchema.TrackingReassignmentLine.Table, CompanySchema.StocktakeTrackingCount.Table, CompanySchema.CashPostingReview.Table, CompanySchema.CashVoucherApproval.Table, CompanySchema.CashVoucherVoid.Table, CompanySchema.CashTransferApproval.Table, CompanySchema.CashTransferVoid.Table, CompanySchema.PurchaseAccountingDraft.Table, CompanySchema.PurchaseAccountingDraftTax.Table, CompanySchema.PurchaseAccountingVersion.Table, CompanySchema.PurchaseAccountingVersionTax.Table, CompanySchema.ReceiptValuation.Table, CompanySchema.SalesDocumentHeader.Table, CompanySchema.AllocationRecord.Table, CompanySchema.Cheque.Table, CompanySchema.ChequeTransition.Table, CompanySchema.ChequePolicyVersion.Table }.Concat(CommercialAccountingTestTables.Since0072))   // Phase 3.8C S4b (migration 0061): placeholders in this pre-0061 drill
        {
            await using var createReassign = new NpgsqlCommand($"CREATE TABLE {table} ({TrackingGateTestSupport.PlaceholderColumns(table)})", conn);
            await createReassign.ExecuteNonQueryAsync();
        }
    }

    private async Task<HashSet<string>> Lines(string sql) => [.. (await Sql<string?>(sql) ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries)];

    private async Task<Dictionary<string, HashSet<string>>> Catalog() => new()
    {
        ["functions"] = await Lines("SELECT string_agg(p.proname || ':' || md5(p.prosrc) || ':' || p.prosecdef::text || ':' || p.provolatile::text || ':' || COALESCE(p.proacl::text, ''), E'\\n') FROM pg_proc p WHERE p.pronamespace = 'public'::regnamespace"),
        ["triggers"] = await Lines("SELECT string_agg(c.relname || ':' || t.tgname || ':' || t.tgenabled::text || ':' || pg_get_triggerdef(t.oid), E'\\n') FROM pg_trigger t JOIN pg_class c ON c.oid = t.tgrelid WHERE NOT t.tgisinternal AND c.relnamespace = 'public'::regnamespace"),
        ["constraints"] = await Lines("SELECT string_agg(c.relname || ':' || k.conname || ':' || pg_get_constraintdef(k.oid), E'\\n') FROM pg_constraint k JOIN pg_class c ON c.oid = k.conrelid WHERE c.relnamespace = 'public'::regnamespace"),
        ["indexes"] = await Lines("SELECT string_agg(tablename || ':' || indexname || ':' || indexdef, E'\\n') FROM pg_indexes WHERE schemaname = 'public'"),
        ["columns"] = await Lines("SELECT string_agg(table_name || ':' || column_name || ':' || ordinal_position || ':' || data_type || ':' || is_nullable || ':' || COALESCE(column_default, ''), E'\\n') FROM information_schema.columns WHERE table_schema = 'public'"),
        ["tables"] = await Lines("SELECT string_agg(table_name, E'\\n') FROM information_schema.tables WHERE table_schema = 'public'"),
        ["privileges"] = await Lines("SELECT string_agg(c.relname || ':' || COALESCE(c.relacl::text, ''), E'\\n') FROM pg_class c WHERE c.relnamespace = 'public'::regnamespace AND c.relkind = 'r'"),
    };

    private async Task<string[]> BaseTables() => (await Sql<string>($"SELECT string_agg(table_name, ',' ORDER BY table_name) FROM information_schema.tables WHERE table_schema = 'public' AND table_type = 'BASE TABLE' AND table_name <> '{SystemSchema.MigrationJournalTable}'")).Split(',');

    private async Task<string> Digest(string[] tables)
    {
        var parts = new List<string>();
        foreach (var t in tables) parts.Add(t + "=" + await Sql<string>($"SELECT COALESCE(md5(string_agg(r::text, ',' ORDER BY r::text)), '-') FROM {t} r"));
        return string.Join("|", parts);
    }

    [PostgresFact]
    public async Task A_populated_0056_database_upgrades_with_every_existing_object_and_row_unchanged_only_five_functions_and_four_triggers_added_the_rerun_a_noop_and_the_previous_build_refused()
    {
        await PrepareAdjustments();
        var legacy = await Stocked(4m, lot: true);                                                    // CQ-15: a tracked item that holds stock with no tracking (0056 has no comparison)
        var t = await Tracked(lot: true, serial: true);
        Assert.Null((await Err(LotRow(Guid.NewGuid(), t.Item.Id, "DL1", t.ReceiptDoc))).State);
        Assert.Equal(56L, await Sql<long>($"SELECT count(*) FROM {SystemSchema.MigrationJournalTable}"));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM pg_proc WHERE proname = '{TR.FnCore}'"));
        var before = await Catalog();
        var oldTables = await BaseTables();
        var digest = await Digest(oldTables);

        var outcome = Assert.Single(await new CompanyMigrator(Options, Registry, UpTo(57)).MigrateAsync(), o => o.CompanyId == Company.Id);
        Assert.Equal(CompanyMigrationStatus.Migrated, outcome.Status);
        Assert.Equal([57], outcome.Applied);
        scripts!.AddRange(MigrationScript.LoadEmbeddedCompany().Where(s => s.Version == 57));         // the SAME list the resolver holds

        // CT15 / T9: nothing that existed is gone or different; the additions are exactly the new functions and triggers
        var after = await Catalog();
        foreach (var kind in before.Keys) Assert.Empty(before[kind].Except(after[kind]));
        Assert.Empty(after["tables"].Except(before["tables"]));
        Assert.Empty(after["columns"].Except(before["columns"]));
        Assert.Empty(after["indexes"].Except(before["indexes"]));
        Assert.Empty(after["privileges"].Except(before["privileges"]));                                  // nothing granted or revoked
        var functions = after["functions"].Except(before["functions"]).Select(f => f.Split(':')[0]).Order().ToList();
        Assert.Equal(new[] { TR.FnCore, TR.FnEntry, TR.FnBalance, TR.FnCost, TO.FnGuard }.Order(), functions);
        var triggers = after["triggers"].Except(before["triggers"]).Select(a => a.Split(':')[0] + "|" + a.Split(':')[1]).Order().ToList();
        Assert.Equal(new[] { $"{TE.Table}|{TR.TrEntry}", $"{TB.Table}|{TR.TrBalance}", $"{CE.Table}|{TR.TrCost}", $"{I.Table}|{TO.TrGuard}" }.Order().ToList(), triggers);
        var constraints = after["constraints"].Except(before["constraints"]).Select(a => a.Split(':')[1]).Order().ToList();
        Assert.Equal(new[] { TR.TrEntry, TR.TrBalance, TR.TrCost }.Order(), constraints);              // the three CONSTRAINT triggers are listed by the catalog; no table constraint is added
        Assert.Equal(digest, await Digest(oldTables));                                                  // every old row is identical
        Assert.Equal(57L, await Sql<long>($"SELECT count(*) FROM {SystemSchema.MigrationJournalTable}"));
        var checksums = await Sql<string>($"SELECT string_agg(checksum, ',' ORDER BY version) FROM {SystemSchema.MigrationJournalTable}");

        // inert: the legacy item is still tracked and unmoved, ordinary posting works, the tracked item is still refused by the services, the extended reconciliation reports the legacy item and only it
        Assert.Equal((0L, 0L, 0L), (await Count(TL.Table), await Count(TE.Table), await Count(TB.Table)));
        Assert.False(await Sql<bool>($"SELECT {TG.Active} FROM {TG.Table}"));
        Assert.NotEqual(ConfigStatus.Ok, (await Docs.CreateAsync(Admin.Id, Company.Id, Receipt(W1, "2026-03-10", L(legacy.Item, Pcs, 1)))).Status);
        Ok(await Post(await Approved(Receipt(W1, "2026-03-12", L(Fifo, Pcs, 2))), Amounts(20m)));
        Assert.Equal([new CostDiscrepancy("tracking_equals_position", $"{legacy.Item.Id}/{W1.Id}")], await Cost.ReconcileAsync(Company.Id));

        // the rerun is a no-op with the same checksums
        var second = Assert.Single(await new CompanyMigrator(Options, Registry, UpTo(57)).MigrateAsync(), o => o.CompanyId == Company.Id);
        Assert.Equal(CompanyMigrationStatus.UpToDate, second.Status);
        Assert.Empty(second.Applied);
        Assert.Equal(checksums, await Sql<string>($"SELECT string_agg(checksum, ',' ORDER BY version) FROM {SystemSchema.MigrationJournalTable}"));

        // the previous build (it does not know 0057) is refused: the migrator fails closed and changes nothing, the runtime gate answers schema_incompatible
        var older = Assert.Single(await new CompanyMigrator(Options, Registry, UpTo(56)).MigrateAsync(), o => o.CompanyId == Company.Id);
        Assert.Equal(CompanyMigrationStatus.Failed, older.Status);
        Assert.Equal("migration", older.ErrorCode);
        Assert.Equal(57L, await Sql<long>($"SELECT count(*) FROM {SystemSchema.MigrationJournalTable}"));
        Assert.Equal(ProvisioningState.Ready, (await Registry.GetAsync(Company.Id))!.State);
        var ex = await Assert.ThrowsAsync<CompanyDatabaseException>(() => SinglePrincipalResolver(Company, scripts: UpTo(56)).OpenAsync(Company.Id));
        Assert.Equal(CompanyDatabaseException.SchemaIncompatible, ex.Code);
    }
}
