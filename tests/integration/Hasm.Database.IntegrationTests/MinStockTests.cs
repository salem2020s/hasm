using System.Net;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Identity;
using Hasm.Infrastructure.Inventory;
using Npgsql;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using CE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostEntry;
using M = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemMinStock;

namespace Hasm.Database.IntegrationTests;

/// <summary>Minimum stock level per item and warehouse (owner decision D-296 P3, company migration 0047) against real PostgreSQL. Disposable cluster only.</summary>
public abstract class MinStockTestBase : StockBalanceTestBase
{
    protected MinStockService Min = null!;
    protected MinStockManagementService MinMgmt = null!;

    protected async Task PrepareMinStock()
    {
        await PrepareBalances();
        Min = new MinStockService(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Clock);
        MinMgmt = new MinStockManagementService(Rbac, BalMgmt, Min);
    }

    /// <summary>A member holding several (permissions, scope) grants, each in its own role.</summary>
    protected async Task<UserRecord> Holder(params (string[] Permissions, ScopeKind Scope, Guid? ScopeId)[] grants)
    {
        var user = await NewUser($"minmember{Interlocked.Increment(ref holders)}");
        Assert.True((await Rbac.GrantMembershipAsync(Admin.Id, Company.Id, user.Login)).IsOk);
        foreach (var g in grants)
        {
            var role = await Rbac.CreateRoleAsync(Admin.Id, Company.Id, $"minrole{Interlocked.Increment(ref holders)}", g.Permissions);
            Assert.True(role.IsOk, role.Code);
            var assigned = await Rbac.AssignRoleAsync(Admin.Id, Company.Id, user.Id, role.Value!.Id, g.Scope, g.ScopeId);
            Assert.True(assigned.IsOk, assigned.Code);
        }
        return user;
    }
    private int holders;

    protected static readonly string[] View = [PermissionCatalog.Codes.StockBalanceView];
    protected static readonly string[] Edit = [PermissionCatalog.Codes.ItemsUpdate];

    protected async Task<MinStockView> SetMin(ItemView item, WarehouseView wh, decimal qty) => Ok(await Min.SetAsync(Admin.Id, Company.Id, item.Id, wh.Id, null, qty));
    protected async Task<LowStockPage> Low(Guid? wh = null) => Ok(await MinMgmt.LowStockAsync(Admin.Id, Company.Id, wh, 0, 50));
    protected Task<long> Events(short type) => Sql<long>($"SELECT count(*) FROM {Audit_.Table} WHERE {Audit_.EventType} = {type}");
    protected Task<long> Rows() => Sql<long>($"SELECT count(*) FROM {M.Table}");
}

public class MinStockTests : MinStockTestBase
{
    [PostgresFact]
    public async Task A_threshold_is_created_changed_and_cleared_with_revisions_validation_and_audit()
    {
        await PrepareMinStock();
        var v1 = Ok(await MinMgmt.SetAsync(Admin.Id, Company.Id, Fifo.Id, W1.Id, null, 10m));
        Assert.Equal((Fifo.Id, W1.Id, 10m, 1L, "PCS"), (v1.ItemId, v1.WarehouseId, v1.MinQuantity, v1.Revision, v1.BaseUnitCode));
        Assert.Equal(1L, await Events(MinStockAuditEvents.Set));
        // a second create is refused: the revision is required to change an existing threshold
        Fails(await MinMgmt.SetAsync(Admin.Id, Company.Id, Fifo.Id, W1.Id, null, 12m), ConfigStatus.PreconditionRequired, "precondition_required");
        var v2 = Ok(await MinMgmt.SetAsync(Admin.Id, Company.Id, Fifo.Id, W1.Id, 1, 12m));
        Assert.Equal((12m, 2L), (v2.MinQuantity, v2.Revision));
        Assert.Equal(2L, await Events(MinStockAuditEvents.Set));
        // the same quantity again changes nothing: no revision, no audit event
        var same = Ok(await MinMgmt.SetAsync(Admin.Id, Company.Id, Fifo.Id, W1.Id, 2, 12m));
        Assert.Equal((2L, 2L), (same.Revision, await Events(MinStockAuditEvents.Set)));
        var stale = await MinMgmt.SetAsync(Admin.Id, Company.Id, Fifo.Id, W1.Id, 1, 13m);
        Assert.Equal((ConfigStatus.PreconditionFailed, "revision_conflict", 2L), (stale.Status, stale.Code, stale.CurrentRevision));
        Fails(await MinMgmt.ClearAsync(Admin.Id, Company.Id, Fifo.Id, W1.Id, null), ConfigStatus.PreconditionRequired, "precondition_required");
        var staleClear = await MinMgmt.ClearAsync(Admin.Id, Company.Id, Fifo.Id, W1.Id, 1);
        Assert.Equal((ConfigStatus.PreconditionFailed, 2L), (staleClear.Status, staleClear.CurrentRevision));
        Assert.Equal(1L, await Rows());
        var cleared = Ok(await MinMgmt.ClearAsync(Admin.Id, Company.Id, Fifo.Id, W1.Id, 2));
        Assert.Equal(12m, cleared.MinQuantity);
        Assert.Equal((0L, 1L), (await Rows(), await Events(MinStockAuditEvents.Cleared)));
        Fails(await MinMgmt.ClearAsync(Admin.Id, Company.Id, Fifo.Id, W1.Id, 2), ConfigStatus.NotFound, "min_stock_not_found");
        Fails(await MinMgmt.SetAsync(Admin.Id, Company.Id, Fifo.Id, W1.Id, 2, 5m), ConfigStatus.NotFound, "min_stock_not_found");   // a revision names a row that no longer exists
        // after a clear the item can get a new threshold, which starts again at revision 1
        Assert.Equal(1L, (await SetMin(Fifo, W1, 3m)).Revision);
        Assert.Equal(3L, await Events(MinStockAuditEvents.Set));
    }

    [PostgresFact]
    public async Task The_quantity_is_positive_within_range_and_has_at_most_the_decimals_of_the_base_unit_and_only_active_goods_in_active_warehouses_qualify()
    {
        await PrepareMinStock();
        Invalid(await MinMgmt.SetAsync(Admin.Id, Company.Id, Fifo.Id, W1.Id, null, null), "minQuantity", "required");
        Invalid(await MinMgmt.SetAsync(Admin.Id, Company.Id, Fifo.Id, W1.Id, null, 0m), "minQuantity", "must_be_positive");
        Invalid(await MinMgmt.SetAsync(Admin.Id, Company.Id, Fifo.Id, W1.Id, null, -1m), "minQuantity", "must_be_positive");
        Invalid(await MinMgmt.SetAsync(Admin.Id, Company.Id, Fifo.Id, W1.Id, null, 1_000_000_000m), "minQuantity", "out_of_range");
        Invalid(await MinMgmt.SetAsync(Admin.Id, Company.Id, Fifo.Id, W1.Id, null, 1.5m), "minQuantity", "too_many_decimals");   // PCS has 0 decimals
        Invalid(await MinMgmt.SetAsync(Admin.Id, Company.Id, Pear.Id, W1.Id, null, 1.2345m), "minQuantity", "too_many_decimals");   // KG has 3
        Assert.Equal(1.234m, Ok(await MinMgmt.SetAsync(Admin.Id, Company.Id, Pear.Id, W1.Id, null, 1.234m)).MinQuantity);
        Invalid(await MinMgmt.SetAsync(Admin.Id, Company.Id, Service.Id, W1.Id, null, 1m), "itemId", "item_not_stockable");
        Fails(await MinMgmt.SetAsync(Admin.Id, Company.Id, Guid.NewGuid(), W1.Id, null, 1m), ConfigStatus.NotFound, "item_not_found");
        Fails(await MinMgmt.SetAsync(Admin.Id, Company.Id, Fifo.Id, Guid.NewGuid(), null, 1m), ConfigStatus.Forbidden, "forbidden");   // an unknown warehouse is not visible: nothing is disclosed
        Ok(await Inv.SetItemActiveAsync(Admin.Id, Company.Id, Avg.Id, Avg.Revision, false));
        Invalid(await MinMgmt.SetAsync(Admin.Id, Company.Id, Avg.Id, W1.Id, null, 1m), "itemId", "item_inactive");
        Ok(await WhDomain.DeactivateAsync(Admin.Id, Company.Id, W2.Id, W2.Revision));
        Invalid(await MinMgmt.SetAsync(Admin.Id, Company.Id, Fifo.Id, W2.Id, null, 1m), "warehouseId", "warehouse_inactive");
        Assert.Equal(1L, await Rows());
    }

    [PostgresFact]
    public async Task The_alert_fires_only_strictly_below_the_threshold_an_unset_or_cleared_threshold_never_alerts_and_the_boundary_is_not_low()
    {
        await PrepareMinStock();
        await Receive(Fifo, 10m, 100m);
        Assert.Empty((await Low()).Items);                                                      // no threshold at all: no alert, however low the stock
        var t = await SetMin(Fifo, W1, 10m);
        Assert.Empty((await Low()).Items);                                                      // quantity == threshold is NOT low
        var below = Ok(await MinMgmt.SetAsync(Admin.Id, Company.Id, Fifo.Id, W1.Id, t.Revision, 11m));
        var page = await Low();
        var row = Assert.Single(page.Items);
        Assert.Equal(1L, page.Total);
        Assert.Equal((Fifo.Id, W1.Id, 11m, 10m, 1m, below.Revision), (row.ItemId, row.WarehouseId, row.MinQuantity, row.OnHandQuantity, row.Shortfall, row.ThresholdRevision));
        Assert.Equal(("FIFO1", "W1", "PCS"), (row.ItemCode, row.WarehouseCode, row.BaseUnitCode));
        Ok(await MinMgmt.ClearAsync(Admin.Id, Company.Id, Fifo.Id, W1.Id, below.Revision));
        Assert.Empty((await Low()).Items);                                                      // cleared = unset = alert disabled
        // an item without any stock entry in the warehouse has on-hand 0 and is low against a positive threshold
        await SetMin(Avg, W1, 1m);
        var zero = Assert.Single((await Low()).Items);
        Assert.Equal((Avg.Id, 0m, 1m), (zero.ItemId, zero.OnHandQuantity, zero.Shortfall));
        // a threshold in one warehouse does not look at the stock of another
        await Receive(Avg, 5m, 50m, W2);
        Assert.Single((await Low()).Items);
        Assert.Empty((await Low(W2.Id)).Items);
        Assert.Single((await Low(W1.Id)).Items);
        // issuing below the threshold makes it low; paging and total agree
        await SetMin(Fifo, W2, 3m);
        await Receive(Fifo, 4m, 40m, W2);
        Assert.Equal(0L, (await Low(W2.Id)).Total);   // 4 >= 3: not low (only Avg in W1 is)
        await IssueOf(Fifo, 2m, W2);
        var low = await Low();
        Assert.Equal(2L, low.Total);
        Assert.Equal(["AVG1", "FIFO1"], low.Items.Select(i => i.ItemCode));
        var paged = Ok(await MinMgmt.LowStockAsync(Admin.Id, Company.Id, null, 1, 1));
        Assert.Equal((2L, 1, "FIFO1"), (paged.Total, paged.Items.Count, paged.Items[0].ItemCode));
    }

    [PostgresFact]
    public async Task An_item_or_warehouse_deactivated_after_the_threshold_was_set_leaves_the_low_stock_list_and_its_total_but_stays_in_the_threshold_list()
    {
        await PrepareMinStock();
        await SetMin(Fifo, W1, 5m); await SetMin(Avg, W1, 5m); await SetMin(Fifo, W2, 5m);
        Assert.Equal(3L, (await Low()).Total);
        Ok(await Inv.SetItemActiveAsync(Admin.Id, Company.Id, Avg.Id, Avg.Revision, false));
        var afterItem = await Low();
        Assert.Equal(2L, afterItem.Total);
        Assert.DoesNotContain(afterItem.Items, r => r.ItemId == Avg.Id);
        Ok(await WhDomain.DeactivateAsync(Admin.Id, Company.Id, W2.Id, W2.Revision));
        var afterWarehouse = await Low();
        Assert.Equal((1L, Fifo.Id, W1.Id), (afterWarehouse.Total, afterWarehouse.Items.Single().ItemId, afterWarehouse.Items.Single().WarehouseId));
        Assert.Equal(0L, (await Low(W2.Id)).Total);
        // the configuration itself is kept: the rows are still listed and a reactivation brings the alert back
        Assert.Equal(3L, Ok(await MinMgmt.ListAsync(Admin.Id, Company.Id, null, null, 0, 50)).Total);
        Ok(await Inv.SetItemActiveAsync(Admin.Id, Company.Id, Avg.Id, Avg.Revision + 1, true));
        Assert.Equal(2L, (await Low()).Total);
    }

    [PostgresFact]
    public async Task Physical_on_hand_is_reported_and_available_quantity_is_explicitly_not_defined_because_no_reservation_rule_exists()
    {
        await PrepareMinStock();
        await Receive(Fifo, 4m, 40m);
        await SetMin(Fifo, W1, 5m);
        var row = Assert.Single((await Low()).Items);
        Assert.Equal(4m, row.OnHandQuantity);                                                   // exactly the quantity of the stock balances report
        var balance = Ok(await BalMgmt.BalancesAsync(Admin.Id, Company.Id, F([W1.Id, W2.Id], item: Fifo.Id, wh: W1.Id)));
        Assert.Equal(balance.Items.Single().Quantity, row.OnHandQuantity);
        Assert.Null(row.AvailableQuantity);                                                     // no reservation or allocation exists in Release 1: no invented rule
        Assert.Equal("reservations_not_implemented", row.AvailabilityReason);
    }

    [PostgresFact]
    public async Task Viewing_is_filtered_by_the_warehouses_the_caller_may_see_and_changing_needs_the_item_edit_permission_and_the_warehouse()
    {
        await PrepareMinStock();
        await SetMin(Fifo, W1, 5m); await SetMin(Fifo, W2, 5m);
        var onlyW1 = await Holder((View, ScopeKind.Warehouse, W1.Id));
        var everywhere = await Holder((View, ScopeKind.Company, null));
        var nobody = await Holder(([PermissionCatalog.Codes.StockDocsView], ScopeKind.Company, null));
        var editorOnly = await Holder((Edit, ScopeKind.Company, null));
        var editorW1 = await Holder((Edit, ScopeKind.Company, null), (View, ScopeKind.Warehouse, W1.Id));
        var mine = Ok(await MinMgmt.LowStockAsync(onlyW1.Id, Company.Id, null, 0, 50));
        Assert.Equal((1L, W1.Id), (mine.Total, Assert.Single(mine.Items).WarehouseId));        // W2 is neither listed nor counted
        Assert.Equal(0L, Ok(await MinMgmt.LowStockAsync(onlyW1.Id, Company.Id, W2.Id, 0, 50)).Total);   // asking for a warehouse that is not visible reveals nothing
        Assert.Equal(1L, Ok(await MinMgmt.ListAsync(onlyW1.Id, Company.Id, null, null, 0, 50)).Total);
        Assert.Equal(0L, Ok(await MinMgmt.ListAsync(onlyW1.Id, Company.Id, null, W2.Id, 0, 50)).Total);
        Assert.Equal(2L, Ok(await MinMgmt.LowStockAsync(everywhere.Id, Company.Id, null, 0, 50)).Total);
        Fails(await MinMgmt.LowStockAsync(nobody.Id, Company.Id, null, 0, 50), ConfigStatus.Forbidden, "forbidden");
        Fails(await MinMgmt.ListAsync(nobody.Id, Company.Id, null, null, 0, 50), ConfigStatus.Forbidden, "forbidden");
        // viewing alone never changes anything; editing alone cannot reach a warehouse it cannot see
        Fails(await MinMgmt.SetAsync(everywhere.Id, Company.Id, Fifo.Id, W1.Id, 1, 6m), ConfigStatus.Forbidden, "forbidden");
        Fails(await MinMgmt.ClearAsync(everywhere.Id, Company.Id, Fifo.Id, W1.Id, 1), ConfigStatus.Forbidden, "forbidden");
        Fails(await MinMgmt.SetAsync(editorOnly.Id, Company.Id, Fifo.Id, W1.Id, 1, 6m), ConfigStatus.Forbidden, "forbidden");
        Fails(await MinMgmt.SetAsync(editorW1.Id, Company.Id, Fifo.Id, W2.Id, 1, 6m), ConfigStatus.Forbidden, "forbidden");   // the other warehouse
        Ok(await MinMgmt.SetAsync(editorW1.Id, Company.Id, Fifo.Id, W1.Id, 1, 6m));
        Ok(await MinMgmt.ClearAsync(editorW1.Id, Company.Id, Fifo.Id, W1.Id, 2));
        Assert.Equal(1L, await Rows());
        Assert.Equal(W2.Id, Assert.Single(Ok(await MinMgmt.ListAsync(Admin.Id, Company.Id, null, null, 0, 50)).Items).WarehouseId);
        Assert.Equal(Fifo.Id, Assert.Single(Ok(await MinMgmt.ListAsync(Admin.Id, Company.Id, Fifo.Id, W2.Id, 0, 50)).Items).ItemId);
        Assert.Empty(Ok(await MinMgmt.ListAsync(Admin.Id, Company.Id, Avg.Id, null, 0, 50)).Items);
    }

    [PostgresFact]
    public async Task Warehouses_of_different_branches_follow_the_warehouse_scope_of_the_caller_and_a_branch_assignment_alone_grants_no_warehouse()
    {
        await PrepareMinStock();
        var other = await Make("B2");
        var w3 = await NewWarehouse("W3", other.Id);
        await SetMin(Fifo, W1, 5m); await SetMin(Fifo, w3, 5m);
        var inMain = await Holder((View, ScopeKind.Warehouse, W1.Id));
        var inOther = await Holder((View, ScopeKind.Warehouse, w3.Id));
        var branchOnly = await Holder((View, ScopeKind.Branch, other.Id));   // the catalog scopes this permission to warehouses: a branch assignment reaches none of them
        Assert.Equal(W1.Id, Assert.Single(Ok(await MinMgmt.LowStockAsync(inMain.Id, Company.Id, null, 0, 50)).Items).WarehouseId);
        Assert.Equal(w3.Id, Assert.Single(Ok(await MinMgmt.LowStockAsync(inOther.Id, Company.Id, null, 0, 50)).Items).WarehouseId);
        Assert.Equal(0L, Ok(await MinMgmt.LowStockAsync(inMain.Id, Company.Id, w3.Id, 0, 50)).Total);
        Fails(await MinMgmt.LowStockAsync(branchOnly.Id, Company.Id, null, 0, 50), ConfigStatus.Forbidden, "forbidden");
        Assert.Equal(2L, Ok(await MinMgmt.LowStockAsync(Admin.Id, Company.Id, null, 0, 50)).Total);
        var editor = await Holder((Edit, ScopeKind.Company, null), (View, ScopeKind.Warehouse, W1.Id));
        Fails(await MinMgmt.SetAsync(editor.Id, Company.Id, Fifo.Id, w3.Id, 1, 6m), ConfigStatus.Forbidden, "forbidden");
        Assert.Equal(6m, Ok(await MinMgmt.SetAsync(editor.Id, Company.Id, Fifo.Id, W1.Id, 1, 6m)).MinQuantity);
    }

    [PostgresFact]
    public async Task Concurrent_writers_are_serialised_by_the_primary_key_and_the_revision_so_exactly_one_wins()
    {
        await PrepareMinStock();
        var creates = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => Min.SetAsync(Admin.Id, Company.Id, Fifo.Id, W1.Id, null, 10m + i)));
        Assert.Equal(1, creates.Count(r => r.IsOk));
        Assert.All(creates.Where(r => !r.IsOk), r => Assert.True(r.Code is "min_stock_exists" or "precondition_required", r.Code));
        Assert.Equal(1L, await Rows());
        var revision = (await Min.ListAsync(Company.Id, [W1.Id], Fifo.Id, W1.Id, 0, 10)).Items.Single().Revision;
        var updates = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => Min.SetAsync(Admin.Id, Company.Id, Fifo.Id, W1.Id, revision, 50m + i)));
        Assert.Equal(1, updates.Count(r => r.IsOk));
        Assert.All(updates.Where(r => !r.IsOk), r => Assert.Equal(ConfigStatus.PreconditionFailed, r.Status));
        Assert.Equal(revision + 1, (await Min.ListAsync(Company.Id, [W1.Id], Fifo.Id, W1.Id, 0, 10)).Items.Single().Revision);
    }

    [PostgresFact]
    public async Task Thresholds_and_the_low_stock_list_never_touch_stock_costing_or_ledger_tables_and_create_no_document()
    {
        await PrepareMinStock();
        await Receive(Fifo, 2m, 20m);
        Ok(await Post(await Approved(Receipt(W1, "2026-03-10", L(Avg, Pcs, 3))), Amounts(30m)));
        async Task<(long, long, long, long, long, decimal)> Snapshot() => ((await Counts()).Ops, (await Counts()).Postings, (await Counts()).Journals, await Sql<long>($"SELECT count(*) FROM {CE.Table}"),
            await Sql<long>($"SELECT count(*) FROM {CompanySchema.StockDocument.Table}"), await Sql<decimal>($"SELECT coalesce(sum({CE.Quantity}), 0) FROM {CE.Table}"));
        var commercial = await Sql<long>($"SELECT count(*) FROM {CompanySchema.CommercialDocument.Table}");
        var before = await Snapshot();
        var t = await SetMin(Fifo, W1, 9m);
        Ok(await MinMgmt.SetAsync(Admin.Id, Company.Id, Fifo.Id, W1.Id, t.Revision, 8m));
        await Low();
        Ok(await MinMgmt.ClearAsync(Admin.Id, Company.Id, Fifo.Id, W1.Id, 2));
        Assert.Equal(before, await Snapshot());
        Assert.Equal(commercial, await Sql<long>($"SELECT count(*) FROM {CompanySchema.CommercialDocument.Table}"));   // no purchase document or order of any kind
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }
}

/// <summary>The DATABASE guards of company migration 0047 by direct SQL as the owner (nobody can bypass them), the runtime role's privileges and the migration journal.</summary>
public class MinStockDatabaseTests : MinStockTestBase
{
    private async Task Refused(string sql, string fragment)
    {
        var ex = await Assert.ThrowsAnyAsync<PostgresException>(() => Sql(sql));
        Assert.Contains(fragment, ex.MessageText + ex.ConstraintName);
    }

    [PostgresFact]
    public async Task The_migration_is_recorded_once_and_the_guards_refuse_invalid_rows_identity_changes_revision_jumps_and_truncate()
    {
        await PrepareMinStock();
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {SystemSchema_Journal} WHERE version = 47"));
        var t = await SetMin(Fifo, W1, 5m);
        var item = Fifo.Id; var wh = W1.Id;
        string Ins(Guid i, Guid w, string q, int rev = 1) => $"INSERT INTO {M.Table} ({M.ItemId},{M.WarehouseId},{M.MinQuantity},{M.Revision},{M.CreatedBy},{M.CreatedAtUtc},{M.UpdatedBy},{M.UpdatedAtUtc}) VALUES ('{i}','{w}',{q},{rev},'{Admin.Id}',now(),'{Admin.Id}',now())";
        await Refused(Ins(Avg.Id, wh, "0"), CompanySchema.ItemMinStock.CkValues);
        await Refused(Ins(Avg.Id, wh, "-1"), CompanySchema.ItemMinStock.CkValues);
        await Refused(Ins(Avg.Id, wh, "1000000000"), CompanySchema.ItemMinStock.CkValues);
        await Refused(Ins(Avg.Id, wh, "1", 2), "starts at revision 1");
        await Refused(Ins(Service.Id, wh, "1"), "goods item only");
        await Refused(Ins(Avg.Id, Guid.NewGuid(), "1"), CompanySchema.ItemMinStock.FkWarehouse);
        await Refused(Ins(Guid.NewGuid(), wh, "1"), "goods item only");   // an unknown item is no goods item (the guard runs before the foreign key)
        await Refused(Ins(item, wh, "1"), CompanySchema.ItemMinStock.Pk);
        await Refused($"UPDATE {M.Table} SET {M.MinQuantity} = 6", "rises by exactly one");
        await Refused($"UPDATE {M.Table} SET {M.MinQuantity} = 6, {M.Revision} = {M.Revision} + 2", "rises by exactly one");
        await Refused($"UPDATE {M.Table} SET {M.ItemId} = '{Avg.Id}', {M.Revision} = {M.Revision} + 1", "never change");
        await Refused($"UPDATE {M.Table} SET {M.WarehouseId} = '{W2.Id}', {M.Revision} = {M.Revision} + 1", "never change");
        await Refused($"UPDATE {M.Table} SET {M.CreatedBy} = '{Guid.NewGuid()}', {M.Revision} = {M.Revision} + 1", "never change");
        await Refused($"TRUNCATE {M.Table}", "never emptied");
        Assert.Equal((5m, 1L), (t.MinQuantity, t.Revision));
        Assert.Equal(1L, await Rows());
        await Sql($"UPDATE {M.Table} SET {M.MinQuantity} = 7, {M.Revision} = {M.Revision} + 1");   // the allowed change
        await Sql($"DELETE FROM {M.Table}");                                                       // and clearing
        Assert.Equal(0L, await Rows());
    }
    private static string SystemSchema_Journal => Hasm.Infrastructure.SystemDatabase.SystemSchema.MigrationJournalTable;

    [PostgresFact]
    public async Task The_table_is_closed_to_public_and_the_runtime_role_grant_is_select_insert_update_and_delete_but_never_truncate()
    {
        await PrepareMinStock();
        var acl = await Sql<string>($"SELECT relacl::text FROM pg_class WHERE relname = '{M.Table}'");
        Assert.DoesNotContain(acl.Trim('{', '}').Split(','), x => x.StartsWith('='));   // nothing for PUBLIC; the runtime role is granted by the provisioner from CompanyRuntimePrivileges
        var grant = Assert.Single(CompanyRuntimePrivileges.Tables, t => t.Table == M.Table);
        Assert.Equal(["DELETE", "INSERT", "SELECT", "UPDATE"], grant.Privileges.Order());
        Assert.DoesNotContain("TRUNCATE", grant.Privileges);
    }
}

public class MinStockApiTests : MinStockTestBase
{
    [PostgresFact]
    public async Task The_endpoints_authenticate_validate_set_clear_and_list_with_revisions_and_visibility()
    {
        await StartApi();
        await PrepareMinStock();
        const string Base = "/api/v1/company/min-stock";
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, Base + "/low-stock")).Status);
        var cookie = await SignIn(Admin);
        string Path(ItemView i, WarehouseView w) => $"{Base}/thresholds/{i.Id}/{w.Id}";
        await Receive(Fifo, 3m, 30m);
        var created = await Send(HttpMethod.Put, Path(Fifo, W1), new { minQuantity = 5m }, cookie);
        Assert.Equal(HttpStatusCode.OK, created.Status);
        Assert.Equal((5m, 1L), (created.Json.GetProperty("minQuantity").GetDecimal(), created.Json.GetProperty("revision").GetInt64()));
        Assert.Equal(HttpStatusCode.PreconditionRequired, (await Send(HttpMethod.Put, Path(Fifo, W1), new { minQuantity = 6m }, cookie)).Status);   // exists: the revision is required
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await Send(HttpMethod.Put, Path(Fifo, W1), new { minQuantity = 6m }, cookie, ifMatch: "\"7\"")).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Put, Path(Fifo, W1), new { minQuantity = 6m }, cookie, ifMatch: "\"abc\"")).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Put, Path(Avg, W1), new { minQuantity = 0m }, cookie)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Put, Path(Avg, W1), new { }, cookie)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Put, Path(Avg, W1), new { minQuantity = 1.5m }, cookie)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Put, $"{Base}/thresholds/{Guid.NewGuid()}/{W1.Id}", new { minQuantity = 1m }, cookie)).Status);
        var low = await Send(HttpMethod.Get, Base + "/low-stock", cookie: cookie);
        var item = Assert.Single(low.Json.GetProperty("items").EnumerateArray());
        Assert.Equal(1, low.Json.GetProperty("total").GetInt32());
        Assert.Equal((Fifo.Id.ToString(), W1.Id.ToString(), 3m, 5m, 2m), (item.GetProperty("itemId").GetString(), item.GetProperty("warehouseId").GetString(), item.GetProperty("onHandQuantity").GetDecimal(), item.GetProperty("minQuantity").GetDecimal(), item.GetProperty("shortfall").GetDecimal()));
        Assert.Equal(System.Text.Json.JsonValueKind.Null, item.GetProperty("availableQuantity").ValueKind);
        Assert.Equal("reservations_not_implemented", item.GetProperty("availableQuantityReason").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Get, Base + "/low-stock?warehouseId=garbage", cookie: cookie)).Status);   // a mistyped filter is refused, not dropped
        Assert.Equal(1, (await Send(HttpMethod.Get, $"{Base}/thresholds?itemId={Fifo.Id}", cookie: cookie)).Json.GetProperty("items").GetArrayLength());
        // a viewer without the edit permission sees but cannot change; one without the stock balance permission sees nothing
        var viewer = await SignIn(await Holder((View, ScopeKind.Warehouse, W1.Id)));
        Assert.Equal(1, (await Send(HttpMethod.Get, Base + "/low-stock", cookie: viewer)).Json.GetProperty("items").GetArrayLength());
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Put, Path(Fifo, W1), new { minQuantity = 6m }, viewer, ifMatch: "\"1\"")).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Delete, Path(Fifo, W1), null, viewer, ifMatch: "\"1\"")).Status);
        var outsider = await SignIn(await Holder(([PermissionCatalog.Codes.StockDocsView], ScopeKind.Company, null)));
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, Base + "/low-stock", cookie: outsider)).Status);
        var updated = await Send(HttpMethod.Put, Path(Fifo, W1), new { minQuantity = 3m }, cookie, ifMatch: "\"1\"");
        Assert.Equal(2L, updated.Json.GetProperty("revision").GetInt64());
        Assert.Equal(0, (await Send(HttpMethod.Get, Base + "/low-stock", cookie: cookie)).Json.GetProperty("items").GetArrayLength());   // 3 == 3: not low
        Assert.Equal(HttpStatusCode.PreconditionRequired, (await Send(HttpMethod.Delete, Path(Fifo, W1), null, cookie)).Status);
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await Send(HttpMethod.Delete, Path(Fifo, W1), null, cookie, ifMatch: "\"1\"")).Status);
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Delete, Path(Fifo, W1), null, cookie, ifMatch: "\"2\"")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Delete, Path(Fifo, W1), null, cookie, ifMatch: "\"2\"")).Status);
        Assert.Equal(0L, await Rows());
    }
}

/// <summary>The on-hand quantity of the low-stock list is exactly the quantity of the stock balances report also after a reversal and for a negative moving-average position.</summary>
public class MinStockReportParityTests : NegativeStockTestBase
{
    private MinStockService Min = null!;
    private StockBalanceManagementService Report = null!;

    private async Task PrepareParity()
    {
        await PrepareNegative();
        Min = new MinStockService(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Clock);
        Report = new StockBalanceManagementService(Rbac, Docs, new StockBalanceService(Resolver));
    }

    private async Task<decimal> ReportQuantity(ItemView item, WarehouseView wh) =>
        Ok(await Report.BalancesAsync(Admin.Id, Company.Id, new StockBalanceFilter(item.Id, null, wh.Id, null, null, true, [], 0, 10))).Items.Single().Quantity;

    [PostgresFact]
    public async Task A_reversed_document_nets_out_exactly_as_in_the_stock_balances_report()
    {
        await PrepareParity();
        var doc = await Approved(Receipt(W1, "2026-03-10", L(Fifo, Pcs, 10)));
        Ok(await Post(doc, Amounts(100m)));
        Ok(await Posting.ReverseAsync(Admin.Id, Company.Id, doc.Id, new StockReverseInput("2026-03-20", "wrong supplier")));
        await ReceiveDoc(Fifo, 4m, 40m, "2026-03-21");
        Ok(await Min.SetAsync(Admin.Id, Company.Id, Fifo.Id, W1.Id, null, 5m));
        var row = Assert.Single((await Min.LowStockAsync(Company.Id, [W1.Id], null, 0, 50)).Items);
        Assert.Equal(await ReportQuantity(Fifo, W1), row.OnHandQuantity);
        Assert.Equal((4m, 1m), (row.OnHandQuantity, row.Shortfall));   // the receipt of 10 and its reversal cancel; only the later 4 remain
    }

    [PostgresFact]
    public async Task A_moving_average_issue_under_the_negative_stock_exception_leaves_on_hand_exactly_as_the_report_shows_it_and_is_low()
    {
        await PrepareParity();
        await Emptied(Avg, 5m, 50m);
        var issue = await Exceptional(Avg, 3m, "2026-03-12");
        Ok(await Post(issue));
        // the negative-stock exception never drives the ledger quantity below zero (the shortfall is a provisional obligation): the report and the list agree on whatever the ledger holds
        Assert.Equal(0m, await ReportQuantity(Avg, W1));
        Ok(await Min.SetAsync(Admin.Id, Company.Id, Avg.Id, W1.Id, null, 2m));
        var row = Assert.Single((await Min.LowStockAsync(Company.Id, [W1.Id], null, 0, 50)).Items);
        Assert.Equal((0m, 2m), (row.OnHandQuantity, row.Shortfall));   // shortfall = minimum - on-hand
        Assert.Equal(await ReportQuantity(Avg, W1), row.OnHandQuantity);
    }
}
