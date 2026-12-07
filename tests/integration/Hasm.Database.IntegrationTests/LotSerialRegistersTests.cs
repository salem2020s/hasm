using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory;
using Npgsql;
using I = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Item;
using IL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemLot;
using IS = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemSerial;
using NF = Hasm.Infrastructure.CompanyDatabase.CompanySchema.NegativeStockItemFlag;
using SPo = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockPosting;
using TE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingEntry;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.8C slice S1b (company migration 0054; design 5.1, 6, 11 (T2, T6, T9, T10), owner decisions D-219 and D-256, record D-452) against real PostgreSQL: the lot register (one row per item and lot code, append-only), the serial
/// register (unique per item for all time, only the state and its warehouse can change), and the item tracking flag trigger that meets raw SQL as well as the services: whole-unit serial items, switching a flag on with stock, an open
/// stock document or stocktake, an approved stock document that is not executed, an unposted adjustment or the negative-stock eligibility flag, switching off with an open document, and the serialisation of a flag switch with a concurrent
/// document. Nothing writes the registers in production before slice S2 and the services still refuse tracked items (`tracked_item_not_supported_yet`).
/// </summary>
public class LotSerialRegistersTests : StockAdjustmentTestBase
{
    private async Task<(string? State, string? Message)> Err(params string[] statements)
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

    private async Task<ItemView> Item(string code, UnitView unit, bool lot = false, bool serial = false, bool expiry = false) =>
        Ok(await Inv.CreateItemAsync(Admin.Id, Company.Id, new ItemInput(code, null, code, 1, Avg.GroupId, unit.Id, null, null, lot, serial, expiry, null, [])));

    private async Task<Guid> Doc() => (await Draft(Receipt(W1, "2026-03-10", L(Avg)))).Id;

    private static string LotRow(Guid item, string code, Guid? doc, string? mfg = null, string? exp = null, Guid? adjustment = null) =>
        $"INSERT INTO {IL.Table} ({IL.Id}, {IL.ItemId}, {IL.LotCode}, {IL.ManufacturedOn}, {IL.ExpiresOn}, {IL.FirstDocumentId}, {IL.FirstAdjustmentId}, {IL.CreatedAtUtc}) VALUES (gen_random_uuid(), '{item}', '{code}', {(mfg is null ? "NULL" : $"DATE '{mfg}'")}, {(exp is null ? "NULL" : $"DATE '{exp}'")}, {(doc is null ? "NULL" : $"'{doc}'")}, {(adjustment is null ? "NULL" : $"'{adjustment}'")}, now())";

    private string SerialRow(Guid item, string no, Guid? doc, Guid? lot = null, string? exp = null, int state = 1, Guid? warehouse = null, Guid? adjustment = null, Guid? id = null) =>
        $"INSERT INTO {IS.Table} ({IS.Id}, {IS.ItemId}, {IS.SerialNo}, {IS.LotId}, {IS.ExpiresOn}, {IS.FirstDocumentId}, {IS.FirstAdjustmentId}, {IS.State}, {IS.WarehouseId}, {IS.CreatedAtUtc}) VALUES ({(id is null ? "gen_random_uuid()" : $"'{id}'")}, '{item}', '{no}', {(lot is null ? "NULL" : $"'{lot}'")}, {(exp is null ? "NULL" : $"DATE '{exp}'")}, {(doc is null ? "NULL" : $"'{doc}'")}, {(adjustment is null ? "NULL" : $"'{adjustment}'")}, {state}, {(state == 1 ? $"'{warehouse ?? W1.Id}'" : "NULL")}, now())";

    /// <summary>Since company migration 0056 a serial row is registered in stock only together with its IN tracking entry (checked at commit), which needs a stock posting line of the SAME item: so the serial items of these tests are plain items that were received and issued back to zero (which leaves a posting) and then flagged, which the S1b trigger allows exactly then.</summary>
    private async Task<(ItemView Item, Guid Receipt, Guid Issue)> Posted(string code, bool lot = false, bool serial = false, bool expiry = false)
    {
        var item = Ok(await Inv.CreateItemAsync(Admin.Id, Company.Id, new ItemInput(code, null, code, 1, Avg.GroupId, Pcs.Id, null, null, false, false, false, null, [])));
        var rd = await Approved(Receipt(W1, "2026-03-10", L(item, Pcs, 5)));
        Ok(await Post(rd, Amounts(50m)));
        var idoc = await Approved(Issue(W1, "2026-03-10", L(item, Pcs, 5)));
        Ok(await Post(idoc));
        await Flip(item, $"{I.IsLot} = {lot.ToString().ToLowerInvariant()}, {I.IsSerial} = {serial.ToString().ToLowerInvariant()}, {I.HasExpiry} = {expiry.ToString().ToLowerInvariant()}");
        return (item, await Sql<Guid>($"SELECT {SPo.Id} FROM {SPo.Table} WHERE {SPo.DocumentId} = '{rd.Id}'"), await Sql<Guid>($"SELECT {SPo.Id} FROM {SPo.Table} WHERE {SPo.DocumentId} = '{idoc.Id}'"));
    }

    private static string InEntry(Guid posting, Guid item, Guid serial) =>
        $"INSERT INTO {TE.Table} ({TE.PostingId}, {TE.PostingLineNo}, {TE.ItemId}, {TE.WarehouseId}, {TE.SerialId}, {TE.Direction}, {TE.BaseQuantity}, {TE.EffectiveDate}, {TE.CreatedAtUtc}) VALUES ('{posting}', 1, '{item}', '{{WH}}', '{serial}', 1, 1, DATE '2026-03-10', now())";

    /// <summary>Registers a serial in W1 together with its IN entry in one transaction (the receipt).</summary>
    private async Task<Guid> Register(ItemView item, Guid posting, string no, Guid? doc, Guid? lot = null, string? exp = null, Guid? adjustment = null)
    {
        var id = Guid.NewGuid();
        Assert.Null((await Err(SerialRow(item.Id, no, doc, lot, exp, 1, W1.Id, adjustment, id), InEntry(posting, item.Id, id).Replace("{WH}", W1.Id.ToString()))).State);
        return id;
    }

    private async Task<Guid> AdjustmentId(ItemView? item = null)
    {
        var adj = await ApprovedTake(W1, C(item ?? Fifo2, Pcs, 3m));
        return Ok(await Generate(adj)).Id;
    }

    private async Task Flip(ItemView item, string set) => await Sql($"UPDATE {I.Table} SET {set}, {I.Revision} = {I.Revision} + 1 WHERE {I.Id} = '{item.Id}'");

    [PostgresFact]
    public async Task The_lot_register_is_unique_per_item_and_code_append_only_and_only_for_lot_or_expiry_items()
    {
        await PrepareAdjustments();
        var doc = await Doc();
        var lot = await Item("LOT1", Pcs, lot: true);
        var exp = await Item("EXP1", Pcs, expiry: true);
        var plain = await Item("PLAIN", Pcs);
        Assert.Null((await Err(LotRow(lot.Id, "L-1", doc, "2026-01-01", "2026-12-31"))).State);
        Assert.Null((await Err(LotRow(lot.Id, "L-2", doc))).State);                                            // lot flag only: no date needed
        Assert.Null((await Err(LotRow(exp.Id, "2026-12-31", doc, null, "2026-12-31"))).State);                  // CQ-8: an expiry-only item is tracked by expiry batches (a lot whose code is the date)
        Assert.Equal("23505", (await Err(LotRow(lot.Id, "L-1", doc))).State);                                   // CQ-2: one lot per item and code
        Assert.Null((await Err(LotRow(exp.Id, "L-1", doc, null, "2027-01-01"))).State);                        // the same code on ANOTHER item is a different lot
        Assert.Contains("lot or the expiry flag", (await Err(LotRow(plain.Id, "L-1", doc))).Message);
        Assert.Contains("needs an expiry date", (await Err(LotRow(exp.Id, "NODATE", doc))).Message);            // the expiry flag needs the date
        Assert.Equal("23514", (await Err(LotRow(lot.Id, "L-3", doc, "2026-06-01", "2026-01-01"))).State);      // manufacturing after expiry
        Assert.Equal("23514", (await Err(LotRow(lot.Id, "l-4", doc))).State);                                  // codes are stored normalised (upper case)
        Assert.Equal("23514", (await Err(LotRow(lot.Id, " L-5 ", doc))).State);                                // trimmed
        Assert.Equal("23503", (await Err(LotRow(lot.Id, "L-6", Guid.NewGuid()))).State);                       // an existing first document
        // the registering source is exactly ONE of a stock document or a stock adjustment (a stocktake surplus posts without a stock document)
        var adjId = await AdjustmentId();
        Assert.Null((await Err(LotRow(lot.Id, "L-7", null, adjustment: adjId))).State);
        Assert.Contains("exactly one source", (await Err(LotRow(lot.Id, "L-8", doc, adjustment: adjId))).Message);               // both
        Assert.Contains("exactly one source", (await Err(LotRow(lot.Id, "L-9", null))).Message);                                 // none
        Assert.Equal("23503", (await Err(LotRow(lot.Id, "L-10", null, adjustment: Guid.NewGuid()))).State);    // an existing adjustment
        Assert.Contains("append-only", (await Err($"UPDATE {IL.Table} SET {IL.ExpiresOn} = NULL")).Message);
        Assert.Contains("append-only", (await Err($"DELETE FROM {IL.Table}")).Message);
        Assert.Contains("never emptied", (await Err($"TRUNCATE {IL.Table} CASCADE")).Message);   // CASCADE: the serial register references the lot register; the guard of the statement trigger still refuses
        Assert.Equal(5L, await Sql<long>($"SELECT count(*) FROM {IL.Table}"));
    }

    [PostgresFact]
    public async Task The_serial_register_is_unique_per_item_for_all_time_and_only_the_state_with_its_warehouse_can_change()
    {
        await PrepareAdjustments();
        await Sql(TrackingGateTestSupport.DisableReconciliationSql);   // S2b (0057): these S1b tests register serials with IN entries that have no cost position; they pin the register guards (the S2b tests pin the reconciliation)
        var doc = await Doc();
        var (ser, serPost, _) = await Posted("SER1", serial: true);
        var (serLot, serLotPost, _) = await Posted("SER2", lot: true, serial: true);
        var other = await Item("LOT2", Pcs, lot: true);
        var plain = await Item("PLAIN", Pcs);
        Assert.Null((await Err(LotRow(serLot.Id, "L-1", doc))).State);
        var lotId = await Sql<Guid>($"SELECT {IL.Id} FROM {IL.Table} WHERE {IL.ItemId} = '{serLot.Id}'");
        await Register(ser, serPost, "SN-1", doc);
        await Register(serLot, serLotPost, "SN-1", doc, lotId);                              // the same number on another item is allowed; a serial may belong to a lot of the SAME item
        Assert.Equal("23505", (await Err(SerialRow(ser.Id, "SN-1", doc))).State);                              // CQ-1: unique per item
        Assert.Equal("23503", (await Err(SerialRow(ser.Id, "SN-2", doc, lotId))).State);                       // a lot of ANOTHER item is refused (composite foreign key)
        Assert.Contains("serial flag", (await Err(SerialRow(plain.Id, "SN-1", doc))).Message);
        Assert.Contains("serial flag", (await Err(SerialRow(other.Id, "SN-1", doc))).Message);
        Assert.Equal("23514", (await Err(SerialRow(ser.Id, "sn-3", doc))).State);                              // normalised codes
        Assert.Contains("is in stock", (await Err(SerialRow(ser.Id, "SN-4", doc, state: 2))).Message);         // a new serial is in stock
        Assert.Equal("23514", (await Err($"INSERT INTO {IS.Table} ({IS.Id}, {IS.ItemId}, {IS.SerialNo}, {IS.FirstDocumentId}, {IS.State}, {IS.WarehouseId}, {IS.CreatedAtUtc}) VALUES (gen_random_uuid(), '{ser.Id}', 'SN-5', '{doc}', 1, NULL, now())")).State);   // in stock needs a warehouse
        // the only change: state with its warehouse
        // since company migration 0056 (Phase 3.8C S2a) the state with its warehouse changes ONLY together with a tracking entry (a deferred check at commit): a bare UPDATE is refused by that rule, not by the 0054 guard (TrackingLedgerTests carries the positive path with its entries)
        Assert.Contains("only together with a tracking entry", (await Err($"UPDATE {IS.Table} SET {IS.State} = 2, {IS.WarehouseId} = NULL WHERE {IS.ItemId} = '{ser.Id}'")).Message);
        Assert.Contains("only together with a tracking entry", (await Err($"UPDATE {IS.Table} SET {IS.State} = 1, {IS.WarehouseId} = '{W2.Id}' WHERE {IS.ItemId} = '{ser.Id}'")).Message);
        Assert.Equal("23514", (await Err($"UPDATE {IS.Table} SET {IS.State} = 2 WHERE {IS.ItemId} = '{ser.Id}'")).State);   // out of stock with a warehouse
        Assert.Contains("only the state and the warehouse", (await Err($"UPDATE {IS.Table} SET {IS.SerialNo} = 'SN-9' WHERE {IS.ItemId} = '{ser.Id}'")).Message);
        Assert.Contains("only the state and the warehouse", (await Err($"UPDATE {IS.Table} SET {IS.ExpiresOn} = DATE '2030-01-01' WHERE {IS.ItemId} = '{ser.Id}'")).Message);
        Assert.Contains("never deleted", (await Err($"DELETE FROM {IS.Table}")).Message);
        Assert.Equal("the serial register is never emptied as a whole", (await Err($"TRUNCATE {IS.Table} CASCADE")).Message);   // CASCADE since 0056: the tracking ledger references the serial register
        var (expItem, expPost, _) = await Posted("SER3", serial: true, expiry: true);
        Assert.Contains("needs an expiry date", (await Err(SerialRow(expItem.Id, "SN-1", doc))).Message);
        await Register(expItem, expPost, "SN-1", doc, exp: "2027-01-01");
        // the registering source: exactly one of a stock document or a stock adjustment
        var adjId = await AdjustmentId();
        await Register(ser, serPost, "SN-A", null, adjustment: adjId);
        Assert.Contains("exactly one source", (await Err(SerialRow(ser.Id, "SN-B", doc, adjustment: adjId))).Message);
        Assert.Contains("exactly one source", (await Err(SerialRow(ser.Id, "SN-C", null))).Message);
        Assert.Equal("23503", (await Err(SerialRow(ser.Id, "SN-D", null, adjustment: Guid.NewGuid()))).State);
        Assert.Contains("only the state and the warehouse", (await Err($"UPDATE {IS.Table} SET {IS.FirstAdjustmentId} = NULL, {IS.FirstDocumentId} = '{doc}' WHERE {IS.SerialNo} = 'SN-A'")).Message);
        var otherAdj = await AdjustmentId(Avg2);
        Assert.Contains("only the state and the warehouse", (await Err($"UPDATE {IS.Table} SET {IS.FirstAdjustmentId} = '{otherAdj}' WHERE {IS.SerialNo} = 'SN-A'")).Message);   // the registering adjustment is frozen too
    }

    [PostgresFact]
    public async Task A_serial_that_has_left_stock_is_never_accepted_as_a_new_unit_and_every_frozen_column_refuses_an_update()
    {
        await PrepareAdjustments();
        await Sql(TrackingGateTestSupport.DisableReconciliationSql);   // S2b (0057): these S1b tests register serials with IN entries that have no cost position; they pin the register guards (the S2b tests pin the reconciliation)
        var doc = await Doc();
        var (ser, serPost, serIssue) = await Posted("SER1", serial: true);
        var (lotItem, lotPost, _) = await Posted("SERL", lot: true, serial: true);
        Assert.Null((await Err(LotRow(lotItem.Id, "L-1", doc))).State);
        Assert.Null((await Err(LotRow(lotItem.Id, "L-2", doc))).State);
        var lotId = await Sql<Guid>($"SELECT {IL.Id} FROM {IL.Table} WHERE {IL.ItemId} = '{lotItem.Id}' AND {IL.LotCode} = 'L-1'");
        var lotId2 = await Sql<Guid>($"SELECT {IL.Id} FROM {IL.Table} WHERE {IL.ItemId} = '{lotItem.Id}' AND {IL.LotCode} = 'L-2'");
        var sn1 = await Register(ser, serPost, "SN-1", doc);
        await Register(lotItem, lotPost, "SN-1", doc, lotId, exp: "2027-01-01");
        // M2 of the review of PR 583: the serial HAS left stock, with its OUT entry and the state change in ONE transaction (since 0056 the only way), and is still not accepted as a new unit (CQ-1 "for all time")
        Assert.Contains("only together with a tracking entry", (await Err($"UPDATE {IS.Table} SET {IS.State} = 2, {IS.WarehouseId} = NULL WHERE {IS.Id} = '{sn1}'")).Message);   // a bare UPDATE is refused
        var outEntry = InEntry(serIssue, ser.Id, sn1).Replace("{WH}", W1.Id.ToString()).Replace(", 1, 1, DATE", ", 2, 1, DATE");
        Assert.Null((await Err(outEntry, $"UPDATE {IS.Table} SET {IS.State} = 2, {IS.WarehouseId} = NULL WHERE {IS.Id} = '{sn1}'")).State);
        Assert.Equal((short)2, await Sql<short>($"SELECT {IS.State} FROM {IS.Table} WHERE {IS.Id} = '{sn1}'"));
        Assert.Equal("23505", (await Err(SerialRow(ser.Id, "SN-1", doc))).State);                            // CQ-1 "for all time": a serial that has left is not accepted as a new unit again (the unique key does not depend on the state)
        var adjId = await AdjustmentId();
        foreach (var change in new[]
        {
            $"{IS.Id} = gen_random_uuid()", $"{IS.ItemId} = '{ser.Id}'", $"{IS.SerialNo} = 'SN-2'", $"{IS.LotId} = '{lotId2}'", $"{IS.ExpiresOn} = DATE '2030-01-01'",
            $"{IS.FirstDocumentId} = NULL, {IS.FirstAdjustmentId} = '{adjId}'", $"{IS.CreatedAtUtc} = now() + interval '1 day'",
        })
            Assert.Contains("only the state and the warehouse", (await Err($"UPDATE {IS.Table} SET {change} WHERE {IS.ItemId} = '{lotItem.Id}'")).Message ?? "x" + change);
    }

    [PostgresFact]
    public async Task A_serial_item_on_a_decimal_unit_can_still_be_changed_in_ways_that_do_not_touch_the_unit_or_the_serial_flag()
    {
        await PrepareAdjustments();
        var kg = await Item("KGLEGACY", Kg);
        // a legacy serial item (possible before the rule existed): planted with the trigger disabled
        await Sql($"ALTER TABLE {I.Table} DISABLE TRIGGER USER; UPDATE {I.Table} SET {I.IsSerial} = true, {I.Revision} = {I.Revision} + 1 WHERE {I.Id} = '{kg.Id}'; ALTER TABLE {I.Table} ENABLE TRIGGER USER");
        Assert.Null((await Err($"UPDATE {I.Table} SET {I.NameEn} = 'Renamed', {I.Revision} = {I.Revision} + 1 WHERE {I.Id} = '{kg.Id}'")).State);
        var off = Ok(await Inv.SetItemActiveAsync(Admin.Id, Company.Id, kg.Id, (await Inv.GetItemAsync(Company.Id, kg.Id))!.Revision, false));
        Assert.False(off.IsActive);   // the activity path ends in a result, never an unmapped PostgreSQL exception
        var back = Ok(await Inv.SetItemActiveAsync(Admin.Id, Company.Id, kg.Id, (await Inv.GetItemAsync(Company.Id, kg.Id))!.Revision, true));
        Assert.True(back.IsActive);
        // L-6: moving a serial item to a decimal base unit, or switching the flag on, is refused for raw SQL (the base-unit-change branch of the trigger)
        var pcs = await Item("PCSSER", Pcs, serial: true);
        Assert.Contains("serial_item_needs_whole_unit", (await Err($"UPDATE {I.Table} SET {I.BaseUnitId} = '{Kg.Id}', {I.Revision} = {I.Revision} + 1 WHERE {I.Id} = '{pcs.Id}'")).Message);
        // but switching the flag on again after it was off, or an unrelated item with a decimal unit, is still refused
        await Sql($"ALTER TABLE {I.Table} DISABLE TRIGGER USER; UPDATE {I.Table} SET {I.IsSerial} = false, {I.Revision} = {I.Revision} + 1 WHERE {I.Id} = '{kg.Id}'; ALTER TABLE {I.Table} ENABLE TRIGGER USER");
        Assert.Contains("serial_item_needs_whole_unit", (await Err($"UPDATE {I.Table} SET {I.IsSerial} = true, {I.Revision} = {I.Revision} + 1 WHERE {I.Id} = '{kg.Id}'")).Message);
    }

    [PostgresFact]
    public async Task The_item_trigger_refuses_a_serial_item_with_a_base_unit_that_has_decimals_for_raw_sql_too()
    {
        await PrepareAdjustments();
        var kg = await Item("KGITEM", Kg);
        var created = await Err($"INSERT INTO {I.Table} SELECT * FROM {I.Table} WHERE {I.Id} = '{kg.Id}' LIMIT 0");   // sanity: the statement shape is valid
        Assert.Null(created.State);
        Assert.Contains("serial_item_needs_whole_unit", (await Err($"UPDATE {I.Table} SET {I.IsSerial} = true, {I.Revision} = {I.Revision} + 1 WHERE {I.Id} = '{kg.Id}'")).Message);
        // an INSERT of a serial item on a unit with decimals: a copy of an existing item row with another id and code
        var copy = $"CREATE TEMP TABLE hasm_item AS SELECT * FROM {I.Table} WHERE {I.Id} = '{kg.Id}'; UPDATE hasm_item SET {I.Id} = gen_random_uuid(), {I.Code} = 'KGCOPY', {I.IsSerial} = true; INSERT INTO {I.Table} SELECT * FROM hasm_item";
        Assert.Contains("serial_item_needs_whole_unit", (await Err(copy)).Message);
        var pcs = await Item("PCSITEM", Pcs);
        Assert.Null((await Err($"UPDATE {I.Table} SET {I.IsSerial} = true, {I.Revision} = {I.Revision} + 1 WHERE {I.Id} = '{pcs.Id}'")).State);
    }

    [PostgresFact]
    public async Task The_item_trigger_refuses_switching_a_flag_on_with_stock_an_open_document_or_the_negative_stock_flag_for_raw_sql_too()
    {
        await PrepareAdjustments();
        await Receive(Fifo, 2m, 20m);
        Assert.Contains("tracking_change_item_has_stock", (await Err($"UPDATE {I.Table} SET {I.IsLot} = true, {I.Revision} = {I.Revision} + 1 WHERE {I.Id} = '{Fifo.Id}'")).Message);
        var draft = await Draft(Receipt(W1, "2026-03-10", L(Avg2)));
        Assert.Contains("tracking_change_item_in_use", (await Err($"UPDATE {I.Table} SET {I.HasExpiry} = true, {I.Revision} = {I.Revision} + 1 WHERE {I.Id} = '{Avg2.Id}'")).Message);        // Draft
        var sub = Ok(await Docs.SubmitAsync(Admin.Id, Company.Id, draft.Id, draft.Revision));
        Assert.Contains("tracking_change_item_in_use", (await Err($"UPDATE {I.Table} SET {I.HasExpiry} = true, {I.Revision} = {I.Revision} + 1 WHERE {I.Id} = '{Avg2.Id}'")).Message);        // Submitted
        Ok(await Docs.ApproveAsync((await Approver()).Id, Company.Id, draft.Id, sub.Revision));
        Assert.Contains("tracking_change_item_in_use", (await Err($"UPDATE {I.Table} SET {I.HasExpiry} = true, {I.Revision} = {I.Revision} + 1 WHERE {I.Id} = '{Avg2.Id}'")).Message);        // Approved, not executed
        var take = Ok(await Takes.CreateAsync(Admin.Id, Company.Id, new StocktakeInput(W1.Id, CountDate, "T", null, [C(Avg, Pcs, 0m)])));
        Assert.Contains("tracking_change_item_in_use", (await Err($"UPDATE {I.Table} SET {I.IsLot} = true, {I.Revision} = {I.Revision} + 1 WHERE {I.Id} = '{Avg.Id}'")).Message);              // Draft stocktake
        Ok(await Takes.SubmitAsync(Admin.Id, Company.Id, take.Id, take.Revision));
        Assert.Contains("tracking_change_item_in_use", (await Err($"UPDATE {I.Table} SET {I.IsLot} = true, {I.Revision} = {I.Revision} + 1 WHERE {I.Id} = '{Avg.Id}'")).Message);              // Submitted stocktake
        var adj = await ApprovedTake(W1, C(Fifo2, Pcs, 3m));
        Ok(await Generate(adj));                                                                                                                                                         // generated, not posted
        Assert.Contains("tracking_change_item_in_use", (await Err($"UPDATE {I.Table} SET {I.IsLot} = true, {I.Revision} = {I.Revision} + 1 WHERE {I.Id} = '{Fifo2.Id}'")).Message);
        // the negative-stock flag: the LATEST row decides
        await Sql($"INSERT INTO {NF.Table} ({NF.ItemId}, {NF.Eligible}, {NF.Note}, {NF.ChangedBy}, {NF.ChangedAtUtc}) VALUES ('{Avg2.Id}', true, 'n', '{Admin.Id}', now())");
        Assert.Contains("tracking_change_item_negative_eligible", (await Err($"UPDATE {I.Table} SET {I.IsLot} = true, {I.Revision} = {I.Revision} + 1 WHERE {I.Id} = '{Avg2.Id}'")).Message);
        // nothing else is blocked: a flag-free edit passes with stock and open documents, and a clean item switches on
        Assert.Null((await Err($"UPDATE {I.Table} SET {I.NameEn} = 'Renamed', {I.Revision} = {I.Revision} + 1 WHERE {I.Id} = '{Fifo.Id}'")).State);
        await Sql($"INSERT INTO {NF.Table} ({NF.ItemId}, {NF.Eligible}, {NF.Note}, {NF.ChangedBy}, {NF.ChangedAtUtc}) VALUES ('{KgAvg.Id}', true, 'n', '{Admin.Id}', now())");
        await Sql($"INSERT INTO {NF.Table} ({NF.ItemId}, {NF.Eligible}, {NF.Note}, {NF.ChangedBy}, {NF.ChangedAtUtc}) VALUES ('{KgAvg.Id}', false, 'n', '{Admin.Id}', now())");   // set, then cleared: the LATEST row decides
        Assert.Null((await Err($"UPDATE {I.Table} SET {I.IsLot} = true, {I.Revision} = {I.Revision} + 1 WHERE {I.Id} = '{KgAvg.Id}'")).State);
    }

    [PostgresFact]
    public async Task The_item_trigger_refuses_switching_a_flag_off_while_an_open_document_names_the_item()
    {
        await PrepareAdjustments();
        var item = await Item("TRK", Pcs, lot: true);
        Assert.Null((await Err($"UPDATE {I.Table} SET {I.IsLot} = false, {I.Revision} = {I.Revision} + 1 WHERE {I.Id} = '{item.Id}'")).State);                       // nothing open: allowed (and back on)
        await Flip(item, $"{I.IsLot} = true");
        // an open document of the tracked item: the service refuses tracked items on documents, so the line is planted with the item's flag temporarily off
        await Flip(item, $"{I.IsLot} = false");
        var draft = await Draft(Receipt(W1, "2026-03-10", L(item)));
        Assert.Contains("tracking_change_item_in_use", (await Err($"UPDATE {I.Table} SET {I.IsLot} = true, {I.Revision} = {I.Revision} + 1 WHERE {I.Id} = '{item.Id}'")).Message);   // on: refused (open document)
        // flag on through the trigger-disabled owner path, then OFF is refused while the document is open
        await Sql($"ALTER TABLE {I.Table} DISABLE TRIGGER USER; UPDATE {I.Table} SET {I.IsLot} = true, {I.Revision} = {I.Revision} + 1 WHERE {I.Id} = '{item.Id}'; ALTER TABLE {I.Table} ENABLE TRIGGER USER");
        Assert.Contains("tracking_change_item_in_use", (await Err($"UPDATE {I.Table} SET {I.IsLot} = false, {I.Revision} = {I.Revision} + 1 WHERE {I.Id} = '{item.Id}'")).Message);
        Ok(await Docs.CancelAsync(Admin.Id, Company.Id, draft.Id, draft.Revision, "not needed"));
        Assert.Null((await Err($"UPDATE {I.Table} SET {I.IsLot} = false, {I.Revision} = {I.Revision} + 1 WHERE {I.Id} = '{item.Id}'")).State);                       // closed: allowed
    }

    [PostgresFact]
    public async Task A_flag_switch_waits_for_a_posting_that_holds_the_item_and_then_sees_the_document_it_created()
    {
        await PrepareAdjustments();
        var item = await Item("RACE", Pcs);
        await using var holder = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await holder.OpenAsync();
        await using var tx = await holder.BeginTransactionAsync();
        await using (var share = new NpgsqlCommand($"SELECT 1 FROM {I.Table} WHERE {I.Id} = '{item.Id}' FOR SHARE", holder, tx)) await share.ExecuteScalarAsync();   // what every document path takes before it writes
        var flip = Err($"UPDATE {I.Table} SET {I.IsLot} = true, {I.Revision} = {I.Revision} + 1 WHERE {I.Id} = '{item.Id}'");                                               // starts while the share lock is held
        await Task.Delay(700);
        Assert.False(flip.IsCompleted, "the flag switch must wait for the holder of the item row");
        var doc = await Draft(Receipt(W1, "2026-03-10", L(item)));                                                                                                           // the document appears while the switch waits (FOR SHARE is compatible)
        await tx.CommitAsync();
        var (_, message) = await flip;
        Assert.Contains("tracking_change_item_in_use", message);                                                                                                             // the trigger evaluated AFTER the lock: it sees the committed document
        Assert.False((await Inv.GetItemAsync(Company.Id, item.Id))!.IsLot);
        Ok(await Docs.CancelAsync(Admin.Id, Company.Id, doc.Id, doc.Revision, "not needed"));
        Assert.Null((await Err($"UPDATE {I.Table} SET {I.IsLot} = true, {I.Revision} = {I.Revision} + 1 WHERE {I.Id} = '{item.Id}'")).State);
    }
}
