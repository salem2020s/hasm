using Hasm.Infrastructure.CommercialAccounting;
using Hasm.Infrastructure.Ledger;

using Hasm.Infrastructure.Sales.Returns;

namespace Hasm.Infrastructure.Sales;

/// <summary>
/// PURE mapping of the SEALED quote of an approved sales document to the base-currency amounts of ONE line (<see cref="SalesReturnAmounts"/>) that the return application needs (M-SAL-04, F5). The rule is: a figure is
/// either proved by the sealed snapshots or the whole answer is <c>null</c>. Nothing is ever replaced by zero or estimated: a missing, unsealed, unverifiable or NULL snapshot (<see cref="SealedQuoteReader.Parse"/> already refuses those),
/// a foreign-currency document (no base conversion policy is invented here), a line whose tax line number, net or quantity disagrees with the pricing line, an overridden price (the discount of an override is not a pricing-rule discount)
/// and negative figures all answer <c>null</c>. Discount = list unit price x quantity - sealed line net, rounded half away from zero to the base minor units (the company-wide rule of <see cref="CurrencyMath"/>); it must not be negative.
/// </summary>
public static class SalesReturnSnapshotMapper
{
    public static SalesReturnAmounts? Map(SealedQuoteRead? read, int lineNo, int lineIndex, decimal lineQuantity, int baseMinorUnits)
    {
        if (read?.Quote is not { } quote || read.Failure is not null) return null;
        if (!quote.IsBaseCurrency || baseMinorUnits is < 0 or > 6 || lineQuantity <= 0m) return null;
        var pricing = quote.Pricing;
        var tax = quote.Tax;
        if (lineIndex < 0 || lineIndex >= pricing.Count || tax?.Result?.Lines is not { } taxLines || tax.Lines is not { } taxInputs
            || taxLines.Count != pricing.Count || taxInputs.Count != pricing.Count) return null;
        var price = pricing[lineIndex];
        var t = taxLines[lineIndex];
        if (price is null || t is null || t.LineNo != lineNo || taxInputs[lineIndex].LineNo != lineNo || taxInputs[lineIndex].Quantity != lineQuantity) return null;
        if (price.Overridden || price.LineNet != t.Net) return null;
        if (price.LineNet < 0m || t.TaxTotal < 0m) return null;
        try
        {
            var discount = CurrencyMath.RoundToMinor(checked(price.ListUnitPrice * lineQuantity) - price.LineNet, baseMinorUnits);
            return discount < 0m ? null : new SalesReturnAmounts(price.LineNet, t.TaxTotal, discount);
        }
        catch (OverflowException) { return null; }
    }
}
