using Hasm.Infrastructure.Commercial;
using Xunit;

namespace Hasm.Infrastructure.Tests;

public class FxSettlementGateTests
{
    private static bool Allow(FxSettlementSide? a, FxSettlementSide? b, out string? code, string? baseCcy = "JOD") => FxSettlementGate.TryAllow(a, b, baseCcy, out code);

    [Fact]
    public void SameNonBaseCurrencyWithEqualRatesIsAllowed()
    {
        Assert.True(Allow(new("USD", 0.71m), new("usd", 0.7100000000m), out var code));
        Assert.Null(code);
    }

    [Fact]
    public void BaseCurrencyIsAlwaysAllowedWithRateOneOrNone()
    {
        Assert.True(Allow(new("JOD", 1m), new("jod", null), out var code)); Assert.Null(code);
        Assert.True(Allow(new("JOD", null), new("JOD", null), out _));
        Assert.False(Allow(new("JOD", 2m), new("JOD", 1m), out code)); Assert.Equal("invalid_exchange_rate", code);   // the base currency has identity rate 1 only
    }

    [Fact]
    public void DifferentCurrencyIsRefused()
    {
        Assert.False(Allow(new("USD", 0.71m), new("EUR", 0.71m), out var code));
        Assert.Equal("fx_settlement_not_supported", code);
        Assert.False(Allow(new("JOD", 1m), new("USD", 0.71m), out code));
        Assert.Equal("fx_settlement_not_supported", code);
    }

    [Theory]
    [InlineData(0.71, 0.7100000001)]
    [InlineData(0.71, 0.75)]
    [InlineData(1.0, 3.5)]
    public void SameNonBaseCurrencyAtDifferentRatesIsRefusedUntilPhase318(double l, double r)
    {
        Assert.False(Allow(new("USD", (decimal)l), new("USD", (decimal)r), out var code));
        Assert.Equal("fx_difference_not_supported", code);
    }

    [Fact]
    public void ASideWithoutARateInANonBaseCurrencyIsRefused()
    {
        Assert.False(Allow(new("USD", null), new("USD", 0.71m), out var code)); Assert.Equal("fx_difference_not_supported", code);
        Assert.False(Allow(new("USD", 0.71m), new("USD", null), out code)); Assert.Equal("fx_difference_not_supported", code);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    public void AnUnusableRateIsRefusedByTheCentralValidatorEvenWhenEqual(double rate)
    {
        Assert.False(Allow(new("USD", (decimal)rate), new("USD", (decimal)rate), out var code));
        Assert.Equal("invalid_exchange_rate", code);
    }

    [Theory]
    [InlineData(null, 1.0)]
    [InlineData("", 1.0)]
    [InlineData("  ", 1.0)]
    public void InvalidSideFailsClosed(string? currency, double? rate)
    {
        var bad = new FxSettlementSide(currency, rate is null ? null : (decimal)rate);
        Assert.False(Allow(bad, new("USD", 1m), out var code));
        Assert.Equal("fx_settlement_not_supported", code);
        Assert.False(Allow(new("USD", 1m), bad, out code));
        Assert.False(Allow(null, new("USD", 1m), out _));
        Assert.False(Allow(new("USD", 1m), new("USD", 1m), out _, baseCcy: null));
    }
}
