using Hasm.Infrastructure.Ledger;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 3.18 (b): playbook AR-29..31 as exact-decimal unit tests of the pure, unwired arithmetic.</summary>
public class FxDifferenceArithmeticTests
{
    [Fact]
    public void Ar29_receivable_settled_at_higher_rate_is_a_gain()
    {
        var r = FxDifferenceArithmetic.Settle(FxItemSide.Asset, 100m, 1000m, 100m, 12m, 2);
        Assert.Equal(1000m, r.CarryingReleased); Assert.Equal(1200m, r.SettledBase); Assert.Equal(200m, r.Difference);
    }

    [Fact]
    public void Ar29_payable_direction_is_opposite()
    {
        Assert.Equal(-200m, FxDifferenceArithmetic.Settle(FxItemSide.Liability, 100m, 1000m, 100m, 12m, 2).Difference);
        Assert.Equal(100m, FxDifferenceArithmetic.Settle(FxItemSide.Liability, 100m, 1000m, 100m, 9m, 2).Difference);
    }

    [Fact]
    public void Ar29_same_rate_is_zero() =>
        Assert.Equal(0m, FxDifferenceArithmetic.Settle(FxItemSide.Asset, 100m, 1000m, 100m, 10m, 2).Difference);

    [Fact]
    public void Ar29_partial_payments_release_exact_residual_and_sum_to_original_carrying()
    {
        // USD 100 at 3.3333 = 333.33; pay 1/3 three times: releases must sum to exactly 333.33
        var carrying = FxDifferenceArithmetic.BaseValue(100m, 3.3333m, 2);
        Assert.Equal(333.33m, carrying);
        decimal remF = 100m, remB = carrying, released = 0, diff = 0;
        foreach (var part in new[] { 33.33m, 33.33m, 33.34m })
        {
            var r = FxDifferenceArithmetic.Settle(FxItemSide.Asset, remF, remB, part, 3.5m, 2);
            released += r.CarryingReleased; diff += r.Difference; remF -= part; remB -= r.CarryingReleased;
        }
        Assert.Equal(carrying, released); Assert.Equal(0m, remF); Assert.Equal(0m, remB);
        Assert.Equal(0.5m, FxDifferenceArithmetic.Settle(FxItemSide.Asset, 1m, 1.00m, 1m, 1.5m, 2).Difference);
    }

    [Fact]
    public void Release_rounds_half_away_from_zero_and_final_takes_residual()
    {
        Assert.Equal(0.67m, FxDifferenceArithmetic.ReleaseCarrying(3m, 1.00m, 2m, 2));   // 0.6667
        Assert.Equal(1.00m, FxDifferenceArithmetic.ReleaseCarrying(3m, 1.00m, 3m, 2));
    }

    [Fact]
    public void Ar30_closing_remeasurement_then_receipt_totals_200_with_no_duplicate()
    {
        var close = FxDifferenceArithmetic.RemeasurementDifference(FxItemSide.Asset, 100m, 1000m, 11m, 2);
        Assert.Equal(100m, close);
        // delta basis: carrying now 1100; re-running at the same closing rate adds nothing
        Assert.Equal(0m, FxDifferenceArithmetic.RemeasurementDifference(FxItemSide.Asset, 100m, 1100m, 11m, 2));
        var receipt = FxDifferenceArithmetic.Settle(FxItemSide.Asset, 100m, 1100m, 100m, 12m, 2);
        Assert.Equal(100m, receipt.Difference);
        Assert.Equal(200m, close + receipt.Difference);
    }

    [Fact]
    public void Ar30_liability_loss_and_zero_outstanding()
    {
        Assert.Equal(-100m, FxDifferenceArithmetic.RemeasurementDifference(FxItemSide.Liability, 100m, 1000m, 11m, 2));
        Assert.Equal(0m, FxDifferenceArithmetic.RemeasurementDifference(FxItemSide.Asset, 0m, 0m, 11m, 2));
    }

    [Fact]
    public void Ar31_advance_components_use_their_own_rates()
    {
        var total = FxDifferenceArithmetic.SumComponents([new(30m, 10m), new(70m, 12m)], 2);
        Assert.Equal(1140m, total);
        Assert.Equal(300m, FxDifferenceArithmetic.BaseValue(30m, 10m, 2));
        Assert.Equal(840m, FxDifferenceArithmetic.BaseValue(70m, 12m, 2));
    }

    [Fact]
    public void Ar31_multiple_advance_dates_are_converted_separately_not_averaged()
    {
        // per-component rounding: 0.005*1 at two dates rounds each (0.01 + 0.01), not the sum (0.01)
        Assert.Equal(0.02m, FxDifferenceArithmetic.SumComponents([new(0.01m, 0.5m), new(0.01m, 0.5m)], 2));
    }

    [Theory]
    [InlineData(-1, 1)]
    [InlineData(0, 1)]
    [InlineData(1, 0)]
    [InlineData(1, -2)]
    public void Invalid_inputs_are_refused(int amount, int rate) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => FxDifferenceArithmetic.Settle(FxItemSide.Asset, 10m, 100m, amount, rate, 2));

    [Fact]
    public void Over_settlement_and_bad_minor_units_are_refused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => FxDifferenceArithmetic.Settle(FxItemSide.Asset, 10m, 100m, 11m, 1m, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => FxDifferenceArithmetic.BaseValue(1m, 1m, 7));
    }
}
