using Hasm.Infrastructure.NumberingRegister;

namespace Hasm.Infrastructure.Tests.Lw14;

/// <summary>LW-M14 M-H: the gap arithmetic against an independent brute-force oracle (no database).</summary>
public class NumberingRegisterUnitTests
{
    /// <summary>Consecutive present values with a hole between them, exactly the shape the SQL window returns.</summary>
    private static List<(long After, long Next)> Ranges(IEnumerable<long> present)
    {
        var sorted = present.Distinct().Order().ToList();
        var list = new List<(long, long)>();
        for (var i = 0; i + 1 < sorted.Count; i++) if (sorted[i + 1] - sorted[i] > 1) list.Add((sorted[i], sorted[i + 1]));
        return list;
    }

    [Fact]
    public void Random_sets_agree_with_the_brute_force_oracle_for_the_listed_values_and_the_arithmetic_count()
    {
        var rng = new Random(20261214);
        for (var round = 0; round < 300; round++)
        {
            var present = Enumerable.Range(0, rng.Next(1, 40)).Select(_ => (long)rng.Next(1, 120)).ToList();
            var distinct = present.Distinct().Order().ToList();
            long min = distinct.First(), max = distinct.Last();
            var oracle = Enumerable.Range((int)min, (int)(max - min + 1)).Select(v => (long)v).Where(v => !distinct.Contains(v)).ToList();
            var (values, truncated) = NumberGaps.Expand(Ranges(present), 1000);
            Assert.Equal(oracle, values);
            Assert.False(truncated);
            Assert.Equal(oracle.Count, NumberGaps.MissingCount(min, max, distinct.Count));
        }
    }

    [Fact]
    public void The_list_is_bounded_and_says_so_while_the_count_stays_exact_and_a_huge_range_is_never_materialized()
    {
        // 1, then 1 000 000 000 000: a hole of 999 999 999 998 values
        var (values, truncated) = NumberGaps.Expand([(1, 1_000_000_000_000)], 1000);
        Assert.Equal(1000, values.Count);
        Assert.True(truncated);
        Assert.Equal(Enumerable.Range(2, 1000).Select(v => (long)v), values);
        Assert.Equal(999_999_999_998L, NumberGaps.MissingCount(1, 1_000_000_000_000, 2));
        // exactly at the cap is not truncated
        var (exact, cut) = NumberGaps.Expand([(0, 1001)], 1000);
        Assert.Equal(1000, exact.Count); Assert.False(cut);
        // contiguous numbers and a single number have no gaps; voided numbers are just present values
        Assert.Empty(NumberGaps.Expand(Ranges([5, 6, 7]), 1000).Values);
        Assert.Equal(0, NumberGaps.MissingCount(9, 9, 1));
    }

    [Fact]
    public void Several_ranges_are_listed_in_order_and_the_cap_applies_across_them()
    {
        var (values, truncated) = NumberGaps.Expand([(1, 4), (10, 13), (20, 30)], 6);
        Assert.Equal([2L, 3, 11, 12, 21, 22], values);
        Assert.True(truncated);
    }
}
