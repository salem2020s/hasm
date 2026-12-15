using Hasm.Infrastructure.Ledger.Fx;
using Hasm.Infrastructure.Ledger.FxRates;

namespace Hasm.Infrastructure.Tests.FxRates;

public class FxClosingRateResolverTests
{
    private static readonly DateOnly PE = new(2026, 12, 31);
    private static readonly Guid A = Guid.NewGuid(), B = Guid.NewGuid();
    private static long _id;
    private static FxSourcedRate R(FxRateKind k = FxRateKind.Closing, FxRateStatus s = FxRateStatus.Confirmed, DateOnly? d = null, string cur = "USD", Guid? conf = null, string? note = null, decimal rate = 0.712m) =>
        new(++_id, cur, k, rate, d ?? PE, A, s, conf ?? B, "ev", note);

    [Fact] public void Exact_date_confirmed_closing_resolves() { var r = FxClosingRateResolver.Resolve([R()], "USD", PE); Assert.True(r.Resolved); Assert.Equal(0.712m, r.Rate!.Rate); }
    [Fact] public void Missing_date_refused_no_previous_day_fallback() { var r = FxClosingRateResolver.Resolve([R(d: PE.AddDays(-1))], "USD", PE); Assert.False(r.Resolved); Assert.Equal("fx_closing_rate_missing", r.Code); }
    [Fact] public void Later_date_not_used() { Assert.False(FxClosingRateResolver.Resolve([R(d: PE.AddDays(1))], "USD", PE).Resolved); }
    [Fact] public void Estimated_without_note_refused() { var r = FxClosingRateResolver.Resolve([R(FxRateKind.Estimated)], "USD", PE); Assert.Equal("fx_estimated_rate_needs_method_note", r.Code); }
    [Fact] public void Estimated_with_note_and_independent_confirmer_resolves() { Assert.True(FxClosingRateResolver.Resolve([R(FxRateKind.Estimated, note: "A11 method")], "USD", PE).Resolved); }
    [Fact] public void Estimated_confirmed_by_enterer_refused() { var r = FxClosingRateResolver.Resolve([R(FxRateKind.Estimated, conf: A, note: "n")], "USD", PE); Assert.Equal("fx_rate_not_independently_confirmed", r.Code); }
    [Fact] public void Closing_confirmed_by_enterer_refused() { Assert.Equal("fx_rate_not_independently_confirmed", FxClosingRateResolver.Resolve([R(conf: A)], "USD", PE).Code); }
    [Fact] public void Two_confirmed_for_same_currency_and_date_refused() { Assert.Equal("fx_multiple_rates_not_supported", FxClosingRateResolver.Resolve([R(), R(rate: 0.713m)], "USD", PE).Code); }
    [Fact] public void Superseded_and_rejected_and_proposed_ignored() { var r = FxClosingRateResolver.Resolve([R(s: FxRateStatus.Superseded), R(s: FxRateStatus.Rejected), R(s: FxRateStatus.Proposed), R(rate: 0.7m)], "USD", PE); Assert.True(r.Resolved); Assert.Equal(0.7m, r.Rate!.Rate); }
    [Fact] public void Spot_rate_never_used() { Assert.False(FxClosingRateResolver.Resolve([R(FxRateKind.Spot)], "USD", PE).Resolved); }
    [Fact] public void Other_currency_ignored_and_case_insensitive() { Assert.False(FxClosingRateResolver.Resolve([R(cur: "EUR")], "USD", PE).Resolved); Assert.True(FxClosingRateResolver.Resolve([R(cur: "usd")], "USD", PE).Resolved); }
    [Fact] public void Invalid_rate_refused() { Assert.Equal("fx_rate_invalid", FxClosingRateResolver.Resolve([R(rate: 0m)], "USD", PE).Code); }
    [Fact] public void Blank_currency_refused() { Assert.False(FxClosingRateResolver.Resolve([R()], " ", PE).Resolved); }
}
