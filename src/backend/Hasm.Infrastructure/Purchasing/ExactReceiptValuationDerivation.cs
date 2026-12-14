using System.Numerics;
namespace Hasm.Infrastructure.Purchasing;

/// <summary>
/// The EXACT counterpart of <see cref="ReceiptValuationDerivation"/> (tracker TR-3.15-RVD-EXACT, finding L-I of the fifth S6 review): the proportional share <c>round(amount x quantity / ordered, minor)</c> half away from zero is computed with
/// BigInteger arithmetic, so it equals the PostgreSQL share function of the clearing register draft on EVERY input, including the large-magnitude near-midpoint vectors on which <c>decimal</c> multiplication and division (28 to 29 significant
/// digits) are off by one minor unit. Same contract, same exceptions as <see cref="ReceiptValuationDerivation.Derive"/>; a result that does not fit <see cref="decimal"/> throws <see cref="OverflowException"/>. INERT: the merged matcher and planner
/// still call the decimal version (company 0067 pairs with it); switching them is a wiring decision recorded in docs/PHASE-3.15-CP4A-S6-REV6-AND-OWNER-REQUESTS.md.
/// </summary>
public static class ExactReceiptValuationDerivation
{
    private static int ScaleOf(decimal x) => (decimal.GetBits(x)[3] >> 16) & 0xFF;
    private static BigInteger Mantissa(decimal x)
    {
        var b = decimal.GetBits(x);
        var m = ((BigInteger)(uint)b[2] << 64) | ((BigInteger)(uint)b[1] << 32) | (uint)b[0];
        return (b[3] < 0) ? -m : m;
    }

    public static ReceiptValuationDerivation.Result Derive(decimal sealedLineNet, decimal orderedQuantity, decimal quantityReceived, decimal quantityAlreadyValued, decimal amountAlreadyValued, int minorUnits)
    {
        if (orderedQuantity <= 0m) throw new ArgumentOutOfRangeException(nameof(orderedQuantity));
        if (quantityReceived <= 0m) throw new ArgumentOutOfRangeException(nameof(quantityReceived));
        if (quantityAlreadyValued < 0m || quantityAlreadyValued + quantityReceived > orderedQuantity) throw new ArgumentOutOfRangeException(nameof(quantityAlreadyValued));
        if (minorUnits is < 0 or > 6) throw new ArgumentOutOfRangeException(nameof(minorUnits));
        var residual = quantityAlreadyValued + quantityReceived == orderedQuantity;
        decimal amount;
        if (residual) amount = Math.Round(sealedLineNet, minorUnits, MidpointRounding.AwayFromZero) - amountAlreadyValued;
        else
        {
            // share x 10^minor = (Am / 10^a) (Qm / 10^q) / (Rm / 10^r) x 10^minor = Am Qm 10^(r + minor) / (Rm 10^(a + q))
            var num = Mantissa(sealedLineNet) * Mantissa(quantityReceived) * BigInteger.Pow(10, ScaleOf(orderedQuantity) + minorUnits);
            var den = Mantissa(orderedQuantity) * BigInteger.Pow(10, ScaleOf(sealedLineNet) + ScaleOf(quantityReceived));
            var sign = (num.Sign < 0) ^ (den.Sign < 0) ? -1 : 1;
            num = BigInteger.Abs(num); den = BigInteger.Abs(den);
            var q = BigInteger.DivRem(num, den, out var rem);
            if (2 * rem >= den) q += 1;
            amount = (decimal)(sign * q) / (decimal)BigInteger.Pow(10, minorUnits);
        }
        if (amount < 0m) throw new ArgumentOutOfRangeException(nameof(amountAlreadyValued));
        return new(amount, residual);
    }
}
