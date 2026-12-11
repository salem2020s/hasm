using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Inventory;

namespace Hasm.Database.IntegrationTests;

/// <summary>Phase 3.8E slice 1 (RR-1): the read-only inventory movement report over the costing ledger (no migration) against real PostgreSQL. Disposable cluster only.</summary>
public class StockMovementReportTests : StockBalanceTestBase
{
    private static StockMovementFilter M(Guid[] visible, string from, string to, Guid? item = null, Guid? wh = null, bool zero = false, string? search = null, int offset = 0, int limit = 50) =>
        new(DateOnly.Parse(from), DateOnly.Parse(to), item, null, wh, search, zero, visible, offset, limit);

    private static void Identity(StockMovementAmounts a)
    {
        Assert.Equal(a.OpeningQuantity + a.InQuantity - a.OutQuantity, a.ClosingQuantity);
        Assert.Equal(a.OpeningValue + a.InValue - a.OutValue, a.ClosingValue);
    }

    [PostgresFact]
    public async Task Opening_plus_incoming_minus_outgoing_equals_closing_with_inclusive_date_boundaries_and_equals_the_item_ledger_and_the_as_of_balance()
    {
        await PrepareBalances();
        Ok(await Post(await Approved(Receipt(W1, "2026-03-10", L(Fifo, Pcs, 10))), Amounts(100m)));
        Ok(await Post(await Approved(Receipt(W1, "2026-03-20", L(Fifo, Pcs, 10))), Amounts(150m)));
        Ok(await Post(await Approved(Issue(W1, "2026-03-25", L(Fifo, Pcs, 12)))));
        var all = new[] { W1.Id, W2.Id };
        var page = Ok(await BalMgmt.MovementAsync(Admin.Id, Company.Id, M(all, "2026-03-20", "2026-03-25", item: Fifo.Id)));
        var a = page.Rows.Single().Amounts;
        Assert.Equal((10m, 100m, 10m, 150m, 12m, 130m, 8m, 120m), (a.OpeningQuantity, a.OpeningValue, a.InQuantity, a.InValue, a.OutQuantity, a.OutValue, a.ClosingQuantity, a.ClosingValue));
        Identity(a);
        Assert.Equal((a, 1L), (page.Totals, page.Total));
        // the first day (a movement on it is inside) and the last day (a movement on it is inside) are inclusive
        var upToBefore = Ok(await BalMgmt.MovementAsync(Admin.Id, Company.Id, M(all, "2026-03-20", "2026-03-24", item: Fifo.Id))).Rows.Single().Amounts;
        Assert.Equal((10m, 10m, 0m), (upToBefore.InQuantity, upToBefore.ClosingQuantity - upToBefore.OpeningQuantity, upToBefore.OutQuantity));      // the issue of the 25th is not in a range ending on the 24th
        var startsAfter = Ok(await BalMgmt.MovementAsync(Admin.Id, Company.Id, M(all, "2026-03-21", "2026-03-25", item: Fifo.Id))).Rows.Single().Amounts;
        Assert.Equal((20m, 0m), (startsAfter.OpeningQuantity, startsAfter.InQuantity));                                                              // the receipt of the 20th is OPENING in a range starting on the 21st
        var oneDay = Ok(await BalMgmt.MovementAsync(Admin.Id, Company.Id, M(all, "2026-03-25", "2026-03-25", item: Fifo.Id))).Rows.Single().Amounts;
        Assert.Equal((20m, 250m, 0m, 12m, 130m, 8m, 120m), (oneDay.OpeningQuantity, oneDay.OpeningValue, oneDay.InQuantity, oneDay.OutQuantity, oneDay.OutValue, oneDay.ClosingQuantity, oneDay.ClosingValue));   // a one-day range includes the movement of that very day
        // the summary equals the detail (the item ledger of the same range) and its closing equals the balance as of the end date
        var ledger = Ok(await BalMgmt.LedgerAsync(Admin.Id, Company.Id, Fifo.Id, W1.Id, new DateOnly(2026, 3, 20), new DateOnly(2026, 3, 25), 0, 100));
        Assert.Equal((ledger.OpeningQuantity, ledger.OpeningValue, ledger.ClosingQuantity, ledger.ClosingValue), (a.OpeningQuantity, a.OpeningValue, a.ClosingQuantity, a.ClosingValue));
        Assert.Equal((ledger.Rows.Where(r => r.Direction > 0).Sum(r => r.Quantity), ledger.Rows.Where(r => r.Direction < 0).Sum(r => r.Quantity)), (a.InQuantity, a.OutQuantity));
        Assert.Equal((ledger.Rows.Where(r => r.Direction > 0).Sum(r => r.Amount), ledger.Rows.Where(r => r.Direction < 0).Sum(r => r.Amount)), (a.InValue, a.OutValue));
        var asOf = Ok(await BalMgmt.BalancesAsync(Admin.Id, Company.Id, F(all, item: Fifo.Id, asOf: new DateOnly(2026, 3, 25)))).Items.Single();
        Assert.Equal((asOf.Quantity, asOf.Value), (a.ClosingQuantity, a.ClosingValue));
        // a range before any movement has nothing; entries after the end date are ignored
        Assert.Equal(0L, Ok(await BalMgmt.MovementAsync(Admin.Id, Company.Id, M(all, "2026-01-01", "2026-03-09"))).Total);
    }

    [PostgresFact]
    public async Task Group_subtotals_and_the_grand_total_cover_every_matching_row_not_only_the_page_and_zero_rows_search_and_paging_work()
    {
        await PrepareBalances();
        Ok(await Post(await Approved(Receipt(W1, "2026-03-10", L(Fifo, Pcs, 10), L(Avg, Pcs, 4))), Amounts(100m, 40m)));
        Ok(await Post(await Approved(Receipt(W2, "2026-03-11", L(Fifo, Pcs, 5))), Amounts(75m)));
        Ok(await Post(await Approved(Issue(W1, "2026-03-12", L(Avg, Pcs, 4)))));
        var all = new[] { W1.Id, W2.Id };
        var full = Ok(await BalMgmt.MovementAsync(Admin.Id, Company.Id, M(all, "2026-03-01", "2026-03-31")));
        Assert.Equal(3L, full.Total);                                                                                                                // W1 Fifo, W1 Avg (received and issued inside the range, so it moved) and W2 Fifo
        var withZero = Ok(await BalMgmt.MovementAsync(Admin.Id, Company.Id, M(all, "2026-03-01", "2026-03-31", zero: true)));
        Assert.Equal(3L, withZero.Total);
        // a position that held stock before the range, moved nothing in it and holds none at its end is hidden unless zero rows are requested (Avg was received and emptied before the 13th)
        var late = Ok(await BalMgmt.MovementAsync(Admin.Id, Company.Id, M(all, "2026-03-13", "2026-03-31")));
        var lateZero = Ok(await BalMgmt.MovementAsync(Admin.Id, Company.Id, M(all, "2026-03-13", "2026-03-31", zero: true)));
        Assert.Equal((2L, 3L), (late.Total, lateZero.Total));
        Assert.Contains(lateZero.Rows, r => r.ItemId == Avg.Id && r.Amounts == new StockMovementAmounts(0, 0, 0, 0, 0, 0, 0, 0));
        foreach (var r in withZero.Rows) Identity(r.Amounts);
        var paged = Ok(await BalMgmt.MovementAsync(Admin.Id, Company.Id, M(all, "2026-03-01", "2026-03-31", zero: true, offset: 1, limit: 1)));
        Assert.Equal((withZero.Total, 1), (paged.Total, paged.Rows.Count));
        Assert.Equal(withZero.Totals, paged.Totals);                                                                                                 // paging never changes the totals or the subtotals
        Assert.Equal(withZero.Groups, paged.Groups);
        Assert.Equal(withZero.Rows.Sum(r => r.Amounts.ClosingValue), withZero.Totals.ClosingValue);
        Assert.Equal(withZero.Rows.Sum(r => r.Amounts.InQuantity), withZero.Groups.Sum(g => g.Totals.InQuantity));
        Assert.Equal(withZero.Totals.ClosingValue, withZero.Groups.Sum(g => g.Totals.ClosingValue));
        Identity(withZero.Totals);
        Assert.All(withZero.Groups, g => Identity(g.Totals));
        Assert.Equal(0L, Ok(await BalMgmt.MovementAsync(Admin.Id, Company.Id, M(all, "2026-03-01", "2026-03-31", zero: true, search: "%"))).Total);   // a wildcard is a literal
        Assert.Equal(1L, Ok(await BalMgmt.MovementAsync(Admin.Id, Company.Id, M(all, "2026-03-01", "2026-03-31", zero: true, search: "FIFO", wh: W2.Id))).Total);
        Invalid(await BalMgmt.MovementAsync(Admin.Id, Company.Id, M(all, "2026-03-31", "2026-03-01")), "to", "invalid_range");
    }

    [PostgresFact]
    public async Task Subtotals_and_the_grand_total_are_unit_aware_a_quantity_subtotal_has_a_unit_only_when_every_contributing_item_shares_it()
    {
        await PrepareBalances();
        Ok(await Post(await Approved(Receipt(W1, "2026-03-10", L(Fifo, Pcs, 10), L(Fifo2, Pcs, 2), L(Avg, Pcs, 4), L(KgAvg, Kg, 3))), Amounts(100m, 20m, 40m, 30m)));
        var all = new[] { W1.Id, W2.Id };
        var page = Ok(await BalMgmt.MovementAsync(Admin.Id, Company.Id, M(all, "2026-03-01", "2026-03-31")));
        Assert.Equal("PCS", page.Groups.Single(g => g.Code == "FIFOG").UnitCode);                    // Pcs only
        Assert.Null(page.Groups.Single(g => g.Code == "AVGG").UnitCode);                            // Pcs + Kg: the summed quantity has no unit; its value is still the sum
        Assert.Equal(70m, page.Groups.Single(g => g.Code == "AVGG").Totals.ClosingValue);
        Assert.Null(page.TotalsUnitCode);                                                           // the grand total mixes units
        // narrowing the filter to one unit makes the grand total unit-aware again; a different unit likewise
        Assert.Equal("PCS", Ok(await BalMgmt.MovementAsync(Admin.Id, Company.Id, M(all, "2026-03-01", "2026-03-31", item: Fifo.Id))).TotalsUnitCode);
        Assert.Equal("KG", Ok(await BalMgmt.MovementAsync(Admin.Id, Company.Id, M(all, "2026-03-01", "2026-03-31", item: KgAvg.Id))).TotalsUnitCode);
        // no rows, no unit; paging never changes it
        Assert.Null(Ok(await BalMgmt.MovementAsync(Admin.Id, Company.Id, M(all, "2026-01-01", "2026-01-31"))).TotalsUnitCode);
        Assert.Equal(page.Groups, Ok(await BalMgmt.MovementAsync(Admin.Id, Company.Id, M(all, "2026-03-01", "2026-03-31", offset: 1, limit: 1))).Groups);
    }

    [PostgresFact]
    public async Task Warehouse_and_item_subtotals_cover_every_matching_row_not_only_the_page_and_hide_unauthorized_warehouses()
    {
        await PrepareBalances();
        Ok(await Post(await Approved(Receipt(W1, "2026-03-10", L(Fifo, Pcs, 10), L(Avg, Pcs, 4))), Amounts(100m, 40m)));
        Ok(await Post(await Approved(Receipt(W2, "2026-03-11", L(Fifo, Pcs, 5))), Amounts(75m)));
        var all = new[] { W1.Id, W2.Id };
        var full = Ok(await BalMgmt.MovementAsync(Admin.Id, Company.Id, M(all, "2026-03-01", "2026-03-31")));
        Assert.NotNull(full.Warehouses); Assert.NotNull(full.Items);
        Assert.Equal(full.Totals.ClosingValue, full.Warehouses!.Sum(w => w.Totals.ClosingValue));
        Assert.Equal(full.Totals.InQuantity, full.Warehouses!.Sum(w => w.Totals.InQuantity));
        Assert.All(full.Warehouses!, w => Identity(w.Totals));
        Assert.Equal(140m, full.Warehouses!.Single(w => w.WarehouseId == W1.Id).Totals.ClosingValue);
        var fifo = full.Items!.Single(i => i.ItemId == Fifo.Id);                                      // one item across both warehouses
        Assert.Equal((15m, 175m), (fifo.Totals.ClosingQuantity, fifo.Totals.ClosingValue));
        Assert.Equal(full.Rows.Where(r => r.ItemId == Fifo.Id).Sum(r => r.Amounts.ClosingValue), fifo.Totals.ClosingValue);
        // paging: subtotals of warehouses are unchanged; item subtotals only for items on the page, each complete
        var paged = Ok(await BalMgmt.MovementAsync(Admin.Id, Company.Id, M(all, "2026-03-01", "2026-03-31", offset: 0, limit: 1)));
        Assert.Equal(full.Warehouses, paged.Warehouses);
        Assert.Equal(paged.Rows.Select(r => r.ItemId).Distinct().OrderBy(x => x), paged.Items!.Select(i => i.ItemId).OrderBy(x => x));
        Assert.All(paged.Items!, i => Assert.Equal(full.Items!.Single(x => x.ItemId == i.ItemId), i));
        // an unauthorized warehouse contributes to no subtotal
        var (onlyW1, _) = await Member([PermissionCatalog.Codes.StockBalanceView], ScopeKind.Warehouse, W1.Id);
        var mine = Ok(await BalMgmt.MovementAsync(onlyW1.Id, Company.Id, M([], "2026-03-01", "2026-03-31")));
        Assert.Equal(W1.Id, mine.Warehouses!.Single().WarehouseId);
        Assert.Equal(10m, mine.Items!.Single(i => i.ItemId == Fifo.Id).Totals.ClosingQuantity);
    }

    [PostgresFact]
    public async Task Authorization_is_applied_inside_the_query_so_an_unauthorized_warehouse_contributes_to_no_row_subtotal_or_total_and_reading_changes_nothing()
    {
        await PrepareBalances();
        Ok(await Post(await Approved(Receipt(W1, "2026-03-10", L(Fifo, Pcs, 10))), Amounts(100m)));
        Ok(await Post(await Approved(Receipt(W2, "2026-03-10", L(Fifo, Pcs, 4))), Amounts(40m)));
        var (onlyW1, _) = await Member([PermissionCatalog.Codes.StockBalanceView], ScopeKind.Warehouse, W1.Id);
        var (nobody, _) = await Member([PermissionCatalog.Codes.StockDocsView], ScopeKind.Company, null);
        var mine = Ok(await BalMgmt.MovementAsync(onlyW1.Id, Company.Id, M([], "2026-03-01", "2026-03-31")));
        Assert.Equal((1L, 10m, 100m), (mine.Total, mine.Totals.ClosingQuantity, mine.Totals.ClosingValue));                                           // W2 is neither listed, counted nor summed
        Assert.Equal(10m, mine.Groups.Sum(g => g.Totals.InQuantity));
        var asked = Ok(await BalMgmt.MovementAsync(onlyW1.Id, Company.Id, M([], "2026-03-01", "2026-03-31", wh: W2.Id)));
        Assert.Equal((0L, 0m), (asked.Total, asked.Totals.ClosingValue));                                                                            // asking for a hidden warehouse reveals nothing
        Fails(await BalMgmt.MovementAsync(nobody.Id, Company.Id, M([], "2026-03-01", "2026-03-31")), ConfigStatus.Forbidden, "forbidden");
        var before = await Counts();
        var position = (await Cost.GetPositionAsync(Company.Id, Fifo.Id, W1.Id))!;
        await BalMgmt.MovementAsync(Admin.Id, Company.Id, M([], "2026-03-01", "2026-03-31"));
        Assert.Equal(before, await Counts());
        var after = (await Cost.GetPositionAsync(Company.Id, Fifo.Id, W1.Id))!;
        Assert.Equal((position.Quantity, position.Value), (after.Quantity, after.Value));                                                            // a report run changes no stored cost
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }
}

public class StockMovementReportApiTests : StockBalanceTestBase
{
    [PostgresFact]
    public async Task The_movement_endpoint_needs_authentication_validates_its_input_and_returns_only_visible_warehouses()
    {
        await StartApi();
        await PrepareBalances();
        Ok(await Post(await Approved(Receipt(W1, "2026-03-10", L(Fifo, Pcs, 10))), Amounts(100m)));
        Ok(await Post(await Approved(Receipt(W2, "2026-03-10", L(Fifo, Pcs, 4))), Amounts(40m)));
        const string Url = "/api/v1/company/stock-balances/movement";
        const string Range = "?from=2026-03-01&to=2026-03-31";
        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, Url + Range)).Status);
        var cookie = await SignIn(Admin);
        foreach (var bad in new[] { "", "?from=2026-03-01", "?to=2026-03-31", "?from=garbage&to=2026-03-31", "?from=2026-03-01&to=garbage", "?from=2026-03-31&to=2026-03-01", Range + "&warehouseId=garbage", Range + "&groupId=garbage", Range + "&itemId=garbage" })
            Assert.Equal(System.Net.HttpStatusCode.BadRequest, (await Send(HttpMethod.Get, Url + bad, cookie: cookie)).Status);
        var ok = await Send(HttpMethod.Get, Url + Range, cookie: cookie);
        Assert.Equal(System.Net.HttpStatusCode.OK, ok.Status);
        Assert.Equal((2, 140m, 14m), (ok.Json.GetProperty("rows").GetArrayLength(), ok.Json.GetProperty("totals").GetProperty("closingValue").GetDecimal(), ok.Json.GetProperty("totals").GetProperty("inQuantity").GetDecimal()));
        Assert.Equal(1, ok.Json.GetProperty("groups").GetArrayLength());
        // D1: the unit-aware subtotal contract (D-328) is part of the HTTP payload, not only of the service record: one item base unit (PCS) gives a unit code, never an undefined field
        Assert.Equal("PCS", ok.Json.GetProperty("totalsUnitCode").GetString());
        Assert.Equal("PCS", ok.Json.GetProperty("groups")[0].GetProperty("unitCode").GetString());
        Assert.Equal(2, ok.Json.GetProperty("warehouses").GetArrayLength());
        Assert.Equal(1, ok.Json.GetProperty("items").GetArrayLength());
        var (onlyW1, _) = await Member([PermissionCatalog.Codes.StockBalanceView], ScopeKind.Warehouse, W1.Id);
        var mine = await Send(HttpMethod.Get, Url + Range, cookie: await SignIn(onlyW1));
        Assert.Equal((1, 100m), (mine.Json.GetProperty("rows").GetArrayLength(), mine.Json.GetProperty("totals").GetProperty("closingValue").GetDecimal()));
        var (nobody, _) = await Member([PermissionCatalog.Codes.StockDocsView], ScopeKind.Company, null);
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, Url + Range, cookie: await SignIn(nobody))).Status);
    }
}
