using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.Sales;
using Hasm.Infrastructure.Sales.Returns;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// M2-SAL-08 LOCAL EVIDENCE (real PostgreSQL, the real sales skeleton): the Cloud SalesReturnFactsLoader / SalesReturnFactsSource / SalesReturnSnapshotMapper (read only, NOT edited) over the real approved invoice and its SEALED pricing and tax snapshots, consumed by the real MasterSalesReturnApplication.
/// Narrowed scope (assignment): a FIRST return of an approved original is planned from the sealed snapshot; every other situation is asserted as a REFUSAL only. An earlier return makes the snapshot and the earlier-returned amounts null (those amounts are stored nowhere), so the application refuses
/// <c>sales_return_cost_not_provable</c> (never zero); repeated-return sums and tracked identities stay BLOCKED (no sales-document-to-stock-posting lineage while D-214 is closed). The loaded facts are a non-posting snapshot of the read instant; a fresh load after a concurrent change reflects it. No stock, ledger, posting or physical-event row changes.
/// </summary>
public class Master2SalesReturnSealedPgTests : SalesSkeletonBase
{
    private const int MinorUnits = 3;   // the company base currency (JOD) minor units, supplied by the caller as in the production contract

    private SalesReturnFactsLoader Loader() => new(SDocs, SLinks, Resolver);

    private async Task<SalesReturnFactsSource> Load(Guid doc, int line = 1)
    {
        var s = await Loader().LoadAsync(Company.Id, doc, line, MinorUnits);
        Assert.NotNull(s);
        return s!;
    }

    private SalesReturnApplicationRequest Ask(Guid doc, SalesReturnOriginal original, decimal qty, int line = 1) =>
        new(Company.Id, doc, line, new SalesReturnRequest(original.CustomerId, original.CurrencyCode, true, qty), []);

    [PostgresFact]
    public async Task S01_a_first_return_is_planned_from_the_sealed_snapshot_with_the_exact_proportional_amounts_and_the_final_return_takes_the_whole_snapshot()
    {
        await PrepareSkeleton();
        var inv = await Approved(SalesDocumentTypes.SalesInvoice, [4m]);
        var source = await Load(inv.Id);
        var original = source.ReadOriginal(Company.Id, inv.Id, 1)!;
        Assert.Equal((inv.Id, 1, Customer, true, 4m, 0m, false), (original.DocumentId, original.LineNo, original.CustomerId, original.Final, original.Quantity, original.ReturnedQuantity, original.IsTracked));
        var snapshot = source.ReadOriginalSnapshot(Company.Id, inv.Id, 1);
        Assert.NotNull(snapshot);
        Assert.Equal((40m, 6.4m, 0m), (snapshot!.Net, snapshot.Tax, snapshot.Discount));   // 4 x 10 JOD, 16 % VAT, from the SEALED snapshot (the server priced; no caller figure exists)
        Assert.Equal(new SalesReturnAmounts(0m, 0m, 0m), source.ReadAlreadyReturned(Company.Id, inv.Id, 1));   // zero only because the derived returned quantity is PROVEN to be 0

        var app = new MasterSalesReturnApplication(source);
        var partial = app.Plan(Ask(inv.Id, original, 1m));
        Assert.True(partial.Accepted, partial.RefusalCode);
        Assert.False(partial.Plan!.IsFinalReturn);
        Assert.Equal((10m, 1.6m), (partial.Plan.Amounts.Net, partial.Plan.Amounts.Tax));
        var whole = app.Plan(Ask(inv.Id, original, 4m));
        Assert.True(whole.Accepted, whole.RefusalCode);
        Assert.True(whole.Plan!.IsFinalReturn);
        Assert.Equal((40m, 6.4m, 0m), (whole.Plan.Amounts.Net, whole.Plan.Amounts.Tax, whole.Plan.Amounts.Discount));   // the final return takes the exact snapshot (no residual lost)
        Assert.Equal(SalesReturnEligibilityRefusal(), app.Plan(Ask(inv.Id, original, 5m)).RefusalCode);   // more than the original quantity
    }

    private static string SalesReturnEligibilityRefusal() => SalesReturnRefusal.QuantityExceedsReturnable;

    [PostgresFact]
    public async Task S02_after_an_earlier_return_the_snapshot_and_the_earlier_amounts_are_unknown_and_the_application_refuses_cost_not_provable_never_zero()
    {
        await PrepareSkeleton();
        var inv = await Approved(SalesDocumentTypes.SalesInvoice, [4m]);
        var first = await Approved(SalesDocumentTypes.SalesReturn, [1m], _ => [Src(inv.Id, 1, CommercialLinkKind.Returns, 1m)]);
        Assert.Equal(CommercialStatus.Approved, first.Status);
        var source = await Load(inv.Id);
        var original = source.ReadOriginal(Company.Id, inv.Id, 1)!;
        Assert.Equal(1m, original.ReturnedQuantity);                                    // the derived returned quantity of the stored link
        Assert.Null(source.ReadOriginalSnapshot(Company.Id, inv.Id, 1));
        Assert.Null(source.ReadAlreadyReturned(Company.Id, inv.Id, 1));                 // never "nothing returned"
        var app = new MasterSalesReturnApplication(source);
        Assert.Equal(SalesReturnProportionalPlan.CostNotProvable, app.Plan(Ask(inv.Id, original, 1m)).RefusalCode);   // a second (repeated) return
        Assert.Equal(SalesReturnProportionalPlan.CostNotProvable, app.Plan(Ask(inv.Id, original, 3m)).RefusalCode);   // the would-be final return
        Assert.Equal(SalesReturnRefusal.QuantityExceedsReturnable, app.Plan(Ask(inv.Id, original, 4m)).RefusalCode);  // the quantity rules keep precedence
    }

    [PostgresFact]
    public async Task S03_an_unapproved_original_has_no_sealed_snapshot_and_is_refused_as_not_final()
    {
        await PrepareSkeleton();
        var submitted = await Submitted(SalesDocumentTypes.SalesInvoice, [4m]);
        var source = await Load(submitted.Id);
        var original = source.ReadOriginal(Company.Id, submitted.Id, 1)!;
        Assert.False(original.Final);
        Assert.Null(source.ReadOriginalSnapshot(Company.Id, submitted.Id, 1));
        Assert.Equal(SalesReturnRefusal.OriginalNotFinal, new MasterSalesReturnApplication(source).Plan(Ask(submitted.Id, original, 1m)).RefusalCode);
    }

    [PostgresFact]
    public async Task S04_a_fresh_load_after_a_concurrent_return_of_the_original_refuses_while_the_earlier_object_is_only_a_non_posting_snapshot_of_its_instant()
    {
        await PrepareSkeleton();
        var inv = await Approved(SalesDocumentTypes.SalesInvoice, [4m]);
        var stale = await Load(inv.Id);
        var staleOriginal = stale.ReadOriginal(Company.Id, inv.Id, 1)!;
        await Approved(SalesDocumentTypes.SalesReturn, [2m], _ => [Src(inv.Id, 1, CommercialLinkKind.Returns, 2m)]);   // the concurrent modification of the original's returned quantity
        var fresh = await Load(inv.Id);
        var freshOriginal = fresh.ReadOriginal(Company.Id, inv.Id, 1)!;
        Assert.Equal((0m, 2m), (staleOriginal.ReturnedQuantity, freshOriginal.ReturnedQuantity));   // the instants differ
        Assert.Equal(SalesReturnProportionalPlan.CostNotProvable, new MasterSalesReturnApplication(fresh).Plan(Ask(inv.Id, freshOriginal, 1m)).RefusalCode);
        // the same company-scoped object answers nothing for a question about another document, line or company
        Assert.Null(fresh.ReadOriginal(Company.Id, Guid.NewGuid(), 1));
        Assert.Null(fresh.ReadOriginal(Company.Id, inv.Id, 2));
        Assert.Null(fresh.ReadOriginal(Guid.NewGuid(), inv.Id, 1));
        Assert.Null(fresh.ReadOriginalSnapshot(Guid.NewGuid(), inv.Id, 1));
    }

    [PostgresFact]
    public async Task S05_an_unknown_line_document_or_company_has_no_original_and_the_application_refuses_original_required()
    {
        await PrepareSkeleton();
        var inv = await Approved(SalesDocumentTypes.SalesInvoice, [4m]);
        foreach (var (doc, line) in new[] { (Guid.NewGuid(), 1), (inv.Id, 7) })
        {
            var source = await Load(doc, line);
            Assert.Null(source.ReadOriginal(Company.Id, doc, line));
            var request = new SalesReturnApplicationRequest(Company.Id, doc, line, new SalesReturnRequest(Customer, "jod", true, 1m), []);
            Assert.Equal(SalesReturnRefusal.OriginalRequired, new MasterSalesReturnApplication(source).Plan(request).RefusalCode);
        }
        Assert.Null(await Loader().LoadAsync(Guid.Empty, inv.Id, 1, MinorUnits));          // an empty company loads nothing
        Assert.Null(await Loader().LoadAsync(Company.Id, inv.Id, 0, MinorUnits));          // an invalid line loads nothing
    }

    [PostgresFact]
    public async Task S06_loading_the_facts_and_planning_change_no_stock_ledger_posting_physical_event_link_or_document_row()
    {
        await PrepareSkeleton();
        var inv = await Approved(SalesDocumentTypes.SalesInvoice, [4m]);
        var before = await Effects();
        var links = await Rows(Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentLink.Table);
        var docs = await Rows(Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument.Table);
        var source = await Load(inv.Id);
        var original = source.ReadOriginal(Company.Id, inv.Id, 1)!;
        Assert.True(new MasterSalesReturnApplication(source).Plan(Ask(inv.Id, original, 2m)).Accepted);
        _ = await Loader().LoadAsync(Company.Id, Guid.NewGuid(), 1, MinorUnits);
        Assert.Equal(before, await Effects());
        Assert.Equal(links, await Rows(Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentLink.Table));
        Assert.Equal(docs, await Rows(Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument.Table));
    }
}
