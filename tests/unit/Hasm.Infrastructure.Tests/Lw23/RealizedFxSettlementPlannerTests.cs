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
