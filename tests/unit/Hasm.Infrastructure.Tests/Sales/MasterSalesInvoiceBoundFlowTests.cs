using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.Sales;

namespace Hasm.Infrastructure.Tests.Sales;

/// <summary>M-SAL-03 LOCAL EVIDENCE: the invoice bound judged on real link-derived line quantities (LineQuantityView); no effect activated.</summary>
public class MasterSalesInvoiceBoundFlowTests
{
    private static LineQuantityView Line(decimal ordered, decimal fulfilled, decimal invoiced) => new(1, ordered, fulfilled, invoiced, 0m);

    [Fact]
    public void Separate_mode_allows_up_to_delivered_minus_invoiced_and_refuses_over_invoice()
    {
        var l = Line(10m, 6m, 2m);
        var ok = MasterSalesDraftWorkflow.CheckInvoiceLine(CommercialMode.Separate, l, 4m);
        Assert.True(ok.Allowed); Assert.Equal(0m, ok.RemainingInvoiceable);
        var over = MasterSalesDraftWorkflow.CheckInvoiceLine(CommercialMode.Separate, l, 4.5m);
        Assert.False(over.Allowed); Assert.Equal(SalesInvoiceQuantityBound.ExceedsDeliveredUninvoiced, over.Code); Assert.Equal(4m, over.RemainingInvoiceable);
    }

    [Fact]
    public void Direct_mode_is_not_double_counted_against_delivery()
    {
        Assert.True(MasterSalesDraftWorkflow.CheckInvoiceLine(CommercialMode.Direct, Line(10m, 0m, 0m), 10m).Allowed);
    }

    [Fact]
    public void Shape_two_stays_closed_and_inconsistent_figures_or_bad_quantity_refuse()
    {
        Assert.Equal(SalesInvoiceQuantityBound.Shape2NotSupported, MasterSalesDraftWorkflow.CheckInvoiceLine(CommercialMode.Separate, Line(10m, 6m, 0m), 1m, true).Code);
        Assert.Equal(SalesInvoiceQuantityBound.InconsistentFigures, MasterSalesDraftWorkflow.CheckInvoiceLine(CommercialMode.Separate, Line(10m, 2m, 3m), 1m).Code);
        Assert.Equal(SalesInvoiceQuantityBound.QuantityNotPositive, MasterSalesDraftWorkflow.CheckInvoiceLine(CommercialMode.Separate, Line(10m, 6m, 0m), 0m).Code);
    }
}
