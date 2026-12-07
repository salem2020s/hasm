using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Costing;
using Hasm.Infrastructure.Inventory;
using TL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingLine;
using TE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingEntry;
using TB = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingBalance;
using LOT = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemLot;
using SER = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemSerial;
using SP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockPosting;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.8C slice S2d (design 5.2 and 7.1 to 7.3, plan S2d; CT1 examples 7.1 to 7.3 with journals and FIFO/average numbers, CT3, CT4, CT6, T1, T3, T5): issues and transfers of tracked items behind the per-company gate, against real PostgreSQL (disposable cluster only; the gate is
/// turned ON by the TEST-ONLY helper). The document NAMES existing lots and serials (CQ-7, the server never picks); a transfer is one outflow and one inflow of the SAME lot or serial identity and the cost moves as before (D-018); a serial is in exactly one warehouse.
/// </summary>
public class TrackedIssueTransferTests : StockPostingTestBase
{
    private ItemView FifoLot = null!, AvgLot = null!, Serial = null!, ExpOnly = null!, LotExp = null!, FifoTwin = null!;

    private Task Gate(bool on) => TrackingGateTestSupport.SetAsync(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName), on);

    private async Task Prepare(bool gateOn = true)
    {
        await PreparePosting();
        if (gateOn) await Gate(true);
        async Task<ItemView> Make(string code, Guid group, bool lot, bool serial, bool exp) =>
            Ok(await Inv.CreateItemAsync(Admin.Id, Company.Id, new ItemInput(code, null, code, 1, group, Pcs.Id, null, null, lot, serial, exp, null, [])));
        FifoLot = await Make("ILOTF", Fifo.GroupId, true, false, false);
        AvgLot = await Make("ILOTA", Avg.GroupId, true, false, false);
        Serial = await Make("ISER", Fifo.GroupId, false, true, false);
        ExpOnly = await Make("IEXP", Avg.GroupId, false, false, true);
        LotExp = await Make("ILOTEXP", Fifo.GroupId, true, false, true);
        FifoTwin = await Make("ITWIN", Fifo.GroupId, false, false, false);
    }

    private static StockTrackingInput Lt(string code, decimal q, string? exp = null, string? mf = null) => new(code, q, exp, mf, null);
    private static StockTrackingInput Sr(string serial) => new(null, null, null, null, serial);
    private StockLineInput TL_(ItemView item, decimal q, params StockTrackingInput[] rows) => new(item.Id, Pcs.Id, q, null, rows.Length == 0 ? null : rows);
    private async Task<(long Lines, long Lots, long Serials, long Entries, long Balances, long Postings, long Journals)> Footprint() =>
        (await Rows(TL.Table), await Rows(LOT.Table), await Rows(SER.Table), await Rows(TE.Table), await Rows(TB.Table), await Rows(SP.Table), await Sql<long>($"SELECT count(*) FROM {JE.Table}"));

    private async Task<decimal> Balance(ItemView item, WarehouseView wh, string lot) =>
        await Sql<decimal?>($"SELECT b.{TB.Quantity} FROM {TB.Table} b JOIN {LOT.Table} l ON l.{LOT.Id} = b.{TB.LotId} WHERE b.{TB.ItemId} = '{item.Id}' AND b.{TB.WarehouseId} = '{wh.Id}' AND l.{LOT.LotCode} = '{lot}'") ?? 0m;
    private async Task<(int State, Guid? Wh)> SerialAt(ItemView item, string serial)
    {
        await using var conn = new Npgsql.NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        await using var cmd = new Npgsql.NpgsqlCommand($"SELECT {SER.State}, {SER.WarehouseId} FROM {SER.Table} WHERE {SER.ItemId} = '{item.Id}' AND {SER.SerialNo} = '{serial}'", conn);
        await using var r = await cmd.ExecuteReaderAsync();
        Assert.True(await r.ReadAsync());
        return ((int)r.GetInt16(0), r.IsDBNull(1) ? null : r.GetGuid(1));
    }

    /// <summary>The stock of example 7.1: lot A (10 units for 100.00, expires 2026-09-30) and lot B (10 units for 120.00, expires 2027-03-31) in warehouse W1.</summary>
    private async Task Example71(ItemView item)
    {
        var dated = item.Id == LotExp.Id;                                                                         // the expiry dates are carried only by an item with the expiry flag
        Ok(await Post(await Approved(Receipt(W1, "2026-03-01", TL_(item, 10, Lt("A", 10, dated ? "2026-09-30" : null)))), Amounts(100m)));
        Ok(await Post(await Approved(Receipt(W1, "2026-04-01", TL_(item, 10, Lt("B", 10, dated ? "2027-03-31" : null)))), Amounts(120m)));
    }

    // ================================================================================================================ gate

    [PostgresFact]
    public async Task With_the_gate_off_issues_and_transfers_of_a_tracked_item_are_refused_exactly_as_before_and_a_gate_turned_off_after_approval_refuses_the_posting()
    {
        await Prepare();
        Ok(await Post(await Approved(Receipt(W1, "2026-03-10", TL_(FifoLot, 5, Lt("A1", 5)))), Amounts(50m)));
        var issue = await Approved(Issue(W1, "2026-03-11", TL_(FifoLot, 1, Lt("A1", 1))));
        var transfer = await Approved(Transfer(W1, W2, "2026-03-11", TL_(FifoLot, 1, Lt("A1", 1))));
        await Gate(false);
        var before = await Footprint();
        Invalid(await Docs.CreateAsync(Admin.Id, Company.Id, Issue(W1, "2026-03-10", TL_(FifoLot, 1, Lt("A1", 1)))), "lines[0].itemId", "tracked_item_not_supported_yet");
        Invalid(await Docs.CreateAsync(Admin.Id, Company.Id, Transfer(W1, W2, "2026-03-10", TL_(FifoLot, 1, Lt("A1", 1)))), "lines[0].itemId", "tracked_item_not_supported_yet");
        var ri = await Post(issue); var rt = await Post(transfer);
        Assert.NotNull(ri.Fields); Assert.NotNull(rt.Fields);
        Assert.Contains(ri.Fields!, f => f.Field == "lines[0].itemId" && f.Code == "tracked_item_not_supported_yet");
        Assert.Contains(rt.Fields!, f => f.Field == "lines[0].itemId" && f.Code == "tracked_item_not_supported_yet");
        Assert.Equal(before, await Footprint());
        Assert.Equal(5m, (await Pos(FifoLot)).Quantity);
    }

    // ================================================================================================================ CT1: examples 7.1, 7.2, 7.3

    [PostgresFact]
    public async Task Example_7_1_FIFO_an_issue_from_lot_B_consumes_the_cost_of_the_oldest_layer_and_the_lots_and_the_position_reconcile()
    {
        await Prepare();
        await Example71(FifoLot);
        var issue = await Approved(Issue(W1, "2026-05-01", TL_(FifoLot, 4, Lt("b", 4))));                      // normalised to B
        Assert.Equal("B", issue.Lines[0].Tracking![0].LotCode);
        var r = Ok(await Post(issue));
        Assert.Equal(40m, r.TotalValue);                                                                         // FIFO: the oldest layer L1, 100.00 x 4 / 10, whichever lot is picked
        Assert.Equal((10m, 6m), (await Balance(FifoLot, W1, "A"), await Balance(FifoLot, W1, "B")));
        var pos = await Pos(FifoLot);
        Assert.Equal((16m, 180m), (pos.Quantity, pos.Value));
        Assert.Equal([(6m, 60m), (10m, 120m)], pos.OpenLayers.OrderBy(l => l.Seq).Select(l => (l.RemainingQuantity, l.RemainingAmount)));
        var j = (await Journal.GetAsync(Company.Id, r.JournalEntryId!.Value))!;
        Assert.Equal([(CogsAcc.Id, 40m, 0m), (StockAcc.Id, 0m, 40m)], j.Lines.OrderByDescending(l => l.Debit).Select(l => (l.AccountId, l.BaseDebit, l.BaseCredit)));
        Assert.True(j.Balanced);
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Audit_.Table} WHERE {Audit_.EventType} = {StockPostingAuditEvents.Posted} AND {Audit_.Detail} LIKE '%tracking_entries=1 lots_created=0 serials_registered=0%'"));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    [PostgresFact]
    public async Task Example_7_2_average_the_issue_of_four_costs_44_whichever_lot_is_picked()
    {
        await Prepare();
        await Example71(AvgLot);
        var r = Ok(await Post(await Approved(Issue(W1, "2026-05-01", TL_(AvgLot, 4, Lt("B", 4))))));
        Assert.Equal(44m, r.TotalValue);                                                                         // 220.00 x 4 / 20
        Assert.Equal((10m, 6m), (await Balance(AvgLot, W1, "A"), await Balance(AvgLot, W1, "B")));
        var pos = await Pos(AvgLot);
        Assert.Equal((16m, 176m), (pos.Quantity, pos.Value));
        var j = (await Journal.GetAsync(Company.Id, r.JournalEntryId!.Value))!;
        Assert.Equal([(CogsAcc.Id, 44m, 0m), (StockAcc.Id, 0m, 44m)], j.Lines.OrderByDescending(l => l.Debit).Select(l => (l.AccountId, l.BaseDebit, l.BaseCredit)));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    [PostgresFact]
    public async Task Example_7_3_a_transfer_moves_the_same_lot_identity_and_the_cost_and_creates_no_journal()
    {
        await Prepare();
        await Example71(FifoLot);
        Ok(await Post(await Approved(Issue(W1, "2026-05-01", TL_(FifoLot, 4, Lt("B", 4))))));                  // layers after: L1 6 for 60.00, L2 10 for 120.00
        var journals = await Sql<long>($"SELECT count(*) FROM {JE.Table}");
        var lotRows = await Rows(LOT.Table);
        var r = Ok(await Post(await Approved(Transfer(W1, W2, "2026-05-02", TL_(FifoLot, 5, Lt("A", 5))))));
        Assert.Equal((50m, (Guid?)null, (int)StockAccountingState.NotRequired), (r.TotalValue, r.JournalEntryId, r.AccountingState));   // 60.00 x 5 / 6
        Assert.Equal(journals, await Sql<long>($"SELECT count(*) FROM {JE.Table}"));
        Assert.Equal(lotRows, await Rows(LOT.Table));                                                            // no new lot: the identity moves
        Assert.Equal((5m, 6m, 5m), (await Balance(FifoLot, W1, "A"), await Balance(FifoLot, W1, "B"), await Balance(FifoLot, W2, "A")));
        var p1 = await Pos(FifoLot, W1); var p2 = await Pos(FifoLot, W2);
        Assert.Equal((11m, 130m), (p1.Quantity, p1.Value));
        Assert.Equal((5m, 50m), (p2.Quantity, p2.Value));
        Assert.Equal(2L, await Sql<long>($"SELECT count(*) FROM {TE.Table} WHERE {TE.PostingId} = '{r.Id}' AND {TE.LotId} IN (SELECT {LOT.Id} FROM {LOT.Table} WHERE {LOT.LotCode} = 'A')"));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {TE.Table} WHERE {TE.PostingId} = '{r.Id}' AND {TE.Direction} = 2 AND {TE.WarehouseId} = '{W1.Id}'"));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {TE.Table} WHERE {TE.PostingId} = '{r.Id}' AND {TE.Direction} = 1 AND {TE.WarehouseId} = '{W2.Id}'"));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    // ================================================================================================================ T5: tracking never changes cost

    [PostgresFact]
    public async Task A_tracked_item_and_its_untracked_twin_have_identical_issue_and_transfer_costs_positions_and_journal_amounts()
    {
        await Prepare();
        foreach (var (date, code, amount) in new[] { ("2026-03-01", "LA", 100m), ("2026-04-01", "LB", 120m) })
        {
            Ok(await Post(await Approved(Receipt(W1, date, TL_(FifoLot, 10, Lt(code, 10)))), Amounts(amount)));
            Ok(await Post(await Approved(Receipt(W1, date, L(FifoTwin, Pcs, 10))), Amounts(amount)));
        }
        var a = Ok(await Post(await Approved(Issue(W1, "2026-05-01", TL_(FifoLot, 13, Lt("LA", 3), Lt("LB", 10))))));
        var b = Ok(await Post(await Approved(Issue(W1, "2026-05-01", L(FifoTwin, Pcs, 13)))));
        Assert.Equal(b.TotalValue, a.TotalValue);
        var ja = (await Journal.GetAsync(Company.Id, a.JournalEntryId!.Value))!; var jb = (await Journal.GetAsync(Company.Id, b.JournalEntryId!.Value))!;
        Assert.Equal(jb.Lines.OrderBy(l => l.AccountId).Select(l => (l.AccountId, l.BaseDebit, l.BaseCredit)), ja.Lines.OrderBy(l => l.AccountId).Select(l => (l.AccountId, l.BaseDebit, l.BaseCredit)));
        var ta = Ok(await Post(await Approved(Transfer(W1, W2, "2026-05-02", TL_(FifoLot, 2, Lt("LA", 2))))));
        var tb = Ok(await Post(await Approved(Transfer(W1, W2, "2026-05-02", L(FifoTwin, Pcs, 2)))));
        Assert.Equal(tb.TotalValue, ta.TotalValue);
        foreach (var wh in new[] { W1, W2 })
        {
            var pa = await Pos(FifoLot, wh); var pb = await Pos(FifoTwin, wh);
            Assert.Equal((pb.Quantity, pb.Value), (pa.Quantity, pa.Value));
            Assert.Equal(pb.OpenLayers.Select(l => (l.RemainingQuantity, l.RemainingAmount)), pa.OpenLayers.Select(l => (l.RemainingQuantity, l.RemainingAmount)));
        }
        var cost = (string item) => Sql<long>($"SELECT count(*) FROM {CompanySchema.CostEntry.Table} WHERE {CompanySchema.CostEntry.ItemId} = '{item}'");
        Assert.Equal(await cost(FifoTwin.Id.ToString()), await cost(FifoLot.Id.ToString()));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    // ================================================================================================================ serials (CT4)

    [PostgresFact]
    public async Task A_serial_issue_takes_the_named_serial_out_a_transfer_moves_it_to_the_other_warehouse_and_a_serial_is_in_exactly_one_place()
    {
        await Prepare();
        Ok(await Post(await Approved(Receipt(W1, "2026-03-10", TL_(Serial, 4, Sr("sn-1"), Sr("SN-2"), Sr("SN-3"), Sr("SN-4")))), Amounts(400m)));
        var issue = Ok(await Post(await Approved(Issue(W1, "2026-03-11", TL_(Serial, 1, Sr("sn-1"))))));
        Assert.Equal(100m, issue.TotalValue);
        Assert.Equal((2, (Guid?)null), await SerialAt(Serial, "SN-1"));
        var tr = Ok(await Post(await Approved(Transfer(W1, W2, "2026-03-12", TL_(Serial, 2, Sr("SN-2"), Sr("SN-3"))))));
        Assert.Equal(200m, tr.TotalValue);
        Assert.Equal((1, (Guid?)W2.Id), await SerialAt(Serial, "SN-2"));
        Assert.Equal((1, (Guid?)W1.Id), await SerialAt(Serial, "SN-4"));
        Assert.Equal((1m, 2m), ((await Pos(Serial, W1)).Quantity, (await Pos(Serial, W2)).Quantity));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {SER.Table} WHERE {SER.State} = 2"));
        Assert.Equal(4L, await Rows(SER.Table));                                                                  // no serial row is created by an outflow
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        // the serial left W1: neither an issue nor a transfer from W1 can name it, and an issued serial is nowhere
        var before = await Footprint();
        Fails(await Post(await Approved(Issue(W1, "2026-03-13", TL_(Serial, 1, Sr("SN-2"))))), ConfigStatus.Conflict, "serial_not_in_warehouse");
        Fails(await Post(await Approved(Issue(W2, "2026-03-13", TL_(Serial, 1, Sr("SN-1"))))), ConfigStatus.Conflict, "serial_not_in_warehouse");
        Fails(await Post(await Approved(Transfer(W1, W2, "2026-03-13", TL_(Serial, 1, Sr("SN-3"))))), ConfigStatus.Conflict, "serial_not_in_warehouse");
        Fails(await Post(await Approved(Issue(W1, "2026-03-13", TL_(Serial, 1, Sr("NOPE"))))), ConfigStatus.Conflict, "serial_not_found");
        Assert.Equal(before.Entries, (await Footprint()).Entries);
        Assert.Equal((1m, 2m), ((await Pos(Serial, W1)).Quantity, (await Pos(Serial, W2)).Quantity));
        // the moved serial can leave from its new warehouse, and a serial is never accepted as new again (CQ-1)
        Ok(await Post(await Approved(Issue(W2, "2026-03-14", TL_(Serial, 1, Sr("SN-2"))))));
        Assert.Equal((2, (Guid?)null), await SerialAt(Serial, "SN-2"));
        Fails(await Post(await Approved(Receipt(W1, "2026-03-15", TL_(Serial, 1, Sr("SN-1")))), Amounts(10m)), ConfigStatus.Conflict, "serial_duplicate");
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    // ================================================================================================================ refusals (CT3, T3) write nothing

    [PostgresFact]
    public async Task Missing_incomplete_misplaced_and_unavailable_details_are_refused_with_stable_codes_and_nothing_is_written()
    {
        await Prepare();
        await Example71(LotExp);
        Ok(await Post(await Approved(Receipt(W1, "2026-03-10", TL_(Serial, 2, Sr("S1"), Sr("S2")))), Amounts(20m)));
        var before = await Footprint();
        async Task Refuse(StockLineInput line, string field, string code) => Invalid(await Docs.CreateAsync(Admin.Id, Company.Id, Issue(W1, "2026-05-01", line)), field, code);
        await Refuse(TL_(LotExp, 4), "lines[0].tracking", "tracking_required");                                  // the server never picks
        await Refuse(TL_(LotExp, 4, Lt("A", 3)), "lines[0].tracking", "tracking_incomplete");
        await Refuse(TL_(LotExp, 4, Lt("A", 5)), "lines[0].tracking", "tracking_incomplete");
        await Refuse(TL_(LotExp, 4, Lt("A", 2), Lt("a", 2)), "lines[0].tracking[1].lotCode", "tracking_duplicate");
        await Refuse(TL_(LotExp, 1, Sr("S1")), "lines[0].tracking[0]", "tracking_kind_mismatch");
        await Refuse(TL_(LotExp, 1, Lt("A", 1, "2026-09-30")), "lines[0].tracking[0].expiryDate", "tracking_not_allowed");   // the dates belong to the register
        await Refuse(TL_(LotExp, 1, Lt("A", 1, null, "2026-01-01")), "lines[0].tracking[0].manufacturingDate", "tracking_not_allowed");
        await Refuse(TL_(Serial, 2, Sr("S1")), "lines[0].tracking", "tracking_incomplete");
        await Refuse(TL_(Serial, 2, Sr("S1"), Sr("s1")), "lines[0].tracking[1].serial", "serial_duplicate");
        await Refuse(TL_(FifoTwin, 1, Lt("A", 1)), "lines[0].tracking", "tracking_not_allowed");
        Invalid(await Docs.CreateAsync(Admin.Id, Company.Id, Issue(W1, "2026-05-01", TL_(Serial, 1, Sr("S1")), TL_(Serial, 1, Sr("S1")))), "lines[1].tracking[0].serial", "serial_duplicate");
        Assert.Equal(before, await Footprint());
        // posting-time refusals: an unknown lot, a lot short of the quantity (the position is NOT short), a lot that is in another warehouse only
        Fails(await Post(await Approved(Issue(W1, "2026-05-01", TL_(LotExp, 1, Lt("NOPE", 1))))), ConfigStatus.Conflict, "lot_not_found");
        Fails(await Post(await Approved(Issue(W1, "2026-05-01", TL_(LotExp, 12, Lt("A", 12))))), ConfigStatus.Conflict, "lot_quantity_insufficient");
        Assert.Equal(before.Entries, (await Footprint()).Entries);
    }

    [PostgresFact]
    public async Task Rows_naming_one_lot_in_several_lines_are_summed_against_its_balance_and_a_lot_in_another_warehouse_yields_the_engines_insufficient_stock()
    {
        await Prepare();
        await Example71(LotExp);
        var before = await Footprint();
        // two lines of the same item name lot A for 6 and 6: 12 against a balance of 10
        Fails(await Post(await Approved(Issue(W1, "2026-05-01", TL_(LotExp, 6, Lt("A", 6)), TL_(LotExp, 6, Lt("A", 6))))), ConfigStatus.Conflict, "lot_quantity_insufficient");
        Fails(await Post(await Approved(Issue(W2, "2026-05-01", TL_(LotExp, 1, Lt("A", 1))))), ConfigStatus.Conflict, "insufficient_stock");   // nothing of the item in W2: the ENGINE's insufficient_stock comes first, not a lot refusal
        Assert.Equal(before.Entries, (await Footprint()).Entries);
        Assert.Equal((10m, 10m), (await Balance(LotExp, W1, "A"), await Balance(LotExp, W1, "B")));
        // 6 + 4 of lot A over two lines is exactly the balance: it leaves a zero balance row, never a negative one
        Ok(await Post(await Approved(Issue(W1, "2026-05-02", TL_(LotExp, 6, Lt("A", 6)), TL_(LotExp, 4, Lt("A", 4))))));
        Assert.Equal((0m, 10m), (await Balance(LotExp, W1, "A"), await Balance(LotExp, W1, "B")));
        Assert.Equal(10m, (await Pos(LotExp)).Quantity);
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    [PostgresFact]
    public async Task A_transfer_with_two_lines_of_one_item_and_an_issue_that_mixes_a_tracked_and_an_untracked_line_hang_their_entries_on_the_right_posting_lines()
    {
        await Prepare();
        Ok(await Post(await Approved(Receipt(W1, "2026-03-10", TL_(FifoLot, 10, Lt("A", 6), Lt("B", 4)), L(FifoTwin, Pcs, 5))), Amounts(100m, 50m)));
        // transfer: two document lines of the same item (summed into one posting line by the engine call)
        var t = Ok(await Post(await Approved(Transfer(W1, W2, "2026-03-11", TL_(FifoLot, 2, Lt("A", 2)), TL_(FifoLot, 3, Lt("B", 3)), L(FifoTwin, Pcs, 1)))));
        Assert.Equal(2, t.Lines.Count);                                                                           // one posting line per item
        Assert.Equal((4m, 1m, 2m, 3m), (await Balance(FifoLot, W1, "A"), await Balance(FifoLot, W1, "B"), await Balance(FifoLot, W2, "A"), await Balance(FifoLot, W2, "B")));
        Assert.Equal(4L, await Sql<long>($"SELECT count(*) FROM {TE.Table} WHERE {TE.PostingId} = '{t.Id}'"));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {TE.Table} WHERE {TE.PostingId} = '{t.Id}' AND {TE.ItemId} = '{FifoTwin.Id}'"));
        // issue: an untracked line first, the tracked line second
        var i = Ok(await Post(await Approved(Issue(W1, "2026-03-12", L(FifoTwin, Pcs, 1), TL_(FifoLot, 2, Lt("A", 2))))));
        Assert.Equal((1L, 1L), (await Sql<long>($"SELECT count(*) FROM {TE.Table} WHERE {TE.PostingId} = '{i.Id}'"), await Sql<long>($"SELECT count(*) FROM {TE.Table} WHERE {TE.PostingId} = '{i.Id}' AND {TE.PostingLineNo} = 2")));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    [PostgresFact]
    public async Task An_expiry_only_item_is_issued_by_naming_its_date_batch_and_a_wrong_code_for_the_date_is_refused()
    {
        await Prepare();
        Ok(await Post(await Approved(Receipt(W1, "2026-03-10", TL_(ExpOnly, 8, new StockTrackingInput(null, 5, "2027-05-31", null, null), new StockTrackingInput(null, 3, "2027-08-31", null, null)))), Amounts(80m)));
        Invalid(await Docs.CreateAsync(Admin.Id, Company.Id, Issue(W1, "2026-03-11", TL_(ExpOnly, 1, Lt("A", 1)))), "lines[0].tracking[0].expiryDate", "expiry_date_required");
        Invalid(await Docs.CreateAsync(Admin.Id, Company.Id, Issue(W1, "2026-03-11", TL_(ExpOnly, 1, Lt("2027-08-31", 1, "2027-05-31")))), "lines[0].tracking[0].lotCode", "lot_attribute_mismatch");
        Ok(await Post(await Approved(Issue(W1, "2026-03-11", TL_(ExpOnly, 4, new StockTrackingInput(null, 4, "2027-05-31", null, null))))));
        Assert.Equal((1m, 3m), (await Balance(ExpOnly, W1, "2027-05-31"), await Balance(ExpOnly, W1, "2027-08-31")));
        Fails(await Post(await Approved(Issue(W1, "2026-03-12", TL_(ExpOnly, 2, new StockTrackingInput(null, 2, "2027-05-31", null, null))))), ConfigStatus.Conflict, "lot_quantity_insufficient");
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    [PostgresFact]
    public async Task A_transfer_into_a_warehouse_that_holds_untracked_legacy_stock_of_the_item_is_refused_and_nothing_is_written()
    {
        await Prepare();
        Ok(await Post(await Approved(Receipt(W1, "2026-03-10", L(FifoTwin, Pcs, 4))), Amounts(40m)));              // legacy stock of an item that is later (wrongly) flagged
        await Sql($"ALTER TABLE {CompanySchema.Item.Table} DISABLE TRIGGER {CompanySchema.ItemTracking.TrRow}");   // TEST-ONLY (owner statement on the disposable cluster): reproduces the legacy state the S1b guard now prevents
        await Sql($"UPDATE {CompanySchema.Item.Table} SET {CompanySchema.Item.IsLot} = true, {CompanySchema.Item.Revision} = {CompanySchema.Item.Revision} + 1 WHERE {CompanySchema.Item.Id} = '{FifoTwin.Id}'");
        Ok(await Post(await Approved(Receipt(W2, "2026-03-11", TL_(FifoTwin, 1, Lt("N1", 1)))), Amounts(10m)));
        var before = await Footprint();
        Fails(await Post(await Approved(Transfer(W2, W1, "2026-03-12", TL_(FifoTwin, 1, Lt("N1", 1))))), ConfigStatus.Conflict, "tracking_position_mismatch");
        Assert.Equal(before.Entries, (await Footprint()).Entries);
        Assert.Equal((4m, 1m), ((await Pos(FifoTwin, W1)).Quantity, (await Pos(FifoTwin, W2)).Quantity));
        Assert.Equal(1m, await Balance(FifoTwin, W2, "N1"));
    }

    // ================================================================================================================ CT6: parallel issues against the last quantity

    [PostgresFact]
    public async Task Eight_parallel_issues_of_the_last_unit_of_a_lot_succeed_exactly_once_and_the_balance_never_goes_negative()
    {
        await Prepare();
        Ok(await Post(await Approved(Receipt(W1, "2026-03-10", TL_(FifoLot, 11, Lt("LAST", 1), Lt("BULK", 10)))), Amounts(110m)));
        var docs = new List<StockDocumentView>();
        for (var n = 0; n < 8; n++) docs.Add(await Approved(Issue(W1, "2026-03-11", TL_(FifoLot, 1, Lt("LAST", 1)))));
        var results = await Task.WhenAll(docs.Select(d => Post(d)));
        Assert.Equal(1, results.Count(r => r.IsOk));
        Assert.All(results.Where(r => !r.IsOk), r => Assert.Equal((ConfigStatus.Conflict, "lot_quantity_insufficient"), (r.Status, r.Code)));
        Assert.Equal((0m, 10m), (await Balance(FifoLot, W1, "LAST"), await Balance(FifoLot, W1, "BULK")));
        Assert.Equal(10m, (await Pos(FifoLot)).Quantity);
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {SP.Table} WHERE {SP.DocType} = 2"));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    [PostgresFact]
    public async Task Parallel_issues_and_transfers_of_the_same_serial_move_it_exactly_once()
    {
        await Prepare();
        Ok(await Post(await Approved(Receipt(W1, "2026-03-10", TL_(Serial, 2, Sr("RACE"), Sr("OTHER")))), Amounts(20m)));
        var docs = new List<StockDocumentView>();
        for (var n = 0; n < 8; n++) docs.Add(await Approved(n % 2 == 0 ? Issue(W1, "2026-03-11", TL_(Serial, 1, Sr("RACE"))) : Transfer(W1, W2, "2026-03-11", TL_(Serial, 1, Sr("RACE")))));
        var results = await Task.WhenAll(docs.Select(d => Post(d)));
        Assert.Equal(1, results.Count(r => r.IsOk));
        Assert.All(results.Where(r => !r.IsOk), r => Assert.Equal((ConfigStatus.Conflict, "serial_not_in_warehouse"), (r.Status, r.Code)));
        var (state, wh) = await SerialAt(Serial, "RACE");
        Assert.True(state == 2 ? wh is null : wh == W2.Id);
        Assert.Equal((1, (Guid?)W1.Id), await SerialAt(Serial, "OTHER"));
        Assert.Equal(1m, (await Pos(Serial, W1)).Quantity);
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    [PostgresFact]
    public async Task Parallel_transfers_and_issues_of_one_lot_never_oversell_it_and_the_two_warehouses_reconcile()
    {
        await Prepare();
        Ok(await Post(await Approved(Receipt(W1, "2026-03-10", TL_(FifoLot, 10, Lt("P", 10)))), Amounts(100m)));
        var docs = new List<StockDocumentView>();
        for (var n = 0; n < 8; n++) docs.Add(await Approved(n % 2 == 0 ? Issue(W1, "2026-03-11", TL_(FifoLot, 3, Lt("P", 3))) : Transfer(W1, W2, "2026-03-11", TL_(FifoLot, 3, Lt("P", 3)))));
        var results = await Task.WhenAll(docs.Select(d => Post(d)));
        Assert.Equal(3, results.Count(r => r.IsOk));                                                              // 10 units, 3 per document
        Assert.All(results.Where(r => !r.IsOk), r => Assert.True(r.Code is "lot_quantity_insufficient" or "insufficient_stock", $"{r.Status} {r.Code}"));
        var w1 = await Balance(FifoLot, W1, "P"); var w2 = await Balance(FifoLot, W2, "P");
        var issued = results.Where((r, n) => r.IsOk && n % 2 == 0).Count() * 3m;                                  // even documents are issues, odd ones transfers
        Assert.Equal(10m, w1 + w2 + issued);                                                                      // nothing is lost or created: on hand plus issued is what was received
        Assert.True(w1 >= 0 && w2 >= 0);
        Assert.Equal(w1, (await Cost.GetPositionAsync(Company.Id, FifoLot.Id, W1.Id))?.Quantity ?? 0m);
        Assert.Equal(w2, (await Cost.GetPositionAsync(Company.Id, FifoLot.Id, W2.Id))?.Quantity ?? 0m);
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    // ================================================================================================================ retries

    [PostgresFact]
    public async Task A_repeated_post_of_a_tracked_issue_creates_one_stock_effect_and_one_set_of_entries()
    {
        await Prepare();
        Ok(await Post(await Approved(Receipt(W1, "2026-03-10", TL_(FifoLot, 5, Lt("R", 5)))), Amounts(50m)));
        var doc = await Approved(Issue(W1, "2026-03-11", TL_(FifoLot, 2, Lt("R", 2))));
        var race = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Post(doc)));
        Assert.All(race, r => Assert.True(r.IsOk, $"{r.Status} {r.Code}"));
        Assert.Equal(1, race.Count(r => !r.Value!.Replayed));
        Assert.True(Ok(await Post(doc)).Replayed);
        Assert.Equal(3m, await Balance(FifoLot, W1, "R"));
        Assert.Equal(3m, (await Pos(FifoLot)).Quantity);
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    [PostgresFact]
    public async Task When_the_position_suffices_but_the_named_lot_does_not_the_refusal_is_lot_quantity_insufficient_and_nothing_is_written()
    {
        await Prepare();
        await Example71(LotExp);                                                                                 // A 10 and B 10: the position is 20
        Ok(await Post(await Approved(Receipt(W2, "2026-04-02", TL_(LotExp, 3, Lt("C", 3, "2027-01-01")))), Amounts(30m)));
        var before = await Footprint();
        Fails(await Post(await Approved(Issue(W2, "2026-05-01", TL_(LotExp, 2, Lt("A", 2))))), ConfigStatus.Conflict, "lot_quantity_insufficient");   // W2 holds 3 (position suffices) but none of lot A
        Assert.Equal(before.Entries, (await Footprint()).Entries);
        Assert.Equal(3m, (await Pos(LotExp, W2)).Quantity);
    }
}
