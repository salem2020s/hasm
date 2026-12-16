using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.Sales;
using Hasm.Infrastructure.Sales.Returns;
using CE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostEntry;
using DPE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentPhysicalEvent;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using JL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalLine;
using NI = Hasm.Infrastructure.CompanyDatabase.CompanySchema.NumberIssue;
using SD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockDocument;
using SP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockPosting;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// M2-QA-02 LOCAL EVIDENCE (real PostgreSQL, the real sales skeleton): the ledger (journal entries and lines), stock (documents, postings, cost entries), physical-event and official-number (counter) tables are compared by ROW COUNT AND CONTENT CHECKSUM before and after every refused or pure
/// MASTER-02 sales operation: quotation reads, a refused and an unknown quotation conversion, a draft creation (which writes a commercial draft only), a refused foreign draft, the fulfilment progress read, the sealed return facts load and an ACCEPTED return plan. The D-214 posting gates stay closed: no operation reaches
/// a posting seam, and no row of these tables is invented. The same invariant is asserted in the other new classes for their own compositions (REC-05 lifecycle, RES-06 refusal, FXS-05 no writes, PUR-07 G06, PUR-08 R06, SAL-07 W05, SAL-08 S06); they use different fixture bases and are not repeated here.
/// </summary>
public class Master2NonPostingInvariantTests : SalesSkeletonBase
{
    private static readonly string[] Tables = [JE.Table, JL.Table, SD.Table, SP.Table, CE.Table, DPE.Table, NI.Table];

    private async Task<string[]> Checksums()
    {
        var r = new List<string>();
        foreach (var t in Tables)
            r.Add(await Sql<string>($"SELECT count(*)::text || ':' || coalesce(md5(string_agg(x::text, '|' ORDER BY x::text)), '') FROM {t} x"));
        return [.. r];
    }

    [PostgresFact]
    public async Task N01_pure_and_refused_sales_preparation_leaves_ledger_stock_counter_and_posting_rows_byte_identical()
    {
        await PrepareSkeleton();
        var quotation = await Approved(SalesDocumentTypes.Quotation, [2m]);
        var submittedQuotation = await Submitted(SalesDocumentTypes.Quotation, [1m]);
        var order = await Approved(SalesDocumentTypes.SalesOrder, [5m]);
        var invoice = await Approved(SalesDocumentTypes.SalesInvoice, [4m]);
        await Approved(SalesDocumentTypes.DeliveryNote, [2m], _ => [Src(order.Id, 1, CommercialLinkKind.Fulfils, 2m)]);
        var before = await Checksums();
        var docsBefore = await DocCount();

        var reader = new Master2QuotationReader((c, id, ct) => SDocs.GetAsync(c, id, ct), Master2QuotationBranchScope.Only([Branch]));
        var draftAdapter = new Master2SalesDraftAdapter(new Master2CommercialDocumentDraftService(SDocs));
        var workflow = new MasterSalesDraftWorkflow(reader, draftAdapter, null, new MasterSalesFulfilmentService(new SalesFulfilmentReaderAdapter(SDocs, SLinks)));

        Assert.NotNull(await reader.ReadAsync(Company.Id, quotation.Id));
        Assert.Null(await reader.ReadAsync(Company.Id, Guid.NewGuid()));
        Assert.False((await workflow.ConvertQuotationAsync(Admin.Id, Company.Id, submittedQuotation.Id, CommercialMode.Direct, Day, "n01-unapproved")).IsOk);   // refused by the planner
        Assert.False((await workflow.ConvertQuotationAsync(Admin.Id, Company.Id, Guid.NewGuid(), CommercialMode.Direct, Day, "n01-unknown")).IsOk);
        Assert.True((await workflow.CheckInvoiceLineAsync(Company.Id, order.Id, 1, SalesBranchScope.Only([Branch]), 1m)).IsOk);
        Assert.False((await workflow.CheckInvoiceLineAsync(Company.Id, Guid.NewGuid(), 1, SalesBranchScope.Only([Branch]), 1m)).IsOk);
        var foreign = new CommercialDocumentInput(SalesDocumentTypes.SalesOrder, Guid.NewGuid(), Customer, "jod", Day, 1, null, "n01-foreign", [new(Item, Unit, 1m, null)]);
        Assert.False((await draftAdapter.CreateDraftAsync(Admin.Id, Company.Id, foreign)).IsOk);
        var plan = await new SalesReturnFactsLoader(SDocs, SLinks, Resolver).LoadAsync(Company.Id, invoice.Id, 1, 3);
        var original = plan!.ReadOriginal(Company.Id, invoice.Id, 1)!;
        Assert.True(new MasterSalesReturnApplication(plan).Plan(new(Company.Id, invoice.Id, 1, new SalesReturnRequest(original.CustomerId, original.CurrencyCode, true, 2m), [])).Accepted);   // an ACCEPTED plan is still a value only
        Assert.Equal(before, await Checksums());
        Assert.Equal(docsBefore, await DocCount());                                                  // nothing but the refusals so far: no commercial row either

        // a successful DRAFT writes a commercial draft and nothing else
        var drafted = await draftAdapter.CreateDraftAsync(Admin.Id, Company.Id, new CommercialDocumentInput(SalesDocumentTypes.SalesOrder, Branch, Customer, "jod", Day, 1, null, "n01-draft", [new(Item, Unit, 1m, null)]));
        Assert.True(drafted.IsOk, drafted.Code);
        Assert.Equal(docsBefore + 1, await DocCount());
        Assert.Equal(before, await Checksums());

        // the approved quotation converts (N-26 fixed: the stored line unit travels with the fact) to a commercial DRAFT order and nothing else
        var converted = await workflow.ConvertQuotationAsync(Admin.Id, Company.Id, quotation.Id, CommercialMode.Direct, Day, "n01-convert");
        Assert.True(converted.IsOk, converted.Code);
        Assert.Equal((SalesDocumentTypes.SalesOrder, CommercialStatus.Draft), (converted.Value!.DocType, converted.Value.Status));
        Assert.Equal(docsBefore + 2, await DocCount());
        Assert.Equal(before, await Checksums());
    }

    [PostgresFact]
    public async Task N02_the_checksum_probe_detects_a_real_posting_row_so_the_invariant_cannot_pass_vacuously()
    {
        await PrepareSkeleton();
        await Approved(SalesDocumentTypes.SalesOrder, [1m]);
        var before = await Checksums();
        Assert.Equal(before, await Checksums());                                                       // stable when nothing happens
        var numbersBefore = await Sql<long>($"SELECT count(*) FROM {NI.Table}");
        await Approved(SalesDocumentTypes.SalesOrder, [1m]);                                           // approval draws an official number: the counter table DOES change
        Assert.NotEqual(before[Array.IndexOf(Tables, NI.Table)], (await Checksums())[Array.IndexOf(Tables, NI.Table)]);
        Assert.Equal(numbersBefore + 1, await Sql<long>($"SELECT count(*) FROM {NI.Table}"));
        Assert.Equal(before[Array.IndexOf(Tables, JE.Table)], (await Checksums())[Array.IndexOf(Tables, JE.Table)]);   // while an approval still posts nothing to the ledger (D-200)
    }
}
