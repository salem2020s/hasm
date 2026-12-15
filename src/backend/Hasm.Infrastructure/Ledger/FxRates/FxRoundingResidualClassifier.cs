namespace Hasm.Infrastructure.Ledger.FxRates;

public enum FxRemainderClass { None, RoundingResidual, ExchangeDifference }

public sealed record FxRemainderVerdict(FxRemainderClass Class, decimal Remainder);

/// <summary>
/// B2-FXS-1 (PHASE-3.18 F5, OR-20; D-527/D-528 ODP-20): a base remainder with a zero foreign balance, or at an UNCHANGED rate, is a ROUNDING RESIDUAL, never an exchange difference; a remainder at a changed rate is a difference.
/// Reports the class only. Clearing of a residual is owner-reserved (Q-FX-1, OQ-B2-2): any request to post one returns <see cref="TreatmentNotDecided"/>. Posts nothing.
/// </summary>
public static class FxRoundingResidualClassifier
{
    public const string TreatmentNotDecided = "fx_residual_treatment_not_decided";

    /// <param name="foreignBalance">Foreign balance still held on the account+currency.</param>
    /// <param name="carryingBase">Base amount carried for it.</param>
    /// <param name="carriedRate">Rate the balance was carried at.</param>
    /// <param name="currentRate">Rate it is compared against (settlement or closing rate).</param>
    public static FxRemainderVerdict Classify(decimal foreignBalance, decimal carryingBase, decimal carriedRate, decimal currentRate, int baseMinorUnits)
    {
        if (foreignBalance < 0) throw new ArgumentOutOfRangeException(nameof(foreignBalance));
        var expected = foreignBalance == 0 ? 0m : FxDifferenceArithmetic.BaseValue(foreignBalance, currentRate, baseMinorUnits);
        var remainder = carryingBase - expected;
        if (remainder == 0) return new(FxRemainderClass.None, 0m);
        if (foreignBalance == 0 || carriedRate == currentRate) return new(FxRemainderClass.RoundingResidual, remainder);
        return new(FxRemainderClass.ExchangeDifference, remainder);
    }

    /// <summary>A request to post a rounding residual is always refused while the clearing treatment is undecided. Returns null for any other class (nothing to refuse here).</summary>
    public static string? RefusePosting(FxRemainderVerdict verdict) => verdict.Class == FxRemainderClass.RoundingResidual ? TreatmentNotDecided : null;

    /// <summary>A residual can never be routed to an exchange gain/loss line: only a verdict of class ExchangeDifference may.</summary>
    public static bool MayReachExchangeAccount(FxRemainderVerdict verdict) => verdict.Class == FxRemainderClass.ExchangeDifference;
}
