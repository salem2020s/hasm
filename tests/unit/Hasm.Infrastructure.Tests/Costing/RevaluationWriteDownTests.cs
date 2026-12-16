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
        Assert.Equal("nothing_to_revalue", Assert.Throws<CostingException>(() => RevaluationWriteDown.Average(0m, 0m, 5m, 2)).Code);   // contract section 13: no stock, nothing to revalue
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
    public void Review_counterexample_M1_an_exact_tie_goes_to_the_older_layer_not_the_smaller_share()
    {
        // layers (1, 79.00), (1, 37.00), (1, 7.00), (1, 97.00), (132, 0.00) at u = 1.00: T = 136.00, V = 220.00, W = 84.00, E = 216.00; exact shares 30.333.., 14, 2.333.., 37.333.., 0:
        // layers 1, 3 and 4 tie on the remainder 1/3; contract 9.2 step 3 gives the one missing minor unit to the OLDEST (layer 1)
        var r = RevaluationWriteDown.Fifo([L(1m, 79m), L(1m, 37m), L(1m, 7m), L(1m, 97m), L(132m, 0m)], 1.00m, 2);
        Assert.Equal((136m, 84m), (r.Target, r.WriteDown));
        Assert.Equal([30.34m, 14.00m, 2.33m, 37.33m, 0m], r.Layers.Select(x => x.WriteDown));
        Assert.Equal([48.66m, 23.00m, 4.67m, 59.67m, 0m], r.Layers.Select(x => x.NewAmount));
    }

    // an independent reference in whole minor units with plain integer remainders (long: the sweep amounts are small)
    private static long[] Reference(long[] amountUnits, long[] targetUnits, long w)
    {
        var excess = amountUnits.Zip(targetUnits, (a, t) => Math.Max(0, a - t)).ToArray();
        var e = excess.Sum(); w = Math.Min(w, e);
        var shares = new long[excess.Length]; var rem = new long[excess.Length];
        for (var i = 0; i < shares.Length; i++) { if (e == 0) break; shares[i] = w * excess[i] / e; rem[i] = w * excess[i] % e; }
        var missing = (int)(w - shares.Sum());
        foreach (var i in Enumerable.Range(0, shares.Length).Where(i => excess[i] > 0).OrderByDescending(i => rem[i]).ThenBy(i => i).Take(missing)) shares[i]++;
        return shares;
    }

    [Fact]
    public void Exact_arithmetic_sweep_matches_an_independent_integer_reference_including_every_tie_and_the_properties()
    {
        var rng = new Random(381); var ties = 0;
        for (var n = 0; n < 6000; n++)
        {
            var count = rng.Next(1, 9);
            var tieProne = n % 2 == 1;                                                                                  // odd cases: equal quantities and near-equal amounts, so exact remainder ties are common
            var layers = Enumerable.Range(0, count).Select(_ => tieProne ? L(1m, (100 + rng.Next(0, 5)) / 100m) : L(rng.Next(0, 20) / 4m, rng.Next(0, 4000) / 100m)).ToArray();
            if (layers.All(l => l.Quantity == 0m)) continue;
            var u = tieProne ? 1m + rng.Next(0, 5) / 1000m : rng.Next(1, 3000) / 1000m;
            var r = RevaluationWriteDown.Fifo(layers, u, 2);
            var q = layers.Where(l => l.Quantity > 0m).Sum(l => l.Quantity); var v = layers.Where(l => l.Quantity > 0m).Sum(l => l.Amount);
            Assert.Equal(RevaluationWriteDown.Target(q, u, 2), r.Target);
            Assert.True(r.WriteDown <= Math.Max(0m, v - r.Target));                                                           // W never above V - T
            Assert.Equal(r.WriteDown, r.Layers.Sum(x => x.WriteDown));                                                        // shares add up to exactly W
            var amountUnits = layers.Select(l => l.Quantity > 0m ? (long)(l.Amount * 100m) : 0L).ToArray();
            var targetUnits = layers.Select(l => (long)(RevaluationWriteDown.Target(l.Quantity, u, 2) * 100m)).ToArray();
            var reference = Reference(amountUnits, targetUnits, Math.Max(0, amountUnits.Sum() - (long)(r.Target * 100m)));
            Assert.Equal(reference, r.Layers.Select(x => (long)(x.WriteDown * 100m)));                                          // identical to the exact reference, ties included
            var excess = amountUnits.Zip(targetUnits, (a, t) => Math.Max(0, a - t)).ToArray(); var e = excess.Sum();
            if (e > 0) { var wu = (long)(r.WriteDown * 100m); ties += Enumerable.Range(0, count).Where(i => excess[i] > 0 && wu * excess[i] % e != 0).GroupBy(i => wu * excess[i] % e).Count(g => g.Count() > 1); }
            for (var i = 0; i < count; i++)
            {
                var own = RevaluationWriteDown.Target(layers[i].Quantity, u, 2);
                Assert.True(r.Layers[i].WriteDown >= 0m);
                if (layers[i].Quantity == 0m) { Assert.Equal((0m, layers[i].Amount), (r.Layers[i].WriteDown, r.Layers[i].NewAmount)); continue; }   // not cycled
                Assert.True(r.Layers[i].WriteDown <= Math.Max(0m, layers[i].Amount - own));                                    // never above the excess
                Assert.True(r.Layers[i].NewAmount >= Math.Min(layers[i].Amount, own) && r.Layers[i].NewAmount <= layers[i].Amount);
            }
        }
        Assert.True(ties > 200, "the sweep must exercise exact remainder ties; saw " + ties);
    }

    [Fact]
    public void Large_amounts_are_exact_and_never_overflow()
    {
        var r = RevaluationWriteDown.Fifo([L(1m, 3e20m), L(1m, 3e20m), L(1m, 3e20m)], 1m, 2);       // each layer 3e20 against target 1: 3e20 - 1 excess
        Assert.Equal(3e20m * 3 - 3m, r.WriteDown + 0m);
        Assert.Equal(r.WriteDown, r.Layers.Sum(x => x.WriteDown));
        Assert.Equal(3e20m - 1m, RevaluationWriteDown.Average(1m, 3e20m, 1m, 2).WriteDown);
    }

    [Fact]
    public void A_layer_without_quantity_is_not_cycled_and_a_position_without_quantity_is_refused()
    {
        var r = RevaluationWriteDown.Fifo([L(0m, 5m), L(10m, 100m)], 8.5m, 2);
        Assert.Equal([0m, 15m], r.Layers.Select(x => x.WriteDown));
        Assert.Equal([5m, 85m], r.Layers.Select(x => x.NewAmount));
        Assert.Equal("nothing_to_revalue", Assert.Throws<CostingException>(() => RevaluationWriteDown.Fifo([L(0m, 0m)], 1m, 2)).Code);
        Assert.Equal("nothing_to_revalue", Assert.Throws<CostingException>(() => RevaluationWriteDown.Fifo([], 1m, 2)).Code);
    }

    [Fact]
    public void A_unit_value_with_more_than_ten_decimals_is_refused()
    {
        Assert.Equal("revaluation_input_invalid", Assert.Throws<CostingException>(() => RevaluationWriteDown.Average(1m, 1m, 0.12345678901m, 2)).Code);
        Assert.Equal(0.12m, RevaluationWriteDown.Target(1m, 0.1234567890m, 2));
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
