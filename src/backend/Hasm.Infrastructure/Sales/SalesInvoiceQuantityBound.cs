using Hasm.Infrastructure.Commercial;

namespace Hasm.Infrastructure.Sales;

public sealed record InvoiceBoundVerdict(bool Allowed, string? Code, decimal RemainingInvoiceable);

/// <summary>B2-SAL-3 (PHASE-3.16 B3, Q-S2 shape 1 only): in separate mode an invoice line may not exceed delivered minus already invoiced. Direct mode bypasses the bound by design. Shape 2 (the invoice carries revenue in separate mode) stays closed while P1-1R is open.</summary>
public static class SalesInvoiceQuantityBound
{
    public const string ExceedsDeliveredUninvoiced = "invoice_exceeds_delivered_uninvoiced";
    public const string Shape2NotSupported = "sales_invoice_revenue_shape_not_supported";
    public const string QuantityNotPositive = "quantity_not_positive";
    public const string InconsistentFigures = "invoiced_exceeds_delivered";

    public static InvoiceBoundVerdict Check(CommercialMode mode, decimal delivered, decimal alreadyInvoiced, decimal requested, bool invoiceCarriesRevenueInSeparateMode = false)
    {
        if (requested <= 0m) return new(false, QuantityNotPositive, 0m);
        if (mode == CommercialMode.Direct) return new(true, null, 0m);
        if (invoiceCarriesRevenueInSeparateMode) return new(false, Shape2NotSupported, 0m);
        if (delivered < 0m || alreadyInvoiced < 0m || alreadyInvoiced > delivered) return new(false, InconsistentFigures, 0m);
        var room = delivered - alreadyInvoiced;
        return requested > room ? new(false, ExceedsDeliveredUninvoiced, room) : new(true, null, room - requested);
    }
}
