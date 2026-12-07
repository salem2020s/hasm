using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.SystemDatabase;
using Npgsql;
using I = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Item;
using IL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemLot;
using ISR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemSerial;
using SDL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockDocumentLine;
using SPo = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockPosting;
using TB = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingBalance;
using TE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingEntry;
using TG = Hasm.Infrastructure.CompanyDatabase.CompanySchema.TrackingGate;
using TL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingLine;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Shared fixture of the Phase 3.8C slice S2a tests (company migration 0056; design 5.2, 6, 11 (T1, T2, T4, T12), plan S2a): items that carry a tracking flag AND a stock posting line (a plain item is received and issued back to zero, then the flag is
/// switched on, which the S1b trigger allows exactly then), raw-SQL builders, and an owner-level statement runner. Everything is DIRECT SQL as the database owner or as the runtime role: nothing in the application writes these tables before slice S2c.
/// </summary>
public abstract class TrackingLedgerTestBase : StockAdjustmentTestBase
{
    protected const string Guard = "P0001";
    private int seq;

    protected async Task<(string? State, string? Message)> Err(params string[] statements)
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        try
        {
            foreach (var s in statements) { await using var cmd = new NpgsqlCommand(s, conn, tx); await cmd.ExecuteNonQueryAsync(); }
            await tx.CommitAsync();
            return (null, null);
        }
        catch (PostgresException ex) { return (ex.SqlState, ex.MessageText); }
    }

    /// <summary>A tracked item with a receipt posting (and an issue posting): returns the item, the document of the receipt and the receipt posting; the position is back to zero so the flags could be switched on.</summary>
    protected async Task<(ItemView Item, Guid ReceiptDoc, Guid Receipt, Guid Issue)> Tracked(bool lot = false, bool serial = false, bool expiry = false)
    {
        var code = "TR" + (++seq);
        var item = Ok(await Inv.CreateItemAsync(Admin.Id, Company.Id, new ItemInput(code, null, code, 1, Avg.GroupId, Pcs.Id, null, null, false, false, false, null, [])));
        var rd = await Approved(Receipt(W1, "2026-03-10", L(item, Pcs, 5)));
        Ok(await Post(rd, Amounts(50m)));
        var id = await Approved(Issue(W1, "2026-03-10", L(item, Pcs, 5)));
        Ok(await Post(id));
        await Sql($"UPDATE {I.Table} SET {I.IsLot} = {lot.ToString().ToLowerInvariant()}, {I.IsSerial} = {serial.ToString().ToLowerInvariant()}, {I.HasExpiry} = {expiry.ToString().ToLowerInvariant()}, {I.Revision} = {I.Revision} + 1 WHERE {I.Id} = '{item.Id}'");
        return (item, rd.Id, await Sql<Guid>($"SELECT {SPo.Id} FROM {SPo.Table} WHERE {SPo.DocumentId} = '{rd.Id}'"), await Sql<Guid>($"SELECT {SPo.Id} FROM {SPo.Table} WHERE {SPo.DocumentId} = '{id.Id}'"));
    }

    protected static string Q(Guid? g) => g is null ? "NULL" : $"'{g}'";

    protected static string LotRow(Guid id, Guid item, string code, Guid doc, string? exp = null) =>
        $"INSERT INTO {IL.Table} ({IL.Id}, {IL.ItemId}, {IL.LotCode}, {IL.ExpiresOn}, {IL.FirstDocumentId}, {IL.CreatedAtUtc}) VALUES ('{id}', '{item}', '{code}', {(exp is null ? "NULL" : $"DATE '{exp}'")}, '{doc}', now())";

    protected static string SerialRow(Guid id, Guid item, string no, Guid doc, Guid warehouse) =>
        $"INSERT INTO {ISR.Table} ({ISR.Id}, {ISR.ItemId}, {ISR.SerialNo}, {ISR.FirstDocumentId}, {ISR.State}, {ISR.WarehouseId}, {ISR.CreatedAtUtc}) VALUES ('{id}', '{item}', '{no}', '{doc}', 1, '{warehouse}', now())";

    protected static string Entry(Guid posting, Guid item, Guid warehouse, Guid? lot, Guid? serial, int direction, decimal quantity, int line = 1) =>
        $"INSERT INTO {TE.Table} ({TE.PostingId}, {TE.PostingLineNo}, {TE.ItemId}, {TE.WarehouseId}, {TE.LotId}, {TE.SerialId}, {TE.Direction}, {TE.BaseQuantity}, {TE.EffectiveDate}, {TE.CreatedAtUtc}) " +
        $"VALUES ('{posting}', {line}, '{item}', '{warehouse}', {Q(lot)}, {Q(serial)}, {direction}, {quantity.ToString(System.Globalization.CultureInfo.InvariantCulture)}, DATE '2026-03-10', now())";

    protected static string BalanceRow(Guid item, Guid warehouse, Guid lot, decimal quantity) =>
        $"INSERT INTO {TB.Table} ({TB.ItemId}, {TB.WarehouseId}, {TB.LotId}, {TB.Quantity}, {TB.UpdatedAtUtc}) VALUES ('{item}', '{warehouse}', '{lot}', {quantity.ToString(System.Globalization.CultureInfo.InvariantCulture)}, now())";

    protected static string BalanceSet(Guid item, Guid warehouse, Guid lot, decimal quantity) =>
        $"UPDATE {TB.Table} SET {TB.Quantity} = {quantity.ToString(System.Globalization.CultureInfo.InvariantCulture)}, {TB.UpdatedAtUtc} = now() WHERE {TB.ItemId} = '{item}' AND {TB.WarehouseId} = '{warehouse}' AND {TB.LotId} = '{lot}'";

    protected static string SerialState(Guid serial, int state, Guid? warehouse) => $"UPDATE {ISR.Table} SET {ISR.State} = {state}, {ISR.WarehouseId} = {Q(warehouse)} WHERE {ISR.Id} = '{serial}'";

    protected Task<long> Count(string table) => Sql<long>($"SELECT count(*) FROM {table}");
}

/// <summary>Phase 3.8C S2a (T2, T4, T12 and the guards of the plan), as the database owner: the tracking ledger tables refuse every bypass and are empty and inert.</summary>
public class TrackingLedgerTests : TrackingLedgerTestBase
{
    [PostgresFact]
    public async Task The_new_tables_are_empty_and_inert_the_gate_is_off_and_ordinary_stock_posting_leaves_them_untouched()
    {
        await PrepareAdjustments();
        var t = await Tracked();                                                    // two posted documents of an item
        Assert.Equal((0L, 0L, 0L), (await Count(TL.Table), await Count(TE.Table), await Count(TB.Table)));
        Assert.Equal(1L, await Count(TG.Table));
        Assert.Equal((false, 0L, true), (await Sql<bool>($"SELECT {TG.Active} FROM {TG.Table}"), await Sql<long>($"SELECT {TG.Revision} FROM {TG.Table}"), await Sql<bool>($"SELECT {TG.ChangedAtUtc} IS NULL FROM {TG.Table}")));
        // a tracked item is still refused by the services (behaviour unchanged): no document of it can be created
        var tracked = Ok(await Inv.CreateItemAsync(Admin.Id, Company.Id, new ItemInput("TRX", null, "TRX", 1, Avg.GroupId, Pcs.Id, null, null, true, false, false, null, [])));
        var refused = await Docs.CreateAsync(Admin.Id, Company.Id, Receipt(W1, "2026-03-10", L(tracked, Pcs, 1)));
        Assert.NotEqual(ConfigStatus.Ok, refused.Status);
        Assert.Contains(refused.Fields ?? [], f => f.Code == "tracked_item_not_supported_yet");
        Assert.Equal((0L, 0L, 0L), (await Count(TL.Table), await Count(TE.Table), await Count(TB.Table)));
        Assert.NotEqual(Guid.Empty, t.Receipt);
    }

    [PostgresFact]
    public async Task The_gate_is_off_by_default_and_changes_only_as_a_counted_revision_through_its_guarded_function_never_by_insert_delete_or_truncate()
    {
        await PrepareAdjustments();
        Assert.Contains("permanent", (await Err($"INSERT INTO {TG.Table} ({TG.Id}, {TG.Active}) VALUES (2, true)")).Message);
        Assert.Contains("permanent", (await Err($"DELETE FROM {TG.Table}")).Message);
        Assert.Contains("never emptied", (await Err($"TRUNCATE {TG.Table}")).Message);
        Assert.Contains("counted and dated", (await Err($"UPDATE {TG.Table} SET {TG.Active} = true")).Message);                                                                   // no revision, no date
        Assert.Contains("counted and dated", (await Err($"UPDATE {TG.Table} SET {TG.Active} = true, {TG.Revision} = {TG.Revision} + 1")).Message);                                // no date
        Assert.Contains("counted and dated", (await Err($"UPDATE {TG.Table} SET {TG.Active} = true, {TG.Revision} = {TG.Revision} + 5, {TG.ChangedAtUtc} = now()")).Message);    // revision skipped
        Assert.Contains("permanent", (await Err($"UPDATE {TG.Table} SET {TG.Id} = 2")).Message);
        Assert.False(await Sql<bool>($"SELECT {TG.Active} FROM {TG.Table}"));
        // the guarded function is the writer: ON, then OFF, each a counted and dated revision
        await TrackingGateTestSupport.SetAsync(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName), true);
        Assert.Equal((true, 1L, false), (await Sql<bool>($"SELECT {TG.Active} FROM {TG.Table}"), await Sql<long>($"SELECT {TG.Revision} FROM {TG.Table}"), await Sql<bool>($"SELECT {TG.ChangedAtUtc} IS NULL FROM {TG.Table}")));
        await TrackingGateTestSupport.SetAsync(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName), false);
        Assert.Equal((false, 2L), (await Sql<bool>($"SELECT {TG.Active} FROM {TG.Table}"), await Sql<long>($"SELECT {TG.Revision} FROM {TG.Table}")));
    }

    [PostgresFact]
    public async Task Document_line_tracking_is_written_only_while_the_document_is_a_draft_for_the_item_of_the_line_and_is_append_only_per_revision()
    {
        await PrepareAdjustments();
        var lotItem = (await Tracked(lot: true)).Item;
        var serItem = (await Tracked(serial: true)).Item;
        var plain = Fifo;
        var d = await Draft(Receipt(W1, "2026-03-12", L(Fifo, Pcs, 4), L(Fifo2, Pcs, 4)));
        // a tracked item cannot be put on a line by the services yet: the line is pointed at it directly (the line guard of a draft allows the change)
        await Sql($"UPDATE {SDL.Table} SET {SDL.ItemId} = '{lotItem.Id}' WHERE {SDL.DocumentId} = '{d.Id}' AND {SDL.LineNo} = 1");
        await Sql($"UPDATE {SDL.Table} SET {SDL.ItemId} = '{serItem.Id}' WHERE {SDL.DocumentId} = '{d.Id}' AND {SDL.LineNo} = 2");
        string Row(int line, Guid item, string? lot, string? serial, decimal q, int rev = 1, string? mfg = null, string? exp = null, Guid? doc = null) =>
            $"INSERT INTO {TL.Table} ({TL.Id}, {TL.DocumentId}, {TL.LineNo}, {TL.DocumentRevision}, {TL.ItemId}, {TL.LotCode}, {TL.SerialNo}, {TL.ManufacturedOn}, {TL.ExpiresOn}, {TL.BaseQuantity}, {TL.CreatedAtUtc}) " +
            $"VALUES (gen_random_uuid(), '{doc ?? d.Id}', {line}, {rev}, '{item}', {(lot is null ? "NULL" : $"'{lot}'")}, {(serial is null ? "NULL" : $"'{serial}'")}, {(mfg is null ? "NULL" : $"DATE '{mfg}'")}, {(exp is null ? "NULL" : $"DATE '{exp}'")}, {q}, now())";
        Assert.Null((await Err(Row(1, lotItem.Id, "LOT-A", null, 3m, 1, "2026-01-01", "2027-01-01"))).State);
        Assert.Null((await Err(Row(1, lotItem.Id, "LOT-B", null, 1m))).State);
        Assert.Null((await Err(Row(2, serItem.Id, null, "SN-1", 1m, 1, null, "2027-01-01"))).State);
        Assert.Null((await Err(Row(1, lotItem.Id, "LOT-A", null, 3m, 2))).State);                                                    // the next revision repeats the codes
        Assert.Equal("23505", (await Err(Row(1, lotItem.Id, "LOT-A", null, 2m))).State);                                            // one detail per lot code, line and revision
        Assert.Equal("23505", (await Err(Row(2, serItem.Id, null, "SN-1", 1m))).State);                                             // a serial once per document revision
        Assert.Equal("23514", (await Err(Row(2, serItem.Id, null, "SN-2", 2m))).State);                                             // serial quantity one
        Assert.Equal("23514", (await Err(Row(1, lotItem.Id, "LOT-C", null, 0m))).State);                                            // positive
        Assert.Equal("23514", (await Err(Row(1, lotItem.Id, "lot-c", null, 1m))).State);                                            // normalised codes
        Assert.Equal("23514", (await Err(Row(2, serItem.Id, null, "SN-3", 1m, 1, "2026-01-01"))).State);                            // a serial has no manufacturing date
        Assert.Equal("23514", (await Err(Row(1, lotItem.Id, "LOT-D", null, 1m, 1, "2027-02-01", "2027-01-01"))).State);              // manufacturing after expiry
        Assert.NotNull((await Err(Row(1, lotItem.Id, "LOT-E", "SN-E", 1m))).State);                                                   // lot AND serial (the item guard or the CHECK)
        Assert.Equal("23514", (await Err(Row(1, lotItem.Id, null, null, 1m))).State);                                               // neither
        Assert.Equal("23514", (await Err(Row(1, lotItem.Id, "LOT-F", null, 1m, 0))).State);                                         // revision
        Assert.Contains("name the item of their document line", (await Err(Row(1, serItem.Id, null, "SN-4", 1m))).Message);
        Assert.Contains("name the item of their document line", (await Err(Row(3, lotItem.Id, "LOT-G", null, 1m))).Message);        // no such line
        var d2 = await Draft(Receipt(W1, "2026-03-12", L(Fifo, Pcs, 4)));
        Assert.Contains("lot or the expiry flag", (await Err(Row(1, plain.Id, "LOT-H", null, 1m, 1, null, null, d2.Id))).Message);   // an untracked item takes no lot detail
        Assert.Contains("serial flag", (await Err(Row(1, plain.Id, null, "SN-6", 1m, 1, null, null, d2.Id))).Message);
        Assert.Equal(Guard, (await Err(Row(1, lotItem.Id, "LOT-I", null, 1m, 1, null, null, Guid.NewGuid()))).State);   // no such document (the guard answers before the foreign key)
        Assert.Contains("append-only", (await Err($"UPDATE {TL.Table} SET {TL.BaseQuantity} = 9")).Message);
        Assert.Contains("append-only", (await Err($"DELETE FROM {TL.Table}")).Message);
        Assert.Contains("never emptied", (await Err($"TRUNCATE {TL.Table}")).Message);
        // only while the document is a draft: after it is submitted nothing can be added
        var s = Ok(await Docs.SubmitAsync(Admin.Id, Company.Id, d2.Id, d2.Revision));                                                // (the services cannot submit a document whose line was pointed at a tracked item, so the plain document is used)
        Assert.Contains("draft", (await Err(Row(1, plain.Id, "LOT-J", null, 1m, 3, null, null, d2.Id))).Message);
        Assert.Equal(4L, await Count(TL.Table));
        Assert.True(s.Revision > 0);
    }

    [PostgresFact]
    public async Task A_lot_balance_never_goes_negative_changes_only_with_its_entries_from_both_sides_and_the_entries_are_append_only()
    {
        await PrepareAdjustments();
        await Sql(TrackingGateTestSupport.DisableReconciliationSql);   // S2b (0057) compares the tracked quantity with the cost position at commit; these S2a tests pin the ledger guards with rows that deliberately have no position (the S2b tests pin the comparison)
        var t = await Tracked(lot: true);
        var other = await Tracked(lot: true);
        var lot = Guid.NewGuid(); var otherLot = Guid.NewGuid();
        Assert.Null((await Err(LotRow(lot, t.Item.Id, "L1", t.ReceiptDoc))).State);
        Assert.Null((await Err(LotRow(otherLot, other.Item.Id, "L1", other.ReceiptDoc))).State);
        // an entry with its balance row, in one transaction
        Assert.Contains("needs its tracking balance row", (await Err(Entry(t.Receipt, t.Item.Id, W1.Id, lot, null, 1, 5m))).Message);          // entry without balance
        Assert.Matches("equals the sum of its entries|only together with its entries", (await Err(BalanceRow(t.Item.Id, W1.Id, lot, 0m), Entry(t.Receipt, t.Item.Id, W1.Id, lot, null, 1, 5m))).Message!);   // balance behind its entries (either deferred check answers first)
        Assert.Contains("only together with its entries", (await Err(BalanceRow(t.Item.Id, W1.Id, lot, 4m))).Message);                         // a balance with no entry
        Assert.Equal(0L, await Count(TB.Table));
        Assert.Null((await Err(BalanceRow(t.Item.Id, W1.Id, lot, 5m), Entry(t.Receipt, t.Item.Id, W1.Id, lot, null, 1, 5m))).State);
        Assert.Equal((1L, 5m), (await Count(TB.Table), await Sql<decimal>($"SELECT {TB.Quantity} FROM {TB.Table}")));
        // a changed balance with no entry, and an entry with no changed balance, both abort at commit
        Assert.Contains("only together with its entries", (await Err(BalanceSet(t.Item.Id, W1.Id, lot, 7m))).Message);
        Assert.Contains("equals the sum of its entries", (await Err(Entry(t.Issue, t.Item.Id, W1.Id, lot, null, 2, 2m))).Message);
        // T2: never negative: the balance cannot be driven below zero, whatever the entries say
        Assert.Equal("23514", (await Err(BalanceSet(t.Item.Id, W1.Id, lot, -1m), Entry(t.Issue, t.Item.Id, W1.Id, lot, null, 2, 6m))).State);
        Assert.Null((await Err(BalanceSet(t.Item.Id, W1.Id, lot, 3m), Entry(t.Issue, t.Item.Id, W1.Id, lot, null, 2, 2m))).State);
        Assert.Null((await Err(BalanceSet(t.Item.Id, W1.Id, lot, 0m), Entry(t.Issue, t.Item.Id, W1.Id, lot, null, 2, 3m))).State);           // a balance of exactly zero is fine
        Assert.Equal(0m, await Sql<decimal>($"SELECT {TB.Quantity} FROM {TB.Table}"));
        // T4: the entries are append-only, every column has its rule, the parent is one stock posting line (T12: single parent in S2a)
        Assert.Contains("append-only", (await Err($"UPDATE {TE.Table} SET {TE.BaseQuantity} = 1")).Message);
        Assert.Contains("append-only", (await Err($"DELETE FROM {TE.Table}")).Message);
        Assert.Contains("never emptied", (await Err($"TRUNCATE {TE.Table}")).Message);
        Assert.Equal("23514", (await Err(Entry(t.Receipt, t.Item.Id, W1.Id, lot, null, 3, 1m))).State);                                       // direction
        Assert.Equal("23514", (await Err(Entry(t.Receipt, t.Item.Id, W1.Id, lot, null, 1, 0m))).State);                                       // quantity
        Assert.Equal("23514", (await Err(Entry(t.Receipt, t.Item.Id, W1.Id, null, null, 1, 1m))).State);                                      // lot or serial
        Assert.Equal(Guard, (await Err(Entry(Guid.NewGuid(), t.Item.Id, W1.Id, lot, null, 1, 1m))).State);                                  // the posting line must exist (the guard answers before the foreign key)
        Assert.Equal(Guard, (await Err(Entry(t.Receipt, t.Item.Id, W1.Id, lot, null, 1, 1m, line: 9))).State);
        Assert.Equal(Guard, (await Err($"INSERT INTO {TE.Table} ({TE.ItemId}, {TE.WarehouseId}, {TE.LotId}, {TE.Direction}, {TE.BaseQuantity}, {TE.EffectiveDate}, {TE.CreatedAtUtc}) VALUES ('{t.Item.Id}', '{W1.Id}', '{lot}', 1, 1, DATE '2026-03-10', now())")).State);   // no parent at all
        Assert.Contains("names the item of its stock posting line", (await Err(Entry(other.Receipt, t.Item.Id, W1.Id, lot, null, 1, 1m))).Message);   // another item's posting line
        Assert.Equal("23503", (await Err(BalanceRow(t.Item.Id, W1.Id, otherLot, 0m))).State);                                                  // a lot of ANOTHER item (composite key)
        Assert.Equal("23503", (await Err(Entry(t.Receipt, t.Item.Id, W1.Id, otherLot, null, 1, 1m))).State);
        // the balance rows: never deleted, only the quantity changes, never truncated
        Assert.Contains("never deleted", (await Err($"DELETE FROM {TB.Table}")).Message);
        Assert.Contains("only the quantity", (await Err($"UPDATE {TB.Table} SET {TB.WarehouseId} = '{W2.Id}'")).Message);
        Assert.Contains("never emptied", (await Err($"TRUNCATE {TB.Table}")).Message);
        Assert.Equal("23514", (await Err($"UPDATE {TB.Table} SET {TB.Quantity} = -0.0000000001")).State);
        Assert.Equal((3L, 1L), (await Count(TE.Table), await Count(TB.Table)));
    }

    [PostgresFact]
    public async Task A_serial_is_in_stock_in_one_warehouse_only_and_changes_state_only_together_with_a_tracking_entry()
    {
        await PrepareAdjustments();
        await Sql(TrackingGateTestSupport.DisableReconciliationSql);   // S2b (0057) compares the tracked quantity with the cost position at commit; these S2a tests pin the ledger guards with rows that deliberately have no position (the S2b tests pin the comparison)
        var t = await Tracked(serial: true);
        var other = await Tracked(serial: true);
        var s1 = Guid.NewGuid(); var s2 = Guid.NewGuid(); var foreign = Guid.NewGuid();
        // M1 of the review of PR 583: a serial is registered in stock only together with its IN entry (the serial INSERT is checked at commit too)
        Assert.Contains("only together with a tracking entry", (await Err(SerialRow(s1, t.Item.Id, "SN-1", t.ReceiptDoc, W1.Id))).Message);                                                           // registered in W1 with no entry
        Assert.Matches("follow its latest tracking entry|only together with a tracking entry", (await Err(SerialRow(s1, t.Item.Id, "SN-1", t.ReceiptDoc, W1.Id), Entry(t.Receipt, t.Item.Id, W2.Id, null, s1, 1, 1m))).Message!);   // registered in W1, entered in W2
        Assert.Equal(0L, await Count(ISR.Table));                                                                                                                                                       // so the bypass (a serial in W1 with no entry, later moved to W2 by an IN entry alone) cannot be built
        Assert.Contains("leaves only the warehouse it is in", (await Err(SerialRow(s1, t.Item.Id, "SN-1", t.ReceiptDoc, W1.Id), Entry(t.Issue, t.Item.Id, W1.Id, null, s1, 2, 1m))).Message);          // an OUT entry is not a receipt
        Assert.Null((await Err(SerialRow(s1, t.Item.Id, "SN-1", t.ReceiptDoc, W1.Id), Entry(t.Receipt, t.Item.Id, W1.Id, null, s1, 1, 1m),
                                SerialRow(s2, t.Item.Id, "SN-2", t.ReceiptDoc, W1.Id), Entry(t.Receipt, t.Item.Id, W1.Id, null, s2, 1, 1m),
                                SerialRow(foreign, other.Item.Id, "SN-1", other.ReceiptDoc, W1.Id), Entry(other.Receipt, other.Item.Id, W1.Id, null, foreign, 1, 1m))).State);   // the receipt: row and IN entry together
        Assert.Contains("one warehouse only", (await Err(Entry(t.Receipt, t.Item.Id, W2.Id, null, s1, 1, 1m))).Message);               // already in stock in W1: an IN entry for W2 is refused at once (the row-versus-entry disagreement of a new serial is covered above)
        Assert.Contains("one warehouse only", (await Err(Entry(t.Receipt, t.Item.Id, W1.Id, null, s1, 1, 1m))).Message);                         // in stock twice
        Assert.Contains("one warehouse only", (await Err(Entry(t.Receipt, t.Item.Id, W2.Id, null, s1, 1, 1m), SerialState(s1, 1, W2.Id))).Message);   // in two warehouses
        Assert.Contains("leaves only the warehouse it is in", (await Err(Entry(t.Issue, t.Item.Id, W2.Id, null, s1, 2, 1m))).Message);
        Assert.Equal("23514", (await Err(Entry(t.Issue, t.Item.Id, W1.Id, null, s2, 2, 2m))).State);                                             // serial quantity one
        Assert.Contains("names the item of its serial number", (await Err(Entry(t.Receipt, t.Item.Id, W1.Id, null, foreign, 1, 1m))).Message);
        // the state change only together with its entry, from both sides
        Assert.Contains("follow its latest tracking entry", (await Err(Entry(t.Issue, t.Item.Id, W1.Id, null, s1, 2, 1m))).Message);               // an OUT entry with the serial still in stock
        Assert.Contains("only together with a tracking entry", (await Err(SerialState(s1, 2, null))).Message);                                     // state change with no entry
        Assert.Contains("only together with a tracking entry", (await Err(SerialState(s1, 1, W2.Id))).Message);                                    // warehouse change with no entry
        Assert.Null((await Err(Entry(t.Issue, t.Item.Id, W1.Id, null, s1, 2, 1m), SerialState(s1, 2, null))).State);                              // out
        Assert.Null((await Err(Entry(t.Receipt, t.Item.Id, W2.Id, null, s1, 1, 1m), SerialState(s1, 1, W2.Id))).State);                           // back in, in another warehouse
        Assert.Equal(W2.Id, await Sql<Guid>($"SELECT {ISR.WarehouseId} FROM {ISR.Table} WHERE {ISR.Id} = '{s1}'"));
        Assert.Null((await Err(SerialState(s1, 1, W2.Id))).State);                                                                                   // an update that changes nothing needs no entry
        Assert.Equal(5L, await Count(TE.Table));
        Assert.Contains("only the state and the warehouse", (await Err($"UPDATE {ISR.Table} SET {ISR.SerialNo} = 'SN-9' WHERE {ISR.Id} = '{s1}'")).Message);   // the 0054 guard still holds
    }
}
