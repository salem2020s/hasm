using Hasm.Infrastructure.Commercial;

namespace Hasm.Infrastructure.Sales;

/// <summary>An order line with the quantities of its Fulfils (delivery) and Invoices (invoice) links, one entry per linked document line.</summary>
public sealed record OrderLineFulfilmentInput(int LineNo, decimal Ordered, IReadOnlyList<decimal> DeliveredQuantities, IReadOnlyList<decimal> InvoicedQuantities);

public sealed record OrderLineProgress(int LineNo, decimal Ordered, decimal Delivered, decimal Invoiced, decimal RemainingToDeliver, decimal RemainingToInvoice, bool FinalDelivery);

public sealed record OrderLineProgressResult(int LineNo, OrderLineProgress? Progress, string? RefusalCode)
{
    public bool Accepted => Progress is not null;
}

/// <summary>B2-SAL-2 (PHASE-3.16 B3, D-201 tolerance 0): pure per-line fulfilment progress. Over-delivery is REFUSED with a code and never clamped; in separate mode invoiced may not exceed delivered.</summary>
public static class SalesFulfilmentProgress
{
    public const string DeliveredExceedsOrdered = "delivered_exceeds_ordered";
    public const string InvoicedExceedsOrdered = "invoiced_exceeds_ordered";
    public const string InvoicedExceedsDelivered = "invoiced_exceeds_delivered";
    public const string QuantityNotPositive = "quantity_not_positive";

    public static OrderLineProgressResult Line(OrderLineFulfilmentInput l, CommercialMode mode)
    {
        ArgumentNullException.ThrowIfNull(l);
        OrderLineProgressResult No(string c) => new(l.LineNo, null, c);
        if (l.Ordered <= 0m || l.DeliveredQuantities.Any(q => q <= 0m) || l.InvoicedQuantities.Any(q => q <= 0m)) return No(QuantityNotPositive);
        var delivered = l.DeliveredQuantities.Sum(); var invoiced = l.InvoicedQuantities.Sum();
        if (delivered > l.Ordered) return No(DeliveredExceedsOrdered);
        if (invoiced > l.Ordered) return No(InvoicedExceedsOrdered);
        if (mode == CommercialMode.Separate && invoiced > delivered) return No(InvoicedExceedsDelivered);
        var remDeliver = l.Ordered - delivered;
        return new(l.LineNo, new OrderLineProgress(l.LineNo, l.Ordered, delivered, invoiced, remDeliver, l.Ordered - invoiced, remDeliver == 0m && delivered > 0m), null);
    }

    public static IReadOnlyList<OrderLineProgressResult> Calculate(IEnumerable<OrderLineFulfilmentInput> lines, CommercialMode mode)
    {
        ArgumentNullException.ThrowIfNull(lines);
        return lines.OrderBy(l => l.LineNo).Select(l => Line(l, mode)).ToList();
    }
}
