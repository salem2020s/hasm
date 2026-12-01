using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Purchasing;
using Npgsql;
using LS = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialLineSource;
using PO = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostPosition;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.13 S3h sub-slice 4 (D-311, no migration): the follow-ups of the S3h-3 review (PR 340 L-1 to L-4). The (warehouse, item) pairs of the pre-lock are the only cost positions it locks, the role STORED on a document judges the mode rule at submit
/// and at approval (not the current registry), and a caller who may not view the documents of the branch is not answered about the stored sources at submit or approval. Disposable cluster only.
/// </summary>
public class ExecutionFollowUpTests : ExecutionGatesBase
{
    private async Task<bool> PositionIsFree(Guid warehouse, Guid item)
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        try
        {
            await using var q = new NpgsqlCommand($"SELECT 1 FROM {PO.Table} WHERE {PO.WarehouseId} = @w AND {PO.ItemId} = @i FOR UPDATE NOWAIT", conn, tx);
            q.Parameters.AddWithValue("w", warehouse); q.Parameters.AddWithValue("i", item);
            Assert.NotNull(await q.ExecuteScalarAsync());   // the position exists: a free answer means unlocked, not missing
            return true;
        }
        catch (PostgresException e) when (e.SqlState == "55P03") { return false; }
    }

    [PostgresFact]
    public async Task L1_the_pre_lock_locks_exactly_the_documents_own_warehouse_item_pairs_and_no_other_cost_position()
    {
        await Setup2();
        var (item2, unit2) = await NewItemAndUnit("PLK2");
        var w2 = await NewWarehouse("PLKW2");
        await Stock(item2, W1, 5m, 50m); await Stock(Item, w2, 5m, 50m); await Stock(item2, w2, 5m, 50m);   // all four positions of the cross product exist
        var doc = Ok(await Docs.CreateAsync(Admin.Id, Company.Id, new CommercialDocumentInput(InvoiceType, Branch, Party, "jod", Day, 1, null, "gate-pl-00001", [new CommercialLineInput(Item, Unit, 1m, W1), new CommercialLineInput(item2, unit2, 1m, w2)])));
        var effect = (CommercialDirectOutboundEffect)RealEffects()[1];
        await using var conn = await Resolver.OpenAsync(Company.Id);
        await using var tx = await conn.BeginTransactionAsync();
        await effect.PreLockAsync(new CompanyAuditedWork(Company.Id, conn, tx, Audit, Clock), doc);
        // the document's pairs are locked ...
        Assert.False(await PositionIsFree(W1, Item));
        Assert.False(await PositionIsFree(w2, item2));
        // ... and the other two positions of the cross product are not (PR 336 review L-4)
        Assert.True(await PositionIsFree(W1, item2));
        Assert.True(await PositionIsFree(w2, Item));
        await tx.RollbackAsync();
        Assert.True(await PositionIsFree(W1, Item));   // released with the transaction
    }

    /// <summary>A registry LATER than the documents: the order type now declares role 2 (direct mode forbidden), the delivery type role 0.</summary>
    private CommercialDocumentService Changed() => new(Resolver, AuditedTx, Clock, new CommercialDocumentTypeRegistry([DeliveryType, InvoiceType, Order], null, null,
        [(DeliveryType, PhysicalRole.None), (InvoiceType, PhysicalRole.ExecutesInDirectMode), (Order, PhysicalRole.ExecutesAlways)]), Pricing, Tax);

    private async Task<CommercialDocumentView> DirectOrderDraft(string key) =>
        Ok(await Docs.CreateAsync(Admin.Id, Company.Id, new CommercialDocumentInput(Order, Branch, Party, "jod", Day, 1, null, key, [new CommercialLineInput(Item, Unit, 2m, W1)])));   // stored role 0: the direct mode is allowed

    [PostgresFact]
    public async Task L4_the_stored_role_decides_the_mode_rule_at_submit_not_the_current_registry()
    {
        await Setup2();
        var draft = await DirectOrderDraft("gate-l4-00001");
        var submitted = Ok(await Changed().SubmitAsync(Submitter.Id, Company.Id, draft.Id, draft.Revision));   // the registry now says role 2 (direct forbidden); the stored role 0 still allows it
        Assert.Equal((CommercialStatus.Submitted, CommercialMode.Direct), (submitted.Status, submitted.Mode));
    }

    [PostgresFact]
    public async Task L4_the_stored_role_decides_the_mode_rule_at_approval_not_the_current_registry()
    {
        await Setup2();
        var submitted = Ok(await Docs.SubmitAsync(Submitter.Id, Company.Id, (await DirectOrderDraft("gate-l4-00003")).Id, 1));
        var approved = Ok(await Changed().ApproveAsync(Approver.Id, Company.Id, submitted.Id, submitted.Revision));   // registry says role 2: only the stored role 0 lets the direct-mode order be approved
        Assert.Equal(CommercialStatus.Approved, approved.Status);
    }

    [PostgresFact]
    public async Task L3_a_caller_who_may_not_view_is_not_answered_about_the_stored_sources_at_submit_or_approval()
    {
        await Setup2();
        var order = await ApprovedOrder(10m);
        var draft = Ok(await Docs.CreateAsync(Admin.Id, Company.Id, new CommercialDocumentInput(DeliveryType, Branch, Party, "jod", Day, 2, null, "gate-l3s-00001", [new CommercialLineInput(Item, Unit, 2m, W1, [From(order, 2m)])])));
        var blindSubmitter = (await Member([PermissionCatalog.Codes.CommercialSubmit], ScopeKind.Branch, Branch)).User;
        var seeingSubmitter = Submitter;   // holds the stock authority the delivery needs at approval; the commercial submit and view permissions are added on the branch
        var extra = await Rbac.CreateRoleAsync(Admin.Id, Company.Id, "l3s-submit-view", [PermissionCatalog.Codes.CommercialSubmit, PermissionCatalog.Codes.CommercialView]);
        Assert.True((await Rbac.AssignRoleAsync(Admin.Id, Company.Id, seeingSubmitter.Id, extra.Value!.Id, ScopeKind.Branch, Branch)).IsOk);
        var before = await Footprint();
        var denied = await DocMgmt.SubmitAsync(blindSubmitter.Id, Company.Id, draft.Id, draft.Revision);
        Assert.Equal((ConfigStatus.Forbidden, "forbidden"), (denied.Status, denied.Code));
        Assert.Equal(before, await Footprint());
        var submitted = Ok(await DocMgmt.SubmitAsync(seeingSubmitter.Id, Company.Id, draft.Id, draft.Revision));
        // the approval carries the same gate; the only roles that can hold the approve permission (the Commercial Approver preset, granted offline) also hold the view permission, and a custom role cannot be granted approve by an administrator, so a
        // blind approver cannot be composed in a test: the control is that an approver with the view permission approves the document with sources through the management service as before (D-311)
        Assert.Equal(Hasm.Infrastructure.Access.AccessService.FiscalApproverStatus.Granted, await Rbac.GrantCommercialApproverOfflineAsync(Approver.Login, Company.Id));   // the stock approver also holds the preset (approve + view)
        var approved = Ok(await DocMgmt.ApproveAsync(Approver.Id, Company.Id, submitted.Id, submitted.Revision));
        Assert.Equal(CommercialStatus.Approved, approved.Status);
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {LS.Table} WHERE {LS.TargetDocumentId} = '{draft.Id}'"));
    }

    [PostgresFact]
    public async Task L1_the_public_link_route_judges_the_type_pair_before_the_status_of_the_documents()
    {
        await Setup2();
        var order = await ApprovedOrder(10m);
        // an UNAPPROVED delivery as the source of a pair that is not registered (delivery -> order, kind 1): the old order of the checks answered document_not_approved first (PR 342 review L-1)
        var draft = Ok(await Docs.CreateAsync(Admin.Id, Company.Id, new CommercialDocumentInput(DeliveryType, Branch, Party, "jod", Day, 2, null, "gate-l1l-00001", [new CommercialLineInput(Item, Unit, 2m, W1)])));
        await Refused(Public(draft, order, 1, 1m), ConfigStatus.Invalid, "link_not_allowed", "kind");
    }

    [PostgresFact]
    public async Task L3_an_approve_only_custom_role_is_refused_at_approval_of_stored_sources()
    {
        await Setup2();
        var order = await ApprovedOrder(10m);
        var draft = Ok(await Docs.CreateAsync(Admin.Id, Company.Id, new CommercialDocumentInput(DeliveryType, Branch, Party, "jod", Day, 2, null, "gate-rv-00001", [new CommercialLineInput(Item, Unit, 2m, W1, [From(order, 2m)])])));
        var submitted = Ok(await Docs.SubmitAsync(Submitter.Id, Company.Id, draft.Id, draft.Revision));
        Assert.Equal(Hasm.Infrastructure.Access.AccessService.FiscalApproverStatus.Granted, await Rbac.GrantCommercialApproverOfflineAsync(Admin.Login, Company.Id));
        var blindRole = await Rbac.CreateRoleAsync(Admin.Id, Company.Id, "rv-approve-only", [PermissionCatalog.Codes.CommercialApprove]);
        Assert.True(blindRole.IsOk, blindRole.Code);
        Assert.True((await Rbac.AssignRoleAsync(Admin.Id, Company.Id, Approver.Id, blindRole.Value!.Id, ScopeKind.Branch, Branch)).IsOk);
        var before = await Footprint();
        var denied = await DocMgmt.ApproveAsync(Approver.Id, Company.Id, submitted.Id, submitted.Revision);
        Assert.Equal((ConfigStatus.Forbidden, "forbidden"), (denied.Status, denied.Code));
        Assert.Equal(before, await Footprint());
    }
}

/// <summary>
/// Phase 3.13 S3h sub-slice 4 (D-311): the source-existence oracle for a PURCHASE target (the only type production registers, PR 340 L-2) and the latent oracle of a non-purchase draft naming a purchase document (PR 340 L-3). Disposable cluster only.
/// </summary>
public class ExecutionPurchaseOracleTests : PurchaseOrderTestBase
{
    private static readonly string[] Base = [PermissionCatalog.Codes.CommercialView, PermissionCatalog.Codes.CommercialCreate, PermissionCatalog.Codes.CommercialUpdate, PermissionCatalog.Codes.PurchasingUpdate];

    [PostgresFact]
    public async Task L2_a_caller_who_may_update_purchasing_but_not_view_it_cannot_probe_a_source_through_a_purchase_order_create_or_update()
    {
        await PreparePo();
        var order = await PricedDraft(1m);
        var blind = await PHolder(Base, ScopeKind.Branch, Branch);                                   // commercialdocs.view, but NOT purchasing.view
        var seeing = await PHolder([.. Base, PermissionCatalog.Codes.PurchasingView], ScopeKind.Branch, Branch);
        CommercialDocumentInput Po(string key) => new(PurchaseDocumentTypes.PurchaseOrder, Branch, Supplier, "jod", Day, 1, null, key, [new CommercialLineInput(Item, Unit, 1m, null, [new LineSourceInput(Guid.NewGuid(), 1, 1, 1m)])]);
        var before = await Rows(CompanySchema.CommercialDocument.Table);
        var create = await PoMgmt.CreateAsync(blind.Id, Company.Id, Po("po-oracle-0001"));
        Assert.Equal((ConfigStatus.Forbidden, "forbidden"), (create.Status, create.Code));
        var update = await PoMgmt.UpdateAsync(blind.Id, Company.Id, order.Id, order.Revision, Po("po-oracle-0002"));
        Assert.Equal((ConfigStatus.Forbidden, "forbidden"), (update.Status, update.Code));
        Assert.Equal(before, await Rows(CompanySchema.CommercialDocument.Table));
        // the caller who also holds purchasing.view is answered by the validation (the source is not there): not forbidden
        Invalid(await PoMgmt.CreateAsync(seeing.Id, Company.Id, Po("po-oracle-0003")), "lines[0].sources[0].documentId", "source_not_found");
        Invalid(await PoMgmt.UpdateAsync(seeing.Id, Company.Id, order.Id, order.Revision, Po("po-oracle-0004")), "lines[0].sources[0].documentId", "source_not_found");
    }

    [PostgresFact]
    public async Task L3_a_non_purchase_draft_naming_a_purchase_document_learns_nothing_of_its_status_party_or_currency_before_link_not_allowed()
    {
        await PreparePo();
        var po = await PricedDraft(2m);
        var customer = await NewCustomerId("ORC1");
        // an UNAPPROVED purchase order of another party: status and party would both be answered first by the old order of the checks
        var input = new CommercialDocumentInput(CommercialTestType.Name, Branch, customer, "jod", Day, 1, null, "orc-key-00001", [new CommercialLineInput(Item, Unit, 1m, null, [new LineSourceInput(po.Id, 1, 1, 1m)])]);
        var r = await Docs.CreateAsync(Admin.Id, Company.Id, input);
        Assert.Equal(ConfigStatus.Invalid, r.Status);
        Assert.Equal(["link_not_allowed"], r.Fields!.Select(f => f.Code));
        Assert.Equal("lines[0].sources[0].kind", r.Fields![0].Field);
    }
}
