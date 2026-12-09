using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Costing;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.Ledger;
using Npgsql;
using G = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemGroup;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// PKG-FIN-04 (findings F-350 and F-121; D-464, owner decision OD-FIN-C option (a): refuse, nothing reclassified): a configuration save that changes how an item resolves its valuation method (company default, group
/// valuation, group parent, item group) is refused while the item has ANY cost position (also an empty one), a decided method may not become undecided while a goods item uses it, and a save that changes the resolved
/// inventory account (item group, group parent, accounting version) is refused while the item holds stock; a position back at zero quantity and value, an unchanged resolution, and the recovery of a frozen position are allowed.
/// Before the fix every one of the refused saves was accepted (the engine then refused the movements). Disposable PostgreSQL cluster only.
/// </summary>
public class InventoryPolicyGuardTests : StockPostingTestBase
{
    private AccountView Acc2 = null!;
    private ItemGroupView AvgGroup = null!, FifoGroup = null!, SubA = null!, SubF = null!, FifoB = null!;
    private ItemView SubAItem = null!, SubFItem = null!;

    /// <summary>Groups AVGG (average, account 1302), FIFOG (FIFO, default account 1301), sub-groups of both that inherit method and account, and a FIFO group FIFOB; Apple/Pear/Lot sit in G (default method: average, default account).</summary>
    private async Task PrepareGuard()
    {
        await PreparePosting();
        var tx = new CompanyAuditedTransactions(Resolver, Audit, Clock);
        var chart = new ChartOfAccountsService(Resolver, tx, new AccountUsageGuard(), new FinancialHistoryGuard(), Clock);
        Acc2 = Ok(await chart.CreateAsync(Admin.Id, Company.Id, new AccountInput("1302", null, "مخزون", "Inventory 2", "asset", null, false, null, null)));
        var groups = await Inv.ListGroupsAsync(Company.Id);
        AvgGroup = groups.Single(g => g.Code == "AVGG"); FifoGroup = groups.Single(g => g.Code == "FIFOG");
        Ok(await Acc.SaveAsync(Admin.Id, Company.Id, 1, new InventoryAccountingInput(StockAcc.Id, GoodsAcc.Id, CogsAcc.Id, [new(AvgGroup.Id, Acc2.Id)], null)));
        SubA = Ok(await Inv.CreateGroupAsync(Admin.Id, Company.Id, new ItemGroupInput("SUBA", "x", "Sub A", AvgGroup.Id, null)));
        SubF = Ok(await Inv.CreateGroupAsync(Admin.Id, Company.Id, new ItemGroupInput("SUBF", "x", "Sub F", FifoGroup.Id, null)));
        FifoB = Ok(await Inv.CreateGroupAsync(Admin.Id, Company.Id, new ItemGroupInput("FIFOB", "x", "Fifo B", null, 1)));
        SubAItem = NewItem("SUBA1", SubA); SubFItem = NewItem("SUBF1", SubF);
    }

    private ItemView NewItem(string code, ItemGroupView g) => Ok(Inv.CreateItemAsync(Admin.Id, Company.Id, new ItemInput(code, null, code, 1, g.Id, Pcs.Id, null, null, false, false, false, null, [])).GetAwaiter().GetResult());
    private async Task<ConfigResult<ItemView>> MoveItem(ItemView i, Guid group)
    {
        var cur = (await Inv.GetItemAsync(Company.Id, i.Id))!;
        return await Inv.UpdateItemAsync(Admin.Id, Company.Id, cur.Id, cur.Revision, new ItemInput(cur.Code, cur.NameAr, cur.NameEn, cur.ItemType, group, cur.BaseUnitId, cur.PurchaseUnitId, cur.SalesUnitId, cur.IsLot, cur.IsSerial, cur.HasExpiry, cur.Notes, []));
    }
    private async Task<ConfigResult<ItemGroupView>> EditGroup(ItemGroupView g, Guid? parent, int? valuation)
    {
        var cur = (await Inv.ListGroupsAsync(Company.Id)).Single(x => x.Id == g.Id);
        return await Inv.UpdateGroupAsync(Admin.Id, Company.Id, cur.Id, cur.Revision, new ItemGroupInput(cur.Code, cur.NameAr, cur.NameEn, parent, valuation));
    }
    private async Task<ConfigResult<InventorySettingsView>> SetDefault(int? method) => await Inv.SaveSettingsAsync(Admin.Id, Company.Id, (await Inv.GetSettingsAsync(Company.Id)).Revision, new InventorySettingsInput(method));
    private async Task<ConfigResult<InventoryAccountingView>> Remap(Guid group, Guid account)
    {
        var cur = await Acc.GetAsync(Company.Id);
        var groups = cur.GroupAccounts.Where(kv => kv.Key != group).Select(kv => new InventoryAccountingGroupInput(kv.Key, kv.Value)).Append(new(group, account)).ToList();
        return await Acc.SaveAsync(Admin.Id, Company.Id, cur.Version!.VersionNo, new InventoryAccountingInput(cur.DefaultInventoryAccountId, cur.ReceiptCounterAccountId, cur.IssueCounterAccountId, groups, null));
    }
    private async Task<int?> DefaultNow() => (await Inv.GetSettingsAsync(Company.Id)).DefaultValuation;
    private async Task<Guid> GroupOf(ItemView i) => (await Inv.GetItemAsync(Company.Id, i.Id))!.GroupId;

    // ------------------------------------------------------------------------------------------------ F-350: the valuation method

    [PostgresFact]
    public async Task The_company_default_method_cannot_change_while_an_item_that_uses_it_has_a_position_even_an_empty_one_and_may_change_without_positions()
    {
        await PrepareGuard();
        Ok(await SetDefault(2));                                                   // unchanged: nothing to refuse
        await Receive(Apple, 5, 50m);
        Fails(await SetDefault(1), ConfigStatus.Conflict, "valuation_policy_in_use");
        Assert.Equal(2, await DefaultNow());
        await IssueOf(Apple, 5);                                                   // the position is empty now (quantity 0, value 0): the engine still refuses a changed method, so the change is refused too
        Assert.Equal((0m, 0m), ((await Pos(Apple)).Quantity, (await Pos(Apple)).Value));
        Fails(await SetDefault(1), ConfigStatus.Conflict, "valuation_policy_in_use");
        Assert.Equal(2, await DefaultNow());
    }

    [PostgresFact]
    public async Task Without_any_position_the_default_and_group_methods_can_change_freely()
    {
        await PrepareGuard();
        Ok(await SetDefault(1));
        Ok(await EditGroup(FifoGroup, null, 2));
        Ok(await EditGroup(AvgGroup, null, 1));
        Assert.Equal(1, await DefaultNow());
    }

    [PostgresFact]
    public async Task A_group_method_change_is_refused_while_an_item_of_the_group_or_a_sub_group_has_a_position_and_allowed_for_a_group_without_positions()
    {
        await PrepareGuard();
        await Receive(Avg, 5, 50m);
        Fails(await EditGroup(AvgGroup, null, 1), ConfigStatus.Conflict, "valuation_policy_in_use");
        Assert.Equal(2, (await Inv.ListGroupsAsync(Company.Id)).Single(g => g.Id == AvgGroup.Id).Valuation);
        await Receive(SubAItem, 1, 10m);
        Ok(await EditGroup(FifoGroup, null, 2));                                   // no position under FIFOG: free
        // the sub-group inherits through AVGG: a change of AVGG reaches SUBA1 as well
        await IssueOf(Avg, 5);
        Fails(await EditGroup(AvgGroup, null, 1), ConfigStatus.Conflict, "valuation_policy_in_use");   // SUBA1 still has a position
    }

    [PostgresFact]
    public async Task A_group_reparent_that_changes_the_method_of_an_item_with_a_position_is_refused_and_one_that_keeps_it_is_allowed()
    {
        await PrepareGuard();
        await Receive(SubFItem, 3, 30m);                                           // SUBF inherits FIFO from FIFOG
        Fails(await EditGroup(SubF, AvgGroup.Id, null), ConfigStatus.Conflict, "valuation_policy_in_use");
        Assert.Equal(FifoGroup.Id, (await Inv.ListGroupsAsync(Company.Id)).Single(g => g.Id == SubF.Id).ParentId);
        Ok(await EditGroup(SubF, FifoB.Id, null));                                 // FIFO to FIFO, same account: allowed
    }

    [PostgresFact]
    public async Task An_item_group_change_that_changes_the_method_of_an_item_with_a_position_is_refused()
    {
        await PrepareGuard();
        await Receive(Fifo, 4, 40m);
        Fails(await MoveItem(Fifo, AvgGroup.Id), ConfigStatus.Conflict, "valuation_policy_in_use");
        Assert.Equal(FifoGroup.Id, await GroupOf(Fifo));
        Ok(await MoveItem(Fifo2, AvgGroup.Id));                                    // another item of the group, no position: free
    }

    [PostgresFact]
    public async Task A_decided_method_cannot_become_undecided_while_a_goods_item_uses_it()
    {
        await PrepareGuard();
        Fails(await SetDefault(null), ConfigStatus.Conflict, "valuation_method_unresolved");   // Apple, Pear and Lot resolve through the default (no position needed)
        Assert.Equal(2, await DefaultNow());
    }

    [PostgresFact]
    public async Task A_position_frozen_by_an_earlier_unguarded_change_can_be_recovered_by_restoring_the_old_method_and_nothing_else()
    {
        await PrepareGuard();
        await Receive(Avg, 5, 50m);
        await Sql($"UPDATE {G.Table} SET {G.Valuation} = 1, {G.Revision} = {G.Revision} + 1 WHERE {G.Id} = '{AvgGroup.Id}'");   // the change an older version accepted
        Assert.Equal("valuation_method_changed", (await Refused(() => IssueOf(Avg, 1))).Code);
        Ok(await EditGroup(AvgGroup, null, 2));                                    // back to the stored method: allowed
        await IssueOf(Avg, 1);
        await AssertConsistent();
    }

    // ------------------------------------------------------------------------------------------------ F-121: the inventory account

    [PostgresFact]
    public async Task An_item_group_change_that_changes_the_inventory_account_is_refused_while_the_item_holds_stock_and_allowed_at_zero_stock()
    {
        await PrepareGuard();
        await Receive(Apple, 5, 50m);                                              // G: average, default account 1301; AVGG: average, account 1302
        Fails(await MoveItem(Apple, AvgGroup.Id), ConfigStatus.Conflict, "inventory_account_change_item_has_stock");
        Assert.Equal(Apple.GroupId, await GroupOf(Apple));
        await IssueOf(Apple, 5);                                                   // back to zero quantity and value
        Ok(await MoveItem(Apple, AvgGroup.Id));
        Ok(await MoveItem(Pear, AvgGroup.Id));                                     // no position at all
    }

    [PostgresFact]
    public async Task A_group_reparent_that_changes_the_resolved_account_is_refused_with_stock_and_one_that_keeps_it_is_allowed()
    {
        await PrepareGuard();
        await Receive(SubAItem, 2, 20m);                                           // SUBA inherits average and account 1302 from AVGG
        Fails(await EditGroup(SubA, Apple.GroupId, null), ConfigStatus.Conflict, "inventory_account_change_item_has_stock");   // G: average, account 1301
        Assert.Equal(AvgGroup.Id, (await Inv.ListGroupsAsync(Company.Id)).Single(g => g.Id == SubA.Id).ParentId);
        await Receive(SubFItem, 2, 20m);
        Ok(await EditGroup(SubF, FifoB.Id, null));                                 // FIFO and account 1301 both before and after
    }

    [PostgresFact]
    public async Task An_accounting_version_that_remaps_a_group_with_stock_is_refused_and_one_for_a_group_at_zero_stock_is_allowed()
    {
        await PrepareGuard();
        await Receive(Avg, 5, 50m);
        Fails(await Remap(AvgGroup.Id, StockAcc.Id), ConfigStatus.Conflict, "inventory_account_change_item_has_stock");
        Assert.Equal(2, (await Acc.GetAsync(Company.Id)).Version!.VersionNo);
        // a mapping for a group nobody resolves through with stock is free (FIFOG: Fifo items hold none)
        Ok(await Remap(FifoGroup.Id, Acc2.Id));
        await Receive(Fifo, 1, 10m);
        Fails(await Remap(FifoGroup.Id, StockAcc.Id), ConfigStatus.Conflict, "inventory_account_change_item_has_stock");
        await IssueOf(Avg, 5);
        await IssueOf(Fifo, 1);                                                    // every position at zero quantity and value
        Ok(await Remap(AvgGroup.Id, StockAcc.Id));
        Assert.Equal(4, (await Acc.GetAsync(Company.Id)).Version!.VersionNo);
    }

    [PostgresFact]
    public async Task The_default_inventory_account_change_is_refused_while_an_item_that_uses_it_holds_stock()
    {
        await PrepareGuard();
        await Receive(Apple, 5, 50m);
        var cur = await Acc.GetAsync(Company.Id);
        var groups = cur.GroupAccounts.Select(kv => new InventoryAccountingGroupInput(kv.Key, kv.Value)).ToList();
        Fails(await Acc.SaveAsync(Admin.Id, Company.Id, cur.Version!.VersionNo, new InventoryAccountingInput(Acc2.Id, cur.ReceiptCounterAccountId, cur.IssueCounterAccountId, groups, null)), ConfigStatus.Conflict, "inventory_account_change_item_has_stock");
    }

    // ------------------------------------------------------------------------------------------------ the lock

    [PostgresFact]
    public async Task The_save_waits_for_the_lock_every_stock_posting_takes_first_so_a_receipt_cannot_commit_between_the_check_and_the_save()
    {
        await PrepareGuard();
        await using var holder = await Resolver.OpenAsync(Company.Id);
        await using var tx = await holder.BeginTransactionAsync();
        await using (var lk = new NpgsqlCommand("SELECT pg_advisory_xact_lock(@a, @b)", holder, tx))
        { lk.Parameters.AddWithValue("a", CompanyBranchService.LockKey1); lk.Parameters.AddWithValue("b", CompanyBranchService.LockKey2); await lk.ExecuteNonQueryAsync(); }
        var save = SetDefault(1);                                                  // no position: it would succeed at once without the lock
        await Task.Delay(1500);
        Assert.False(save.IsCompleted);
        await tx.RollbackAsync();
        Ok(await save.WaitAsync(TimeSpan.FromSeconds(30)));
    }

    [PostgresFact]
    public async Task The_accounting_mapping_save_waits_for_the_lock_every_stock_posting_takes_first()
    {
        await PrepareGuard();
        await using var holder = await Resolver.OpenAsync(Company.Id);
        await using var tx = await holder.BeginTransactionAsync();
        await using (var lk = new NpgsqlCommand("SELECT pg_advisory_xact_lock(@a, @b)", holder, tx))
        { lk.Parameters.AddWithValue("a", CompanyBranchService.LockKey1); lk.Parameters.AddWithValue("b", CompanyBranchService.LockKey2); await lk.ExecuteNonQueryAsync(); }
        var save = Remap(FifoGroup.Id, Acc2.Id);                                   // a group without stock: it would succeed at once without the lock
        await Task.Delay(1500);
        Assert.False(save.IsCompleted);
        await tx.RollbackAsync();
        Ok(await save.WaitAsync(TimeSpan.FromSeconds(30)));
    }

    [PostgresFact]
    public async Task An_item_group_change_takes_the_posting_lock_before_it_locks_the_item_row_so_it_cannot_deadlock_with_a_posting()
    {
        await PrepareGuard();
        var item = Apple;
        await using var poster = await Resolver.OpenAsync(Company.Id);
        await using var tx = await poster.BeginTransactionAsync();
        await using (var lk = new NpgsqlCommand("SELECT pg_advisory_xact_lock(@a, @b)", poster, tx))        // what a posting does first
        { lk.Parameters.AddWithValue("a", CompanyBranchService.LockKey1); lk.Parameters.AddWithValue("b", CompanyBranchService.LockKey2); await lk.ExecuteNonQueryAsync(); }
        var move = MoveItem(item, AvgGroup.Id);
        await Task.Delay(1500);
        Assert.False(move.IsCompleted);
        // what a posting does next: the item row is needed (foreign keys of the cost position); it must not wait for the group change
        await using (var kl = new NpgsqlCommand($"SET LOCAL lock_timeout = '5s'; SELECT 1 FROM {CompanySchema.Item.Table} WHERE {CompanySchema.Item.Id} = '{item.Id}' FOR KEY SHARE", poster, tx)) await kl.ExecuteNonQueryAsync();
        await tx.CommitAsync();
        Ok(await move.WaitAsync(TimeSpan.FromSeconds(30)));
        Assert.Equal(AvgGroup.Id, await GroupOf(item));
    }
}
