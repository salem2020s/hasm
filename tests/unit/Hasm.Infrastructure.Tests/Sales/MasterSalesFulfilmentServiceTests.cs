using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Sales;

namespace Hasm.Infrastructure.Tests.Sales;

/// <summary>M-SAL-02 LOCAL EVIDENCE (fake reader; links as the real DocumentLinkView).</summary>
public class MasterSalesFulfilmentServiceTests
{
    private static readonly Guid Co = Guid.NewGuid(), Order = Guid.NewGuid(), Branch = Guid.NewGuid(), Dn = Guid.NewGuid();

    private sealed class Reader(CommercialDocumentView? doc, List<DocumentLinkView> links) : ISalesFulfilmentReader
    {
        public Guid? Company;
        public Task<CommercialDocumentView?> GetDocumentAsync(Guid c, Guid d, CancellationToken ct = default) { Company = c; return Task.FromResult(c == Co ? doc : null); }
        public Task<IReadOnlyList<DocumentLinkView>> ListLinksAsync(Guid c, Guid d, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<DocumentLinkView>>(c == Co ? links : []);
    }
    private static CommercialDocumentView Doc(CommercialMode mode = CommercialMode.Separate, string type = SalesDocumentTypes.SalesOrder) =>
        new(Order, type, Branch, Guid.NewGuid(), "USD", new(2026, 3, 1), mode, CommercialStatus.Approved, null, null, 1, Guid.NewGuid(), DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch,
            [new(1, Guid.NewGuid(), Guid.NewGuid(), 10m, null), new(2, Guid.NewGuid(), Guid.NewGuid(), 5m, null)], []);
    private static DocumentLinkView Link(int line, CommercialLinkKind k, decimal q, Guid? from = null) => new(Guid.NewGuid(), from ?? Order, line, Dn, 1, k, q, Guid.NewGuid(), DateTimeOffset.UnixEpoch);

    [Fact]
    public async Task Remaining_quantities_come_from_the_links_not_from_the_caller()
    {
        var r = new Reader(Doc(), [Link(1, CommercialLinkKind.Fulfils, 4m), Link(1, CommercialLinkKind.Fulfils, 2m), Link(1, CommercialLinkKind.Invoices, 3m), Link(2, CommercialLinkKind.Fulfils, 5m)]);
        var res = await new MasterSalesFulfilmentService(r).ProgressAsync(Co, Order, null);
        var l1 = res.Value!.Lines[0]; var l2 = res.Value.Lines[1];
        Assert.Equal((6m, 3m, 4m, 7m, false), (l1.Delivered, l1.Invoiced, l1.RemainingToDeliver, l1.RemainingToInvoice, l1.FinalDelivery));
        Assert.True(l2.FinalDelivery); Assert.Equal(0m, l2.RemainingToDeliver);
    }

    [Fact]
    public async Task Links_from_other_documents_are_ignored_and_unknown_lines_are_inconsistent()
    {
        var svc = (List<DocumentLinkView> l) => new MasterSalesFulfilmentService(new Reader(Doc(), l));
        var ok = await svc([Link(1, CommercialLinkKind.Fulfils, 3m, Guid.NewGuid())]).ProgressAsync(Co, Order, null);
        Assert.Equal(0m, ok.Value!.Lines[0].Delivered);
        var bad = await svc([Link(9, CommercialLinkKind.Fulfils, 3m)]).ProgressAsync(Co, Order, null);
        Assert.Equal(MasterSalesFulfilmentService.LinkLineUnknown, bad.Code);
    }

    [Fact]
    public async Task Over_delivery_over_invoice_and_invoiced_above_delivered_refuse_instead_of_clamping()
    {
        Task<ConfigResult<SalesOrderFulfilment>> Run(CommercialMode m, params DocumentLinkView[] l) => new MasterSalesFulfilmentService(new Reader(Doc(m), [.. l])).ProgressAsync(Co, Order, null);
        Assert.Equal(SalesFulfilmentProgress.DeliveredExceedsOrdered, (await Run(CommercialMode.Separate, Link(1, CommercialLinkKind.Fulfils, 11m))).Code);
        Assert.Equal(SalesFulfilmentProgress.InvoicedExceedsDelivered, (await Run(CommercialMode.Separate, Link(1, CommercialLinkKind.Fulfils, 2m), Link(1, CommercialLinkKind.Invoices, 3m))).Code);
        Assert.Equal(ConfigStatus.Ok, (await Run(CommercialMode.Direct, Link(1, CommercialLinkKind.Invoices, 3m))).Status);
    }

    [Fact]
    public async Task Other_company_other_type_and_out_of_scope_branch_are_all_plain_not_found()
    {
        var svc = new MasterSalesFulfilmentService(new Reader(Doc(), []));
        Assert.Equal(MasterSalesFulfilmentService.NotFound, (await svc.ProgressAsync(Guid.NewGuid(), Order, null)).Code);
        Assert.Equal(MasterSalesFulfilmentService.NotFound, (await svc.ProgressAsync(Co, Guid.NewGuid(), null)).Code);
        Assert.Equal(MasterSalesFulfilmentService.NotFound, (await new MasterSalesFulfilmentService(new Reader(Doc(type: SalesDocumentTypes.Quotation), [])).ProgressAsync(Co, Order, null)).Code);
        Assert.Equal(MasterSalesFulfilmentService.NotFound, (await svc.ProgressAsync(Co, Order, new HashSet<Guid> { Guid.NewGuid() })).Code);
        Assert.Equal(ConfigStatus.Ok, (await svc.ProgressAsync(Co, Order, new HashSet<Guid> { Branch })).Status);
    }
}
