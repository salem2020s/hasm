using Hasm.Infrastructure.Ledger;

namespace Hasm.Infrastructure.Sales.Returns;

/// <summary>The original line's sealed snapshot amounts (base currency) and what earlier returns of the line already took.</summary>
public sealed record SalesReturnAmounts(decimal Net, decimal Tax, decimal Discount);

public sealed record SalesReturnProportionalResult(bool Accepted, string? RefusalCode, SalesReturnAmounts? Amounts, bool IsFinalReturn);

/// <summary>
/// B2-SAL-6 (PHASE-3.16 B4, D-203, D-204/D-350 residual-to-final): non-posting plan. A non-final return takes original x returnedQty / originalQty rounded half away from zero to the base minor unit; the FINAL return (the one that brings the
/// returned quantity to the original) takes the exact remainder, so all returns sum to the original. Quantity eligibility reuses <see cref="SalesReturnEligibilityCheck"/>.
/// </summary>
public static class SalesReturnProportionalPlan
{
    public const string CostNotProvable = "sales_return_cost_not_provable";
    public const string AmountsInvalid = "sales_return_amounts_invalid";
    public const string ShareExceedsRemaining = "sales_return_share_exceeds_remaining";

    public static SalesReturnProportionalResult Plan(SalesReturnOriginal? original, SalesReturnRequest request, SalesReturnAmounts originalAmounts, SalesReturnAmounts alreadyReturned, int baseMinorUnits, bool costProvable)
    {
        ArgumentNullException.ThrowIfNull(request); ArgumentNullException.ThrowIfNull(originalAmounts); ArgumentNullException.ThrowIfNull(alreadyReturned);
        SalesReturnProportionalResult No(string c) => new(false, c, null, false);
        var elig = SalesReturnEligibilityCheck.Check(original, request);
        if (!elig.Eligible) return No(elig.RefusalCode!);
        if (!costProvable) return No(CostNotProvable);
        if (baseMinorUnits is < 0 or > 6 || Neg(originalAmounts) || Neg(alreadyReturned) || Over(alreadyReturned, originalAmounts)) return No(AmountsInvalid);
        var final = elig.RemainingAfter == 0m;
        decimal Share(decimal total, decimal taken)
        {
            if (final) return total - taken;
            return CurrencyMath.RoundToMinor(checked(total * request.Quantity / original!.Quantity), baseMinorUnits);
        }
        var a = new SalesReturnAmounts(Share(originalAmounts.Net, alreadyReturned.Net), Share(originalAmounts.Tax, alreadyReturned.Tax), Share(originalAmounts.Discount, alreadyReturned.Discount));
        if (a.Net + alreadyReturned.Net > originalAmounts.Net || a.Tax + alreadyReturned.Tax > originalAmounts.Tax || a.Discount + alreadyReturned.Discount > originalAmounts.Discount) return No(ShareExceedsRemaining);
        return new(true, null, a, final);
    }

    private static bool Neg(SalesReturnAmounts a) => a.Net < 0m || a.Tax < 0m || a.Discount < 0m;
    private static bool Over(SalesReturnAmounts r, SalesReturnAmounts o) => r.Net > o.Net || r.Tax > o.Tax || r.Discount > o.Discount;
}
