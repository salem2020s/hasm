using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Sales;
using PR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.PartyRole;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.16 slice S2b: the SALES GATE, the parallel of the purchase gates. In the test composition (which registers the sales types) a holder of the generic commercial permissions cannot read, list, create, edit, submit, approve,
/// cancel, link or quote the sources of a sales document unless the caller also holds the sales permission of the branch, and an approval or submit of a document whose party is not an active customer is refused (Q-S13). Disposable cluster only.
/// </summary>
public class SalesGateTests : SalesSkeletonBase
{
    private CommercialDocumentManagementService Mgmt = null!;
    private DocumentLinkManagementService LinkMgmt2 = null!;

    private async Task PrepareGate()
    {
        await PrepareSkeleton();
        Mgmt = new CommercialDocumentManagementService(Rbac, SDocs);
        LinkMgmt2 = new DocumentLinkManagementService(Rbac, SLinks, SDocs);
    }

    private string[] CommercialCodes => [PermissionCatalog.Codes.CommercialView, PermissionCatalog.Codes.CommercialCreate, PermissionCatalog.Codes.CommercialUpdate, PermissionCatalog.Codes.CommercialSubmit, PermissionCatalog.Codes.CommercialCancel];

    // nobody can be GRANTED the sales codes through the API (no preset holds them): the role rows are written directly, as the purchase tests do
    private Task<Hasm.Infrastructure.Identity.UserRecord> SalesHolder(string[] permissions, ScopeKind scope, Guid? scopeId) => SHolder(permissions, scope, scopeId);

    private static void Denied<T>(ConfigResult<T> r) => Assert.Equal((ConfigStatus.Forbidden, "forbidden"), (r.Status, r.Code));

    [PostgresFact]
    public async Task A_holder_of_the_generic_commercial_permissions_cannot_use_a_sales_document_through_any_generic_path_and_the_sales_permission_opens_exactly_its_branch()
    {
        await PrepareGate();
        var other = await NewBranchId("SB9");
        var so = await Approved(SalesDocumentTypes.SalesOrder, [5m]);
        var dn = await Approved(SalesDocumentTypes.DeliveryNote, [1m], _ => [Src(so.Id, 1, CommercialLinkKind.Fulfils, 1m)]);
        var draft = Ok(await SDocs.CreateAsync(Admin.Id, Company.Id, new CommercialDocumentInput(SalesDocumentTypes.Quotation, Branch, Customer, "jod", Day, 1, null, "gate-key-000001", [new(Item, Unit, 1m, null)])));
        var sub = await Submitted(SalesDocumentTypes.SalesInvoice, [1m]);
        var (clerk, _) = await Member(CommercialCodes, ScopeKind.Company, null);
        var input = new CommercialDocumentInput(SalesDocumentTypes.Quotation, Branch, Customer, "jod", Day, 1, null, "gate-key-000002", [new(Item, Unit, 1m, null)]);
        var withSrc = new CommercialDocumentInput(SalesDocumentTypes.SalesInvoice, Branch, Customer, "jod", Day, 1, null, "gate-key-000003", [new(Item, Unit, 1m, null, [Src(so.Id, 1, CommercialLinkKind.Invoices, 1m)])]);
        var docs = await Rows(CompanySchema.CommercialDocument.Table);

        // every generic path answers 403, exactly as without the commercial permission
        Denied(await Mgmt.GetAsync(clerk.Id, Company.Id, so.Id));
        Denied(await Mgmt.ApprovalProgressAsync(clerk.Id, Company.Id, so.Id));
        Denied(await Mgmt.CreateAsync(clerk.Id, Company.Id, input));
        Denied(await Mgmt.CreateAsync(clerk.Id, Company.Id, input with { BranchId = null }));
        Denied(await Mgmt.CreateAsync(clerk.Id, Company.Id, withSrc));
        Denied(await Mgmt.UpdateAsync(clerk.Id, Company.Id, draft.Id, draft.Revision, input));
        Denied(await Mgmt.SubmitAsync(clerk.Id, Company.Id, draft.Id, draft.Revision));
        Denied(await Mgmt.WithdrawAsync(clerk.Id, Company.Id, sub.Id, sub.Revision));
        Denied(await Mgmt.ApproveAsync(Approver, Company.Id, sub.Id, sub.Revision));       // the Commercial Approver preset holds no sales code either
        Denied(await Mgmt.RejectAsync(Approver, Company.Id, sub.Id, sub.Revision, "x"));
        Denied(await Mgmt.CancelAsync(clerk.Id, Company.Id, draft.Id, draft.Revision, "x"));
        Denied(await Mgmt.GetAsync(Admin.Id, Company.Id, so.Id));                          // not even the company administrator (no preset holds the codes)
        // links: as target, as source, listing
        Denied(await LinkMgmt2.CreateAsync(clerk.Id, Company.Id, new DocumentLinkInput(so.Id, 1, dn.Id, 1, (int)CommercialLinkKind.Fulfils, 1m, "link-key-0001")));
        Denied(await LinkMgmt2.ListAsync(clerk.Id, Company.Id, so.Id));
        Denied(await LinkMgmt2.QuantitiesAsync(clerk.Id, Company.Id, so.Id));
        // the list silently omits sales documents of a branch the caller holds no sales view on (a non-sales draft would remain visible)
        var page = Ok(await Mgmt.ListPageAsync(clerk.Id, Company.Id, new CommercialDocumentFilter()));
        Assert.Empty(page.Items.Where(d => SalesDocumentTypes.IsSalesType(d.DocType)));
        Assert.Equal(0L, page.Total);
        Assert.Equal(docs, await Rows(CompanySchema.CommercialDocument.Table));            // nothing was created, changed or linked
        Assert.Equal(1L, await Rows(CompanySchema.DocumentLink.Table));                    // only the link of the delivery source exists

        // the sales permission of the branch opens that branch and no other
        var seller = await SalesHolder([.. CommercialCodes, PermissionCatalog.Codes.SalesView, PermissionCatalog.Codes.SalesUpdate], ScopeKind.Branch, Branch);
        Assert.Equal(so.Id, Ok(await Mgmt.GetAsync(seller.Id, Company.Id, so.Id)).Id);
        Assert.Contains(Ok(await Mgmt.ListPageAsync(seller.Id, Company.Id, new CommercialDocumentFilter())).Items, d => d.Id == so.Id);
        var created = Ok(await Mgmt.CreateAsync(seller.Id, Company.Id, input));
        Assert.Equal(SalesDocumentTypes.Quotation, created.DocType);
        Denied(await Mgmt.CreateAsync(seller.Id, Company.Id, input with { BranchId = other, IdempotencyKey = "gate-key-000004" }));
        // a view-only sales holder reads but cannot change
        var viewer = await SalesHolder([.. CommercialCodes, PermissionCatalog.Codes.SalesView], ScopeKind.Company, null);
        Assert.Equal(so.Id, Ok(await Mgmt.GetAsync(viewer.Id, Company.Id, so.Id)).Id);
        Denied(await Mgmt.UpdateAsync(viewer.Id, Company.Id, draft.Id, draft.Revision, input));
        Denied(await Mgmt.CreateAsync(viewer.Id, Company.Id, input with { IdempotencyKey = "gate-key-000005" }));
        Denied(await Mgmt.CreateAsync(viewer.Id, Company.Id, withSrc));
    }

    [PostgresFact]
    public async Task Submit_and_approval_refuse_a_sales_document_whose_party_is_no_longer_an_active_customer()
    {
        await PrepareGate();
        var d = Ok(await SDocs.CreateAsync(Admin.Id, Company.Id, new CommercialDocumentInput(SalesDocumentTypes.SalesOrder, Branch, Customer, "jod", Day, 1, null, "cust-key-000001", [new(Item, Unit, 1m, null)])));
        var s = Ok(await SDocs.SubmitAsync(Admin.Id, Company.Id, d.Id, d.Revision));
        // the party keeps an active SUPPLIER role, so the generic party check passes and only the sales customer check can refuse
        Ok(await Roles.CreateRoleAsync(Admin.Id, Company.Id, new Hasm.Infrastructure.Parties.PartyRoleInput(Customer, Hasm.Infrastructure.Parties.PartyRoleKind.Supplier, Hasm.Infrastructure.Parties.PartyPaymentMode.Cash, null, null, null, null)));
        await Sql($"UPDATE {PR.Table} SET {PR.IsActive} = false, {PR.Revision} = {PR.Revision} + 1 WHERE {PR.PartyId} = '{Customer}' AND {PR.Role} = 1");
        var refused = await SDocs.ApproveAsync(Approver, Company.Id, s.Id, s.Revision);
        Invalid(refused, "customer_required");
        Assert.Equal(CommercialStatus.Submitted, (await SDocs.GetAsync(Company.Id, s.Id))!.Status);
        var d2 = Ok(await SDocs.CreateAsync(Admin.Id, Company.Id, new CommercialDocumentInput(SalesDocumentTypes.SalesOrder, Branch, Customer, "jod", Day, 1, null, "cust-key-000002", [new(Item, Unit, 1m, null)])));
        Invalid(await SDocs.SubmitAsync(Admin.Id, Company.Id, d2.Id, d2.Revision), "customer_required");
    }

    // ---- review M-4 of the 3.16 branch: BEHAVIOURAL tests for three sales clauses (each fails when its clause is removed)

    [PostgresFact]
    public async Task M4a_a_replayed_create_by_a_sales_updater_without_sales_view_is_redacted_to_the_id()
    {
        await PrepareGate();
        var updater = await SalesHolder([PermissionCatalog.Codes.CommercialView, PermissionCatalog.Codes.CommercialCreate, PermissionCatalog.Codes.SalesUpdate], ScopeKind.Branch, Branch);
        var full = await SalesHolder([PermissionCatalog.Codes.CommercialView, PermissionCatalog.Codes.CommercialCreate, PermissionCatalog.Codes.SalesUpdate, PermissionCatalog.Codes.SalesView], ScopeKind.Branch, Branch);
        var input = new CommercialDocumentInput(SalesDocumentTypes.Quotation, Branch, Customer, "jod", Day, 1, null, "replay-key-0001", [new(Item, Unit, 1m, null)]);
        var first = Ok(await Mgmt.CreateAsync(updater.Id, Company.Id, input));
        Assert.False(first.Replayed);
        var replay = Ok(await Mgmt.CreateAsync(updater.Id, Company.Id, input));
        Assert.True(replay.Replayed);
        Assert.Equal(("", Guid.Empty), (replay.DocType, replay.PartyId));   // nothing of the sales document is disclosed without the sales view
        var seen = Ok(await Mgmt.CreateAsync(full.Id, Company.Id, input));
        Assert.Equal((SalesDocumentTypes.Quotation, Customer), (seen.DocType, seen.PartyId));   // a holder of the sales view receives the document
    }

    [PostgresFact]
    public async Task M4b_naming_sources_of_a_sales_document_needs_the_sales_view_even_with_the_sales_update()
    {
        await PrepareGate();
        var so = await Approved(SalesDocumentTypes.SalesOrder, [5m]);
        var input = new CommercialDocumentInput(SalesDocumentTypes.SalesInvoice, Branch, Customer, "jod", Day, 1, null, "src-key-000001", [new(Item, Unit, 1m, null, [Src(so.Id, 1, CommercialLinkKind.Invoices, 1m)])]);
        string[] codes = [PermissionCatalog.Codes.CommercialView, PermissionCatalog.Codes.CommercialCreate, PermissionCatalog.Codes.CommercialUpdate, PermissionCatalog.Codes.SalesUpdate];
        var blind = await SalesHolder(codes, ScopeKind.Branch, Branch);
        Denied(await Mgmt.CreateAsync(blind.Id, Company.Id, input));
        var sighted = await SalesHolder([.. codes, PermissionCatalog.Codes.SalesView], ScopeKind.Branch, Branch);
        Ok(await Mgmt.CreateAsync(sighted.Id, Company.Id, input with { IdempotencyKey = "src-key-000002" }));
    }

    [PostgresFact]
    public async Task M4c_a_link_whose_source_is_a_sales_document_of_a_branch_without_the_sales_update_is_refused_before_the_service_answers()
    {
        await PrepareGate();
        var other = await NewBranchId("SB8");
        var s = await Submitted(SalesDocumentTypes.SalesOrder, [5m], branch: other);
        var soOther = Ok(await SDocs.ApproveAsync(Approver, Company.Id, s.Id, s.Revision));
        var dn = Ok(await SDocs.CreateAsync(Admin.Id, Company.Id, new CommercialDocumentInput(SalesDocumentTypes.DeliveryNote, Branch, Customer, "jod", Day, 1, null, "lnk-dn-000001", [new(Item, Unit, 1m, null)])));
        var link = new DocumentLinkInput(soOther.Id, 1, dn.Id, 1, (int)CommercialLinkKind.Fulfils, 1m, "link-key-m4c01");
        string[] codes = [PermissionCatalog.Codes.CommercialView, PermissionCatalog.Codes.CommercialUpdate, PermissionCatalog.Codes.SalesView, PermissionCatalog.Codes.SalesUpdate];
        var branchOnly = await SalesHolder(codes, ScopeKind.Branch, Branch);   // sales update on the target's branch only
        Denied(await LinkMgmt2.CreateAsync(branchOnly.Id, Company.Id, link));
        var everywhere = await SalesHolder(codes, ScopeKind.Company, null);
        var r = await LinkMgmt2.CreateAsync(everywhere.Id, Company.Id, link with { IdempotencyKey = "link-key-m4c02" });
        Assert.NotEqual(ConfigStatus.Forbidden, r.Status);   // the gate lets the caller through; the service then judges the link (another branch: refused, never a 403)
    }
}
