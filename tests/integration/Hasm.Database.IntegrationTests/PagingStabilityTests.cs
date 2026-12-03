using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Inventory;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// PAGINATION-1 slice 4a-1: deterministic ordering and page-boundary stability of the stock list queries that moved to the unified paging validator (stock balances, min-stock list, low-stock list, stock ledger).
/// Paging through the whole result with a small page size must return exactly the unpaged result: no row twice, none missing, the same order. Real PostgreSQL, disposable cluster only.
/// </summary>
public class PagingStabilityTests : MinStockTestBase
{
    private static readonly int[] Sizes = [1, 2, 3];

    private static async Task<List<T>> Walk<T>(int size, Func<int, int, Task<(IReadOnlyList<T> Items, long Total)>> page)
    {
        var all = new List<T>(); long total = -1;
        for (var offset = 0; ; offset += size)
        {
            var (items, t) = await page(offset, size);
            if (total >= 0) Assert.Equal(total, t);                                    // the total is the same on every page
            total = t;
            Assert.True(items.Count <= size);
            all.AddRange(items);
            if (items.Count < size) break;
            Assert.True(offset < 1000, "paging did not terminate");
        }
        Assert.Equal(total, all.Count);
        return all;
    }

    [PostgresFact]
    public async Task Stock_balances_and_the_min_stock_lists_page_without_gaps_or_repeats_in_one_stable_order()
    {
        await PrepareMinStock();
        // 5 items x 6 warehouses: every item ties on its own code across six warehouses, and the random ids are (all but certainly) in a different order than the codes,
        // so removing the item-code or warehouse-code key of any ORDER BY below changes the order and fails the explicit expected order (verified by mutation, see the PR).
        var whs = new List<WarehouseView> { W1, W2 };
        foreach (var code in new[] { "W3", "W4", "W5", "W6" }) whs.Add(await NewWarehouse(code));
        var items = new[] { Fifo, Fifo2, Avg, Avg2, KgAvg };
        foreach (var item in items)
            foreach (var wh in whs)
            {
                await Receive(item, 5m, 50m, wh);
                await SetMin(item, wh, 100m);                                          // every position is below its threshold: it is in the low-stock list too
            }
        var visible = whs.Select(w => w.Id).ToArray();
        var expected = items.OrderBy(i => i.Code, StringComparer.Ordinal).SelectMany(i => whs.OrderBy(w => w.Data.Code, StringComparer.Ordinal).Select(w => (ItemCode: i.Code, WarehouseCode: w.Data.Code))).ToList();
        Assert.Equal(30, expected.Count);

        var allBalances = Ok(await BalMgmt.BalancesAsync(Admin.Id, Company.Id, F(visible, limit: 200))).Items.Select(r => (r.ItemCode, r.WarehouseCode)).ToList();
        Assert.Equal(expected, allBalances);
        foreach (var size in Sizes)
            Assert.Equal(expected, (await Walk(size, async (o, l) => { var p = Ok(await BalMgmt.BalancesAsync(Admin.Id, Company.Id, F(visible, offset: o, limit: l))); return ((IReadOnlyList<StockBalanceRow>)p.Items, p.Total); })).Select(r => (r.ItemCode, r.WarehouseCode)).ToList());

        var allMin = Ok(await MinMgmt.ListAsync(Admin.Id, Company.Id, null, null, 0, 200)).Items.Select(r => (r.ItemCode, r.WarehouseCode)).ToList();
        Assert.Equal(expected, allMin);
        foreach (var size in Sizes)
            Assert.Equal(expected, (await Walk(size, async (o, l) => { var p = Ok(await MinMgmt.ListAsync(Admin.Id, Company.Id, null, null, o, l)); return ((IReadOnlyList<MinStockView>)p.Items, p.Total); })).Select(r => (r.ItemCode, r.WarehouseCode)).ToList());

        var allLow = Ok(await MinMgmt.LowStockAsync(Admin.Id, Company.Id, null, 0, 200)).Items.Select(r => (r.ItemCode, r.WarehouseCode)).ToList();
        Assert.Equal(expected, allLow);
        foreach (var size in Sizes)
            Assert.Equal(expected, (await Walk(size, async (o, l) => { var p = Ok(await MinMgmt.LowStockAsync(Admin.Id, Company.Id, null, o, l)); return ((IReadOnlyList<LowStockRow>)p.Items, p.Total); })).Select(r => (r.ItemCode, r.WarehouseCode)).ToList());
    }

    [PostgresFact]
    public async Task The_stock_ledger_orders_entries_on_the_same_date_by_their_sequence_and_pages_without_gaps_or_repeats()
    {
        await PrepareMinStock();
        for (var i = 0; i < 7; i++) await Receive(Fifo, 1m + i, 10m + i, W1, D1);     // seven entries on one effective date: the date ties, the sequence breaks the tie
        var full = Ok(await BalMgmt.LedgerAsync(Admin.Id, Company.Id, Fifo.Id, W1.Id, null, null, 0, 500));
        Assert.Equal(7, full.Rows.Count);
        Assert.Equal(full.Rows.Select(r => r.Seq).OrderBy(s => s).ToList(), full.Rows.Select(r => r.Seq).ToList());
        Assert.Equal(7, full.Rows.Select(r => r.Seq).Distinct().Count());
        foreach (var size in Sizes)
        {
            var walked = await Walk(size, async (o, l) => { var p = Ok(await BalMgmt.LedgerAsync(Admin.Id, Company.Id, Fifo.Id, W1.Id, null, null, o, l)); return ((IReadOnlyList<StockLedgerRow>)p.Rows, p.Total); });
            Assert.Equal(full.Rows.Select(r => r.Seq).ToList(), walked.Select(r => r.Seq).ToList());
        }
    }
}
