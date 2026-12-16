using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Ledger.FxRates;

namespace Hasm.Infrastructure.Tests.FxRates;

/// <summary>M-FX-05 LOCAL EVIDENCE (D-N4-1/D-N4-3): pure, non-posting settlement preparation; rounding residuals are typed and never gain/loss.</summary>
public class MasterFxSettlementPreparationTests
{
    private static readonly FxScopeFacts Ok = new();
    private static FxSettlementPreparationResult P(FxItemSide side, decimal remF, decimal remBase, decimal carried, decimal settle, decimal rate, FxScopeFacts? scope = null) =>
        MasterFxSettlementPreparationCalculator.Prepare(scope ?? Ok, side, remF, remBase, carried, settle, rate, 2);

    [Fact]
    public void Same_rate_exact_settlement_has_no_difference()
    {
        var r = P(FxItemSide.Asset, 100m, 5000m, 50m, 40m, 50m).Preparation!;
        Assert.Equal(FxSettlementOutcome.None, r.Outcome); Assert.Equal(2000m, r.CarryingReleased); Assert.Equal(2000m, r.SettledBase); Assert.Null(r.PostingRefusal);
    }

    [Fact]
    public void A_remainder_at_an_unchanged_rate_is_a_typed_rounding_residual_never_gain_or_loss_and_posting_is_refused()
    {
        // carrying 33.34 for 3 foreign carried at 11.113333; settling 1 at the same rate leaves a base remainder that is rounding only
        var r = P(FxItemSide.Asset, 3m, 33.34m, 11.11m, 2m, 11.11m).Preparation!;
        Assert.Equal(FxSettlementOutcome.RoundingResidual, r.Outcome);
        Assert.Equal(r.SettledBase - r.CarryingReleased, r.RoundingResidual); Assert.NotEqual(0m, r.RoundingResidual);
        Assert.Equal(0m, r.ExchangeDifference);
        Assert.Equal(FxRoundingResidualClassifier.TreatmentNotDecided, r.PostingRefusal);
        Assert.False(FxRoundingResidualClassifier.MayReachExchangeAccount(new FxRemainderVerdict(FxRemainderClass.RoundingResidual, r.RoundingResidual)));
    }

    [Fact]
    public void Residual_sign_does_not_depend_on_the_item_side()
    {
        var a = P(FxItemSide.Asset, 3m, 33.34m, 11.11m, 2m, 11.11m).Preparation!;
        var l = P(FxItemSide.Liability, 3m, 33.34m, 11.11m, 2m, 11.11m).Preparation!;
        Assert.Equal(a.RoundingResidual, l.RoundingResidual); Assert.Equal(FxSettlementOutcome.RoundingResidual, l.Outcome);
    }

    [Fact]
    public void A_changed_rate_gives_a_signed_exchange_difference_for_assets_and_the_opposite_for_liabilities()
    {
        var a = P(FxItemSide.Asset, 100m, 5000m, 50m, 100m, 52m).Preparation!;
        Assert.Equal(FxSettlementOutcome.ExchangeDifference, a.Outcome); Assert.Equal(200m, a.ExchangeDifference); Assert.True(a.IsFinalSettlement); Assert.Equal(0m, a.RoundingResidual);
        Assert.Equal(-200m, P(FxItemSide.Liability, 100m, 5000m, 50m, 100m, 52m).Preparation!.ExchangeDifference);
    }

    [Fact]
    public void Unsupported_scope_invalid_rates_and_invalid_amounts_are_refused()
    {
        Assert.Contains(FxUnsupportedScopeGuard.Settlement, P(FxItemSide.Asset, 100m, 5000m, 50m, 40m, 50m, new FxScopeFacts(CrossCurrencySettlement: true)).Codes);
        Assert.Contains(FxUnsupportedScopeGuard.Advance, P(FxItemSide.Asset, 100m, 5000m, 50m, 40m, 50m, new FxScopeFacts(ForeignAdvance: true)).Codes);
        Assert.Contains(FxClosingRateResolver.Invalid, P(FxItemSide.Asset, 100m, 5000m, 0m, 40m, 50m).Codes);
        Assert.Contains(MasterFxSettlementPreparationCalculator.InputInvalid, P(FxItemSide.Asset, 100m, 5000m, 50m, 101m, 50m).Codes);
        Assert.Contains(MasterFxSettlementPreparationCalculator.InputInvalid, P(FxItemSide.Asset, 100m, 5000m, 50m, 0m, 50m).Codes);
    }
}
