using Hasm.Infrastructure.Purchasing;

namespace Hasm.Infrastructure.Tests;

/// <summary>The receipt valuation derivation of Phase 3.15 S5 (design section 2): the shared vectors (the same values the PostgreSQL guard of migration 0067 is tested against), the residual rule and the refusals. No database.</summary>
public class ReceiptValuationDerivationTests
{
    [Theory]
    [InlineData("1000000", "7", "3", 2, "428571.43")]
    [InlineData("1000000", "7", "5", 2, "714285.71")]
    [InlineData("1000000", "7", "2", 2, "285714.29")]
    [InlineData("1.005", "7", "1", 2, "0.14")]
    [InlineData("63.0063", "7", "3", 3, "27.003")]
    [InlineData("9.999999", "3", "1", 3, "3.333")]
    [InlineData("123456789.123456", "13", "7", 3, "66476732.605")]
    public void Proportional_amounts_round_half_away_from_zero_to_the_minor_units(string net, string ordered, string received, int minor, string expected) =>
        Assert.Equal((decimal.Parse(expected), false), Tuple(ReceiptValuationDerivation.Derive(decimal.Parse(net), decimal.Parse(ordered), decimal.Parse(received), 0m, 0m, minor)));

    [Theory]
    [InlineData("1.005", "1", "1", 2, "1.01")]     // exactly 0.5 of a minor unit: half away from zero (banker's rounding would give 1.00)
    [InlineData("2.5", "1", "1", 0, "3")]
    [InlineData("0.125", "1", "1", 2, "0.13")]
    [InlineData("10.005", "2", "1", 2, "5.00")]
    [InlineData("0.0005", "1", "1", 3, "0.001")]
    public void The_midpoint_rounds_away_from_zero(string net, string ordered, string received, int minor, string expected) =>
        Assert.Equal(decimal.Parse(expected), ReceiptValuationDerivation.Derive(decimal.Parse(net), decimal.Parse(ordered), decimal.Parse(received), 0m, 0m, minor).Amount);

    [Fact]
    public void The_completing_receipt_carries_the_remainder_so_the_line_total_is_exactly_the_rounded_net()
    {
        var r1 = ReceiptValuationDerivation.Derive(1_000_000m, 7m, 3m, 0m, 0m, 2);
        var r2 = ReceiptValuationDerivation.Derive(1_000_000m, 7m, 2m, 3m, r1.Amount, 2);
        var r3 = ReceiptValuationDerivation.Derive(1_000_000m, 7m, 2m, 5m, r1.Amount + r2.Amount, 2);
        Assert.Equal((428571.43m, 285714.29m, 285714.28m), (r1.Amount, r2.Amount, r3.Amount));
        Assert.True(r3.IsResidual); Assert.False(r1.IsResidual); Assert.False(r2.IsResidual);
        Assert.Equal(1_000_000m, r1.Amount + r2.Amount + r3.Amount);
    }

    [Fact]
    public void A_short_closed_line_is_never_completed_so_its_rounding_residue_stays_unvalued_and_nothing_is_invented()
    {
        // Q-S5-1: 3 kg at 33.333 (net 99.999), 1.5 kg received (JOD, 3 minor units) then the remainder is short-closed: the valuation stays 50.000, no completing row exists
        var r = ReceiptValuationDerivation.Derive(99.999m, 3m, 1.5m, 0m, 0m, 3);
        Assert.Equal((50.000m, false), Tuple(r));
    }

    [Theory]
    [InlineData("100", "0", "1", "0", "0", 2)]
    [InlineData("100", "7", "0", "0", "0", 2)]
    [InlineData("100", "7", "3", "5", "0", 2)]       // more than the ordered quantity
    [InlineData("100", "7", "3", "0", "0", 7)]       // minor units out of range
    [InlineData("100", "7", "2", "5", "150", 2)]     // a completing receipt would be negative
    public void Impossible_inputs_are_refused(string net, string ordered, string received, string valued, string prior, int minor) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => ReceiptValuationDerivation.Derive(decimal.Parse(net), decimal.Parse(ordered), decimal.Parse(received), decimal.Parse(valued), decimal.Parse(prior), minor));

    private static (decimal, bool) Tuple(ReceiptValuationDerivation.Result r) => (r.Amount, r.IsResidual);
}
