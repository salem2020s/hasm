using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Parties;
using Hasm.Infrastructure.Sales;
using SH = Hasm.Infrastructure.CompanyDatabase.CompanySchema.SalesDocumentHeader;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// MASTER-01 review F2 (M-SAL-06), behavioural proof through the REAL SalesDocumentService and a real company database: the sales representative (and every other header field) may change only while the document is a Draft.
/// The refusal is produced by the shared write gate (<c>GateAsync</c>, stable code <c>document_not_draft</c>) BEFORE the in-service <c>SalesRepresentativeSeal</c> can be reached, so the seal call in SaveHeaderAsync is defence in depth and
/// this class asserts the observable contract: the code, and that the stored header (representative, texts, header revision), the commercial document revision and the HeaderSaved audit count are UNCHANGED on refusal.
/// A withdrawal returns the document to Draft, where the change is allowed again (the seal follows the status, not the history).
/// Mutation notes (each makes at least one assertion fail): (M-A) drop the Draft check in <c>GateAsync</c> and the seal call, so a submitted header is saved: the refusal assertions and the unchanged-state assertions fail;
/// (M-B) make the gate refuse every header save, including in Draft: the Draft-acceptance assertions fail; (M-C) write the header before the status check (refusal after a partial write): the unchanged-header assertion fails.
/// Disposable cluster only. Run through scripts/test-pg/cloud-validate.sh.
/// </summary>
public class MasterSalesDraftImmutabilityPgTests : SalesSkeletonBase
{
    private async Task<(Guid RepB, Guid DocId)> NewDocWithHeader()
    {
        await PrepareSkeleton();
        var repB = Ok(await Roles.CreateRepresentativeAsync(Admin.Id, Company.Id, new SalesRepresentativeInput("R9", "مندوب ب", "Rep B", null))).Id;
        var doc = await NewSale(SalesDocumentTypes.SalesOrder);
        return (repB, doc.Id);
    }

    private async Task<(long HeaderRev, Guid? Rep, string? Ref, string? CustRef, long DocRev, long Audits)> State(Guid docId)
    {
        var h = (await Sales.GetAsync(Company.Id, docId))!.Header;
        return (h?.Revision ?? 0, h?.RepresentativeId, h?.Reference, h?.CustomerReference, await Rev(docId), await Events(SalesAuditEvents.HeaderSaved));
    }

    [PostgresFact]
    public async Task The_representative_changes_freely_while_draft_including_to_none()
    {
        var (repB, docId) = await NewDocWithHeader();
        var h1 = Ok(await Sales.SaveHeaderAsync(Admin.Id, Company.Id, docId, 0, new SalesHeaderInput("r", "c", Rep)));
        Assert.Equal((1L, Rep), (h1.Header!.Revision, h1.Header.RepresentativeId));
        var h2 = Ok(await Sales.SaveHeaderAsync(Admin.Id, Company.Id, docId, 1, new SalesHeaderInput("r", "c", repB)));
        Assert.Equal((2L, repB), (h2.Header!.Revision, h2.Header.RepresentativeId));
        var h3 = Ok(await Sales.SaveHeaderAsync(Admin.Id, Company.Id, docId, 2, new SalesHeaderInput("r", "c", null)));
        Assert.Equal((3L, (Guid?)null), (h3.Header!.Revision, h3.Header.RepresentativeId));
        Assert.Equal(3L, await Events(SalesAuditEvents.HeaderSaved));
        Assert.Equal(3L, await Sql<long>($"SELECT {SH.Revision} FROM {SH.Table} WHERE {SH.DocumentId} = '{docId}'"));
    }

    [PostgresFact]
    public async Task After_submission_a_representative_change_is_refused_with_document_not_draft_and_nothing_changes()
    {
        var (repB, docId) = await NewDocWithHeader();
        Ok(await Sales.SaveHeaderAsync(Admin.Id, Company.Id, docId, 0, new SalesHeaderInput("ref-1", "cust-1", Rep)));
        var doc = (await SDocs.GetAsync(Company.Id, docId))!;
        Ok(await SDocs.SubmitAsync(Admin.Id, Company.Id, docId, doc.Revision));
        var before = await State(docId);
        Assert.Equal(CommercialStatus.Submitted, (await SDocs.GetAsync(Company.Id, docId))!.Status);

        // another representative, no representative, and the same representative with a stale or the current header revision: every one is refused by the status, never by the revision
        Refused(await Sales.SaveHeaderAsync(Admin.Id, Company.Id, docId, before.HeaderRev, new SalesHeaderInput("ref-1", "cust-1", repB)), ConfigStatus.Conflict, "document_not_draft");
        Refused(await Sales.SaveHeaderAsync(Admin.Id, Company.Id, docId, before.HeaderRev, new SalesHeaderInput("ref-1", "cust-1", null)), ConfigStatus.Conflict, "document_not_draft");
        Refused(await Sales.SaveHeaderAsync(Admin.Id, Company.Id, docId, before.HeaderRev, new SalesHeaderInput("ref-1", "cust-1", Rep)), ConfigStatus.Conflict, "document_not_draft");
        Refused(await Sales.SaveHeaderAsync(Admin.Id, Company.Id, docId, before.HeaderRev + 7, new SalesHeaderInput("ref-1", "cust-1", repB)), ConfigStatus.Conflict, "document_not_draft");

        Assert.Equal(before, await State(docId));
        Assert.Equal(Rep, before.Rep);
        Assert.Equal(before.HeaderRev, await Sql<long>($"SELECT {SH.Revision} FROM {SH.Table} WHERE {SH.DocumentId} = '{docId}'"));
    }

    [PostgresFact]
    public async Task After_submission_the_other_header_fields_are_equally_immutable_and_a_missing_header_cannot_be_created()
    {
        var (repB, docId) = await NewDocWithHeader();
        Ok(await Sales.SaveHeaderAsync(Admin.Id, Company.Id, docId, 0, new SalesHeaderInput("ref-1", "cust-1", Rep)));
        var doc = (await SDocs.GetAsync(Company.Id, docId))!;
        Ok(await SDocs.SubmitAsync(Admin.Id, Company.Id, docId, doc.Revision));
        var before = await State(docId);
        Refused(await Sales.SaveHeaderAsync(Admin.Id, Company.Id, docId, before.HeaderRev, new SalesHeaderInput("changed", "cust-1", Rep)), ConfigStatus.Conflict, "document_not_draft");
        Refused(await Sales.SaveHeaderAsync(Admin.Id, Company.Id, docId, before.HeaderRev, new SalesHeaderInput("ref-1", "changed", Rep)), ConfigStatus.Conflict, "document_not_draft");
        Refused(await Sales.SaveHeaderAsync(Admin.Id, Company.Id, docId, before.HeaderRev, new SalesHeaderInput(null, null, null)), ConfigStatus.Conflict, "document_not_draft");
        Assert.Equal(before, await State(docId));
        Assert.Equal(("ref-1", "cust-1"), (before.Ref, before.CustRef));

        // a submitted document that never had a header cannot acquire one (nor a representative) either: no row is created
        var bare = await NewSale(SalesDocumentTypes.SalesOrder);
        Ok(await SDocs.SubmitAsync(Admin.Id, Company.Id, bare.Id, bare.Revision));
        var rows = await Rows(SH.Table);
        var barRev = await Rev(bare.Id);
        Refused(await Sales.SaveHeaderAsync(Admin.Id, Company.Id, bare.Id, 0, new SalesHeaderInput("x", null, repB)), ConfigStatus.Conflict, "document_not_draft");
        Assert.Equal(rows, await Rows(SH.Table));
        Assert.Equal(barRev, await Rev(bare.Id));
        Assert.Null((await Sales.GetAsync(Company.Id, bare.Id))!.Header);
    }

    [PostgresFact]
    public async Task A_withdrawal_returns_the_document_to_draft_where_the_representative_may_change_again_and_a_cancelled_document_stays_sealed()
    {
        var (repB, docId) = await NewDocWithHeader();
        Ok(await Sales.SaveHeaderAsync(Admin.Id, Company.Id, docId, 0, new SalesHeaderInput("r", null, Rep)));
        var doc = (await SDocs.GetAsync(Company.Id, docId))!;
        var sub = Ok(await SDocs.SubmitAsync(Admin.Id, Company.Id, docId, doc.Revision));
        Refused(await Sales.SaveHeaderAsync(Admin.Id, Company.Id, docId, 1, new SalesHeaderInput("r", null, repB)), ConfigStatus.Conflict, "document_not_draft");
        Ok(await SDocs.WithdrawAsync(Admin.Id, Company.Id, docId, sub.Revision));
        var h = Ok(await Sales.SaveHeaderAsync(Admin.Id, Company.Id, docId, 1, new SalesHeaderInput("r", null, repB)));
        Assert.Equal((2L, repB), (h.Header!.Revision, h.Header.RepresentativeId));
        Ok(await SDocs.CancelAsync(Admin.Id, Company.Id, docId, await Rev(docId), "test"));
        var before = await State(docId);
        Refused(await Sales.SaveHeaderAsync(Admin.Id, Company.Id, docId, 2, new SalesHeaderInput("r", null, Rep)), ConfigStatus.Conflict, "document_not_draft");
        Assert.Equal(before, await State(docId));
    }
}
