using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory;
using TL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingLine;
using TE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingEntry;
using TB = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingBalance;
using LOT = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemLot;
using SER = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemSerial;
using SP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockPosting;
using IT = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Item;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.8C slice S2c (design 5.2, plan S2c; CT1 receipt part, CT2, CT3, CT4, CT5, CT22, CT28, CT29, CT24): the receipt of tracked items behind the per-company gate, against real PostgreSQL (disposable cluster only; the gate is turned ON by the
/// TEST-ONLY helper). Tracking never changes cost, layers, positions or journals (T5); the tracked quantity equals the cost position at commit (T1); the lot and serial registers are unique under parallel receipts.
/// </summary>
public class TrackedReceiptTests : StockPostingTestBase
{
    private ItemView LotItem = null!, LotExp = null!, SerialItem = null!, ExpOnly = null!, Twin = null!;

    private Task Gate(bool on) => TrackingGateTestSupport.SetAsync(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName), on);

    private async Task PrepareTracked(bool gateOn = true)
    {
        await PreparePosting();
        if (gateOn) await Gate(true);
        async Task<ItemView> Make(string code, bool lot, bool serial, bool exp, params (UnitView U, decimal F)[] alt) =>
            Ok(await Inv.CreateItemAsync(Admin.Id, Company.Id, new ItemInput(code, null, code, 1, Avg.GroupId, Pcs.Id, null, null, lot, serial, exp, null, [.. alt.Select(a => new ItemUnitInput(a.U.Id, a.F))])));
        LotItem = await Make("TLOT", true, false, false);
        LotExp = await Make("TLOTEXP", true, false, true);
        SerialItem = await Make("TSER", false, true, false, (Box, 2.5m));
        ExpOnly = await Make("TEXP", false, false, true);
        Twin = await Make("TWIN", false, false, false);
    }

    private static StockTrackingInput Lt(string code, decimal q, string? exp = null, string? mf = null) => new(code, q, exp, mf, null);
    private static StockTrackingInput Sr(string serial, string? exp = null) => new(null, null, exp, null, serial);
    private StockLineInput TL_(ItemView item, decimal q, params StockTrackingInput[] rows) => new(item.Id, Pcs.Id, q, null, rows.Length == 0 ? null : rows);
    private async Task<long> Rows(string table) => await Sql<long>($"SELECT count(*) FROM {table}");
    private async Task<(long Lines, long Lots, long Serials, long Entries, long Balances, long Postings)> Footprint() =>
        (await Rows(TL.Table), await Rows(LOT.Table), await Rows(SER.Table), await Rows(TE.Table), await Rows(TB.Table), await Rows(SP.Table));

    // ================================================================================================================ the gate

    [PostgresFact]
    public async Task With_the_gate_off_a_tracked_item_is_refused_exactly_as_before_even_with_details_and_nothing_is_written()
    {
        await PrepareTracked(gateOn: false);
        var before = await Footprint();
        Invalid(await Docs.CreateAsync(Admin.Id, Company.Id, Receipt(W1, "2026-03-10", TL_(LotItem, 5, Lt("A1", 5)))), "lines[0].itemId", "tracked_item_not_supported_yet");
        Assert.Equal(before, await Footprint());
    }

    [PostgresFact]
    public async Task With_the_gate_on_issues_and_transfers_of_a_tracked_item_are_still_refused_and_a_gate_turned_off_after_approval_refuses_the_posting()
    {
        await PrepareTracked();
        Invalid(await Docs.CreateAsync(Admin.Id, Company.Id, Issue(W1, "2026-03-10", TL_(LotItem, 1, Lt("A1", 1)))), "lines[0].itemId", "tracked_item_not_supported_yet");
        Invalid(await Docs.CreateAsync(Admin.Id, Company.Id, Transfer(W1, W2, "2026-03-10", TL_(LotItem, 1, Lt("A1", 1)))), "lines[0].itemId", "tracked_item_not_supported_yet");
        var doc = await Approved(Receipt(W1, "2026-03-10", TL_(LotItem, 5, Lt("A1", 5))));
        await Gate(false);
        var r = await Post(doc, Amounts(50m));
        Assert.False(r.IsOk);
        Assert.Equal(0L, await Rows(SP.Table));
        Assert.Equal((0L, 0L), (await Rows(TE.Table), await Rows(LOT.Table)));
    }

    // ================================================================================================================ CT1 (receipt part)

    [PostgresFact]
    public async Task A_lot_receipt_registers_the_lot_writes_entries_and_balances_and_the_tracked_quantity_equals_the_cost_position()
    {
        await PrepareTracked();
        var doc = await Approved(Receipt(W1, "2026-03-10", TL_(LotExp, 10, Lt("lot-a", 6, "2027-01-31", "2026-01-01"), Lt("LOT-B", 4, "2027-02-28"))));
        Assert.Equal(["LOT-A", "LOT-B"], doc.Lines[0].Tracking!.Select(t => t.LotCode));                       // codes are stored normalised
        var r = Ok(await Post(doc, Amounts(100m)));
        Assert.Equal(100m, r.TotalValue);
        Assert.Equal(2L, await Rows(LOT.Table));
        Assert.Equal(2L, await Rows(TE.Table));
        Assert.Equal([6m, 4m], (await Balances(LotExp, W1)));
        Assert.Equal(10m, (await Pos(LotExp)).Quantity);
        Assert.Equal(2L, await Sql<long>($"SELECT count(*) FROM {LOT.Table} WHERE {LOT.ExpiresOn} IS NOT NULL AND {LOT.FirstDocumentId} = '{doc.Id}'"));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Audit_.Table} WHERE {Audit_.EventType} = {StockPostingAuditEvents.Posted} AND {Audit_.Detail} LIKE '%lots_created=2 serials_registered=0%'"));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        // the same lot received into ANOTHER warehouse keeps its identity (CQ-2) and has its own balance
        var second = await Approved(Receipt(W2, "2026-03-11", TL_(LotExp, 3, Lt("LOT-A", 3, "2027-01-31", "2026-01-01"))));
        Ok(await Post(second, Amounts(30m)));
        Assert.Equal(2L, await Rows(LOT.Table));
        Assert.Equal([3m], await Balances(LotExp, W2));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    private async Task<List<decimal>> Balances(ItemView item, WarehouseView wh)
    {
        var list = new List<decimal>();
        await using var conn = new Npgsql.NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        await using var cmd = new Npgsql.NpgsqlCommand($"SELECT b.{TB.Quantity} FROM {TB.Table} b JOIN {LOT.Table} l ON l.{LOT.Id} = b.{TB.LotId} WHERE b.{TB.ItemId} = '{item.Id}' AND b.{TB.WarehouseId} = '{wh.Id}' ORDER BY l.{LOT.LotCode}", conn);
        await using var rd = await cmd.ExecuteReaderAsync();
        while (await rd.ReadAsync()) list.Add(rd.GetDecimal(0));
        return list;
    }

    [PostgresFact]
    public async Task An_expiry_only_item_is_carried_as_date_batches_and_a_lot_received_again_with_other_dates_is_refused_at_posting_writing_nothing()
    {
        await PrepareTracked();
        var doc = await Approved(Receipt(W1, "2026-03-10", TL_(ExpOnly, 5, new StockTrackingInput(null, 5, "2027-05-31", null, null))));
        Assert.Equal("2027-05-31", doc.Lines[0].Tracking![0].LotCode);                                           // CQ-8: the lot code is the date
        Ok(await Post(doc, Amounts(10m)));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {LOT.Table} WHERE {LOT.LotCode} = '2027-05-31'"));
        Ok(await Post(await Approved(Receipt(W1, "2026-03-11", TL_(ExpOnly, 2, new StockTrackingInput(null, 2, "2027-05-31", null, null)))), Amounts(4m)));
        Assert.Equal((1L, 7m), (await Rows(LOT.Table), (await Pos(ExpOnly)).Quantity));
        // CQ-17: an existing lot with different dates is refused (the document was valid when approved; the register decides at posting)
        Ok(await Post(await Approved(Receipt(W1, "2026-03-12", TL_(LotExp, 1, Lt("X1", 1, "2027-01-01")))), Amounts(1m)));
        var clash = await Approved(Receipt(W1, "2026-03-13", TL_(LotExp, 1, Lt("X1", 1, "2027-06-01"))));
        var before = await Footprint();
        var refused = await Post(clash, Amounts(1m));
        Fails(refused, ConfigStatus.Conflict, "lot_attribute_mismatch");
        Assert.Equal(before, await Footprint());
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    // ================================================================================================================ CT2

    [PostgresFact]
    public async Task A_tracked_item_and_its_untracked_twin_have_identical_costs_positions_and_journal_amounts()
    {
        await PrepareTracked();
        var a = Ok(await Post(await Approved(Receipt(W1, "2026-03-10", TL_(LotItem, 10, Lt("L1", 6), Lt("L2", 4)))), Amounts(100m)));
        var b = Ok(await Post(await Approved(Receipt(W1, "2026-03-10", L(Twin, Pcs, 10))), Amounts(100m)));
        a = Ok(await Post(await Approved(Receipt(W1, "2026-03-11", TL_(LotItem, 5, Lt("L3", 5)))), Amounts(77m)));
        b = Ok(await Post(await Approved(Receipt(W1, "2026-03-11", L(Twin, Pcs, 5))), Amounts(77m)));
        var pa = await Pos(LotItem); var pb = await Pos(Twin);
        Assert.Equal((pb.Quantity, pb.Value, pb.OpenLayers.Count, pb.Method), (pa.Quantity, pa.Value, pa.OpenLayers.Count, pa.Method));
        Assert.Equal((15m, 177m), (pa.Quantity, pa.Value));
        Assert.Equal(b.TotalValue, a.TotalValue);
        Assert.Equal(b.Lines.Select(l => (l.BaseQuantity, l.Amount)), a.Lines.Select(l => (l.BaseQuantity, l.Amount)));
        // journals: the same accounts and amounts
        var ja = await Journal.GetAsync(Company.Id, a.JournalEntryId!.Value); var jb = await Journal.GetAsync(Company.Id, b.JournalEntryId!.Value);
        Assert.Equal(jb!.Lines.OrderBy(l => l.AccountId).Select(l => (l.AccountId, l.BaseDebit, l.BaseCredit)), ja!.Lines.OrderBy(l => l.AccountId).Select(l => (l.AccountId, l.BaseDebit, l.BaseCredit)));
        Assert.Equal(await Sql<long>($"SELECT count(*) FROM {CompanySchema.CostEntry.Table} WHERE {CompanySchema.CostEntry.ItemId} = '{Twin.Id}'"), await Sql<long>($"SELECT count(*) FROM {CompanySchema.CostEntry.Table} WHERE {CompanySchema.CostEntry.ItemId} = '{LotItem.Id}'"));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    // ================================================================================================================ CT3

    [PostgresFact]
    public async Task Missing_short_excess_and_misplaced_details_are_refused_with_stable_codes_and_nothing_is_written()
    {
        await PrepareTracked();
        var before = await Footprint();
        async Task Refuse(StockLineInput line, string field, string code) => Invalid(await Docs.CreateAsync(Admin.Id, Company.Id, Receipt(W1, "2026-03-10", line)), field, code);
        await Refuse(TL_(LotItem, 10), "lines[0].tracking", "tracking_required");
        await Refuse(TL_(LotItem, 10, Lt("A", 9)), "lines[0].tracking", "tracking_incomplete");
        await Refuse(TL_(LotItem, 10, Lt("A", 6), Lt("B", 5)), "lines[0].tracking", "tracking_incomplete");
        await Refuse(TL_(LotItem, 10, Lt("A", 5), Lt("a", 5)), "lines[0].tracking[1].lotCode", "tracking_duplicate");
        await Refuse(TL_(LotItem, 1, Sr("S1")), "lines[0].tracking[0]", "tracking_kind_mismatch");
        await Refuse(TL_(SerialItem, 1, Lt("A", 1)), "lines[0].tracking[0]", "tracking_kind_mismatch");
        await Refuse(TL_(SerialItem, 2, Sr("S1"), Sr("s1")), "lines[0].tracking[1].serial", "serial_duplicate");
        await Refuse(TL_(SerialItem, 2, Sr("S1")), "lines[0].tracking", "tracking_incomplete");
        await Refuse(TL_(SerialItem, 1, new StockTrackingInput(null, 2, null, null, "S1")), "lines[0].tracking[0].baseQuantity", "serial_quantity_must_be_one");
        await Refuse(TL_(Apple, 1, Lt("A", 1)), "lines[0].tracking", "tracking_not_allowed");
        await Refuse(TL_(LotExp, 1, Lt("A", 1)), "lines[0].tracking[0].expiryDate", "expiry_date_required");
        await Refuse(TL_(LotItem, 1, Lt("A", 1, "2027-01-01")), "lines[0].tracking[0].expiryDate", "tracking_not_allowed");
        await Refuse(TL_(LotExp, 1, Lt("A", 1, "2026-01-01", "2026-02-01")), "lines[0].tracking[0].manufacturingDate", "invalid_date_range");
        Invalid(await Docs.CreateAsync(Admin.Id, Company.Id, Receipt(W1, "2026-03-10", TL_(LotItem, 1, Lt("A", 1)), TL_(LotExp, 2, Lt("A", 1, "2027-01-01"), Lt("B", 1, "2027-01-01")), TL_(LotExp, 1, Lt("B", 1, "2028-01-01")))), "lines[2].tracking[0]", "lot_attribute_mismatch");
        Assert.Equal(before, await Footprint());
    }

    [PostgresFact]
    public async Task A_draft_edit_writes_a_complete_new_set_and_the_document_shows_only_the_current_set()
    {
        await PrepareTracked();
        var d = Ok(await Docs.CreateAsync(Admin.Id, Company.Id, Receipt(W1, "2026-03-10", TL_(LotItem, 5, Lt("A", 5)))));
        var e = Ok(await Docs.UpdateAsync(Admin.Id, Company.Id, d.Id, d.Revision, Receipt(W1, "2026-03-10", TL_(LotItem, 5, Lt("B", 2), Lt("C", 3)))));
        Assert.Equal(["B", "C"], e.Lines[0].Tracking!.Select(t => t.LotCode));
        Assert.Equal(3L, await Rows(TL.Table));                                                                       // the first revision stays as history
        Invalid(await Docs.UpdateAsync(Admin.Id, Company.Id, d.Id, e.Revision, Receipt(W1, "2026-03-10", TL_(LotItem, 5, Lt("B", 2)))), "lines[0].tracking", "tracking_incomplete");
        Assert.Equal(["B", "C"], (await Docs.GetAsync(Company.Id, d.Id))!.Lines[0].Tracking!.Select(t => t.LotCode));
        var s = Ok(await Docs.SubmitAsync(Admin.Id, Company.Id, d.Id, e.Revision));
        Assert.Equal(["B", "C"], s.Lines[0].Tracking!.Select(t => t.LotCode));                                       // a status change does not lose the details
    }

    // ================================================================================================================ CT4 and CT29

    [PostgresFact]
    public async Task A_serial_receipt_registers_each_serial_in_the_warehouse_and_a_serial_is_never_accepted_as_new_again()
    {
        await PrepareTracked();
        var doc = await Approved(Receipt(W1, "2026-03-10", TL_(SerialItem, 3, Sr("sn-1"), Sr("SN-2"), Sr("SN-3"))));
        Ok(await Post(doc, Amounts(90m)));
        Assert.Equal((3L, 3L), (await Rows(SER.Table), await Rows(TE.Table)));
        Assert.Equal(3L, await Sql<long>($"SELECT count(*) FROM {SER.Table} WHERE {SER.State} = 1 AND {SER.WarehouseId} = '{W1.Id}'"));
        Assert.Equal(3m, (await Pos(SerialItem)).Quantity);
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        var again = await Approved(Receipt(W2, "2026-03-11", TL_(SerialItem, 2, Sr("SN-9"), Sr("SN-2"))));
        var before = await Footprint();
        Fails(await Post(again, Amounts(20m)), ConfigStatus.Conflict, "serial_duplicate");
        Assert.Equal(before, await Footprint());                                                                      // SN-9 was not registered either: one transaction
        Assert.Equal(3m, (await Pos(SerialItem)).Quantity);
        // the same number on ANOTHER item is a different serial
        var other = await Approved(Receipt(W1, "2026-03-12", TL_(await SecondSerialItem(), 1, Sr("SN-2"))));
        Ok(await Post(other, Amounts(5m)));
        Assert.Equal(4L, await Rows(SER.Table));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    private async Task<ItemView> SecondSerialItem() => Ok(await Inv.CreateItemAsync(Admin.Id, Company.Id, new ItemInput("TSER2", null, "TSER2", 1, Avg.GroupId, Pcs.Id, null, null, false, true, false, null, [])));

    [PostgresFact]
    public async Task A_fractional_base_quantity_of_a_serial_item_is_refused_also_after_alternate_unit_conversion()
    {
        await PrepareTracked();
        // 1 box = 2.5 pieces: the base unit has no decimals, so the conversion itself is refused (the whole-unit rule of the serial item)
        Invalid(await Docs.CreateAsync(Admin.Id, Company.Id, Receipt(W1, "2026-03-10", new StockLineInput(SerialItem.Id, Box.Id, 1m, null, [Sr("S1")]))), "lines[0].quantity", "base_quantity_precision_exceeded");
        Invalid(await Docs.CreateAsync(Admin.Id, Company.Id, Receipt(W1, "2026-03-10", TL_(SerialItem, 1.5m, Sr("S1")))), "lines[0].quantity", "quantity_precision_exceeded");
        // two boxes = five pieces: whole, so five serials are needed
        Invalid(await Docs.CreateAsync(Admin.Id, Company.Id, Receipt(W1, "2026-03-10", new StockLineInput(SerialItem.Id, Box.Id, 2m, null, [Sr("S1"), Sr("S2")]))), "lines[0].tracking", "tracking_incomplete");
        Ok(await Docs.CreateAsync(Admin.Id, Company.Id, Receipt(W1, "2026-03-10", new StockLineInput(SerialItem.Id, Box.Id, 2m, null, [Sr("S1"), Sr("S2"), Sr("S3"), Sr("S4"), Sr("S5")]))));
    }

    [PostgresFact]
    public async Task A_large_serial_receipt_posts_in_one_transaction_and_a_second_large_receipt_into_a_populated_warehouse_still_reconciles()
    {
        await PrepareTracked();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Ok(await Post(await Approved(Receipt(W1, "2026-03-10", TL_(SerialItem, 300, [.. Enumerable.Range(1, 300).Select(i => Sr($"A-{i:D4}"))]))), Amounts(300m)));
        Ok(await Post(await Approved(Receipt(W1, "2026-03-11", TL_(SerialItem, 300, [.. Enumerable.Range(1, 300).Select(i => Sr($"B-{i:D4}"))]))), Amounts(300m)));
        clock.Stop();
        Assert.Equal((600L, 600L, 600m), (await Rows(SER.Table), await Rows(TE.Table), (await Pos(SerialItem)).Quantity));
        Assert.True(clock.Elapsed < TimeSpan.FromMinutes(2), $"two 300-serial receipts took {clock.Elapsed}");     // F1/L8 measurement of D-470: a loose bound, the figure is recorded in the PR
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    // ================================================================================================================ CT5

    [PostgresFact]
    public async Task Sixteen_parallel_receipts_of_the_same_serial_register_it_exactly_once_and_the_others_are_refused_without_a_deadlock()
    {
        await PrepareTracked();
        var docs = new List<StockDocumentView>();
        for (var i = 0; i < 16; i++) docs.Add(await Approved(Receipt(i % 2 == 0 ? W1 : W2, "2026-03-10", TL_(SerialItem, 1, Sr("SN-RACE")))));
        var results = await Task.WhenAll(docs.Select(d => Post(d, Amounts(10m))));
        Assert.Equal(1, results.Count(r => r.IsOk));
        Assert.All(results.Where(r => !r.IsOk), r => Assert.Equal((ConfigStatus.Conflict, "serial_duplicate"), (r.Status, r.Code)));
        Assert.Equal((1L, 1L, 1L), (await Rows(SER.Table), await Rows(TE.Table), await Rows(SP.Table)));
        Assert.Equal(1m, await Sql<decimal>($"SELECT coalesce(sum({CompanySchema.CostPosition.Quantity}), 0) FROM {CompanySchema.CostPosition.Table} WHERE {CompanySchema.CostPosition.ItemId} = '{SerialItem.Id}'"));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    [PostgresFact]
    public async Task Sixteen_parallel_receipts_of_the_same_new_lot_code_in_two_warehouses_create_one_lot_and_exact_balances()
    {
        await PrepareTracked();
        var docs = new List<StockDocumentView>();
        for (var i = 0; i < 16; i++) docs.Add(await Approved(Receipt(i % 2 == 0 ? W1 : W2, "2026-03-10", TL_(LotItem, 2, Lt("lot-race", 2)))));
        var results = await Task.WhenAll(docs.Select(d => Post(d, Amounts(20m))));
        Assert.All(results, r => Assert.True(r.IsOk, $"{r.Status} {r.Code}"));
        Assert.Equal((1L, 16L, 2L), (await Rows(LOT.Table), await Rows(TE.Table), await Rows(TB.Table)));
        Assert.Equal([16m], await Balances(LotItem, W1));
        Assert.Equal([16m], await Balances(LotItem, W2));
        Assert.Equal((16m, 16m), ((await Pos(LotItem, W1)).Quantity, (await Pos(LotItem, W2)).Quantity));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    // ================================================================================================================ CT22

    [PostgresFact]
    public async Task A_retried_or_concurrent_post_of_a_tracked_document_creates_one_stock_effect_and_one_set_of_entries()
    {
        await PrepareTracked();
        var doc = await Approved(Receipt(W1, "2026-03-10", TL_(SerialItem, 2, Sr("R1"), Sr("R2"))));
        var race = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Post(doc, Amounts(20m))));
        Assert.All(race, r => Assert.True(r.IsOk, $"{r.Status} {r.Code}"));
        Assert.Equal(1, race.Count(r => !r.Value!.Replayed));
        var again = Ok(await Post(doc, Amounts(20m)));
        Assert.True(again.Replayed);
        Assert.Equal((2L, 2L, 1L), (await Rows(SER.Table), await Rows(TE.Table), await Rows(SP.Table)));
        Assert.Equal(2m, (await Pos(SerialItem)).Quantity);
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    // ================================================================================================================ CT28 (receipt part)

    [PostgresFact]
    public async Task A_tracked_item_that_already_holds_untracked_legacy_stock_cannot_be_received_into_and_nothing_is_written()
    {
        await PrepareTracked();
        Ok(await Post(await Approved(Receipt(W1, "2026-03-10", L(Twin, Pcs, 4))), Amounts(40m)));                       // legacy stock of an item that is later (wrongly) flagged
        await Sql($"ALTER TABLE {IT.Table} DISABLE TRIGGER {CompanySchema.ItemTracking.TrRow}");                        // TEST-ONLY (owner statement on the disposable cluster): reproduces the legacy state the S1b guard now prevents
        await Sql($"UPDATE {IT.Table} SET {IT.IsLot} = true, {IT.Revision} = {IT.Revision} + 1 WHERE {IT.Id} = '{Twin.Id}'");
        var doc = await Approved(Receipt(W1, "2026-03-11", TL_(Twin, 2, Lt("N1", 2))));
        var before = await Footprint();
        Fails(await Post(doc, Amounts(20m)), ConfigStatus.Conflict, "tracking_position_mismatch");
        Assert.Equal(before, await Footprint());
        Assert.Equal(4m, (await Pos(Twin)).Quantity);
    }

    // ================================================================================================================ review of PR 604

    [PostgresFact]
    public async Task M1_a_stale_tracking_set_never_resurfaces_after_later_saves_and_a_flag_switch()
    {
        await PrepareTracked();
        var x = Ok(await Inv.CreateItemAsync(Admin.Id, Company.Id, new ItemInput("TX", null, "TX", 1, Avg.GroupId, Pcs.Id, null, null, true, false, false, null, [])));
        var d = Ok(await Docs.CreateAsync(Admin.Id, Company.Id, Receipt(W1, "2026-03-10", TL_(x, 5, Lt("OLD", 5)))));
        var e = Ok(await Docs.UpdateAsync(Admin.Id, Company.Id, d.Id, d.Revision, Receipt(W1, "2026-03-10", L(Apple, Pcs, 1))));      // the save without tracking rows
        await Sql($"UPDATE {IT.Table} SET {IT.IsLot} = false, {IT.Revision} = {IT.Revision} + 1 WHERE {IT.Id} = '{x.Id}'");           // X is no longer tracked
        var f = Ok(await Docs.UpdateAsync(Admin.Id, Company.Id, d.Id, e.Revision, Receipt(W1, "2026-03-10", L(x, Pcs, 5))));
        Assert.Null(f.Lines[0].Tracking);
        Assert.Null((await Docs.GetAsync(Company.Id, d.Id))!.Lines[0].Tracking);
        Ok(await Docs.SubmitAsync(Admin.Id, Company.Id, d.Id, f.Revision));                                                           // the stale row neither blocks nor is read
    }

    [PostgresFact]
    public async Task M2_lot_and_serial_row_quantities_respect_the_decimals_of_the_base_unit()
    {
        await PrepareTracked();
        Invalid(await Docs.CreateAsync(Admin.Id, Company.Id, Receipt(W1, "2026-03-10", TL_(LotItem, 1, Lt("A", 0.3333333333m), Lt("B", 0.6666666667m)))), "lines[0].tracking[0].baseQuantity", "base_quantity_precision_exceeded");
        Assert.Equal(0L, await Rows(TL.Table));
    }

    [PostgresFact]
    public async Task L1_the_in_work_entries_used_by_internal_callers_keep_refusing_a_tracked_item_even_with_the_gate_on()
    {
        await PrepareTracked();
        var tx = new CompanyAuditedTransactions(Resolver, Audit, Clock);
        var ex = await Assert.ThrowsAsync<StockDocumentService.Abort>(() => tx.ExecuteAsync(Company.Id, w => Docs.CreateInWorkAsync(w, Admin.Id, Receipt(W1, "2026-03-10", TL_(LotItem, 1, Lt("A", 1))), default), default));
        Assert.Contains(ex.To<StockDocumentView>().Fields!, f => f.Code == "tracked_item_not_supported_yet");
        var doc = await Approved(Receipt(W1, "2026-03-10", TL_(LotItem, 1, Lt("A", 1))));                                              // approved through the public entries
        var ex2 = await Assert.ThrowsAsync<StockDocumentService.Abort>(() => tx.ExecuteAsync(Company.Id, w => Posting.PostInWorkAsync(w, Admin.Id, doc.Id, doc.Revision, Amounts(1m), default), default));
        Assert.Contains(ex2.To<StockPostingView>().Fields!, f => f.Code == "tracked_item_not_supported_yet");
        Assert.Equal(0L, await Rows(SP.Table));
    }

    [PostgresFact]
    public async Task L2_an_untracked_item_that_sends_tracking_is_refused()
    {
        await PrepareTracked();
        Invalid(await Docs.CreateAsync(Admin.Id, Company.Id, Receipt(W1, "2026-03-10", TL_(Twin, 1, Lt("A", 1)))), "lines[0].tracking", "tracking_not_allowed");
    }

    [Fact]
    public async Task L3_a_posting_aborted_by_a_deadlock_or_serialization_failure_is_repeated_at_most_three_times_and_other_failures_are_not()
    {
        static Npgsql.PostgresException Pg(string state) => new("x", "ERROR", "ERROR", state);
        var n = 0;
        Assert.Equal(7, await StockPostingService.WithRetryAsync(() => ++n < 3 ? Task.FromException<int>(Pg(n == 1 ? "40001" : "40P01")) : Task.FromResult(7), default));
        Assert.Equal(3, n);
        n = 0;
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => StockPostingService.WithRetryAsync<int>(() => { n++; return Task.FromException<int>(Pg("40001")); }, default));
        Assert.Equal(3, n);
        n = 0;
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => StockPostingService.WithRetryAsync<int>(() => { n++; return Task.FromException<int>(Pg("23505")); }, default));
        Assert.Equal(1, n);
    }

    // ================================================================================================================ CT24

    [Fact]
    public void No_tracking_type_or_ledger_table_of_this_phase_carries_a_reserved_quantity()
    {
        var names = typeof(StockTrackingInput).GetProperties().Concat(typeof(StockTrackingView).GetProperties()).Select(p => p.Name)
            .Concat(typeof(StockLineView).GetProperties().Select(p => p.Name)).Concat(typeof(StockLineInput).GetProperties().Select(p => p.Name));
        Assert.DoesNotContain(names, n => n.Contains("reserv", StringComparison.OrdinalIgnoreCase));
        var nested = typeof(CompanySchema).GetNestedTypes().Where(t => t.Name is "TrackingGate" or "ItemTrackingLine" or "ItemTrackingEntry" or "ItemTrackingBalance" or "ItemLot" or "ItemSerial")
            .SelectMany(t => t.GetFields().Select(f => f.Name));
        Assert.DoesNotContain(nested, n => n.Contains("reserv", StringComparison.OrdinalIgnoreCase));
    }
}
