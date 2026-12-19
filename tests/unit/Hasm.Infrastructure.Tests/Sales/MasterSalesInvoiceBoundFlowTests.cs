using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Sales;

namespace Hasm.Infrastructure.Tests.Sales;

/// <summary>
/// M-SAL-03 LOCAL EVIDENCE: the invoice bound is judged on the order's ACTUAL Fulfils/Invoices links read through the company-scoped fulfilment reader on the draft validation path; the caller supplies identities and the requested quantity only. No effect activated.
/// </summary>
public class MasterSalesInvoiceBoundFlowTests
{
    private static readonly Guid Co = Guid.NewGuid(), Order = Guid.NewGuid(), Branch = Guid.NewGuid(), Dn = Guid.NewGuid();

    private sealed class Reader(CommercialDocumentView? doc, List<DocumentLinkView> links) : ISalesFulfilmentReader
    {
        public Task<CommercialDocumentView?> GetDocumentAsync(Guid c, Guid d, CancellationToken ct = default) => Task.FromResult(c == Co && d == Order ? doc : null);
        public Task<IReadOnlyList<DocumentLinkView>> ListLinksAsync(Guid c, Guid d, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<DocumentLinkView>>(c == Co ? links : []);
    }
    private sealed class Yes : ISalesAllBranchesAuthority { public Task<bool> MayReadAllBranchesAsync(Guid a, Guid c, CancellationToken ct = default) => Task.FromResult(true); }
    private static readonly SalesBranchScope All = SalesBranchScope.AllBranchesAsync(new Yes(), Guid.NewGuid(), Co).GetAwaiter().GetResult();

    private static CommercialDocumentView Doc(CommercialMode mode) =>
        new(Order, SalesDocumentTypes.SalesOrder, Branch, Guid.NewGuid(), "USD", new(2026, 3, 1), mode, CommercialStatus.Approved, null, null, 1, Guid.NewGuid(), DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch,
            [new(1, Guid.NewGuid(), Guid.NewGuid(), 10m, null)], []);
    private static DocumentLinkView Link(CommercialLinkKind k, decimal q) => new(Guid.NewGuid(), Order, 1, Dn, 1, k, q, Guid.NewGuid(), DateTimeOffset.UnixEpoch);
    private static MasterSalesDraftWorkflow Wf(CommercialMode mode, params DocumentLinkView[] links) =>
        new(new MasterSalesDraftWorkflowTests.Quotes(null), new MasterSalesDraftWorkflowTests.Drafts(), null, new MasterSalesFulfilmentService(new Reader(Doc(mode), [.. links])));

    [Fact]
    public async Task Separate_mode_allows_up_to_delivered_minus_invoiced_and_refuses_over_invoice()
    {
        var wf = Wf(CommercialMode.Separate, Link(CommercialLinkKind.Fulfils, 6m), Link(CommercialLinkKind.Invoices, 2m));
        var ok = (await wf.CheckInvoiceLineAsync(Co, Order, 1, All, 4m)).Value!;
        Assert.True(ok.Allowed); Assert.Equal(0m, ok.RemainingInvoiceable);
        var over = (await wf.CheckInvoiceLineAsync(Co, Order, 1, All, 4.5m)).Value!;
        Assert.False(over.Allowed); Assert.Equal(SalesInvoiceQuantityBound.ExceedsDeliveredUninvoiced, over.Code); Assert.Equal(4m, over.RemainingInvoiceable);
    }

    [Fact]
    public async Task Direct_mode_is_not_double_counted_against_delivery()
    {
        Assert.True((await Wf(CommercialMode.Direct).CheckInvoiceLineAsync(Co, Order, 1, All, 10m)).Value!.Allowed);
    }

    [Fact]
    public async Task Shape_two_stays_closed_and_inconsistent_links_or_bad_quantity_refuse()
    {
        var wf = Wf(CommercialMode.Separate, Link(CommercialLinkKind.Fulfils, 6m));
        Assert.Equal(SalesInvoiceQuantityBound.Shape2NotSupported, (await wf.CheckInvoiceLineAsync(Co, Order, 1, All, 1m, true)).Value!.Code);
        Assert.Equal(SalesInvoiceQuantityBound.QuantityNotPositive, (await wf.CheckInvoiceLineAsync(Co, Order, 1, All, 0m)).Value!.Code);
        var bad = await Wf(CommercialMode.Separate, Link(CommercialLinkKind.Fulfils, 2m), Link(CommercialLinkKind.Invoices, 3m)).CheckInvoiceLineAsync(Co, Order, 1, All, 1m);
        Assert.Equal(ConfigStatus.Conflict, bad.Status); Assert.Equal(SalesFulfilmentProgress.InvoicedExceedsDelivered, bad.Code);   // the link facts are inconsistent: refuse, never clamp
    }

    [Fact]
    public async Task Identities_are_bound_before_validation_and_an_absent_scope_or_missing_reader_refuses()
    {
        var wf = Wf(CommercialMode.Separate, Link(CommercialLinkKind.Fulfils, 6m));
        Assert.Equal(MasterSalesFulfilmentService.NotFound, (await wf.CheckInvoiceLineAsync(Guid.NewGuid(), Order, 1, All, 1m)).Code);      // other company
        Assert.Equal(MasterSalesFulfilmentService.NotFound, (await wf.CheckInvoiceLineAsync(Co, Guid.NewGuid(), 1, All, 1m)).Code);          // other document
        Assert.Equal(MasterSalesFulfilmentService.NotFound, (await wf.CheckInvoiceLineAsync(Co, Order, 9, All, 1m)).Code);                   // unknown line
        Assert.Equal(MasterSalesFulfilmentService.NotFound, (await wf.CheckInvoiceLineAsync(Co, Order, 1, SalesBranchScope.Only([Guid.NewGuid()]), 1m)).Code);   // other branch
        Assert.Equal(MasterSalesFulfilmentService.NotFound, (await wf.CheckInvoiceLineAsync(Co, Order, 1, null, 1m)).Code);                  // absent scope denies
        var none = new MasterSalesDraftWorkflow(new MasterSalesDraftWorkflowTests.Quotes(null), new MasterSalesDraftWorkflowTests.Drafts());
        Assert.Equal(SalesWorkflowRefusal.FulfilmentReaderNotConfigured, (await none.CheckInvoiceLineAsync(Co, Order, 1, All, 1m)).Code);
    }
}
