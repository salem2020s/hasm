using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Purchasing;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using CDA = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentApproval;

namespace Hasm.Database.IntegrationTests;

/// <summary>Phase 3.23 slice (b): the tax report reads only the sealed snapshots of APPROVED documents. Disposable cluster only.</summary>
public class TaxReportTests : PurchaseTestBase
{
    [PostgresFact]
    public async Task The_tax_report_sums_sealed_snapshots_of_approved_documents_only_and_honours_branch_scope()
    {
        await Prepare();
        var a = await NewBranchId("BA"); var b = await NewBranchId("BB"); var party = await NewCustomerId("C1"); var (item, unit) = await NewItemAndUnit("TX1");
        var approver = await NewApprover();
        var docA = await NewApproved(a, party, "tax-key-000001", approver, CommercialTestType.Name, (item, unit, 2m));
        var docB = await NewApproved(b, party, "tax-key-000002", approver, CommercialTestType.Name, (item, unit, 3m));
        var draft = await NewDraft(a, party, item, unit, "tax-key-000003");                       // never counts
        var svc = new TaxReportService(Resolver);
        var all = await svc.ReportAsync(Company.Id, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), null, null, null, null);
        Assert.Equal(2, all.IncludedDocuments);
        Assert.Empty(all.ExcludedDocumentIds);
        var t = Assert.Single(all.Totals);
        Assert.Equal((2, docA.TotalNet + docB.TotalNet, docA.TotalTax + docB.TotalTax, docA.TotalGross + docB.TotalGross), (t.Documents, t.Net, t.Tax, t.Gross));
        Assert.Equal(t.Tax, all.Rows.Sum(r => r.Amount));
        Assert.DoesNotContain(draft.Id, all.ExcludedDocumentIds);
        var onlyA = await svc.ReportAsync(Company.Id, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), null, null, [a], null);
        Assert.Equal(docA.TotalTax, Assert.Single(onlyA.Totals).Tax);
        Assert.Empty((await svc.ReportAsync(Company.Id, new DateOnly(2025, 1, 1), new DateOnly(2025, 12, 31), null, null, null, null)).Totals);

        var mgmt = new TaxReportManagementService(Rbac, svc);
        var full = (await Member([PermissionCatalog.Codes.TaxView, PermissionCatalog.Codes.CommercialView], ScopeKind.Company, null)).User;
        var noTax = (await Member([PermissionCatalog.Codes.CommercialView], ScopeKind.Company, null)).User;
        var nobody = (await Member([PermissionCatalog.Codes.ItemsView], ScopeKind.Company, null)).User;
        Assert.Equal(2, Ok(await mgmt.ReportAsync(full.Id, Company.Id, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), null, null)).IncludedDocuments);
        Fails(await mgmt.ReportAsync(noTax.Id, Company.Id, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), null, null), ConfigStatus.Forbidden, "forbidden");
        Fails(await mgmt.ReportAsync(nobody.Id, Company.Id, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), null, null), ConfigStatus.Forbidden, "forbidden");
        Fails(await mgmt.ReportAsync(full.Id, Company.Id, new DateOnly(2026, 2, 1), new DateOnly(2026, 1, 1), null, null), ConfigStatus.Invalid, "validation_failed");
    }

    private Task Unguarded(string update) => Sql($"ALTER TABLE {CD.Table} DISABLE TRIGGER USER; {update}; ALTER TABLE {CD.Table} ENABLE TRIGGER USER");

    [PostgresFact]
    public async Task Branch_limited_viewers_see_only_their_branches_purchase_documents_need_the_purchasing_view_and_a_tampered_snapshot_is_excluded()
    {
        await Prepare();
        var a = await NewBranchId("BA"); var b = await NewBranchId("BB"); var party = await NewCustomerId("C1"); var (item, unit) = await NewItemAndUnit("TX1");
        var approver = await NewApprover();
        var saleA = await NewApproved(a, party, "tax-key-000011", approver, CommercialTestType.Name, (item, unit, 2m));
        var saleB = await NewApproved(b, party, "tax-key-000012", approver, CommercialTestType.Name, (item, unit, 3m));
        var purA = await NewApproved(a, party, "tax-key-000013", approver, CommercialTestType.Name, (item, unit, 4m));
        var purB = await NewApproved(b, party, "tax-key-000014", approver, CommercialTestType.Name, (item, unit, 5m));
        // the report reads only the stored columns, so two approved documents are re-typed as purchase documents (guards switched off for this test fixture only)
        await Unguarded($"UPDATE {CD.Table} SET {CD.DocType} = '{PurchaseDocumentTypes.SupplierInvoice}' WHERE {CD.Id} IN ('{purA.Id}', '{purB.Id}')");
        var svc = new TaxReportService(Resolver); var mgmt = new TaxReportManagementService(Rbac, svc);
        var (f, t) = (new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));
        static string[] Perms(params string[] p) => p;

        var company = await PHolder(Perms(PermissionCatalog.Codes.TaxView, PermissionCatalog.Codes.CommercialView, PermissionCatalog.Codes.PurchasingView), ScopeKind.Company, null);
        Assert.Equal(4, Ok(await mgmt.ReportAsync(company.Id, Company.Id, f, t, null, null)).IncludedDocuments);

        // company-wide tax view and commercial view, no purchasing view: the purchase documents are excluded from the query, not listed as tampered
        var noPurchasing = (await Member(Perms(PermissionCatalog.Codes.TaxView, PermissionCatalog.Codes.CommercialView), ScopeKind.Company, null)).User;
        var np = Ok(await mgmt.ReportAsync(noPurchasing.Id, Company.Id, f, t, null, null));
        Assert.Equal(2, np.IncludedDocuments); Assert.Empty(np.ExcludedDocumentIds);
        Assert.Equal(new[] { CommercialTestType.Name }, np.Totals.Select(x => x.DocType).Distinct());

        // company-wide tax view plus commercial and purchasing view limited to branch A: only branch A documents
        var tax = await PHolder(Perms(PermissionCatalog.Codes.TaxView), ScopeKind.Company, null);
        await PHolder(Perms(PermissionCatalog.Codes.CommercialView), ScopeKind.Branch, a, tax);
        var onlyCommercialA = Ok(await mgmt.ReportAsync(tax.Id, Company.Id, f, t, null, null));
        Assert.Equal(1, onlyCommercialA.IncludedDocuments);                                   // sale on A; no purchasing view at all
        Assert.Equal(saleA.TotalTax, Assert.Single(onlyCommercialA.Totals).Tax);
        await PHolder(Perms(PermissionCatalog.Codes.PurchasingView), ScopeKind.Branch, a, tax);
        var both = Ok(await mgmt.ReportAsync(tax.Id, Company.Id, f, t, null, null));
        Assert.Equal(2, both.IncludedDocuments);                                              // sale on A and purchase on A, never branch B
        Assert.Equal(saleA.TotalTax + purA.TotalTax, both.Totals.Sum(x => x.Tax));

        // a document whose stored hash no longer equals its snapshot's hash is excluded and listed, never summed
        await Unguarded($"UPDATE {CD.Table} SET {CDA.TaxHash} = '{new string('d', 64)}' WHERE {CD.Id} = '{saleB.Id}'");
        var after = Ok(await mgmt.ReportAsync(company.Id, Company.Id, f, t, null, null));
        Assert.Equal(3, after.IncludedDocuments);
        Assert.Equal(new[] { saleB.Id }, after.ExcludedDocumentIds);
        Assert.Equal(saleA.TotalTax + purA.TotalTax + purB.TotalTax, after.Totals.Sum(x => x.Tax));
    }

    [PostgresFact]
    public async Task Purchasing_view_on_one_branch_only_limits_purchase_documents_to_that_branch_while_sales_stay_company_wide()
    {
        await Prepare();
        var a = await NewBranchId("BA"); var b = await NewBranchId("BB"); var party = await NewCustomerId("C1"); var (item, unit) = await NewItemAndUnit("TX1");
        var approver = await NewApprover();
        var saleA = await NewApproved(a, party, "tax-key-000021", approver, CommercialTestType.Name, (item, unit, 2m));
        var saleB = await NewApproved(b, party, "tax-key-000022", approver, CommercialTestType.Name, (item, unit, 3m));
        var purA = await NewApproved(a, party, "tax-key-000023", approver, CommercialTestType.Name, (item, unit, 4m));
        var purB = await NewApproved(b, party, "tax-key-000024", approver, CommercialTestType.Name, (item, unit, 5m));
        await Unguarded($"UPDATE {CD.Table} SET {CD.DocType} = '{PurchaseDocumentTypes.SupplierInvoice}' WHERE {CD.Id} IN ('{purA.Id}', '{purB.Id}')");
        var mgmt = new TaxReportManagementService(Rbac, new TaxReportService(Resolver));
        var user = await PHolder([PermissionCatalog.Codes.TaxView, PermissionCatalog.Codes.CommercialView], ScopeKind.Company, null);
        await PHolder([PermissionCatalog.Codes.PurchasingView], ScopeKind.Branch, a, user);
        var r = Ok(await mgmt.ReportAsync(user.Id, Company.Id, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), null, null));
        Assert.Equal(3, r.IncludedDocuments);                                                  // saleA, saleB, purA - never purB
        Assert.Equal(saleA.TotalNet + saleB.TotalNet + purA.TotalNet, r.Totals.Sum(x => x.Net));
        Assert.NotEqual(saleA.TotalNet + saleB.TotalNet + purA.TotalNet + purB.TotalNet, r.Totals.Sum(x => x.Net));
    }
}
