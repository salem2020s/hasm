using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Ledger.FxRates;
using Xunit;

namespace Hasm.Infrastructure.Tests.Lw19;

public class ClosingRateConfirmationTests
{
    private static readonly Guid A = Guid.NewGuid(), B = Guid.NewGuid(), C1 = Guid.NewGuid(), C2 = Guid.NewGuid();
    private const string Base = "JOD";
    private static readonly DateOnly Past = new(2020, 12, 31);
    private static ClosingRateConfirmationService Svc() => new(new InMemorySourcedRateStore(), TimeProvider.System);
    private static SourcedRateInput In(RateKind k = RateKind.Closing, decimal? rate = 0.71m, Guid? src = null, string? note = null, string cur = "usd", DateOnly? asOf = null, string? evidence = "ev-1")
        => new(cur, k, rate, asOf ?? Past, k == RateKind.Estimated ? null : src ?? Src, "ref-1", evidence, note);
    private static readonly Guid Src = Guid.NewGuid();
    private static Task<RateWorkflowResult> Propose(ClosingRateConfirmationService s, SourcedRateInput? i, Guid actor, Guid? company = null) => s.ProposeAsync(company ?? C1, Base, i, actor, default);

    [Fact]
    public async Task Proposal_requires_valid_rate_source_and_evidence()
    {
        var s = Svc();
        Assert.Equal("invalid_exchange_rate", (await Propose(s, In(rate: 0m), A)).Code);
        Assert.Equal("invalid_exchange_rate", (await Propose(s, In(rate: null), A)).Code);
        Assert.Equal("source_required", (await Propose(s, new SourcedRateInput("USD", RateKind.Closing, 0.71m, Past, null, null, "ev", null), A)).Code);
        Assert.Equal("evidence_required", (await Propose(s, In(evidence: " "), A)).Code);
        Assert.Equal("body_required", (await Propose(s, null, A)).Code);
        var ok = await Propose(s, In(), A);
        Assert.True(ok.Ok);
        Assert.Equal("USD", ok.Rate!.CurrencyCode);
        Assert.Equal(C1, ok.Rate.CompanyId);
        Assert.Equal(RateRecordStatus.Proposed, ok.Rate.Status);
    }

    [Fact]
    public async Task Base_currency_and_future_as_of_are_refused()
    {
        var s = Svc();
        Assert.Equal("currency_is_base", (await Propose(s, In(cur: "jod"), A)).Code);
        var future = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(2));
        Assert.Equal("as_of_in_future", (await Propose(s, In(asOf: future), A)).Code);
        Assert.Equal("as_of_required", (await Propose(s, new SourcedRateInput("USD", RateKind.Closing, 0.71m, null, Src, null, "ev", null), A)).Code);
    }

    [Fact]
    public async Task Estimated_rate_needs_a_note_and_other_kinds_refuse_it()
    {
        var s = Svc();
        Assert.Equal("estimate_note_required", (await Propose(s, In(RateKind.Estimated), A)).Code);
        Assert.True((await Propose(s, In(RateKind.Estimated, note: "no exchangeability"), A)).Ok);
        Assert.Equal("estimate_note_not_allowed", (await Propose(s, In(RateKind.Closing, note: "x"), A)).Code);
        Assert.Equal("evidence_required", (await Propose(s, In(RateKind.Estimated, note: "n", evidence: null), A)).Code);
    }

    [Fact]
    public async Task Estimated_rate_cannot_be_confirmed_and_is_never_usable_for_closing()
    {
        var s = Svc();
        var id = (await Propose(s, In(RateKind.Estimated, note: "n"), A)).Rate!.Id;
        Assert.Equal("estimated_rate_not_confirmable", (await s.ConfirmAsync(C1, id, B, default)).Code);
        Assert.Equal("rate_not_confirmed", (await s.RequireUsableForClosingAsync(C1, id, default)).Code);
    }

    [Fact]
    public async Task Enterer_cannot_confirm_and_confirmed_rows_are_immutable()
    {
        var s = Svc();
        var id = (await Propose(s, In(), A)).Rate!.Id;
        Assert.Equal("independent_confirmation_required", (await s.ConfirmAsync(C1, id, A, default)).Code);
        var c = await s.ConfirmAsync(C1, id, B, default);
        Assert.True(c.Ok);
        Assert.Equal(B, c.Rate!.ConfirmedBy);
        Assert.Equal("rate_already_confirmed", (await s.ConfirmAsync(C1, id, Guid.NewGuid(), default)).Code);
        Assert.Equal("rate_not_found", (await s.ConfirmAsync(C1, Guid.NewGuid(), B, default)).Code);
    }

    [Fact]
    public async Task Closing_use_requires_confirmed_closing_rate()
    {
        var s = Svc();
        var closing = (await Propose(s, In(), A)).Rate!.Id;
        Assert.Equal("rate_not_confirmed", (await s.RequireUsableForClosingAsync(C1, closing, default)).Code);
        await s.ConfirmAsync(C1, closing, B, default);
        Assert.True((await s.RequireUsableForClosingAsync(C1, closing, default)).Ok);
        var spot = (await Propose(s, In(RateKind.Spot, cur: "eur"), A)).Rate!.Id;
        Assert.Equal("spot_rate_confirmation_not_supported", (await s.ConfirmAsync(C1, spot, B, default)).Code);
        Assert.Equal("rate_not_confirmed", (await s.RequireUsableForClosingAsync(C1, spot, default)).Code);
        var store = new InMemorySourcedRateStore();
        var s2 = new ClosingRateConfirmationService(store, TimeProvider.System);
        var spot2 = (await Propose(s2, In(RateKind.Spot), A)).Rate!.Id;
        Assert.True((await store.TryConfirmAsync(C1, spot2, B, DateTimeOffset.UtcNow, default)).Ok);
        Assert.Equal("rate_kind_not_closing", (await s2.RequireUsableForClosingAsync(C1, spot2, default)).Code);
    }

    [Fact]
    public async Task Only_one_closing_rate_may_be_confirmed_per_company_currency_and_as_of()
    {
        var s = Svc();
        var first = (await Propose(s, In(), A)).Rate!.Id;
        var second = (await Propose(s, In(rate: 0.72m), A)).Rate!.Id;
        Assert.True((await s.ConfirmAsync(C1, first, B, default)).Ok);
        Assert.Equal("closing_rate_already_confirmed", (await s.ConfirmAsync(C1, second, B, default)).Code);
        // a different as-of or currency is a different key
        var other = (await Propose(s, In(asOf: Past.AddDays(-1)), A)).Rate!.Id;
        Assert.True((await s.ConfirmAsync(C1, other, B, default)).Ok);
        var eur = (await Propose(s, In(cur: "EUR"), A)).Rate!.Id;
        Assert.True((await s.ConfirmAsync(C1, eur, B, default)).Ok);
    }

    [Fact]
    public async Task Store_uniqueness_is_per_currency_kind_and_as_of()
    {
        var store = new InMemorySourcedRateStore();
        var s = new ClosingRateConfirmationService(store, TimeProvider.System);
        var a = (await Propose(s, In(RateKind.Spot), A)).Rate!;
        var b = (await Propose(s, In(RateKind.Spot, rate: 0.72m), A)).Rate!;
        Assert.True((await store.TryConfirmAsync(C1, a.Id, B, DateTimeOffset.UtcNow, default)).Ok);
        Assert.Equal("closing_rate_already_confirmed", (await store.TryConfirmAsync(C1, b.Id, B, DateTimeOffset.UtcNow, default)).Code);
        var c = (await Propose(s, In(), A)).Rate!; // closing, same currency and as-of: a different kind is a different key
        Assert.True((await store.TryConfirmAsync(C1, c.Id, B, DateTimeOffset.UtcNow, default)).Ok);
    }

    [Fact]
    public void Kind_codes_mirror_the_0082_candidate()
        => Assert.Equal(new[] { 1, 2, 3 }, new[] { RateKind.Spot, RateKind.Closing, RateKind.Estimated }.Select(x => (int)x));

    [Fact]
    public async Task Length_bounds_and_empty_source_are_enforced()
    {
        var s = Svc();
        Assert.True((await Propose(s, In(evidence: new string('e', 200)), A)).Ok);
        Assert.Equal("evidence_too_long", (await Propose(s, In(evidence: new string('e', 201)), A)).Code);
        Assert.True((await Propose(s, In(RateKind.Estimated, note: new string('n', 2000)), A)).Ok);
        Assert.Equal("estimate_note_too_long", (await Propose(s, In(RateKind.Estimated, note: new string('n', 2001)), A)).Code);
        Assert.Equal("source_required", (await Propose(s, In(src: Guid.Empty), A)).Code);
    }

    [Fact]
    public async Task Undefined_kind_is_refused_at_proposal_and_never_confirmable()
    {
        var s = Svc();
        Assert.Equal("rate_kind_invalid", (await Propose(s, In(default(RateKind)), A)).Code);
        Assert.Equal("rate_kind_invalid", (await Propose(s, In((RateKind)4), A)).Code);
        var store = new InMemorySourcedRateStore();
        var s2 = new ClosingRateConfirmationService(store, TimeProvider.System);
        var id = Guid.NewGuid();
        await store.AddAsync(new SourcedRate(id, C1, "USD", default, 0.7m, Past, Src, null, "ev", null, A, DateTimeOffset.UtcNow, RateRecordStatus.Proposed, null, null), default);
        Assert.Equal("rate_kind_not_confirmable", (await s2.ConfirmAsync(C1, id, B, default)).Code);
    }

    [Fact]
    public void Status_codes_mirror_the_0082_candidate()
        => Assert.Equal(new[] { 1, 2, 3, 4 }, new[] { RateRecordStatus.Proposed, RateRecordStatus.Confirmed, RateRecordStatus.Superseded, RateRecordStatus.Rejected }.Select(x => (int)x));

    [Fact]
    public async Task Rates_are_company_isolated()
    {
        var s = Svc();
        var id = (await Propose(s, In(), A)).Rate!.Id;
        Assert.Equal("rate_not_found", (await s.ConfirmAsync(C2, id, B, default)).Code);
        Assert.Equal("rate_not_found", (await s.RequireUsableForClosingAsync(C2, id, default)).Code);
        // the same key in another company is independent
        var other = (await Propose(s, In(), A, C2)).Rate!.Id;
        Assert.True((await s.ConfirmAsync(C1, id, B, default)).Ok);
        Assert.True((await s.ConfirmAsync(C2, other, B, default)).Ok);
    }

    [Fact]
    public async Task Concurrent_confirmers_yield_exactly_one_success()
    {
        var s = Svc();
        var first = (await Propose(s, In(), A)).Rate!.Id;
        var second = (await Propose(s, In(rate: 0.72m), A)).Rate!.Id;
        var results = await Task.WhenAll(Enumerable.Range(0, 16).Select(i => Task.Run(() => s.ConfirmAsync(C1, i % 2 == 0 ? first : second, B, default))));
        Assert.Equal(1, results.Count(r => r.Ok));
        Assert.All(results.Where(r => !r.Ok), r => Assert.Contains(r.Code, new[] { "rate_already_confirmed", "closing_rate_already_confirmed" }));
    }

    [Theory]
    [InlineData(0, 100.5, 1.0, 101)]      // scale 0, half away from zero
    [InlineData(2, 10.00, 0.715, 7.15)]   // scale 2
    [InlineData(3, 1.000, 0.7155, 0.716)] // scale 3, half away
    [InlineData(2, 0.01, 0.5, 0.01)]      // 0.005 -> 0.01
    public void Conversion_rounds_half_away_from_zero(int minor, decimal amount, decimal rate, decimal expected)
        => Assert.Equal(expected, CurrencyMath.ConvertToBase(amount, rate, minor));
}
