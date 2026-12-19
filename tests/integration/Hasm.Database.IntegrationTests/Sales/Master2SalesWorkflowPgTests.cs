using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Sales;
using DL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentLink;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// M2-SAL-07 LOCAL EVIDENCE (real PostgreSQL, the real sales skeleton registry and services of SalesSkeletonBase): the real Master2QuotationReader over CommercialDocumentService.GetAsync, the real Master2SalesDraftAdapter over CommercialDocumentService.CreateAsync, the real
/// MasterSalesDraftWorkflow and the real MasterSalesFulfilmentService over the Cloud SalesFulfilmentReaderAdapter (read only). The sales types are the production sales skeleton types (registered by the fixture composition; this class registers nothing). Draft only: no link is created by the conversion,
/// no journal, stock document, posting or physical event appears, and unknown, foreign, out-of-branch and wrong-type sources all answer one indistinguishable refusal.
/// </summary>
public class Master2SalesWorkflowPgTests : SalesSkeletonBase
{
    private MasterSalesDraftWorkflow Workflow(IEnumerable<Guid> branches, bool withFulfilment = false) => new(
        new Master2QuotationReader((c, id, ct) => SDocs.GetAsync(c, id, ct), Master2QuotationBranchScope.Only(branches)),
        new Master2SalesDraftAdapter(new Master2CommercialDocumentDraftService(SDocs)), null,
        withFulfilment ? new MasterSalesFulfilmentService(new SalesFulfilmentReaderAdapter(SDocs, SLinks)) : null);

    private MasterSalesFulfilmentService Fulfilment() => new(new SalesFulfilmentReaderAdapter(SDocs, SLinks));

    [PostgresFact]
    public async Task W01_an_approved_quotation_converts_to_a_real_order_draft_without_price_link_or_effect_and_a_replay_returns_the_same_draft()
    {
        await PrepareSkeleton();
        var quotation = await Approved(SalesDocumentTypes.Quotation, [2m, 3m]);
        var effects = await Effects(); var links = await Rows(DL.Table); var docs = await Rows(Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument.Table);
        var wf = Workflow([Branch]);
        // N-26 fixed: the stored line unit travels through the fact and the plan, so the REAL service accepts the converted order draft: no price copied, no link, no effect; the quotation number is the reference text
        var r = await wf.ConvertQuotationAsync(Admin.Id, Company.Id, quotation.Id, CommercialMode.Direct, Day, "m2-w01-key");
        Assert.True(r.IsOk, r.Code);
        var converted = r.Value!;
        Assert.Equal((SalesDocumentTypes.SalesOrder, CommercialStatus.Draft, Branch, Customer), (converted.DocType, converted.Status, converted.BranchId, converted.PartyId));
        Assert.Equal([2m, 3m], converted.Lines.OrderBy(l => l.LineNo).Select(l => l.Quantity));
        Assert.All(converted.Lines, l => { Assert.Equal(Unit, l.UnitId); Assert.Null(l.LineNet); });
        Assert.Equal(quotation.OfficialNumber, converted.Note);
        Assert.Equal((links, effects, docs + 1), (await Rows(DL.Table), await Effects(), await Rows(Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument.Table)));
        var again = await wf.ConvertQuotationAsync(Admin.Id, Company.Id, quotation.Id, CommercialMode.Direct, Day, "m2-w01-key");
        Assert.True(again.IsOk, again.Code);
        Assert.Equal(converted.Id, again.Value!.Id);                                // a replay returns the same draft
        docs += 1;

        // the REAL Master2SalesDraftAdapter itself: a draft built from explicit input (with units) is stored as a Draft, priced by nobody, linked to nothing; the same idempotency key and payload replays the SAME draft
        var adapter = new Master2SalesDraftAdapter(new Master2CommercialDocumentDraftService(SDocs));
        var input = new CommercialDocumentInput(SalesDocumentTypes.SalesOrder, Branch, Customer, "jod", Day, (int)CommercialMode.Direct, quotation.OfficialNumber, "m2-w01-direct", [new(Item, Unit, 2m, null), new(Item, Unit, 3m, null)]);
        var created = await adapter.CreateDraftAsync(Admin.Id, Company.Id, input);
        Assert.True(created.IsOk, created.Code);
        var order = created.Value!;
        Assert.Equal((SalesDocumentTypes.SalesOrder, CommercialStatus.Draft, Branch, Customer), (order.DocType, order.Status, order.BranchId, order.PartyId));
        Assert.Equal([2m, 3m], order.Lines.OrderBy(l => l.LineNo).Select(l => l.Quantity));
        Assert.All(order.Lines, l => Assert.Null(l.LineNet));                     // no price is copied; the server prices at submit
        Assert.Equal(quotation.OfficialNumber, order.Note);                        // the quotation number travels as reference text only
        var stored = (await SDocs.GetAsync(Company.Id, order.Id))!;
        Assert.Equal((order.Id, CommercialStatus.Draft), (stored.Id, stored.Status));
        Assert.Equal(links, await Rows(DL.Table));                                 // Q-S1: no link is created
        Assert.Equal(effects, await Effects());
        Assert.Equal(docs + 1, await Rows(Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument.Table));
        var replay = await adapter.CreateDraftAsync(Admin.Id, Company.Id, input);
        Assert.True(replay.IsOk, replay.Code);
        Assert.Equal(order.Id, replay.Value!.Id);
        Assert.Equal(docs + 1, await Rows(Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument.Table));   // exactly one draft per identity
    }

    [PostgresFact]
    public async Task W02_an_unknown_foreign_wrong_type_or_out_of_branch_quotation_gives_one_refusal_and_creates_nothing()
    {
        await PrepareSkeleton();
        var quotation = await Approved(SalesDocumentTypes.Quotation, [2m]);
        var order = await Approved(SalesDocumentTypes.SalesOrder, [2m]);
        var otherBranch = await NewBranchId("SB9");
        var docs = await Rows(Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument.Table);
        async Task<(ConfigStatus, string?)> Try(MasterSalesDraftWorkflow w, Guid id) { var x = await w.ConvertQuotationAsync(Admin.Id, Company.Id, id, CommercialMode.Direct, Day, "m2-w02-" + Guid.NewGuid().ToString("N")[..8]); return (x.Status, x.Code); }
        var expected = (ConfigStatus.NotFound, SalesWorkflowRefusal.QuotationNotFound);
        Assert.Equal(expected, await Try(Workflow([Branch]), Guid.NewGuid()));      // unknown
        Assert.Equal(expected, await Try(Workflow([Branch]), order.Id));            // a sales order is not a quotation
        Assert.Equal(expected, await Try(Workflow([otherBranch]), quotation.Id));   // outside the caller's branch scope
        Assert.Equal(expected, await Try(Workflow([]), quotation.Id));              // an empty scope reads nothing
        var unapproved = await Submitted(SalesDocumentTypes.Quotation, [1m]);
        var notApproved = await Try(Workflow([Branch]), unapproved.Id);             // a stored but unapproved quotation is read, then refused by the planner (never converted)
        Assert.False(notApproved.Item2 is null);
        Assert.NotEqual(expected, notApproved);
        Assert.Equal(docs + 1, await Rows(Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument.Table));   // only the unapproved quotation created above; no conversion draft
    }

    [PostgresFact]
    public async Task W03_fulfilment_progress_equals_the_stored_links_of_the_order()
    {
        await PrepareSkeleton();
        var so = await Approved(SalesDocumentTypes.SalesOrder, [10m]);
        var dn = await Approved(SalesDocumentTypes.DeliveryNote, [6m], _ => [Src(so.Id, 1, CommercialLinkKind.Fulfils, 6m)]);
        await Approved(SalesDocumentTypes.SalesInvoice, [4m], _ => [Src(dn.Id, 1, CommercialLinkKind.Invoices, 4m)]);   // an invoice from the delivery is NOT a link from the order
        await Approved(SalesDocumentTypes.SalesInvoice, [3m], _ => [Src(so.Id, 1, CommercialLinkKind.Invoices, 3m)]);
        var p = await Fulfilment().ProgressAsync(Company.Id, so.Id, SalesBranchScope.Only([Branch]));
        Assert.True(p.IsOk, p.Code);
        var line = Assert.Single(p.Value!.Lines);
        var storedFulfils = await Sql<decimal>($"SELECT coalesce(sum({DL.Quantity}), 0) FROM {DL.Table} WHERE {DL.FromDocumentId} = '{so.Id}' AND {DL.Kind} = {(int)CommercialLinkKind.Fulfils}");
        var storedInvoices = await Sql<decimal>($"SELECT coalesce(sum({DL.Quantity}), 0) FROM {DL.Table} WHERE {DL.FromDocumentId} = '{so.Id}' AND {DL.Kind} = {(int)CommercialLinkKind.Invoices}");
        Assert.Equal((10m, 6m, 3m, 4m), (line.Ordered, line.Delivered, line.Invoiced, line.RemainingToDeliver));
        Assert.Equal((storedFulfils, storedInvoices), (line.Delivered, line.Invoiced));
        // the same facts through the workflow invoice-bound check (identities only; the caller supplies no figure)
        var bound = await Workflow([Branch], withFulfilment: true).CheckInvoiceLineAsync(Company.Id, so.Id, 1, SalesBranchScope.Only([Branch]), 1m);
        Assert.True(bound.IsOk, bound.Code);
        Assert.Equal(MasterSalesFulfilmentService.NotFound, (await Workflow([Branch], true).CheckInvoiceLineAsync(Company.Id, so.Id, 9, SalesBranchScope.Only([Branch]), 1m)).Code);   // an unknown line looks like an unknown document
    }

    [PostgresFact]
    public async Task W04_an_unknown_foreign_wrong_type_or_unscoped_source_refuses_with_one_indistinguishable_code()
    {
        await PrepareSkeleton();
        var so = await Approved(SalesDocumentTypes.SalesOrder, [5m]);
        var quotation = await Approved(SalesDocumentTypes.Quotation, [5m]);
        var otherBranch = await NewBranchId("SB8");
        var svc = Fulfilment();
        foreach (var (id, scope) in new (Guid, SalesBranchScope?)[]
        {
            (Guid.NewGuid(), SalesBranchScope.Only([Branch])),    // unknown
            (quotation.Id, SalesBranchScope.Only([Branch])),      // wrong type
            (so.Id, SalesBranchScope.Only([otherBranch])),        // another branch
            (so.Id, SalesBranchScope.None),                       // the denying scope
            (so.Id, null),                                        // an absent scope denies, never "all"
        })
        {
            var r = await svc.ProgressAsync(Company.Id, id, scope);
            Assert.Equal((ConfigStatus.NotFound, MasterSalesFulfilmentService.NotFound), (r.Status, r.Code));
        }
        Assert.Equal((ConfigStatus.NotFound, MasterSalesFulfilmentService.NotFound), ((await svc.ProgressAsync(Guid.Empty, so.Id, SalesBranchScope.Only([Branch]))).Status, (await svc.ProgressAsync(Guid.Empty, so.Id, SalesBranchScope.Only([Branch]))).Code));
    }

    [PostgresFact]
    public async Task W05_the_workflow_and_the_progress_read_cause_no_stock_ledger_posting_or_physical_event_row()
    {
        await PrepareSkeleton();
        var quotation = await Approved(SalesDocumentTypes.Quotation, [2m]);
        var so = await Approved(SalesDocumentTypes.SalesOrder, [4m]);
        await Approved(SalesDocumentTypes.DeliveryNote, [1m], _ => [Src(so.Id, 1, CommercialLinkKind.Fulfils, 1m)]);
        var before = await Effects(); var numbers = await Rows(Hasm.Infrastructure.CompanyDatabase.CompanySchema.NumberIssue.Table);
        Assert.True((await Workflow([Branch]).ConvertQuotationAsync(Admin.Id, Company.Id, quotation.Id, CommercialMode.Direct, Day, "m2-w05-key")).IsOk, "conversion key must satisfy the idempotency key pattern (8 to 64 characters)");   // a draft order only (N-26 fixed): still no stock, ledger, posting or physical effect
        Assert.True((await Fulfilment().ProgressAsync(Company.Id, so.Id, SalesBranchScope.Only([Branch]))).IsOk);
        Assert.Equal(before, await Effects());                                    // journal, stock document, posting, physical event
        Assert.Equal(numbers, await Rows(Hasm.Infrastructure.CompanyDatabase.CompanySchema.NumberIssue.Table));   // a draft draws no official number
    }
}
