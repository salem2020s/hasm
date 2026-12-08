using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory;
using TE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingEntry;
using TB = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingBalance;
using LOT = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemLot;
using SER = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemSerial;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.8C slice S2e (D-480, plan S2e, CT7, CT31, T1, T2, T4): reversal of tracked postings behind the per-company gate, against real PostgreSQL (disposable cluster, 5433). The tracking ledger gets the negating entries of exactly the posting's lots
/// and serials; an inflow is reversed only while the lot still holds the quantity and the serial is where the posting left it; with the gate OFF the refusal of before stays; cost, positions and journals are the engine's (T5).
/// </summary>
public class TrackedReversalTests : StockPostingTestBase
{
    private ItemView FifoLot = null!, Serial = null!;

    private Task Gate(bool on) => TrackingGateTestSupport.SetAsync(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName), on);

    private async Task Prepare()
    {
        await PreparePosting();
        await Gate(true);
        async Task<ItemView> Make(string code, Guid group, bool lot, bool serial) =>
            Ok(await Inv.CreateItemAsync(Admin.Id, Company.Id, new ItemInput(code, null, code, 1, group, Pcs.Id, null, null, lot, serial, false, null, [])));
        FifoLot = await Make("RLOTF", Fifo.GroupId, true, false);
        Serial = await Make("RSER", Fifo.GroupId, false, true);
    }

    private static StockTrackingInput Lt(string code, decimal q) => new(code, q, null, null, null);
    private static StockTrackingInput Sr(string serial) => new(null, null, null, null, serial);
    private StockLineInput TL_(ItemView item, decimal q, params StockTrackingInput[] rows) => new(item.Id, Pcs.Id, q, null, rows);
    private static string Day(StockPostingView p, int plus = 0) => DateOnly.ParseExact(p.EffectiveDate, "yyyy-MM-dd").AddDays(plus).ToString("yyyy-MM-dd");
    private Task<ConfigResult<StockPostingView>> Reverse(StockPostingView p, int plusDays = 0) => Posting.ReverseAsync(Admin.Id, Company.Id, p.DocumentId, new StockReverseInput(Day(p, plusDays), "wrong lot"));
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
    private async Task<(long Entries, decimal NetLots)> Ledger() =>
        (await Rows(TE.Table), await Sql<decimal?>($"SELECT sum(b.{TB.Quantity}) FROM {TB.Table} b") ?? 0m);

    [PostgresFact]
    public async Task Reversing_a_lot_receipt_negates_its_entries_and_restores_the_balances_exactly()
    {
        await Prepare();
        var a = Ok(await Post(await Approved(Receipt(W1, "2026-03-01", TL_(FifoLot, 10, Lt("A", 10)))), Amounts(100m)));
        Ok(await Reverse(a));
        Assert.Equal(0m, await Balance(FifoLot, W1, "A"));
        Assert.Equal(2L, await Sql<long>($"SELECT count(*) FROM {TE.Table} WHERE {TE.PostingId} = '{a.Id}'"));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {TE.Table} WHERE {TE.PostingId} = '{a.Id}' AND {TE.Direction} = 2 AND {TE.BaseQuantity} = 10 AND {TE.EffectiveDate} = DATE '2026-03-01'"));
        Assert.Equal(0m, (await Pos(FifoLot)).Quantity);
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    [PostgresFact]
    public async Task Reversing_a_lot_issue_puts_the_same_lots_back_and_a_second_reversal_is_refused()
    {
        await Prepare();
        Ok(await Post(await Approved(Receipt(W1, "2026-03-01", TL_(FifoLot, 10, Lt("A", 10)))), Amounts(100m)));
        Ok(await Post(await Approved(Receipt(W1, "2026-03-02", TL_(FifoLot, 10, Lt("B", 10)))), Amounts(120m)));
        var issue = Ok(await Post(await Approved(Issue(W1, "2026-03-10", TL_(FifoLot, 7, Lt("A", 3), Lt("B", 4))))));
        Assert.Equal((7m, 6m), (await Balance(FifoLot, W1, "A"), await Balance(FifoLot, W1, "B")));
        Ok(await Reverse(issue, 1));
        Assert.Equal((10m, 10m), (await Balance(FifoLot, W1, "A"), await Balance(FifoLot, W1, "B")));
        Assert.Equal(20m, (await Pos(FifoLot)).Quantity);
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        var before = await Ledger();
        Fails(await Reverse(issue, 2), ConfigStatus.Conflict, "already_reversed");
        Assert.Equal(before, await Ledger());
    }

    [PostgresFact]
    public async Task A_lot_receipt_cannot_be_reversed_once_the_lot_was_issued_and_nothing_changes_CT31()
    {
        await Prepare();
        var a = Ok(await Post(await Approved(Receipt(W1, "2026-03-01", TL_(FifoLot, 10, Lt("A", 10)))), Amounts(100m)));
        var b = Ok(await Post(await Approved(Receipt(W1, "2026-03-02", TL_(FifoLot, 10, Lt("B", 10)))), Amounts(120m)));
        Ok(await Post(await Approved(Issue(W1, "2026-03-10", TL_(FifoLot, 4, Lt("B", 4))))));       // FIFO takes the cost of the older layer A, the lot is B (design 7.1)
        var before = await Ledger();
        var posX = await Pos(FifoLot);
        var ra = await Reverse(a, 12); var rb = await Reverse(b, 11);
        Assert.Equal(ConfigStatus.Conflict, ra.Status); Assert.Equal(ConfigStatus.Conflict, rb.Status);
        Assert.Equal("reversal_not_possible_goods_consumed", ra.Code);                                // the engine's cost rule: layer A is consumed
        Assert.Equal("tracking_lot_consumed", rb.Code);                                               // layer B is untouched, but lot B no longer holds 10
        Assert.Equal(before, await Ledger());
        Assert.Equal((10m, 6m), (await Balance(FifoLot, W1, "A"), await Balance(FifoLot, W1, "B")));
        Assert.Equal(posX.Quantity, (await Pos(FifoLot)).Quantity);
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    [PostgresFact]
    public async Task Reversing_a_transfer_returns_lot_and_serial_to_the_source_and_a_moved_serial_blocks_the_reversal_of_its_receipt()
    {
        await Prepare();
        Ok(await Post(await Approved(Receipt(W1, "2026-03-01", TL_(Serial, 1, Sr("S1")))), Amounts(100m)));
        var rec2 = Ok(await Post(await Approved(Receipt(W1, "2026-03-02", TL_(Serial, 1, Sr("S2")))), Amounts(100m)));
        Ok(await Post(await Approved(Receipt(W1, "2026-03-02", TL_(FifoLot, 6, Lt("A", 6)))), Amounts(60m)));
        var tr = Ok(await Post(await Approved(Transfer(W1, W2, "2026-03-05", TL_(Serial, 1, Sr("S2")), TL_(FifoLot, 4, Lt("A", 4))))));   // FIFO takes the cost of the older layer (S1), the serial named is S2
        Assert.Equal((1, (Guid?)W2.Id), await SerialAt(Serial, "S2"));
        Assert.Equal((2m, 4m), (await Balance(FifoLot, W1, "A"), await Balance(FifoLot, W2, "A")));
        var before = await Ledger();
        Fails(await Reverse(rec2, 4), ConfigStatus.Conflict, "tracking_serial_moved");                  // layer of the receipt untouched (the engine passes), the serial is in W2
        Assert.Equal(before, await Ledger());
        Ok(await Reverse(tr));
        Assert.Equal((1, (Guid?)W1.Id), await SerialAt(Serial, "S2"));
        Assert.Equal((6m, 0m), (await Balance(FifoLot, W1, "A"), await Balance(FifoLot, W2, "A")));
        Assert.Equal(2m, (await Pos(Serial, W1)).Quantity);
        Assert.Equal(0m, (await Pos(Serial, W2)).Quantity);
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        Ok(await Reverse(rec2, 4));                                                                       // now the serial is where the receipt left it
        Assert.Equal((2, (Guid?)null), await SerialAt(Serial, "S2"));
        Assert.Equal((1, (Guid?)W1.Id), await SerialAt(Serial, "S1"));
        Assert.Equal(1m, (await Pos(Serial, W1)).Quantity);
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    [PostgresFact]
    public async Task Reversing_a_serial_issue_puts_the_serial_back_in_the_source_warehouse()
    {
        await Prepare();
        Ok(await Post(await Approved(Receipt(W1, "2026-03-01", TL_(Serial, 2, Sr("S1"), Sr("S2")))), Amounts(200m)));
        var issue = Ok(await Post(await Approved(Issue(W1, "2026-03-05", TL_(Serial, 1, Sr("S1"))))));
        Assert.Equal((2, (Guid?)null), await SerialAt(Serial, "S1"));
        Ok(await Reverse(issue, 1));
        Assert.Equal((1, (Guid?)W1.Id), await SerialAt(Serial, "S1"));
        Assert.Equal(2m, (await Pos(Serial, W1)).Quantity);
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    [PostgresFact]
    public async Task With_the_gate_off_the_reversal_of_a_tracked_posting_is_refused_exactly_as_before_and_changes_nothing()
    {
        await Prepare();
        var a = Ok(await Post(await Approved(Receipt(W1, "2026-03-01", TL_(FifoLot, 10, Lt("A", 10)))), Amounts(100m)));
        await Gate(false);
        var before = await Ledger();
        var ops = await Counts();
        Fails(await Reverse(a), ConfigStatus.Conflict, "tracked_item_not_supported_yet");
        Assert.Equal(before, await Ledger());
        Assert.Equal(ops, await Counts());
        Assert.Equal(10m, await Balance(FifoLot, W1, "A"));
    }
}
