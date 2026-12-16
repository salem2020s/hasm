namespace Hasm.Infrastructure.Ledger.FxRates;

public enum FxSettlementOutcome { None = 0, RoundingResidual = 1, ExchangeDifference = 2 }

/// <summary>Typed settlement-preparation output. <see cref="RoundingResidual"/> is a signed base remainder (settled minus carrying) and is NEVER a gain or loss; <see cref="ExchangeDifference"/> is the signed gain (positive) or loss of a settlement at a CHANGED rate.</summary>
public sealed record FxSettlementPreparation(
    FxSettlementOutcome Outcome, decimal CarryingReleased, decimal SettledBase, decimal RoundingResidual, decimal ExchangeDifference, bool IsFinalSettlement, string? PostingRefusal);

public sealed record FxSettlementPreparationResult(FxSettlementPreparation? Preparation, IReadOnlyList<string> Codes)
{
    public bool Accepted => Preparation is not null;
    public static FxSettlementPreparationResult Refuse(params string[] codes) => new(null, codes);
}

/// <summary>
/// M-FX-05 (owner decisions D-N4-1, D-N4-3): PURE, NON-POSTING settlement preparation. It composes the existing exact <see cref="FxDifferenceArithmetic.Settle"/> with the B2 scope guard and the rounding-residual classifier. A difference at an UNCHANGED
/// rate (or none foreign left) is emitted as a typed <c>RoundingResidual</c>, never as an exchange gain or loss; its posting is refused with <c>fx_residual_treatment_not_decided</c> (the residual is not allocated anywhere). Only a settlement at a changed
/// rate yields an <c>ExchangeDifference</c> figure, and it is still only a number: no journal, no rate lookup, no store. Unsupported scopes (cross-currency, advances, functional/presentation currency ...) refuse with their stable codes. INERT, unregistered.
/// </summary>
public static class MasterFxSettlementPreparationCalculator
{
    public const string InputInvalid = "fx_settlement_input_invalid";

    public static FxSettlementPreparationResult Prepare(FxScopeFacts scope, FxItemSide side, decimal remainingForeign, decimal remainingCarryingBase, decimal carriedRate, decimal settleForeign, decimal settlementRate, int baseMinorUnits)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var verdict = FxUnsupportedScopeGuard.Evaluate(scope);
        if (!verdict.Supported) return new(null, verdict.Codes);
        if (!ExchangeRateValidator.IsValid(carriedRate) || !ExchangeRateValidator.IsValid(settlementRate)) return FxSettlementPreparationResult.Refuse(FxClosingRateResolver.Invalid);
        FxSettlementResult s;
        try { s = FxDifferenceArithmetic.Settle(side, remainingForeign, remainingCarryingBase, settleForeign, settlementRate, baseMinorUnits); }
        catch (ArgumentOutOfRangeException) { return FxSettlementPreparationResult.Refuse(InputInvalid); }
        var final = settleForeign == remainingForeign;
        if (s.Difference == 0m) return new(new(FxSettlementOutcome.None, s.CarryingReleased, s.SettledBase, 0m, 0m, final, null), []);
        if (carriedRate == settlementRate)
        {
            var residual = s.SettledBase - s.CarryingReleased;   // signed, side independent: base settled minus base carried
            var verdictR = new FxRemainderVerdict(FxRemainderClass.RoundingResidual, residual);
            return new(new(FxSettlementOutcome.RoundingResidual, s.CarryingReleased, s.SettledBase, residual, 0m, final, FxRoundingResidualClassifier.RefusePosting(verdictR)), []);
        }
        return new(new(FxSettlementOutcome.ExchangeDifference, s.CarryingReleased, s.SettledBase, 0m, s.Difference, final, null), []);
    }
}
