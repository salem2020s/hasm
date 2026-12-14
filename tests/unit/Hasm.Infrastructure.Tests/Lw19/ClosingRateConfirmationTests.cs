using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Ledger.FxRates;
using Xunit;

namespace Hasm.Infrastructure.Tests.Lw19;

public class ClosingRateConfirmationTests
{
    private static readonly Guid A = Guid.NewGuid(), B = Guid.NewGuid();
    private static ClosingRateConfirmationService Svc() => new(new InMemorySourcedRateStore(), TimeProvider.System);
    private static SourcedRateInput In(RateKind k = RateKind.Closing, decimal? rate = 0.71m, string? label = "CBJ", string? note = null)
        => new("usd", k, rate, new DateOnly(2026, 12, 31), label, "ref-1", note);

    [Fact]
    public async Task Proposal_requires_valid_rate_and_source_label()
    {
        var s = Svc();
        Assert.Equal("invalid_exchange_rate", (await s.ProposeAsync(In(rate: 0m), A, default)).Code);
        Assert.Equal("invalid_exchange_rate", (await s.ProposeAsync(In(rate: null), A, default)).Code);
        Assert.Equal("source_label_required", (await s.ProposeAsync(In(label: " "), A, default)).Code);
        Assert.Equal("body_required", (await s.ProposeAsync(null, A, default)).Code);
        var ok = await s.ProposeAsync(In(), A, default);
        Assert.True(ok.Ok);
        Assert.Equal("USD", ok.Rate!.CurrencyCode);
        Assert.Equal(RateRecordStatus.Proposed, ok.Rate.Status);
    }

    [Fact]
    public async Task Estimated_rate_needs_a_note_and_other_kinds_drop_it()
    {
        var s = Svc();
        Assert.Equal("estimate_note_required", (await s.ProposeAsync(In(RateKind.Estimated), A, default)).Code);
        Assert.True((await s.ProposeAsync(In(RateKind.Estimated, note: "no exchangeability"), A, default)).Ok);
        Assert.Null((await s.ProposeAsync(In(RateKind.Closing, note: "x"), A, default)).Rate!.EstimateNote);
    }

    [Fact]
    public async Task Enterer_cannot_confirm_and_confirmed_rows_are_immutable()
    {
        var s = Svc();
        var id = (await s.ProposeAsync(In(), A, default)).Rate!.Id;
        Assert.Equal("independent_confirmation_required", (await s.ConfirmAsync(id, A, default)).Code);
        var c = await s.ConfirmAsync(id, B, default);
        Assert.True(c.Ok);
        Assert.Equal(B, c.Rate!.ConfirmedBy);
        Assert.Equal("rate_already_confirmed", (await s.ConfirmAsync(id, Guid.NewGuid(), default)).Code);
        Assert.Equal("rate_not_found", (await s.ConfirmAsync(Guid.NewGuid(), B, default)).Code);
    }

    [Fact]
    public async Task Closing_use_requires_confirmed_non_spot_rate()
    {
        var s = Svc();
        var closing = (await s.ProposeAsync(In(), A, default)).Rate!.Id;
        Assert.Equal("rate_not_confirmed", (await s.RequireUsableForClosingAsync(closing, default)).Code);
        await s.ConfirmAsync(closing, B, default);
        Assert.True((await s.RequireUsableForClosingAsync(closing, default)).Ok);
        var spot = (await s.ProposeAsync(In(RateKind.Spot), A, default)).Rate!.Id;
        await s.ConfirmAsync(spot, B, default);
        Assert.Equal("rate_kind_not_closing", (await s.RequireUsableForClosingAsync(spot, default)).Code);
    }

    [Theory]
    [InlineData(0, 100.5, 1.0, 101)]      // scale 0, half away from zero
    [InlineData(2, 10.00, 0.715, 7.15)]   // scale 2
    [InlineData(3, 1.000, 0.7155, 0.716)] // scale 3, half away
    [InlineData(2, 0.01, 0.5, 0.01)]      // 0.005 -> 0.01
    public void Conversion_rounds_half_away_from_zero(int minor, decimal amount, decimal rate, decimal expected)
        => Assert.Equal(expected, CurrencyMath.ConvertToBase(amount, rate, minor));
}
