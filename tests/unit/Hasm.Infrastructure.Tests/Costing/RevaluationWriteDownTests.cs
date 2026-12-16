using Hasm.Infrastructure.Costing;

namespace Hasm.Infrastructure.Tests.Costing;

/// <summary>Phase 3.8D revaluation contract section 9.2 (RQ-5 option (b), D-255): the pure per-position write-down arithmetic and its properties. No database; revaluation execution stays closed.</summary>
public class RevaluationWriteDownTests
{
    private static RevaluationLayer L(decimal q, decimal a) => new(q, a);

    [Fact]
    public void The_target_rounds_half_away_from_zero_to_the_minor_unit()
    {
        Assert.Equal(0.13m, RevaluationWriteDown.Target(1m, 0.125m, 2));
        Assert.Equal(2.50m, RevaluationWriteDown.Target(3m, 0.8333333333m, 2));
        Assert.Equal(85m, RevaluationWriteDown.Target(10m, 8.5m, 0));
    }

    [Fact]
    public void Average_writes_down_to_the_target_and_never_up()
    {
        var r = RevaluationWriteDown.Average(10m, 100m, 8.5m, 2);
        Assert.Equal((85m, 15m), (r.Target, r.WriteDown));
        Assert.Empty(r.Layers);
        Assert.Equal(0m, RevaluationWriteDown.Average(10m, 100m, 12m, 2).WriteDown);        // above cost: nothing (write-up unavailable, RQ-6)
        Assert.Equal(0m, RevaluationWriteDown.Average(10m, 100m, 10m, 2).WriteDown);        // equal: nothing
        Assert.Equal(0m, RevaluationWriteDown.Average(0m, 0m, 5m, 2).WriteDown);
    }

    [Fact]
    public void Fifo_per_position_writes_down_only_layers_above_their_own_target_in_proportion_to_the_excess()
    {
        // u = 10: layer targets 10 / 40 / 100; amounts 20 (excess 10), 40 (excess 0), 130 (excess 30); position V = 190, T = 150, W = 40, E = 40
        var r = RevaluationWriteDown.Fifo([L(1m, 20m), L(4m, 40m), L(10m, 130m)], 10m, 2);
        Assert.Equal((150m, 40m), (r.Target, r.WriteDown));
        Assert.Equal([10m, 0m, 30m], r.Layers.Select(x => x.WriteDown));
        Assert.Equal([10m, 40m, 100m], r.Layers.Select(x => x.NewAmount));
    }

    [Fact]
    public void Fifo_nothing_is_written_down_when_the_position_is_not_above_its_target_even_if_one_layer_is()
    {
        // layer 1 is above its own target (excess 10) but layer 2 is below (-10): V = 100, T = 100 at u = 10 and Q = 10
        var r = RevaluationWriteDown.Fifo([L(5m, 60m), L(5m, 40m)], 10m, 2);
        Assert.Equal(0m, r.WriteDown);
        Assert.All(r.Layers, x => Assert.Equal(0m, x.WriteDown));
    }

    [Fact]
    public void The_seven_and_five_layer_counter_examples_of_section_9_2_give_the_oldest_layers_the_missing_minor_units()
    {
        // seven layers, excess 0.01 each (target 1.00, amount 1.01), position target 7.03: W = 0.04, E = 0.07; every floor is 0.00; the four OLDEST receive 0.01
        var seven = RevaluationWriteDown.Fifo([.. Enumerable.Repeat(L(1m, 1.01m), 7)], 1.004m, 2);
        Assert.Equal(0.04m, seven.WriteDown);
        Assert.Equal([0.01m, 0.01m, 0.01m, 0.01m, 0m, 0m, 0m], seven.Layers.Select(x => x.WriteDown));
        // five layers at 1.0049: layer targets 1.00, position target 5.02, V = 5.05, W = 0.03, E = 0.05: the three oldest receive 0.01
        var five = RevaluationWriteDown.Fifo([.. Enumerable.Repeat(L(1m, 1.01m), 5)], 1.0049m, 2);
        Assert.Equal(0.03m, five.WriteDown);
        Assert.Equal([0.01m, 0.01m, 0.01m, 0m, 0m], five.Layers.Select(x => x.WriteDown));
    }

    [Fact]
    public void W_is_limited_to_the_sum_of_the_excesses_when_the_rounded_targets_leave_minor_units_over()
    {
        // two layers q = 0.5 at u = 1.01: layer targets round(0.505) = 0.51 each (sum 1.02); position target round(1.01) = 1.01; amounts 0.52 each: V = 1.04, W = 0.03, E = 0.02
        var r = RevaluationWriteDown.Fifo([L(0.5m, 0.52m), L(0.5m, 0.52m)], 1.01m, 2);
        Assert.Equal(0.02m, r.WriteDown);
        Assert.Equal([0.01m, 0.01m], r.Layers.Select(x => x.WriteDown));
    }

    [Fact]
    public void Properties_hold_for_a_deterministic_sweep_of_layer_sets()
    {
        var rng = new Random(380);
        for (var n = 0; n < 2000; n++)
        {
            var count = rng.Next(1, 9);
            var layers = Enumerable.Range(0, count).Select(_ => L(rng.Next(1, 20) / 4m, rng.Next(1, 4000) / 100m)).ToArray();
            var u = rng.Next(1, 3000) / 1000m;
            var r = RevaluationWriteDown.Fifo(layers, u, 2);
            var v = layers.Sum(l => l.Amount);
            Assert.True(r.WriteDown >= 0m && r.WriteDown <= Math.Max(0m, v - r.Target) + 0m);
            Assert.Equal(r.WriteDown, r.Layers.Sum(x => x.WriteDown));                                               // shares add up to exactly W
            for (var i = 0; i < count; i++)
            {
                var own = RevaluationWriteDown.Target(layers[i].Quantity, u, 2);
                Assert.True(r.Layers[i].WriteDown >= 0m);
                Assert.True(r.Layers[i].WriteDown <= Math.Max(0m, layers[i].Amount - own));                           // never above the excess
                Assert.True(r.Layers[i].NewAmount >= Math.Min(layers[i].Amount, own));                                // never below the own target (nor raised)
                Assert.True(r.Layers[i].NewAmount <= layers[i].Amount);
            }
            Assert.True(r.Layers.SequenceEqual(RevaluationWriteDown.Fifo(layers, u, 2).Layers));                                 // deterministic
        }
    }

    [Theory]
    [InlineData(-1, 1, 1, 2)]
    [InlineData(1, -1, 1, 2)]
    [InlineData(1, 1, -1, 2)]
    [InlineData(1, 1, 1, 7)]
    [InlineData(1, 1, 1, -1)]
    public void Invalid_inputs_fail_closed(int q, int a, int u, int minor) =>
        Assert.Equal("revaluation_input_invalid", Assert.Throws<CostingException>(() => RevaluationWriteDown.Average(q, a, u, minor)).Code);

    [Fact]
    public void An_amount_with_more_decimals_than_the_currency_fails_closed() =>
        Assert.Equal("revaluation_input_invalid", Assert.Throws<CostingException>(() => RevaluationWriteDown.Fifo([L(1m, 1.005m)], 1m, 2)).Code);
}
