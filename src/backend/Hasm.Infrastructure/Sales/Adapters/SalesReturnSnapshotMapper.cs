using Hasm.Infrastructure.CommercialAccounting;

using Hasm.Infrastructure.Sales.Returns;

namespace Hasm.Infrastructure.Sales;

/// <summary>
/// PURE mapping of the SEALED quote of an approved sales document to the base-currency amounts of ONE line (<see cref="SalesReturnAmounts"/>) that the return application needs (M-SAL-04, F5). The rule is: a figure is
/// either proved by the sealed snapshots or the whole answer is <c>null</c>. Nothing is ever replaced by zero or estimated: a missing, unsealed, unverifiable or NULL snapshot (<see cref="SealedQuoteReader.Parse"/> already refuses those),
/// a foreign-currency document (no base conversion policy is invented here), a line whose tax line number, net or quantity disagrees with the pricing line, an overridden price (the discount of an override is not a pricing-rule discount)
/// and negative figures all answer <c>null</c>. Discount = exactly the approved posting derivation (zero percent: discount 0; otherwise list x quantity - net), NEVER rounded: a figure that is not whole in the base minor units, or a discount outside 0..gross, answers null.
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
            // The approved derivation of the SAME sealed quote (the revenue accounting effect, EventLines and GrossOf), copied exactly: with a zero discount percent gross = net and discount = 0;
            // otherwise gross = list unit price x quantity (EXACT) and discount = gross - net. Nothing is rounded: every figure must already be a whole number of base minor units and 0 <= discount <= gross, else null.
            var net = price.LineNet; var gross = price.DiscountPercent > 0m ? checked(price.ListUnitPrice * lineQuantity) : net; var discount = gross - net; var taxAmount = t.TaxTotal;
            bool Whole(decimal v) => v >= 0m && decimal.Round(v, baseMinorUnits, MidpointRounding.AwayFromZero) == v;
            if (!Whole(net) || !Whole(gross) || !Whole(discount) || !Whole(taxAmount) || discount > gross) return null;
            return new SalesReturnAmounts(net, taxAmount, discount);
        }
        catch (OverflowException) { return null; }
    }
}
