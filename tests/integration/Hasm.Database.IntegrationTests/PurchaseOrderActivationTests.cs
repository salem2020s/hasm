using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Pricing;
using Hasm.Infrastructure.Purchasing;
using Hasm.Infrastructure.Taxes;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using LP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.LocalParty;
using NI = Hasm.Infrastructure.CompanyDatabase.CompanySchema.NumberIssue;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.15 slice S2 (D-287): the purchase order is activated in the production composition (only that type) WITHOUT any stock or ledger effect. The tests use the production registry shape (purchase_order alone),
/// the real commercial service and PostgreSQL. Disposable cluster only.
/// </summary>
public abstract class PurchaseOrderTestBase : PurchaseTestBase
{
    protected static readonly DateOnly Jan = new(2026, 1, 1);
    protected CommercialDocumentManagementService PoMgmt = null!;
    protected ICommercialDocumentTypeRegistry ProductionLike = null!;

    protected async Task PreparePo(bool purchaseTax = true)
    {
        await PreparePurchase();
        ProductionLike = new CommercialDocumentTypeRegistry([PurchaseDocumentTypes.PurchaseOrder]);
        var tx = new CompanyAuditedTransactions(Resolver, Audit, Clock);
        PDocs = new CommercialDocumentService(Resolver, tx, Clock, ProductionLike, Pricing, Tax);
        PoMgmt = new CommercialDocumentManagementService(Rbac, PDocs);
        if (purchaseTax)
        {
            var vat = Ok(await Tax.CreateTaxAsync(Admin.Id, Company.Id, new TaxInput("PVAT", "ضريبة", "VAT")));
            Ok(await Tax.AddRateAsync(Admin.Id, Company.Id, vat.Id, new TaxRateInput(Jan, TaxTreatment.Standard, 16m)));
            await NoDefaultUntaxed(PurchaseDocumentTypes.PurchaseOrder, CommercialDefaults.PurchaseTaxOperation);
            Ok(await Tax.CreateRuleAsync(Admin.Id, Company.Id, new TaxRuleInput(PurchaseDocumentTypes.PurchaseOrder, CommercialDefaults.PurchaseTaxOperation, null, null, vat.Id, 10, [], Jan, null)));
        }
        else await NoDefaultUntaxed(PurchaseDocumentTypes.PurchaseOrder, CommercialDefaults.PurchaseTaxOperation);   // P1-9 (D-520): no purchase rule at all, so the order is refused
    }

    protected async Task<CommercialDocumentView> PricedDraft(params decimal[] quantities)
    {
        var doc = await NewPurchase(PurchaseDocumentTypes.PurchaseOrder, null, null, quantities);
        var header = Ok(await Purchases.SaveHeaderAsync(Admin.Id, Company.Id, doc.Id, 0, new PurchaseHeaderInput(null, null, "ref")));
        Ok(await Purchases.SetPricesAsync(Admin.Id, Company.Id, doc.Id, header.Header!.Revision, Prices([.. quantities.Select((_, i) => (i + 1, 10m, 0m))])));
        return (await PDocs.GetAsync(Company.Id, doc.Id))!;   // F-371 (D-441): purchase edits advance the commercial revision
    }

    protected static void Invalid<T>(ConfigResult<T> r, string field, string code)
    {
        Assert.Equal(ConfigStatus.Invalid, r.Status);
        Assert.Contains(r.Fields!, f => f.Field == field && f.Code == code);
    }

    protected async Task<(long Journal, long Stock)> Effects() =>
        (await Rows(CompanySchema.JournalEntry.Table), await Rows(CompanySchema.StockDocument.Table));
}

public class PurchaseOrderLifecycleTests : PurchaseOrderTestBase
{
    [PostgresFact]
    public async Task An_order_is_priced_from_its_sealed_entered_prices_never_the_customer_list_taxed_with_the_purchase_operation_approved_and_numbered_with_no_stock_or_ledger_effect()
    {
        await PreparePo();
        // a customer price list for the same item must play no part in a purchase order
        var list = Ok(await Pricing.CreatePriceListAsync(Admin.Id, Company.Id, new PriceListInput("PL-SALE", "قائمة", "Sale list", 10, "JOD", Jan, null, true, null)));
        Ok(await Pricing.CreateEntryAsync(Admin.Id, Company.Id, list.Id, new PriceEntryInput(Item, null, Unit, 0m, 99m, null)));
        var effects = await Effects();
        var approver = await NewApprover();

        var doc = await NewPurchase(quantities: [2m, 3m]);
        var header = Ok(await Purchases.SaveHeaderAsync(Admin.Id, Company.Id, doc.Id, 0, new PurchaseHeaderInput(null, null, "ref")));
        Ok(await Purchases.SetPricesAsync(Admin.Id, Company.Id, doc.Id, header.Header!.Revision, Prices((1, 10.5m, 10m), (2, 4m, 0m))));   // nets 9.45 and 4: lines 18.9 and 12
        var submitted = Ok(await PDocs.SubmitAsync(Admin.Id, Company.Id, doc.Id, await Rev(doc.Id)));
        Assert.Equal([18.9m, 12m], submitted.Lines.Select(l => l.LineNet!.Value));
        Assert.Equal((30.9m, 4.94m, 35.84m), (submitted.TotalNet!.Value, submitted.TotalTax!.Value, submitted.TotalGross!.Value));   // 16 % of 18.9 = 3.02 and of 12 = 1.92, per line
        var sealedHash = await Sql<string>($"SELECT {CompanySchema.PurchaseDocumentLine.SnapshotHash} FROM {CompanySchema.PurchaseDocumentLine.Table} WHERE {CompanySchema.PurchaseDocumentLine.DocumentId} = '{doc.Id}' AND {CompanySchema.PurchaseDocumentLine.LineNo} = 1");
        Assert.Equal(sealedHash, submitted.Lines[0].PricingHash);   // the commercial line carries the very snapshot S1 sealed

        var approved = Ok(await PDocs.ApproveAsync(approver, Company.Id, submitted.Id, submitted.Revision));
        Assert.Equal(CommercialStatus.Approved, approved.Status);
        Assert.StartsWith("PO-", approved.OfficialNumber!);
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {NI.Table} WHERE {NI.DocType} = 'purchase_order'"));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {NI.Table}"));   // and nothing else was numbered
        Assert.Equal(effects, await Effects());                                  // no journal entry, no stock document, during the whole life of the order
    }

    [PostgresFact]
    public async Task Submit_refuses_a_missing_or_stale_sealed_price_or_a_party_that_is_no_longer_a_supplier()
    {
        await PreparePo();
        // no price at all, and a price for only one of two lines
        var none = await NewPurchase(quantities: [1m, 1m]);
        Invalid(await PDocs.SubmitAsync(Admin.Id, Company.Id, none.Id, none.Revision), "lines[0]", "purchase_price_missing");
        Ok(await Purchases.SaveHeaderAsync(Admin.Id, Company.Id, none.Id, 0, new PurchaseHeaderInput(null, null, null)));
        Assert.False((await Purchases.SetPricesAsync(Admin.Id, Company.Id, none.Id, 1, Prices((1, 5m, 0m)))).IsOk);   // a price set names EVERY line (S1)
        Invalid(await PDocs.SubmitAsync(Admin.Id, Company.Id, none.Id, await Rev(none.Id)), "lines[0]", "purchase_price_missing");
        // the quantity changes after pricing: stale
        var stale = await PricedDraft(2m);
        var edited = Ok(await PDocs.UpdateAsync(Admin.Id, Company.Id, stale.Id, stale.Revision, new CommercialDocumentInput(PurchaseDocumentTypes.PurchaseOrder, Branch, Supplier, "jod", Day, 1, null, null, [new(Item, Unit, 5m, null)])));
        Invalid(await PDocs.SubmitAsync(Admin.Id, Company.Id, edited.Id, edited.Revision), "lines[0]", "purchase_price_stale");
        // the document date changes after pricing: stale
        var dated = await PricedDraft(1m);
        var moved = Ok(await PDocs.UpdateAsync(Admin.Id, Company.Id, dated.Id, dated.Revision, new CommercialDocumentInput(PurchaseDocumentTypes.PurchaseOrder, Branch, Supplier, "jod", Day.AddDays(1), 1, null, null, [new(Item, Unit, 1m, null)])));
        Invalid(await PDocs.SubmitAsync(Admin.Id, Company.Id, moved.Id, moved.Revision), "lines[0]", "purchase_price_stale");
        // the supplier is deactivated after pricing
        var gone = await PricedDraft(1m);
        await Sql($"UPDATE {LP.Table} SET {LP.IsActive} = false, {LP.Revision} = {LP.Revision} + 1 WHERE {LP.Id} = '{Supplier}'");
        Invalid(await PDocs.SubmitAsync(Admin.Id, Company.Id, gone.Id, gone.Revision), "partyId", "supplier_required");
        Assert.All(new[] { none.Id, stale.Id, dated.Id, gone.Id }, id => Assert.Equal(CommercialStatus.Draft, PDocs.GetAsync(Company.Id, id).Result!.Status));
        Assert.Equal(0L, await Rows(CompanySchema.JournalEntry.Table));
    }

    /// <summary>
    /// C-4 (PURCHASING-S2-FOLLOWUPS L2): the supplier re-check at submit locks the party and its supplier role FOR SHARE (after the document row, the same order as every write), so a deactivation that is
    /// in flight is waited for and then seen. Without the lock the check reads the old committed row, the submit succeeds and a document of a deactivated supplier is committed (the stale read).
    /// </summary>
    [PostgresTheory]
    [InlineData("party")]
    [InlineData("role")]
    public async Task The_supplier_recheck_at_submit_waits_for_a_concurrent_deactivation_of_the_party_or_its_supplier_role_and_refuses(string what)
    {
        await PreparePo();
        var doc = await PricedDraft(1m);
        var deactivate = what == "party"
            ? $"UPDATE {LP.Table} SET {LP.IsActive} = false, {LP.Revision} = {LP.Revision} + 1 WHERE {LP.Id} = '{Supplier}'"
            : $"UPDATE {CompanySchema.PartyRole.Table} SET {CompanySchema.PartyRole.IsActive} = false, {CompanySchema.PartyRole.Revision} = {CompanySchema.PartyRole.Revision} + 1 WHERE {CompanySchema.PartyRole.PartyId} = '{Supplier}' AND {CompanySchema.PartyRole.Role} = 2";
        await using var other = new Npgsql.NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await other.OpenAsync();
        await using var otherTx = await other.BeginTransactionAsync();
        await using (var cmd = new Npgsql.NpgsqlCommand(deactivate, other, otherTx)) Assert.Equal(1, await cmd.ExecuteNonQueryAsync());   // uncommitted: the second session's change is in flight
        var submit = Task.Run(() => PDocs.SubmitAsync(Admin.Id, Company.Id, doc.Id, doc.Revision));
        await Task.Delay(2000);
        Assert.False(submit.IsCompleted, "the supplier re-check must wait for the in-flight change (a completed submit is the stale read)");
        await otherTx.CommitAsync();
        Invalid(await submit.WaitAsync(TimeSpan.FromSeconds(30)), "partyId", what == "party" ? "supplier_required" : "party_role_required");   // the role row is already locked FOR SHARE by the generic party check (pinned here); the party row is the L2 gap
        Assert.Equal(CommercialStatus.Draft, (await PDocs.GetAsync(Company.Id, doc.Id))!.Status);
    }

    [PostgresFact]
    public async Task Without_a_purchase_tax_rule_the_order_is_refused_no_tax_rule_and_a_missing_tax_policy_refuses_submit()
    {
        await PreparePo(purchaseTax: false);
        // P1-9 (D-520): a missing purchase rule is refused `no_tax_rule`, never read as zero tax (the earlier behaviour carried no tax); nothing is invented and the draft stays a draft
        var doc = await PricedDraft(2m);
        Invalid(await PDocs.SubmitAsync(Admin.Id, Company.Id, doc.Id, doc.Revision), "lines[0]", "no_tax_rule");
        Assert.Equal(CommercialStatus.Draft, (await PDocs.GetAsync(Company.Id, doc.Id))!.Status);

        // no saved tax policy at all: the tax resolver answers no_tax_policy and the submit is refused (nothing is invented)
        await Sql($"ALTER TABLE {CompanySchema.TaxPolicyVersion.Table} DISABLE TRIGGER USER");   // the test cluster only: the guard is append-only, so a company without a policy is simulated by switching it off for one statement
        await Sql($"DELETE FROM {CompanySchema.TaxPolicyVersion.Table}");
        await Sql($"ALTER TABLE {CompanySchema.TaxPolicyVersion.Table} ENABLE TRIGGER USER");
        var other = await PricedDraft(1m);
        Invalid(await PDocs.SubmitAsync(Admin.Id, Company.Id, other.Id, other.Revision), "lines[0]", "no_tax_policy");
        Assert.Equal(CommercialStatus.Draft, (await PDocs.GetAsync(Company.Id, other.Id))!.Status);
    }

    [PostgresFact]
    public async Task A_sealed_price_that_no_longer_verifies_is_refused_as_invalid_evidence()
    {
        await PreparePo();
        var doc = await PricedDraft(2m);
        // the database guards refuse a direct edit of a sealed line, so the corruption is simulated by disabling user triggers for this one statement inside the test cluster
        await Sql($"ALTER TABLE {CompanySchema.PurchaseDocumentLine.Table} DISABLE TRIGGER USER");
        await Sql($"UPDATE {CompanySchema.PurchaseDocumentLine.Table} SET {CompanySchema.PurchaseDocumentLine.LineNet} = {CompanySchema.PurchaseDocumentLine.LineNet} + 1 WHERE {CompanySchema.PurchaseDocumentLine.DocumentId} = '{doc.Id}'");
        await Sql($"ALTER TABLE {CompanySchema.PurchaseDocumentLine.Table} ENABLE TRIGGER USER");
        Invalid(await PDocs.SubmitAsync(Admin.Id, Company.Id, doc.Id, doc.Revision), "lines[0]", "purchase_price_invalid");
    }

    [PostgresFact]
    public async Task The_sale_quote_path_is_unchanged_for_a_non_purchase_type()
    {
        await PreparePo();
        var branch = await NewBranchId("SB1"); var customer = await NewCustomerId("SC1"); var (item, unit) = await NewItemAndUnit("SPI");
        var list = Ok(await Pricing.CreatePriceListAsync(Admin.Id, Company.Id, new PriceListInput("PL-S2", "قائمة", "Sale list", 10, "JOD", Jan, null, true, null)));
        Ok(await Pricing.CreateEntryAsync(Admin.Id, Company.Id, list.Id, new PriceEntryInput(item, null, unit, 0m, 7m, null)));
        var d = await NewDraft(branch, customer, item, unit, "sale-key-00001", qty: 2m);
        var s = Ok(await Docs.SubmitAsync(Admin.Id, Company.Id, d.Id, d.Revision));
        Assert.Equal(14m, s.Lines[0].LineNet);
    }
}

public class PurchaseOrderAccessTests : PurchaseOrderTestBase
{
    private static readonly string[] Commercial = [PermissionCatalog.Codes.CommercialView, PermissionCatalog.Codes.CommercialCreate, PermissionCatalog.Codes.CommercialUpdate, PermissionCatalog.Codes.CommercialSubmit];

    [PostgresFact]
    public async Task A_caller_without_the_purchasing_permissions_cannot_create_read_list_change_or_submit_an_order_through_the_generic_commercial_services_and_the_permissions_work_per_branch()
    {
        await PreparePo();
        var other = await NewBranchId("PB2");
        var order = await PricedDraft(1m);
        var otherOrder = await NewPurchase(branch: other);
        var plain = await PHolder(Commercial, ScopeKind.Branch, Branch);
        var reader = await PHolder([.. Commercial, PermissionCatalog.Codes.PurchasingView], ScopeKind.Branch, Branch);
        var editor = await PHolder([.. Commercial, PermissionCatalog.Codes.PurchasingView, PermissionCatalog.Codes.PurchasingUpdate], ScopeKind.Branch, Branch);
        var input = new CommercialDocumentInput(PurchaseDocumentTypes.PurchaseOrder, Branch, Supplier, "jod", Day, 1, null, "po-access-0001", [new(Item, Unit, 1m, null)]);

        // no purchasing permission: every door answers forbidden and the order stays invisible
        Refused(await PoMgmt.CreateAsync(plain.Id, Company.Id, input), ConfigStatus.Forbidden, "forbidden");
        Refused(await PoMgmt.GetAsync(plain.Id, Company.Id, order.Id), ConfigStatus.Forbidden, "forbidden");
        Refused(await PoMgmt.UpdateAsync(plain.Id, Company.Id, order.Id, order.Revision, input), ConfigStatus.Forbidden, "forbidden");
        Refused(await PoMgmt.SubmitAsync(plain.Id, Company.Id, order.Id, order.Revision), ConfigStatus.Forbidden, "forbidden");
        Refused(await PoMgmt.ApprovalProgressAsync(plain.Id, Company.Id, order.Id), ConfigStatus.Forbidden, "forbidden");
        Assert.Empty(Ok(await PoMgmt.ListAsync(plain.Id, Company.Id, new CommercialDocumentFilter())));
        var linkMgmt = new DocumentLinkManagementService(Rbac, new DocumentLinkService(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Clock, ProductionLike), PDocs);
        Refused(await linkMgmt.QuantitiesAsync(plain.Id, Company.Id, order.Id), ConfigStatus.Forbidden, "forbidden");
        Refused(await linkMgmt.ListAsync(plain.Id, Company.Id, order.Id), ConfigStatus.Forbidden, "forbidden");

        // the purchasing view reads and lists the order of ITS branch only, and still changes nothing
        Assert.Equal(order.Id, Ok(await PoMgmt.GetAsync(reader.Id, Company.Id, order.Id)).Id);
        Assert.Equal([order.Id], Ok(await PoMgmt.ListAsync(reader.Id, Company.Id, new CommercialDocumentFilter())).Select(d => d.Id));
        Refused(await PoMgmt.GetAsync(reader.Id, Company.Id, otherOrder.Id), ConfigStatus.Forbidden, "forbidden");
        Refused(await PoMgmt.UpdateAsync(reader.Id, Company.Id, order.Id, order.Revision, input), ConfigStatus.Forbidden, "forbidden");
        Refused(await PoMgmt.SubmitAsync(reader.Id, Company.Id, order.Id, order.Revision), ConfigStatus.Forbidden, "forbidden");
        Refused(await PoMgmt.CreateAsync(reader.Id, Company.Id, input), ConfigStatus.Forbidden, "forbidden");

        // the privileged purchasing update (with the commercial permission) creates and submits on its own branch only
        var created = Ok(await PoMgmt.CreateAsync(editor.Id, Company.Id, input));
        Assert.Equal(PurchaseDocumentTypes.PurchaseOrder, created.DocType);
        Refused(await PoMgmt.CreateAsync(editor.Id, Company.Id, input with { BranchId = other, IdempotencyKey = "po-access-0002" }), ConfigStatus.Forbidden, "forbidden");
        Refused(await PoMgmt.SubmitAsync(editor.Id, Company.Id, otherOrder.Id, otherOrder.Revision), ConfigStatus.Forbidden, "forbidden");
        Assert.Equal(CommercialStatus.Submitted, Ok(await PoMgmt.SubmitAsync(editor.Id, Company.Id, order.Id, order.Revision)).Status);
    }

    [PostgresFact]
    public async Task A_non_purchase_document_is_not_affected_by_the_purchasing_gate()
    {
        await PreparePo();
        var branch = await NewBranchId("PB3"); var customer = await NewCustomerId("PC3"); var (item, unit) = await NewItemAndUnit("PI3");
        var plain = await PHolder(Commercial, ScopeKind.Branch, branch);
        var mgmt = new CommercialDocumentManagementService(Rbac, Docs);   // the test composition (commercial_test)
        var made = Ok(await mgmt.CreateAsync(plain.Id, Company.Id, Doc(branch, customer, item, unit, "sale-access-001")));
        Assert.Equal(made.Id, Ok(await mgmt.GetAsync(plain.Id, Company.Id, made.Id)).Id);
        Assert.Contains(made.Id, Ok(await mgmt.ListAsync(plain.Id, Company.Id, new CommercialDocumentFilter())).Select(d => d.Id));
    }
}

public class PurchaseOrderApprovalGateTests : PurchaseOrderTestBase
{
    [PostgresFact]
    public async Task Holding_the_commercial_approve_cancel_or_close_permission_without_the_purchasing_update_never_reaches_a_purchase_order_and_a_branch_grant_stops_at_its_branch()
    {
        await PreparePo();
        var other = await NewBranchId("PB9");
        var tx = new CompanyAuditedTransactions(Resolver, Audit, Clock);
        var links = new DocumentLinkService(Resolver, tx, Clock, ProductionLike);
        var linkMgmt = new DocumentLinkManagementService(Rbac, links, PDocs);
        var approver = await NewApprover();
        var d1 = await PricedDraft(1m);
        var submitted = Ok(await PDocs.SubmitAsync(Admin.Id, Company.Id, d1.Id, d1.Revision));
        var approvedDoc = Ok(await PDocs.ApproveAsync(approver, Company.Id, submitted.Id, submitted.Revision));
        var d2 = await PricedDraft(1m);
        var pending = Ok(await PDocs.SubmitAsync(Admin.Id, Company.Id, d2.Id, d2.Revision));
        var draft = await PricedDraft(1m);
        string[] commercial = [PermissionCatalog.Codes.CommercialView, PermissionCatalog.Codes.CommercialUpdate, PermissionCatalog.Codes.CommercialSubmit, PermissionCatalog.Codes.CommercialApprove, PermissionCatalog.Codes.CommercialCancel, PermissionCatalog.Codes.CommercialClose];
        var holder = await PHolder([.. commercial, PermissionCatalog.Codes.PurchasingView], ScopeKind.Branch, Branch);   // purchasing VIEW only
        var before = (await Effects(), await Sql<long>($"SELECT count(*) FROM {CD.Table}"));

        Refused(await PoMgmt.ApproveAsync(holder.Id, Company.Id, pending.Id, pending.Revision), ConfigStatus.Forbidden, "forbidden");
        Refused(await PoMgmt.RejectAsync(holder.Id, Company.Id, pending.Id, pending.Revision, "no"), ConfigStatus.Forbidden, "forbidden");
        Refused(await PoMgmt.WithdrawAsync(holder.Id, Company.Id, pending.Id, pending.Revision), ConfigStatus.Forbidden, "forbidden");
        Refused(await PoMgmt.CancelAsync(holder.Id, Company.Id, draft.Id, draft.Revision, "no"), ConfigStatus.Forbidden, "forbidden");
        Refused(await PoMgmt.CancelAsync(holder.Id, Company.Id, approvedDoc.Id, approvedDoc.Revision, "no"), ConfigStatus.Forbidden, "forbidden");
        Refused(await linkMgmt.ShortCloseAsync(holder.Id, Company.Id, approvedDoc.Id, approvedDoc.Revision, new ShortCloseInput("reason", null, "po-gate-sc-0001")), ConfigStatus.Forbidden, "forbidden");
        Refused(await linkMgmt.CreateAsync(holder.Id, Company.Id, new DocumentLinkInput(approvedDoc.Id, 1, approvedDoc.Id, 1, 1, 1m, "po-gate-lk-0001")), ConfigStatus.Forbidden, "forbidden");
        Assert.Equal(CommercialStatus.Submitted, (await PDocs.GetAsync(Company.Id, pending.Id))!.Status);
        Assert.Equal(CommercialStatus.Draft, (await PDocs.GetAsync(Company.Id, draft.Id))!.Status);
        Assert.Equal(before, (await Effects(), await Sql<long>($"SELECT count(*) FROM {CD.Table}")));

        // branch scoping of BOTH halves: commercial codes on the order's branch with the purchasing codes ONLY on another branch, and the mirror (purchasing on the order's branch, commercial codes only elsewhere)
        string[] purchasing = [PermissionCatalog.Codes.PurchasingView, PermissionCatalog.Codes.PurchasingUpdate];
        var purchasingElsewhere = await PHolder(commercial, ScopeKind.Branch, Branch);
        await PHolder(purchasing, ScopeKind.Branch, other, purchasingElsewhere);
        Refused(await PoMgmt.CancelAsync(purchasingElsewhere.Id, Company.Id, draft.Id, draft.Revision, "no"), ConfigStatus.Forbidden, "forbidden");
        Refused(await PoMgmt.GetAsync(purchasingElsewhere.Id, Company.Id, draft.Id), ConfigStatus.Forbidden, "forbidden");
        Refused(await PoMgmt.SubmitAsync(purchasingElsewhere.Id, Company.Id, draft.Id, draft.Revision), ConfigStatus.Forbidden, "forbidden");
        var commercialElsewhere = await PHolder(purchasing, ScopeKind.Branch, Branch);
        await PHolder(commercial, ScopeKind.Branch, other, commercialElsewhere);
        Refused(await PoMgmt.CancelAsync(commercialElsewhere.Id, Company.Id, draft.Id, draft.Revision, "no"), ConfigStatus.Forbidden, "forbidden");
        Refused(await PoMgmt.GetAsync(commercialElsewhere.Id, Company.Id, draft.Id), ConfigStatus.Forbidden, "forbidden");
        // and a holder of both on the right branch is NOT refused (the gates are not simply closed)
        var both = await PHolder([.. commercial, .. purchasing], ScopeKind.Branch, Branch);
        Assert.Equal(draft.Id, Ok(await PoMgmt.GetAsync(both.Id, Company.Id, draft.Id)).Id);

        // link creation: the source gate and the target gate are each decisive. The non-purchase document is a commercial_test draft of the same branch.
        var customer = await NewCustomerId("PGC"); var (ci, cu) = await NewItemAndUnit("PGI");
        var plainDoc = Ok(await Docs.CreateAsync(Admin.Id, Company.Id, Doc(Branch, customer, ci, cu, "po-gate-plain-01")));
        var noPurchasing = await PHolder(commercial, ScopeKind.Branch, Branch);
        var withPurchasing = await PHolder([.. commercial, .. purchasing], ScopeKind.Branch, Branch);
        DocumentLinkInput L(Guid from, Guid to, string key) => new(from, 1, to, 1, 1, 1m, key);
        // purchase SOURCE, non-purchase target: only the source gate can refuse
        Refused(await linkMgmt.CreateAsync(noPurchasing.Id, Company.Id, L(approvedDoc.Id, plainDoc.Id, "po-gate-lk-0002")), ConfigStatus.Forbidden, "forbidden");
        Assert.NotEqual(ConfigStatus.Forbidden, (await linkMgmt.CreateAsync(withPurchasing.Id, Company.Id, L(approvedDoc.Id, plainDoc.Id, "po-gate-lk-0003"))).Status);
        // non-purchase SOURCE, purchase target: only the target gate can refuse
        Refused(await linkMgmt.CreateAsync(noPurchasing.Id, Company.Id, L(plainDoc.Id, approvedDoc.Id, "po-gate-lk-0004")), ConfigStatus.Forbidden, "forbidden");
        Assert.NotEqual(ConfigStatus.Forbidden, (await linkMgmt.CreateAsync(withPurchasing.Id, Company.Id, L(plainDoc.Id, approvedDoc.Id, "po-gate-lk-0005"))).Status);
        Assert.Equal(CommercialStatus.Draft, (await PDocs.GetAsync(Company.Id, draft.Id))!.Status);
    }
}

public class PurchaseOrderInertGatesTests : PurchaseOrderTestBase
{
    [PostgresFact]
    public async Task An_approved_order_cannot_be_short_closed_or_linked_and_the_approval_policy_and_numbering_cover_the_type()
    {
        await PreparePo();
        var tx = new CompanyAuditedTransactions(Resolver, Audit, Clock);
        var links = new DocumentLinkService(Resolver, tx, Clock, ProductionLike);
        var approver = await NewApprover();
        var doc = await PricedDraft(1m);
        var s = Ok(await PDocs.SubmitAsync(Admin.Id, Company.Id, doc.Id, doc.Revision));
        var approved = Ok(await PDocs.ApproveAsync(approver, Company.Id, s.Id, s.Revision));
        // short close stays fail-closed until SHORT-CLOSE-READINGS is answered
        Refused(await links.ShortCloseAsync(Admin.Id, Company.Id, approved.Id, approved.Revision, new ShortCloseInput("reason", null, "sc-po-key-0001")), ConfigStatus.Conflict, "short_close_not_allowed_for_type");
        Assert.Empty(ProductionLike.LinkPairs); Assert.Empty(ProductionLike.ShortCloseTypes);
        Assert.Equal(0L, await Rows(CompanySchema.JournalEntry.Table));
        Assert.Equal(0L, await Rows(CompanySchema.StockDocument.Table));

        // the approval-policy engine covers the registered type and still refuses an unregistered purchase type
        var policies = new ApprovalPolicyService(Resolver, tx, Clock, ProductionLike);
        Ok(await policies.CreateAsync(Admin.Id, Company.Id, new ApprovalPolicyInput(PurchaseDocumentTypes.PurchaseOrder, "manual", null, 0m, 1, "سياسة", "Purchase order policy")));
        Assert.False((await policies.CreateAsync(Admin.Id, Company.Id, new ApprovalPolicyInput(PurchaseDocumentTypes.GoodsReceipt, "manual", null, 0m, 1, "سياسة", "Receipt policy"))).IsOk);

        // numbering: the default rule of the type is visible and prefixed
        var numbering = new NumberingService(Resolver, tx, Clock);
        Assert.Equal("PO", (await numbering.GetAsync(Company.Id, DocumentTypes.PurchaseOrder))!.Prefix);
    }
}
