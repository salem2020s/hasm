using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Ledger.FxRates;

namespace Hasm.Infrastructure.Tests.FxRates;

public class FxRemeasurementRunKeyTests
{
    private static readonly Guid Co = new(1, 0, 0, new byte[8]), Acc = new(2, 0, 0, new byte[8]);
    private static readonly DateOnly End = new(2026, 12, 31);
    private static FxRemeasurementRunKey K(string cur = "USD", string item = "inv-1") => FxRemeasurementPlanner.Key(Co, End, cur, Acc, item);

    [Fact] public void Example_3_gain_3_000() { var d = FxRemeasurementPlanner.Plan(K(), FxItemSide.Asset, 1000m, 709.000m, 0.712m, 3); Assert.Equal(712.000m, d.Target); Assert.Equal(3.000m, d.Delta); Assert.Equal(3.000m, d.Gain); }
    [Fact] public void Example_3_rerun_is_zero() { var d = FxRemeasurementPlanner.Plan(K(), FxItemSide.Asset, 1000m, 712.000m, 0.712m, 3); Assert.True(d.IsZero); Assert.Equal(0m, d.Gain); }
    [Fact] public void Example_4_payable_gain_2_500() { var d = FxRemeasurementPlanner.Plan(K("EUR"), FxItemSide.Liability, 500m, 385.000m, 0.765m, 3); Assert.Equal(382.500m, d.Target); Assert.Equal(-2.500m, d.Delta); Assert.Equal(2.500m, d.Gain); }
    [Fact] public void Changed_closing_rate_before_close_yields_only_new_delta() { var first = FxRemeasurementPlanner.Plan(K(), FxItemSide.Asset, 1000m, 709m, 0.712m, 3); var second = FxRemeasurementPlanner.Plan(K(), FxItemSide.Asset, 1000m, first.Target, 0.713m, 3); Assert.Equal(1.000m, second.Delta); }
    [Fact] public void Delta_reuses_existing_arithmetic() { var d = FxRemeasurementPlanner.Plan(K(), FxItemSide.Asset, 33.33m, 23.643m, 0.7101m, 3); Assert.Equal(FxDifferenceArithmetic.RemeasurementDifference(FxItemSide.Asset, 33.33m, 23.643m, 0.7101m, 3), d.Gain); }
    [Fact] public void Rounding_half_away_from_zero() { var d = FxRemeasurementPlanner.Plan(K(), FxItemSide.Asset, 1m, 0m, 0.0005m, 3); Assert.Equal(0.001m, d.Target); }
    [Fact] public void Key_is_stable() { Assert.Equal(K().Text, K().Text); Assert.Equal(K("usd").Text, K("USD").Text); }
    [Fact]
    public void Key_distinct_per_component()
    {
        var b = K().Text;
        Assert.NotEqual(b, FxRemeasurementPlanner.Key(Guid.NewGuid(), End, "USD", Acc, "inv-1").Text);
        Assert.NotEqual(b, FxRemeasurementPlanner.Key(Co, End.AddDays(-1), "USD", Acc, "inv-1").Text);
        Assert.NotEqual(b, K("EUR").Text);
        Assert.NotEqual(b, FxRemeasurementPlanner.Key(Co, End, "USD", Guid.NewGuid(), "inv-1").Text);
        Assert.NotEqual(b, K(item: "inv-2").Text);
    }
    [Theory] [InlineData("")] [InlineData("US")] [InlineData(null)]
    public void Bad_currency_refused(string? c) { Assert.Throws<ArgumentException>(() => FxRemeasurementPlanner.Key(Co, End, c, Acc, "i")); }
    [Fact] public void Empty_ids_or_item_refused() { Assert.Throws<ArgumentException>(() => FxRemeasurementPlanner.Key(Guid.Empty, End, "USD", Acc, "i")); Assert.Throws<ArgumentException>(() => FxRemeasurementPlanner.Key(Co, End, "USD", Guid.Empty, "i")); Assert.Throws<ArgumentException>(() => FxRemeasurementPlanner.Key(Co, End, "USD", Acc, " ")); }
}
