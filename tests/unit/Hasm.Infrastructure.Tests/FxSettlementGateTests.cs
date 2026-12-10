using Hasm.Infrastructure.Commercial;
using Xunit;

namespace Hasm.Infrastructure.Tests;

public class FxSettlementGateTests
{
    private static bool Allow(FxSettlementSide? a, FxSettlementSide? b, out string? code) => FxSettlementGate.TryAllow(a, b, out code);

    [Fact]
    public void SameCurrencyAndRateIsAllowed()
    {
        Assert.True(Allow(new("USD", 0.71m), new("usd", 0.7100000000m), out var code));
        Assert.Null(code);
    }

    [Fact]
    public void DifferentCurrencyIsRefused()
    {
        Assert.False(Allow(new("USD", 0.71m), new("EUR", 0.71m), out var code));
        Assert.Equal("fx_settlement_not_supported", code);
    }

    [Theory]
    [InlineData(0.71, 0.7100000001)]
    [InlineData(0.71, 0.75)]
    [InlineData(1.0, 3.5)]
    public void SameCurrencyIsAllowedWhateverTheRatesAre(double l, double r) => Assert.True(Allow(new("USD", (decimal)l), new("USD", (decimal)r), out _));

    [Theory]
    [InlineData(null)]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    public void TheRateIsNotEvaluated(double? rate) => Assert.True(Allow(new("USD", rate is null ? null : (decimal)rate), new("USD", 2m), out _));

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
    }
}
