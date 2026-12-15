namespace Hasm.Infrastructure.Sales.Returns;

/// <summary>Stable refusal codes of the sales return eligibility check (LW-M22 M-D / T-SAL-002). Part of a future API contract; persisted nowhere.</summary>
public static class SalesReturnRefusal
{
    public const string OriginalRequired = "original_document_required";
    public const string OriginalNotFinal = "original_document_not_final";
    public const string NonPositiveQuantity = "quantity_not_positive";
    public const string PartyDiffers = "party_differs_from_original";
    public const string CurrencyDiffers = "currency_differs_from_original";
    public const string PeriodNotOpen = "period_not_open";
    public const string QuantityExceedsReturnable = "quantity_exceeds_returnable";
    public const string OriginalInconsistent = "original_line_inconsistent";
    public const string TrackedItemNotSupported = "tracked_item_not_supported_yet";
}

/// <summary>The sold line a return refers to. <see cref="Final"/> is true only for an approved (not draft, rejected or cancelled) document.</summary>
public sealed record SalesReturnOriginal(Guid DocumentId, int LineNo, Guid CustomerId, string CurrencyCode, bool Final, decimal Quantity, decimal ReturnedQuantity, bool IsTracked);

public sealed record SalesReturnRequest(Guid CustomerId, string CurrencyCode, bool PeriodOpen, decimal Quantity);

public sealed record SalesReturnEligibility(bool Eligible, string? RefusalCode, decimal RemainingAfter)
{
    public static SalesReturnEligibility Refuse(string code, decimal remaining = 0m) => new(false, code, remaining);
}

/// <summary>
/// LW-M22 M-D: PURE, INERT eligibility of a sales return against its original line: quantity, party, currency, period and finality only. It builds NO journal, reads no price, tax or cost and decides no accounting (revenue, COGS and tax
/// reversal accounts are an open mapping decision); a plan with entries belongs to the later posting package. Tracked items (lot/serial) stay refused (`tracked_item_not_supported_yet`) until the owner's R-1 and T-SAL-001 integration
/// (M-G). The returnable quantity is the sold quantity minus what is already returned; exact decimals, no rounding.
/// </summary>
public static class SalesReturnEligibilityCheck
{
    public static SalesReturnEligibility Check(SalesReturnOriginal? original, SalesReturnRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (original is null) return SalesReturnEligibility.Refuse(SalesReturnRefusal.OriginalRequired);
        if (!original.Final) return SalesReturnEligibility.Refuse(SalesReturnRefusal.OriginalNotFinal);
        if (original.Quantity <= 0m || original.ReturnedQuantity < 0m || original.ReturnedQuantity > original.Quantity) return SalesReturnEligibility.Refuse(SalesReturnRefusal.OriginalInconsistent);
        var remaining = original.Quantity - original.ReturnedQuantity;
        if (request.Quantity <= 0m) return SalesReturnEligibility.Refuse(SalesReturnRefusal.NonPositiveQuantity, remaining);
        if (original.CustomerId != request.CustomerId) return SalesReturnEligibility.Refuse(SalesReturnRefusal.PartyDiffers, remaining);
        if (!string.Equals(original.CurrencyCode, request.CurrencyCode, StringComparison.Ordinal)) return SalesReturnEligibility.Refuse(SalesReturnRefusal.CurrencyDiffers, remaining);
        if (original.IsTracked) return SalesReturnEligibility.Refuse(SalesReturnRefusal.TrackedItemNotSupported, remaining);
        if (!request.PeriodOpen) return SalesReturnEligibility.Refuse(SalesReturnRefusal.PeriodNotOpen, remaining);
        if (request.Quantity > remaining) return SalesReturnEligibility.Refuse(SalesReturnRefusal.QuantityExceedsReturnable, remaining);
        return new(true, null, remaining - request.Quantity);
    }
}
