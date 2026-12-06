using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Purchasing;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// F-371 / PKG-SEC-02 (D-441): a purchase header or price edit is an edit of the commercial document, so its author becomes the document's last editor and can never approve it (D-066, D-158).
/// Disposable cluster only.
/// </summary>
public class PurchaseOrderPriceSetterIndependenceTests : PurchaseOrderTestBase
{
    [PostgresFact]
    public async Task Purchase_price_setter_cannot_approve()
    {
        await PreparePo();
        var setter = await NewApprover();
        var third = await NewApprover();
        var doc = await PricedDraft(1m);                                   // created, header and prices by Admin
        var header = (await Purchases.GetAsync(Company.Id, doc.Id))!.Header!;
        Ok(await Purchases.SetPricesAsync(setter, Company.Id, doc.Id, header.Revision, Prices((1, 250m, 0m))));
        doc = (await PDocs.GetAsync(Company.Id, doc.Id))!;
        var submitted = Ok(await PDocs.SubmitAsync(Admin.Id, Company.Id, doc.Id, doc.Revision));
        Refused(await PDocs.ApproveAsync(setter, Company.Id, submitted.Id, submitted.Revision), ConfigStatus.Conflict, "approver_not_independent");
        Assert.Equal(CommercialStatus.Approved, Ok(await PDocs.ApproveAsync(third, Company.Id, submitted.Id, submitted.Revision)).Status);   // a third user may
    }

    [PostgresFact]
    public async Task Purchase_header_editor_cannot_approve()
    {
        await PreparePo();
        var editor = await NewApprover();
        var doc = await PricedDraft(1m);
        var header = (await Purchases.GetAsync(Company.Id, doc.Id))!.Header!;
        Ok(await Purchases.SaveHeaderAsync(editor, Company.Id, doc.Id, header.Revision, new PurchaseHeaderInput("SUP-1", null, "changed")));
        doc = (await PDocs.GetAsync(Company.Id, doc.Id))!;
        var submitted = Ok(await PDocs.SubmitAsync(Admin.Id, Company.Id, doc.Id, doc.Revision));
        Refused(await PDocs.ApproveAsync(editor, Company.Id, submitted.Id, submitted.Revision), ConfigStatus.Conflict, "approver_not_independent");
    }
}
