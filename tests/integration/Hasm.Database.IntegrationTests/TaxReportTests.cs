using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Database.IntegrationTests;

/// <summary>Phase 3.23 slice (b): the tax report reads only the sealed snapshots of APPROVED documents. Disposable cluster only.</summary>
public class TaxReportTests : CommercialTestBase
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
}
