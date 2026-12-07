using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Costing;
using Hasm.Infrastructure.Inventory;
using PO = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostPosition;
using OP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostOperation;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.8C S2.0 (design 5.2, T13, CT27, T9): the costing engine refuses a tracked item unless the caller opts in with the explicit, default-off flag, on every entry (receipt, issue, transfer, reversal,
/// position lock helper); an untracked item is unaffected either way; a refusal writes nothing. Nothing in production opts in. Disposable cluster only.
/// </summary>
public class TrackedEngineOptInTests : CostingTestBase
{
    private async Task<ItemView> TrackedItem()
    {
        await PrepareCosting("USD");
        await Sql(TrackingGateTestSupport.DisableReconciliationSql);   // S2b (0057): these S2.0 tests pin the ENGINE's opt-in with cost entries that carry no tracking rows; the S2b tests pin the commit-time reconciliation that refuses exactly that
        var group = Ok(await Inv.CreateGroupAsync(Admin.Id, Company.Id, new ItemGroupInput("TRKG", "x", "Trk", null, 2)));
        return Ok(await Inv.CreateItemAsync(Admin.Id, Company.Id, new ItemInput("TRK1", null, "TRK1", 1, group.Id, Pcs.Id, null, null, true, false, false, null, [])));
    }

    private Task Lock(ItemView t, bool accepted) =>
        new CompanyAuditedTransactions(Resolver, Audit, Clock).ExecuteAsync(Company.Id, async w => { await Cost.LockPositionsInWorkAsync(w, [(t.Id, W1.Id)], default, accepted); });

    [PostgresFact]
    public async Task Receipt_issue_transfer_and_lock_refuse_a_tracked_item_by_default_and_write_nothing()
    {
        var t = await TrackedItem();
        Assert.Equal("tracked_item_not_supported_yet", (await Refused(() => Receive(t, 1, 1m))).Code);
        Assert.Equal("tracked_item_not_supported_yet", (await Refused(() => IssueOf(t, 1))).Code);
        Assert.Equal("tracked_item_not_supported_yet", (await Refused(() => Move(t, 1))).Code);
        Assert.Equal("tracked_item_not_supported_yet", (await Refused(() => Lock(t, false))).Code);
        Assert.Equal(0L, await Count(OP.Table));
        Assert.Equal(0L, await Count(PO.Table));
    }

    [PostgresFact]
    public async Task An_explicit_false_flag_is_the_default_and_still_refuses()
    {
        var t = await TrackedItem();
        var req = new CostingReceiptRequest(Key("r"), D1, null, [new CostingReceiptLine(t.Id, W1.Id, 1, 1m)], false, null, TrackedItemsAccepted: false);
        Assert.Equal("tracked_item_not_supported_yet", (await Refused(() => Cost.ReceiveAsync(Company.Id, Admin.Id, req))).Code);
        Assert.Equal(0L, await Count(OP.Table));
    }

    [PostgresFact]
    public async Task The_opt_in_lets_a_tracked_item_through_every_entry_and_reversal_reaches_it_through_the_lock()
    {
        var t = await TrackedItem();
        var r = await Cost.ReceiveAsync(Company.Id, Admin.Id, new CostingReceiptRequest(Key("r"), D1, null, [new CostingReceiptLine(t.Id, W1.Id, 5, 5m)], TrackedItemsAccepted: true));
        Assert.Equal(5m, r.Lines[0].QuantityAfter);
        var key = Key("r");
        await Cost.ReceiveAsync(Company.Id, Admin.Id, new CostingReceiptRequest(key, D1, null, [new CostingReceiptLine(t.Id, W1.Id, 1, 1m)], TrackedItemsAccepted: true));
        // the same item without the opt-in is refused for every other entry, including the reversal
        Assert.Equal("tracked_item_not_supported_yet", (await Refused(() => Undo(key))).Code);
        Assert.Equal("tracked_item_not_supported_yet", (await Refused(() => IssueOf(t, 1))).Code);
        Assert.Equal("tracked_item_not_supported_yet", (await Refused(() => Move(t, 1))).Code);
        await Cost.ReverseAsync(Company.Id, Admin.Id, new CostingReversalRequest(Key("x"), key, D1, null, null, true));
        await Cost.IssueAsync(Company.Id, Admin.Id, new CostingIssueRequest(Key("i"), D1, null, [new CostingIssueLine(t.Id, W1.Id, 1)], TrackedItemsAccepted: true));
        await Cost.TransferAsync(Company.Id, Admin.Id, new CostingTransferRequest(Key("t"), D1, null, W1.Id, W2.Id, [new CostingTransferLine(t.Id, 1)], TrackedItemsAccepted: true));
        // the opted-in lock passes the item check; the helper is not a business mutation, so the audited transaction then reports the missing audit event (not a costing refusal)
        await Assert.ThrowsAsync<InvalidOperationException>(() => Lock(t, true));
    }

    [PostgresFact]
    public async Task An_untracked_item_is_unaffected_by_the_flag_in_both_states()
    {
        await PrepareCosting("USD");
        await Receive(Avg, 2, 2m);
        await Cost.ReceiveAsync(Company.Id, Admin.Id, new CostingReceiptRequest(Key("r"), D1, null, [new CostingReceiptLine(Avg.Id, W1.Id, 1, 1m)], TrackedItemsAccepted: true));
        Assert.Equal(3m, (await Pos(Avg)).Quantity);
        await AssertConsistent();
    }
}
