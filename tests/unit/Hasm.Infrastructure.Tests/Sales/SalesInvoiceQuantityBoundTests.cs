using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.Sales;

namespace Hasm.Infrastructure.Tests.Sales;

public class SalesInvoiceQuantityBoundTests
{
    [Fact] public void Exact_boundary_accepted() { var v = SalesInvoiceQuantityBound.Check(CommercialMode.Separate, 10m, 4m, 6m); Assert.True(v.Allowed); Assert.Equal(0m, v.RemainingInvoiceable); }
    [Fact] public void One_unit_above_refused() { var v = SalesInvoiceQuantityBound.Check(CommercialMode.Separate, 10m, 4m, 7m); Assert.False(v.Allowed); Assert.Equal("invoice_exceeds_delivered_uninvoiced", v.Code); Assert.Equal(6m, v.RemainingInvoiceable); }
    [Fact] public void Smallest_decimal_above_refused() { Assert.False(SalesInvoiceQuantityBound.Check(CommercialMode.Separate, 10m, 4m, 6.0000000001m).Allowed); }
    [Fact] public void Nothing_delivered_refuses_any_invoice() { Assert.Equal("invoice_exceeds_delivered_uninvoiced", SalesInvoiceQuantityBound.Check(CommercialMode.Separate, 0m, 0m, 1m).Code); }
    [Fact] public void Direct_mode_not_bounded() { Assert.True(SalesInvoiceQuantityBound.Check(CommercialMode.Direct, 0m, 0m, 1000m).Allowed); }
    [Fact] public void Shape_2_closed_code_pinned() { var v = SalesInvoiceQuantityBound.Check(CommercialMode.Separate, 10m, 0m, 1m, invoiceCarriesRevenueInSeparateMode: true); Assert.Equal("sales_invoice_revenue_shape_not_supported", v.Code); Assert.False(v.Allowed); }
    [Fact] public void Shape_flag_irrelevant_in_direct_mode() { Assert.True(SalesInvoiceQuantityBound.Check(CommercialMode.Direct, 0m, 0m, 1m, true).Allowed); }
    [Theory] [InlineData(0)] [InlineData(-1)]
    public void Non_positive_request_refused(double q) { Assert.Equal("quantity_not_positive", SalesInvoiceQuantityBound.Check(CommercialMode.Direct, 5m, 0m, (decimal)q).Code); }
    [Fact] public void Inconsistent_figures_refused() { Assert.Equal("invoiced_exceeds_delivered", SalesInvoiceQuantityBound.Check(CommercialMode.Separate, 3m, 4m, 1m).Code); }
    [Fact] public void Remaining_after_acceptance_reported() { Assert.Equal(2m, SalesInvoiceQuantityBound.Check(CommercialMode.Separate, 10m, 4m, 4m).RemainingInvoiceable); }
}
