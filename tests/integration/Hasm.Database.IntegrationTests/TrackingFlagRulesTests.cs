using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory;
using I = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Item;
using NF = Hasm.Infrastructure.CompanyDatabase.CompanySchema.NegativeStockItemFlag;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.8C slice S1a (design 5.1, T6 and T10, owner decisions D-219 and D-256; no migration, nothing activated): the shared tracking flag rule of the item writers and the read-only CQ-15 pre-check, against real PostgreSQL.
/// A serial item needs a base unit without decimals; switching a flag ON is refused while the item holds stock, sits on an open stock document, stocktake (also an approved one whose adjustment is not generated) or has the
/// negative-stock eligibility flag; switching OFF and unrelated edits stay allowed; the three writers (create, update, import creation function) meet the same rule; <c>tracked_item_not_supported_yet</c> is untouched.
/// </summary>
public class TrackingFlagRulesTests : StockAdjustmentTestBase
{
    private ItemInput Same(ItemView i, bool? lot = null, bool? serial = null, bool? expiry = null, string? name = null) =>
        new(i.Code, i.NameAr, name ?? i.NameEn, i.ItemType, i.GroupId, i.BaseUnitId, i.PurchaseUnitId, i.SalesUnitId, lot ?? i.IsLot, serial ?? i.IsSerial, expiry ?? i.HasExpiry, i.Notes, [.. i.AlternateUnits.Select(a => new ItemUnitInput(a.UnitId, a.Factor))]);
    private Task<ConfigResult<ItemView>> Update(ItemView i, ItemInput input) => Inv.UpdateItemAsync(Admin.Id, Company.Id, i.Id, i.Revision, input);
    private async Task<ItemView> Fresh(ItemView i) => (await Inv.GetItemAsync(Company.Id, i.Id))!;
    private async Task<StocktakeView> NewTake(ItemView item, decimal qty) => Ok(await Takes.CreateAsync(Admin.Id, Company.Id, new StocktakeInput(W1.Id, CountDate, "T", null, [C(item, Pcs, qty)])));
    private static void Conflict<T>(ConfigResult<T> r, string code) => Assert.Equal((ConfigStatus.Conflict, code), (r.Status, r.Code));

    [PostgresFact]
    public async Task A_serial_item_needs_a_base_unit_without_decimals_on_create_and_update_and_the_other_flags_do_not()
    {
        await PrepareAdjustments();
        var group = (await Inv.ListGroupsAsync(Company.Id)).First();
        ItemInput New(string code, UnitView unit, bool lot, bool serial, bool expiry) => new(code, null, code, 1, group.Id, unit.Id, null, null, lot, serial, expiry, null, []);
        Invalid(await Inv.CreateItemAsync(Admin.Id, Company.Id, New("S-KG", Kg, false, true, false)), "isSerial", TrackingFlagCodes.SerialNeedsWholeUnit);
        Invalid(await Inv.CreateItemAsync(Admin.Id, Company.Id, New("S-BOX", Box, true, true, true)), "isSerial", TrackingFlagCodes.SerialNeedsWholeUnit);
        var serial = Ok(await Inv.CreateItemAsync(Admin.Id, Company.Id, New("S-PCS", Pcs, false, true, false)));        // whole base unit: accepted
        Assert.True(serial.IsSerial);
        Ok(await Inv.CreateItemAsync(Admin.Id, Company.Id, New("L-KG", Kg, true, false, true)));                       // lot and expiry accept decimals
        var plain = Ok(await Inv.CreateItemAsync(Admin.Id, Company.Id, New("P-KG", Kg, false, false, false)));
        Invalid(await Update(plain, Same(plain, serial: true)), "isSerial", TrackingFlagCodes.SerialNeedsWholeUnit);   // the update meets the same rule
        Assert.False((await Fresh(plain)).IsSerial);
    }

    [PostgresFact]
    public async Task Switching_a_flag_on_is_refused_while_the_item_holds_stock_in_any_warehouse_and_allowed_at_zero_stock_and_off_is_always_allowed()
    {
        await PrepareAdjustments();
        await Receive(Fifo, 4m, 40m, W2);                                                       // stock in ANY warehouse
        Conflict(await Update(Fifo, Same(Fifo, lot: true)), TrackingFlagCodes.ChangeItemHasStock);
        Conflict(await Update(Fifo, Same(Fifo, expiry: true)), TrackingFlagCodes.ChangeItemHasStock);
        Assert.False((await Fresh(Fifo)).IsLot);
        Ok(await Update(Fifo, Same(Fifo, name: "Renamed")));                                    // an edit that does not switch a flag on is not blocked by stock
        await IssueOf(Fifo, 4m, W2);                                                            // back to zero
        var on = Ok(await Update(await Fresh(Fifo), Same(Fifo, lot: true)));
        Assert.True(on.IsLot);
        var off = Ok(await Update(on, Same(on, lot: false)));                                   // off: allowed (no tracking balance exists yet)
        Assert.False(off.IsLot);
    }

    [PostgresFact]
    public async Task Switching_a_flag_on_is_refused_while_an_open_stock_document_or_stocktake_names_the_item_and_a_cancelled_one_does_not()
    {
        await PrepareAdjustments();
        var doc = await Draft(Receipt(W1, "2026-03-10", L(Avg2)));
        Conflict(await Update(Avg2, Same(Avg2, expiry: true)), TrackingFlagCodes.ChangeItemInUse);                 // a Draft document
        doc = Ok(await Docs.SubmitAsync(Admin.Id, Company.Id, doc.Id, doc.Revision));
        Assert.Equal(2, doc.Status);
        Conflict(await Update(Avg2, Same(Avg2, expiry: true)), TrackingFlagCodes.ChangeItemInUse);                 // a Submitted document
        Ok(await Docs.CancelAsync(Admin.Id, Company.Id, doc.Id, doc.Revision, "not needed"));
        var take = await NewTake(Avg, 0m);
        Conflict(await Update(Avg, Same(Avg, lot: true)), TrackingFlagCodes.ChangeItemInUse);                      // a Draft stocktake
        take = Ok(await Takes.SubmitAsync(Admin.Id, Company.Id, take.Id, take.Revision));
        Assert.Equal(2, take.Status);
        Conflict(await Update(Avg, Same(Avg, lot: true)), TrackingFlagCodes.ChangeItemInUse);                      // a Submitted stocktake
        var cancelled = Ok(await Takes.CancelAsync(Admin.Id, Company.Id, take.Id, take.Revision, "not needed"));
        Assert.Equal(5, cancelled.Status);
        Assert.True(Ok(await Update(Avg, Same(Avg, lot: true))).IsLot);                        // nothing open any more
        Assert.True(Ok(await Update(await Fresh(Avg2), Same(Avg2, expiry: true))).HasExpiry);
    }

    [PostgresFact]
    public async Task An_approved_stocktake_blocks_the_item_only_while_it_can_still_produce_an_adjustment_line_for_it()
    {
        await PrepareAdjustments();
        var withVariance = await ApprovedTake(W1, C(Avg2, Pcs, 2m));                             // counted 2, book 0: a non-zero variance
        Assert.Equal(3, withVariance.Status);
        Assert.Null(withVariance.AdjustmentId);
        Conflict(await Update(Avg2, Same(Avg2, serial: true)), TrackingFlagCodes.ChangeItemInUse);
        var matching = await ApprovedTake(W1, C(Avg, Pcs, 0m));                                  // counted 0, book 0: no adjustment can ever be generated (no_variance)
        Assert.Equal(3, matching.Status);
        Fails(await Adj.GenerateAsync(Admin.Id, Company.Id, matching.Id, matching.Revision), ConfigStatus.Conflict, "no_variance");
        Assert.True(Ok(await Update(Avg, Same(Avg, lot: true))).IsLot);                         // must not refuse the item for ever
    }

    [PostgresFact]
    public async Task An_approved_stock_document_that_is_not_executed_yet_blocks_the_item()
    {
        await PrepareAdjustments();
        var d = await Draft(Receipt(W1, "2026-03-10", L(Avg2)));
        var sub = Ok(await Docs.SubmitAsync(Admin.Id, Company.Id, d.Id, d.Revision));
        var approved = Ok(await Docs.ApproveAsync((await Approver()).Id, Company.Id, d.Id, sub.Revision));
        Assert.Equal(3, approved.Status);
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {CompanySchema.StockPosting.Table} WHERE {CompanySchema.StockPosting.DocumentId} = '{d.Id}'"));   // approved, not executed
        Conflict(await Update(Avg2, Same(Avg2, expiry: true)), TrackingFlagCodes.ChangeItemInUse);
    }

    [PostgresFact]
    public async Task A_generated_stock_adjustment_that_is_not_posted_yet_blocks_the_item()
    {
        await PrepareAdjustments();
        var take = await ApprovedTake(W1, C(Avg2, Pcs, 3m));
        Ok(await Generate(take));                                                                // generated, not posted
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {CompanySchema.StockAdjustmentPosting.Table}"));
        Conflict(await Update(Avg2, Same(Avg2, lot: true)), TrackingFlagCodes.ChangeItemInUse);
    }

    [PostgresFact]
    public async Task Switching_a_flag_off_is_refused_while_an_open_document_names_the_item_and_allowed_once_it_is_closed()
    {
        await PrepareAdjustments();
        var doc = await Draft(Receipt(W1, "2026-03-10", L(Avg2)));
        // the item is switched on by the trigger-disabled owner path (the service refuses to switch ON with an open document), so that the OFF rule meets an open document
        await Sql($"ALTER TABLE {I.Table} DISABLE TRIGGER USER; UPDATE {I.Table} SET {I.IsLot} = true, {I.Revision} = {I.Revision} + 1 WHERE {I.Id} = '{Avg2.Id}'; ALTER TABLE {I.Table} ENABLE TRIGGER USER");
        var tracked = await Fresh(Avg2);
        Assert.True(tracked.IsLot);
        Conflict(await Update(tracked, Same(tracked, lot: false)), TrackingFlagCodes.ChangeItemInUse);              // design T10: OFF is refused with an open document
        Ok(await Update(tracked, Same(tracked, name: "Renamed")));                                                    // an edit that does not switch a flag is not blocked
        Ok(await Docs.CancelAsync(Admin.Id, Company.Id, doc.Id, doc.Revision, "not needed"));
        Assert.False(Ok(await Update(await Fresh(Avg2), Same(await Fresh(Avg2), lot: false))).IsLot);                // closed: allowed
    }

    [PostgresFact]
    public async Task Switching_a_flag_on_is_refused_while_the_negative_stock_eligibility_flag_is_set_and_allowed_once_it_was_cleared()
    {
        await PrepareAdjustments();
        await Sql($"INSERT INTO {NF.Table} ({NF.ItemId}, {NF.Eligible}, {NF.Note}, {NF.ChangedBy}, {NF.ChangedAtUtc}) VALUES ('{Avg.Id}', true, 'n', '{Admin.Id}', now())");
        Conflict(await Update(Avg, Same(Avg, lot: true)), TrackingFlagCodes.ChangeNegativeEligible);
        await Sql($"INSERT INTO {NF.Table} ({NF.ItemId}, {NF.Eligible}, {NF.Note}, {NF.ChangedBy}, {NF.ChangedAtUtc}) VALUES ('{Avg.Id}', false, 'n', '{Admin.Id}', now())");   // the LATEST row decides
        Assert.True(Ok(await Update(Avg, Same(Avg, lot: true))).IsLot);
    }

    [PostgresFact]
    public async Task The_pre_check_lists_exactly_the_tracked_items_that_hold_stock_and_writes_nothing()
    {
        await PrepareAdjustments();
        await Receive(Fifo, 3m, 30m); await Receive(Avg, 2m, 20m, W2); await Receive(Avg, 1m, 10m, W1);
        await Receive(Fifo2, 2m, 20m); await IssueOf(Fifo2, 2m);                                 // a position row that went back to zero
        // items that were tracked BEFORE they got stock (the state that exists in a company today): the flags are flipped with the item triggers disabled, because the service and (since migration 0054) the item trigger refuse this
        var raw = await Raw($"ALTER TABLE {I.Table} DISABLE TRIGGER USER", $"UPDATE {I.Table} SET {I.IsLot} = true, {I.Revision} = {I.Revision} + 1 WHERE {I.Id} = '{Fifo.Id}'", $"UPDATE {I.Table} SET {I.IsSerial} = true, {I.HasExpiry} = true, {I.Revision} = {I.Revision} + 1 WHERE {I.Id} = '{Avg.Id}'", $"UPDATE {I.Table} SET {I.IsLot} = true, {I.Revision} = {I.Revision} + 1 WHERE {I.Id} = '{Avg2.Id}'", $"UPDATE {I.Table} SET {I.IsLot} = true, {I.Revision} = {I.Revision} + 1 WHERE {I.Id} = '{Fifo2.Id}'", $"ALTER TABLE {I.Table} ENABLE TRIGGER USER");
        Assert.Null(raw);
        var audit = await Sql<long>($"SELECT count(*) FROM {CompanySchema.BusinessAudit.Table}");
        var page = await Page();
        Assert.Equal(2L, page.Total);
        Assert.Equal(["AVG1", "FIFO1"], page.Items.Select(i => i.Code));                          // Avg2 is tracked without any position, Fifo2 is tracked with a zero position
        var avg = page.Items.Single(i => i.Code == "AVG1");
        Assert.Equal((false, true, true, 2, 3m), (avg.IsLot, avg.IsSerial, avg.HasExpiry, avg.WarehouseCount, avg.BaseQuantity));
        Assert.Equal(audit, await Sql<long>($"SELECT count(*) FROM {CompanySchema.BusinessAudit.Table}"));
        Assert.Single((await Page(0, 1)).Items);            // paged
        // the way out of the state (design CQ-15): switching the flags OFF is allowed while no tracking balance exists, and the item then disappears from the list
        var fifo = Ok(await Update(await Fresh(Fifo), Same(await Fresh(Fifo), lot: false)));
        Assert.False(fifo.IsLot);
        Assert.Equal(["AVG1"], (await Page()).Items.Select(i => i.Code));
    }

    [PostgresFact]
    public async Task A_tracked_item_still_cannot_be_moved_counted_or_costed_the_refusal_is_untouched()
    {
        await PrepareAdjustments();
        var tracked = Lot;                                                                       // created tracked (lot) by the shared fixture, no stock
        var refusedDoc = await Docs.CreateAsync(Admin.Id, Company.Id, Receipt(W1, "2026-03-10", L(tracked)));
        Assert.Contains(refusedDoc.Fields ?? [], f => f.Code == "tracked_item_not_supported_yet");
        var ex = await Refused(() => Receive(tracked, 1m, 10m));
        Assert.Equal("tracked_item_not_supported_yet", ex.Code);
    }

    private Task<CompanyInventoryService.TrackedStockedItemPage> Page(int offset = 0, int limit = 50) => Inv.ListTrackedItemsWithStockAsync(Company.Id, offset, limit);
}
