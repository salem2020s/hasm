using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Costing;
using Hasm.Infrastructure.Inventory;
using PO =Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostPosition;
using EN = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostEntry;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// B2-QA-2 (LB-NEXT-2, P-QA): after a seeded pseudo-random sequence of receipts, issues and transfers through the existing costing engine entry points
/// (<c>ReceiveAsync</c>, <c>IssueAsync</c>, <c>TransferAsync</c>) the ledger reconciliation is empty and the on-hand quantity per item and warehouse equals the signed
/// sum of the cost entries (and an independent in-test model). Uses only existing test support. LOCAL EVIDENCE only.
/// </summary>
public class StockLedgerReconcileInvariantTests : CostingTestBase
{
    private const int Seed = 20261215;

    private async Task<decimal> EntrySum(ItemView item, WarehouseView wh) =>
        await Sql<decimal>($"SELECT coalesce(sum(e.{EN.Direction} * e.{EN.Quantity}), 0) FROM {EN.Table} e JOIN {PO.Table} p ON p.{PO.Id} = e.{EN.PositionId} WHERE p.{PO.ItemId} = '{item.Id}' AND p.{PO.WarehouseId} = '{wh.Id}'");

    private async Task<Dictionary<(Guid, Guid), decimal>> RunSequence(int steps)
    {
        Console.WriteLine($"StockLedgerReconcileInvariant seed={Seed} steps={steps}");
        var rnd = new Random(Seed);
        var items = new[] { Fifo, Avg };
        var whs = new[] { W1, W2 };
        var model = new Dictionary<(Guid, Guid), decimal>();
        decimal M(ItemView i, WarehouseView w) => model.GetValueOrDefault((i.Id, w.Id));
        for (var s = 0; s < steps; s++)
        {
            var item = items[rnd.Next(items.Length)];
            var wh = whs[rnd.Next(2)];
            var other = wh == W1 ? W2 : W1;
            var kind = rnd.Next(3);
            var onHand = M(item, wh);
            if (kind == 0 || onHand == 0)
            {
                var q = rnd.Next(1, 20);
                await Receive(item, q, q * rnd.Next(1, 50) + rnd.Next(0, 100) / 100m, wh);
                model[(item.Id, wh.Id)] = onHand + q;
            }
            else if (kind == 1)
            {
                var q = rnd.Next(1, (int)onHand + 1);
                await IssueOf(item, q, wh);
                model[(item.Id, wh.Id)] = onHand - q;
            }
            else
            {
                var q = rnd.Next(1, (int)onHand + 1);
                await Move(item, q, wh, other);
                model[(item.Id, wh.Id)] = onHand - q;
                model[(item.Id, other.Id)] = M(item, other) + q;
            }
        }
        return model;
    }

    [PostgresFact]
    public async Task A_seeded_random_sequence_of_receipts_issues_and_transfers_leaves_the_ledger_reconciled_and_on_hand_equal_to_the_signed_entry_sum()
    {
        await PrepareCosting();
        var model = await RunSequence(60);
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        foreach (var item in new[] { Fifo, Avg })
            foreach (var wh in new[] { W1, W2 })
            {
                var expected = model.GetValueOrDefault((item.Id, wh.Id));
                var entries = await EntrySum(item, wh);
                var position = (await Cost.GetPositionAsync(Company.Id, item.Id, wh.Id))?.Quantity ?? 0m;
                Assert.Equal(expected, entries);
                Assert.Equal(entries, position);
            }
    }

    [PostgresFact]
    public async Task The_company_database_refuses_a_position_quantity_that_differs_from_the_signed_entry_sum_and_nothing_changes()
    {
        await PrepareCosting();
        var model = await RunSequence(20);
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        var target = model.First(k => k.Value > 0).Key;
        var item = target.Item1 == Fifo.Id ? Fifo : Avg;
        var wh = target.Item2 == W1.Id ? W1 : W2;
        var before = await EntrySum(item, wh);
        // the company database refuses it (trigger: a position advances by exactly one entry at a time), so the stored sum cannot be corrupted behind the engine
        var refused = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => Sql($"UPDATE {PO.Table} SET {PO.Quantity} = {PO.Quantity} + 1 WHERE {PO.ItemId} = '{item.Id}' AND {PO.WarehouseId} = '{wh.Id}'"));
        Assert.Equal("P0001", refused.SqlState);
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        Assert.Equal(before, (await Cost.GetPositionAsync(Company.Id, item.Id, wh.Id))!.Quantity);
    }

    [PostgresFact]
    public async Task Reconcile_reports_a_constructed_position_difference_when_the_trigger_is_bypassed_by_the_owner_harness()
    {
        await PrepareCosting();
        var model = await RunSequence(20);
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        var target = model.First(k => k.Value > 0).Key;
        var item = target.Item1 == Fifo.Id ? Fifo : Avg;
        var wh = target.Item2 == W1.Id ? W1 : W2;
        // test harness only: the owner role disables the user triggers of the position table, corrupts the quantity, and re-enables them
        await Sql($"ALTER TABLE {PO.Table} DISABLE TRIGGER USER");
        try
        {
            await Sql($"UPDATE {PO.Table} SET {PO.Quantity} = {PO.Quantity} + 1 WHERE {PO.ItemId} = '{item.Id}' AND {PO.WarehouseId} = '{wh.Id}'");
            var findings = await Cost.ReconcileAsync(Company.Id);
            Assert.NotEmpty(findings);
            Assert.Equal(await EntrySum(item, wh) + 1, (await Cost.GetPositionAsync(Company.Id, item.Id, wh.Id))!.Quantity);
        }
        finally
        {
            await Sql($"UPDATE {PO.Table} SET {PO.Quantity} = {PO.Quantity} - 1 WHERE {PO.ItemId} = '{item.Id}' AND {PO.WarehouseId} = '{wh.Id}'");
            await Sql($"ALTER TABLE {PO.Table} ENABLE TRIGGER USER");
        }
    }
}
