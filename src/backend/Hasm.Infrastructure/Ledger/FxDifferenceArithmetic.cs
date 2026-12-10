namespace Hasm.Infrastructure.Ledger;

/// <summary>Whether the monetary item is owed TO the company (receivable, an asset) or BY it (payable, a liability).</summary>
public enum FxItemSide { Asset, Liability }

/// <summary>One foreign-currency component of an amount: the foreign amount and the rate it is carried at.</summary>
public readonly record struct FxComponent(decimal ForeignAmount, decimal Rate);

/// <summary>Result of a settlement: base amounts released/settled and the signed difference (positive = gain, negative = loss).</summary>
public readonly record struct FxSettlementResult(decimal CarryingReleased, decimal SettledBase, decimal Difference);

/// <summary>
/// Phase 3.18 slice (b): PURE, UNWIRED exchange-difference arithmetic (playbook AR-29..31). Exact decimal only, reusing
/// <see cref="CurrencyMath"/> (half away from zero to the base minor units). It posts nothing, reads no rate source, classifies nothing:
/// callers pass amounts and rates. Open policy questions (reversal vs delta, classification source, rate source, residual
/// rounding beyond the final-settlement exact residual) are in docs/PHASE-3.18-OPEN-QUESTIONS.md and are NOT decided here.
/// </summary>
public static class FxDifferenceArithmetic
{
    /// <summary>Base value of a foreign amount at a rate (rounded to base minor units).</summary>
    public static decimal BaseValue(decimal foreignAmount, decimal rate, int baseMinorUnits)
    {
        Validate(foreignAmount, rate, baseMinorUnits, allowZeroAmount: true);
        return CurrencyMath.ConvertToBase(foreignAmount, rate, baseMinorUnits);
    }

    /// <summary>
    /// Base carrying amount released when <paramref name="settleForeign"/> of the outstanding <paramref name="remainingForeign"/> is settled.
    /// The final settlement (settle == remaining) releases the EXACT remaining carrying, so partial releases always sum to the original carrying.
    /// Intermediate releases are proportional, rounded half away from zero.
    /// </summary>
    public static decimal ReleaseCarrying(decimal remainingForeign, decimal remainingCarryingBase, decimal settleForeign, int baseMinorUnits)
    {
        if (remainingForeign <= 0) throw new ArgumentOutOfRangeException(nameof(remainingForeign));
        if (settleForeign <= 0 || settleForeign > remainingForeign) throw new ArgumentOutOfRangeException(nameof(settleForeign));
        if (remainingCarryingBase < 0) throw new ArgumentOutOfRangeException(nameof(remainingCarryingBase));
        if (baseMinorUnits is < 0 or > 6) throw new ArgumentOutOfRangeException(nameof(baseMinorUnits));
        if (settleForeign == remainingForeign) return remainingCarryingBase;
        return CurrencyMath.RoundToMinor(checked(remainingCarryingBase * settleForeign / remainingForeign), baseMinorUnits);
    }

    /// <summary>
    /// AR-29 realized difference for one settlement. Receivable: gain when settled base exceeds carrying (1000 carrying, 1200 settled = +200).
    /// Payable is the opposite. Same rate gives zero. The original (sealed) rate is an input and is never altered.
    /// </summary>
    public static FxSettlementResult Settle(FxItemSide side, decimal remainingForeign, decimal remainingCarryingBase, decimal settleForeign, decimal settlementRate, int baseMinorUnits)
    {
        Validate(settleForeign, settlementRate, baseMinorUnits, allowZeroAmount: false);
        var carrying = ReleaseCarrying(remainingForeign, remainingCarryingBase, settleForeign, baseMinorUnits);
        var settled = CurrencyMath.ConvertToBase(settleForeign, settlementRate, baseMinorUnits);
        return new(carrying, settled, SignedGain(side, carrying, settled));
    }

    /// <summary>
    /// AR-30 difference between the current base carrying and the base value at a closing rate (positive = gain). Which carrying is passed
    /// (original, or original plus earlier remeasurements) is the caller's choice; the policy is an OPEN question and not decided here.
    /// </summary>
    public static decimal RemeasurementDifference(FxItemSide side, decimal foreignOutstanding, decimal carryingBase, decimal closingRate, int baseMinorUnits)
    {
        Validate(foreignOutstanding, closingRate, baseMinorUnits, allowZeroAmount: true);
        if (carryingBase < 0) throw new ArgumentOutOfRangeException(nameof(carryingBase));
        var target = CurrencyMath.ConvertToBase(foreignOutstanding, closingRate, baseMinorUnits);
        return SignedGain(side, carryingBase, target);
    }

    /// <summary>
    /// AR-31 nonmonetary advance: each advance/recognition component is converted at its OWN rate and the converted parts are summed
    /// (USD30 at 10 + USD70 at 12 = 300 + 840 = 1140). Components are never re-rated. Does not classify an item as monetary.
    /// </summary>
    public static decimal SumComponents(IReadOnlyList<FxComponent> components, int baseMinorUnits)
    {
        ArgumentNullException.ThrowIfNull(components);
        decimal total = 0;
        foreach (var c in components) total = checked(total + BaseValue(c.ForeignAmount, c.Rate, baseMinorUnits));
        return total;
    }

    private static decimal SignedGain(FxItemSide side, decimal carrying, decimal other) => side == FxItemSide.Asset ? other - carrying : carrying - other;

    private static void Validate(decimal amount, decimal rate, int minor, bool allowZeroAmount)
    {
        if (amount < 0 || (!allowZeroAmount && amount == 0)) throw new ArgumentOutOfRangeException(nameof(amount));
        if (!ExchangeRateValidator.IsValid(rate)) throw new ArgumentOutOfRangeException(nameof(rate));   // the central rate validator (D-556); no second range check
        if (minor is < 0 or > 6) throw new ArgumentOutOfRangeException(nameof(minor));
    }
}
