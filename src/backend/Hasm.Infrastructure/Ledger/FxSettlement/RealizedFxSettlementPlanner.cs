namespace Hasm.Infrastructure.Ledger.FxSettlement;

public enum FxSettlementPlanStatus { Planned = 1, InvalidInput = 2, OverSettlement = 3 }

/// <summary>The planned (never posted) effect of settling part of a foreign-currency open item. Difference: positive gain, negative loss; zero when the rates agree.</summary>
public sealed record RealizedFxSettlementPlan(FxSettlementPlanStatus Status, string? Code, decimal CarryingReleased, decimal SettledBase, decimal Difference, decimal RemainingForeign, decimal RemainingCarryingBase);

/// <summary>
/// LW-M23 M-E / T-FX-002: plans the realized exchange difference of one settlement using the pure <see cref="FxDifferenceArithmetic"/>. It posts nothing, reads no rate source, classifies no account and opens no gate: the caller
/// supplies the sealed carrying and the settlement rate, and posting the plan stays behind the closed allocation/FX gates (activation is Cloud's, Q-FX-011). A refusal is a result (never an exception) and changes nothing;
/// the final settlement releases the EXACT remaining carrying so partial releases always sum to the original carrying.
/// </summary>
public static class RealizedFxSettlementPlanner
{
    public static RealizedFxSettlementPlan Plan(FxItemSide side, decimal remainingForeign, decimal remainingCarryingBase, decimal settleForeign, decimal settlementRate, int baseMinorUnits)
    {
        RealizedFxSettlementPlan Refuse(FxSettlementPlanStatus s, string code) => new(s, code, 0m, 0m, 0m, remainingForeign, remainingCarryingBase);
        if (remainingForeign <= 0 || remainingCarryingBase < 0 || baseMinorUnits is < 0 or > 6) return Refuse(FxSettlementPlanStatus.InvalidInput, "fx_settlement_invalid_item");
        if (settleForeign <= 0) return Refuse(FxSettlementPlanStatus.InvalidInput, "fx_settlement_invalid_amount");
        if (settleForeign > remainingForeign) return Refuse(FxSettlementPlanStatus.OverSettlement, "fx_settlement_exceeds_remaining");
        if (!ExchangeRateValidator.IsValid(settlementRate)) return Refuse(FxSettlementPlanStatus.InvalidInput, "fx_settlement_invalid_rate");
        var r = FxDifferenceArithmetic.Settle(side, remainingForeign, remainingCarryingBase, settleForeign, settlementRate, baseMinorUnits);
        return new(FxSettlementPlanStatus.Planned, null, r.CarryingReleased, r.SettledBase, r.Difference, remainingForeign - settleForeign, remainingCarryingBase - r.CarryingReleased);
    }
}
