using Hasm.Infrastructure.Commercial;

namespace Hasm.Infrastructure.Sales;

/// <summary>UnitId is the stored line's unit of measure (N-26): the server refuses an order line without one, so the conversion must carry it. Null means the reader could not supply it and the real service refuses the draft (fail closed).</summary>
public sealed record QuotationLineFact(Guid ItemId, decimal Quantity, Guid? UnitId = null);

/// <summary>The quotation facts the plan needs. No price, tax or discount is carried (the server prices at order creation).</summary>
public sealed record QuotationFact(string? Number, CommercialStatus Status, Guid CustomerId, Guid BranchId, string? CurrencyCode, IReadOnlyList<QuotationLineFact> Lines);

/// <summary>New order header plan: the quotation number is REFERENCE TEXT only (Q-S1: no link, no converts kind).</summary>
public sealed record OrderHeaderPlan(string ReferenceText, Guid CustomerId, Guid BranchId, string CurrencyCode);

/// <summary><see cref="PriceFromQuotePath"/> is always true: the order line is priced by the server quote path, never copied from the quotation.</summary>
public sealed record OrderLinePlan(Guid ItemId, decimal Quantity, bool PriceFromQuotePath, Guid? UnitId = null);

public sealed record QuotationConversionPlan(OrderHeaderPlan Header, IReadOnlyList<OrderLinePlan> Lines);

public sealed record QuotationConversionResult(QuotationConversionPlan? Plan, string? RefusalCode)
{
    public bool Accepted => Plan is not null;
}

/// <summary>B2-SAL-1 (PHASE-3.16 Q-S1, answered A by D-530): pure plan converting an APPROVED quotation into a NEW sales order plan. No expiry, no re-pricing, no link. Refuses draft, submitted, rejected and cancelled quotations.</summary>
public static class QuotationConversionPlanner
{
    public const string NotApproved = "quotation_not_approved";
    public const string NumberMissing = "quotation_number_missing";
    public const string NoLines = "quotation_has_no_lines";
    public const string QuantityNotPositive = "quantity_not_positive";
    public const string Incomplete = "quotation_incomplete";

    public static QuotationConversionResult Plan(QuotationFact? q)
    {
        static QuotationConversionResult No(string c) => new(null, c);
        if (q is null) return No(Incomplete);
        if (q.Status != CommercialStatus.Approved) return No(NotApproved);
        if (string.IsNullOrWhiteSpace(q.Number)) return No(NumberMissing);
        if (q.CustomerId == Guid.Empty || q.BranchId == Guid.Empty || string.IsNullOrWhiteSpace(q.CurrencyCode)) return No(Incomplete);
        if (q.Lines is null || q.Lines.Count == 0) return No(NoLines);
        if (q.Lines.Any(l => l.Quantity <= 0m || l.ItemId == Guid.Empty)) return No(QuantityNotPositive);
        return new(new QuotationConversionPlan(new OrderHeaderPlan(q.Number.Trim(), q.CustomerId, q.BranchId, q.CurrencyCode), [.. q.Lines.Select(l => new OrderLinePlan(l.ItemId, l.Quantity, true, l.UnitId))]), null);
    }
}
