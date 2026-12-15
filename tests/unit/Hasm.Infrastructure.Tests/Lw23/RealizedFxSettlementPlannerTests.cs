using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Ledger.FxSettlement;
using Xunit;

namespace Hasm.Infrastructure.Tests.Lw23;

public sealed class RealizedFxSettlementPlannerTests
{
    [Fact]
    public void A_receivable_settled_above_its_carrying_is_a_gain_and_a_payable_the_opposite()
    {
        var asset = RealizedFxSettlementPlanner.Plan(FxItemSide.Asset, 100m, 1000m, 100m, 12m, 2);
        Assert.Equal((FxSettlementPlanStatus.Planned, 1000m, 1200m, 200m), (asset.Status, asset.CarryingReleased, asset.SettledBase, asset.Difference));
        var liability = RealizedFxSettlementPlanner.Plan(FxItemSide.Liability, 100m, 1000m, 100m, 12m, 2);
        Assert.Equal(-200m, liability.Difference);
    }

    [Fact]
    public void The_same_rate_gives_zero_difference()
    {
        Assert.Equal(0m, RealizedFxSettlementPlanner.Plan(FxItemSide.Asset, 100m, 1000m, 40m, 10m, 2).Difference);
    }

    [Fact]
    public void Refusals_are_results_and_change_nothing()
    {
        Assert.Equal("fx_settlement_exceeds_remaining", RealizedFxSettlementPlanner.Plan(FxItemSide.Asset, 100m, 1000m, 101m, 10m, 2).Code);
        Assert.Equal("fx_settlement_invalid_amount", RealizedFxSettlementPlanner.Plan(FxItemSide.Asset, 100m, 1000m, 0m, 10m, 2).Code);
        Assert.Equal("fx_settlement_invalid_rate", RealizedFxSettlementPlanner.Plan(FxItemSide.Asset, 100m, 1000m, 10m, 0m, 2).Code);
        Assert.Equal("fx_settlement_invalid_item", RealizedFxSettlementPlanner.Plan(FxItemSide.Asset, 0m, 0m, 10m, 10m, 2).Code);
        var refused = RealizedFxSettlementPlanner.Plan(FxItemSide.Asset, 100m, 1000m, 101m, 10m, 2);
        Assert.Equal((0m, 0m, 0m, 100m, 1000m), (refused.CarryingReleased, refused.SettledBase, refused.Difference, refused.RemainingForeign, refused.RemainingCarryingBase));
    }

    [Fact]
    public void An_intermediate_release_rounds_half_away_from_zero_to_the_base_minor_units()
    {
        // 1.00 * 1/8 = 0.125 -> 0.13 (a banker's rounding would give 0.12); settled 1 * 1 = 1.00.
        var plan = RealizedFxSettlementPlanner.Plan(FxItemSide.Asset, 8m, 1.00m, 1m, 1m, 2);
        Assert.Equal((0.13m, 1.00m, 0.87m, 7m, 0.87m), (plan.CarryingReleased, plan.SettledBase, plan.Difference, plan.RemainingForeign, plan.RemainingCarryingBase));
        // A zero-minor-unit base currency rounds to whole units: 100 * 2/3 = 66.67 -> 67; settled 20; loss of 47 on a receivable.
        var whole = RealizedFxSettlementPlanner.Plan(FxItemSide.Asset, 3m, 100m, 2m, 10m, 0);
        Assert.Equal((67m, 20m, -47m, 1m, 33m), (whole.CarryingReleased, whole.SettledBase, whole.Difference, whole.RemainingForeign, whole.RemainingCarryingBase));
    }

    [Theory]
    [InlineData(FxItemSide.Asset, 3, 100.00, 1, 10.0)]
    [InlineData(FxItemSide.Liability, 3, 100.00, 1, 10.0)]
    [InlineData(FxItemSide.Asset, 7, 1234.57, 3, 190.1234)]
    [InlineData(FxItemSide.Liability, 7, 1234.57, 7, 0.0001)]
    public void The_plan_is_balanced_signed_by_side_and_replays_identically(FxItemSide side, int foreign, double carrying, int settle, double rate)
    {
        var plan = RealizedFxSettlementPlanner.Plan(side, foreign, (decimal)carrying, settle, (decimal)rate, 2);
        Assert.Equal(FxSettlementPlanStatus.Planned, plan.Status);
        // settled base and released carrying differ by exactly the planned difference (never a hidden residual), signed by side.
        var expected = side == FxItemSide.Asset ? plan.SettledBase - plan.CarryingReleased : plan.CarryingReleased - plan.SettledBase;
        Assert.Equal(expected, plan.Difference);
        // Value conservation: what is released plus what remains equals the carrying that was supplied.
        Assert.Equal((decimal)carrying, plan.CarryingReleased + plan.RemainingCarryingBase);
        Assert.Equal(foreign - settle, plan.RemainingForeign);
        // Replay safety: the planner is pure, an identical request yields an identical plan.
        Assert.Equal(plan, RealizedFxSettlementPlanner.Plan(side, foreign, (decimal)carrying, settle, (decimal)rate, 2));
    }

    [Fact]
    public void The_final_settlement_releases_the_exact_residual_even_when_the_rate_differs()
    {
        // After rounded partial releases, the last settlement must take whatever carrying is left, not a proportional recompute.
        var first = RealizedFxSettlementPlanner.Plan(FxItemSide.Asset, 3m, 100m, 1m, 9m, 2);
        Assert.Equal(33.33m, first.CarryingReleased);
        var last = RealizedFxSettlementPlanner.Plan(FxItemSide.Asset, first.RemainingForeign, first.RemainingCarryingBase, 2m, 9m, 2);
        Assert.Equal(66.67m, last.CarryingReleased);
        Assert.Equal(0m, last.RemainingForeign);
        Assert.Equal(0m, last.RemainingCarryingBase);
    }

    [Theory]
    [InlineData(-0.01, 10.0, 2)]   // negative carrying
    [InlineData(1000.0, 10.0, -1)] // minor units below range
    [InlineData(1000.0, 10.0, 7)]  // minor units above range
    [InlineData(1000.0, -5.0, 2)]  // negative rate
    public void Invalid_inputs_are_refused_as_results_without_any_effect(double carrying, double rate, int minor)
    {
        var plan = RealizedFxSettlementPlanner.Plan(FxItemSide.Asset, 100m, (decimal)carrying, 10m, (decimal)rate, minor);
        Assert.Equal(FxSettlementPlanStatus.InvalidInput, plan.Status);
        Assert.NotNull(plan.Code);
        Assert.Equal((0m, 0m, 0m), (plan.CarryingReleased, plan.SettledBase, plan.Difference));
    }

    [Fact]
    public void A_rate_above_the_central_maximum_or_with_too_many_decimals_is_refused()
    {
        Assert.Equal("fx_settlement_invalid_rate", RealizedFxSettlementPlanner.Plan(FxItemSide.Asset, 100m, 1000m, 10m, ExchangeRateValidatorMax() + 1m, 2).Code);
        Assert.Equal("fx_settlement_invalid_rate", RealizedFxSettlementPlanner.Plan(FxItemSide.Asset, 100m, 1000m, 10m, 1.00000000001m, 2).Code);
    }

    private static decimal ExchangeRateValidatorMax() => CurrencyMath.MaxRate;

    [Theory]
    [InlineData(300, 3333.33, new[] { 100, 100, 100 })]
    [InlineData(70, 1000.01, new[] { 10, 25, 35 })]
    [InlineData(9, 100.00, new[] { 3, 3, 3 })]
    public void Partial_settlements_release_exactly_the_original_carrying_and_end_at_zero(int foreign, double carrying, int[] parts)
    {
        decimal remF = foreign, remC = (decimal)carrying, released = 0m;
        foreach (var p in parts)
        {
            var plan = RealizedFxSettlementPlanner.Plan(FxItemSide.Asset, remF, remC, p, 11m, 2);
            Assert.Equal(FxSettlementPlanStatus.Planned, plan.Status);
            released += plan.CarryingReleased; remF = plan.RemainingForeign; remC = plan.RemainingCarryingBase;
        }
        Assert.Equal(0m, remF);
        Assert.Equal(0m, remC);
        Assert.Equal((decimal)carrying, released);
    }
}
