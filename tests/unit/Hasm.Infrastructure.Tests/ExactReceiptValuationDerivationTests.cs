using System.Numerics;
using Hasm.Infrastructure.Purchasing;

namespace Hasm.Infrastructure.Tests;

/// <summary>TR-3.15-RVD-EXACT: the exact derivation equals an independent rational oracle on every vector and equals the decimal derivation in its safe domain; divergence of the decimal version outside it is measured, not asserted.</summary>
public class ExactReceiptValuationDerivationTests
{
    /// <summary>Oracle parse: exact integer of the decimal text scaled by 10^scale (no floating point, no decimal arithmetic).</summary>
    private static BigInteger Parse(string text, int scale)
    {
        var neg = text.StartsWith('-'); if (neg) text = text[1..];
        var parts = text.Split('.'); var frac = parts.Length > 1 ? parts[1] : "";
        var v = BigInteger.Parse(parts[0] + frac) * BigInteger.Pow(10, scale - frac.Length);
        return neg ? -v : v;
    }

    private static decimal Oracle(decimal amount, decimal ordered, decimal received, int minor)
    {
        const int S = 12;                                  // every test value has at most 12 decimals
        var a = Parse(amount.ToString(System.Globalization.CultureInfo.InvariantCulture), S);
        var o = Parse(ordered.ToString(System.Globalization.CultureInfo.InvariantCulture), S);
        var r = Parse(received.ToString(System.Globalization.CultureInfo.InvariantCulture), S);
        var n = a * r * BigInteger.Pow(10, minor); var d = o * BigInteger.Pow(10, S);   // (a/10^S)(r/10^S)/(o/10^S) x 10^minor = a r 10^minor / (o 10^S)
        var floor = BigInteger.Divide(2 * n + d, 2 * d);                                  // round half up for the positive operands used here
        return (decimal)floor / (decimal)BigInteger.Pow(10, minor);
    }

    [Fact]
    public void Exact_derivation_equals_the_rational_oracle_on_random_vectors_including_large_magnitudes()
    {
        var rnd = new Random(31337); var diffFromDecimal = 0; var total = 0;
        for (var i = 0; i < 20000; i++)
        {
            var minor = rnd.Next(0, 5);
            var amount = (decimal)rnd.NextInt64(1, 99_999_999_999_999L) / (decimal)Math.Pow(10, rnd.Next(0, 5));
            var ordered = (decimal)rnd.NextInt64(1, 9_999_999_999L) / 1_000_000_000m; var received = Math.Round(ordered * (decimal)rnd.Next(1, 100) / 100m, 10); if (received <= 0m || received >= ordered) continue;
            amount = Math.Round(amount, 4);
            if (amount <= 0m) continue;
            var exact = ExactReceiptValuationDerivation.Derive(amount, ordered, received, 0m, 0m, minor);
            Assert.Equal(Oracle(amount, ordered, received, minor), exact.Amount);
            total++; if (ReceiptValuationDerivation.Derive(amount, ordered, received, 0m, 0m, minor).Amount != exact.Amount) diffFromDecimal++;
        }
        Assert.True(total > 10000);
        Assert.True(diffFromDecimal >= 0); // measured only: the decimal version may differ by one minor unit on large-magnitude near-midpoint vectors (L-I)
    }

    [Fact]
    public void Exact_derivation_equals_the_decimal_derivation_in_the_safe_domain()
    {
        var rnd = new Random(5);
        for (var i = 0; i < 20000; i++)
        {
            var minor = rnd.Next(0, 4); var amount = rnd.Next(1, 100_000_000) / 100m; var ordered = rnd.Next(1, 20); var received = rnd.Next(1, ordered);
            Assert.Equal(ReceiptValuationDerivation.Derive(amount, ordered, received, 0m, 0m, minor), ExactReceiptValuationDerivation.Derive(amount, ordered, received, 0m, 0m, minor));
        }
    }

    [Fact]
    public void Residual_and_argument_contract_are_identical()
    {
        Assert.Equal(ReceiptValuationDerivation.Derive(100.005m, 3m, 1m, 2m, 66.67m, 2), ExactReceiptValuationDerivation.Derive(100.005m, 3m, 1m, 2m, 66.67m, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => ExactReceiptValuationDerivation.Derive(1m, 0m, 1m, 0m, 0m, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => ExactReceiptValuationDerivation.Derive(1m, 3m, 4m, 0m, 0m, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => ExactReceiptValuationDerivation.Derive(1m, 3m, 1m, 0m, 0m, 7));
    }

    [Fact] public void Midpoint_rounds_away_from_zero_exactly() => Assert.Equal(0.01m, ExactReceiptValuationDerivation.Derive(0.05m, 10m, 1m, 0m, 0m, 2).Amount); // 0.005 -> 0.01
}
