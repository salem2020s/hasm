using Hasm.Infrastructure.Ledger.Fx;
using Hasm.Infrastructure.Ledger.FxRates;

namespace Hasm.Infrastructure.Tests.FxRates;

/// <summary>M-FX-03: the closing-rate read path over the stored (in-memory reference) rate records, composed with the real decision service. No PostgreSQL claim (N-1).</summary>
public class MasterFxClosingRateReadTests
{
    private sealed class OpenRegistry : IFxQ6CodeRegistry { public bool IsRegistered(FxQ6Action a) => true; }

    private readonly InMemoryFxRateRecordStore _store = new(() => FxF.T0.AddHours(1));
    private readonly FxRateDecisionService _decisions;
    private readonly FxRateSource _src = FxF.Source();
    private static readonly Guid OtherCo = Guid.NewGuid();

    public MasterFxClosingRateReadTests() { _store.AddSourceAsync(_src, default).GetAwaiter().GetResult(); _decisions = new FxRateDecisionService(_store); }

    private async Task<FxRateRecord> Confirmed(string cur = "USD", decimal rate = 50m, DateOnly? day = null, Guid? company = null)
    {
        var p = (await _decisions.ProposeAsync(company ?? FxF.Co, FxF.Maker, cur, FxRateKind.Closing, rate, day ?? FxF.Day, _src.Id, null, "evidence-1", null, default)).Rate!;
        return (await _decisions.ConfirmAsync(company ?? FxF.Co, p.Id, FxF.Checker, true, null, default)).Rate!;
    }

    private MasterFxClosingRateReadService Svc(IFxQ6CodeRegistry? q6 = null) => new(_store, q6);

    [Fact] public async Task Resolves_the_confirmed_closing_rate_of_exactly_that_date_with_its_stored_record()
    {
        var c = await Confirmed();
        var r = await Svc().ResolveAsync(FxF.Co, "EGP", "usd", FxF.Day, default);
        Assert.True(r.Resolved, r.Code); Assert.Equal(c.Id, r.Read!.Record.Id); Assert.Equal(50m, r.Read.Resolved.Rate);
        Assert.Equal("evidence-1", r.Read.Record.EvidenceReference); Assert.Equal(FxF.Checker, r.Read.Record.DecidedBy);
    }

    [Fact] public async Task An_earlier_or_later_date_is_never_used_as_a_fallback()
    {
        await Confirmed(day: FxF.Day);
        Assert.Equal(FxClosingRateResolver.Missing, (await Svc().ResolveAsync(FxF.Co, "EGP", "USD", FxF.Day.AddDays(1), default)).Code);
        Assert.Equal(FxClosingRateResolver.Missing, (await Svc().ResolveAsync(FxF.Co, "EGP", "USD", FxF.Day.AddDays(-1), default)).Code);
    }

    [Fact] public async Task A_proposed_rejected_or_superseded_rate_is_not_usable_and_a_supersede_resolves_to_the_new_rate()
    {
        var p = (await _decisions.ProposeAsync(FxF.Co, FxF.Maker, "USD", FxRateKind.Closing, 50m, FxF.Day, _src.Id, null, "ev", null, default)).Rate!;
        Assert.Equal(FxClosingRateResolver.Missing, (await Svc().ResolveAsync(FxF.Co, "EGP", "USD", FxF.Day, default)).Code);   // proposed
        await _decisions.RejectAsync(FxF.Co, p.Id, FxF.Checker, true, "wrong source", default);
        Assert.Equal(FxClosingRateResolver.Missing, (await Svc().ResolveAsync(FxF.Co, "EGP", "USD", FxF.Day, default)).Code);   // rejected
        var old = await Confirmed(rate: 51m);
        var nw = (await _decisions.ProposeAsync(FxF.Co, FxF.Maker, "USD", FxRateKind.Closing, 52m, FxF.Day, _src.Id, null, "ev-2", null, default)).Rate!;
        Assert.True((await new FxRateSupersedeService(_store).SupersedeAsync(FxF.Co, old.Id, nw.Id, FxF.Checker, true, null, default)).Ok);
        var r = await Svc().ResolveAsync(FxF.Co, "EGP", "USD", FxF.Day, default);
        Assert.True(r.Resolved, r.Code); Assert.Equal(nw.Id, r.Read!.Record.Id); Assert.Equal(52m, r.Read.Resolved.Rate);
    }

    [Fact] public async Task Other_companies_rates_are_invisible_and_the_base_currency_has_no_rate()
    {
        await Confirmed(company: OtherCo);
        Assert.Equal(FxClosingRateResolver.Missing, (await Svc().ResolveAsync(FxF.Co, "EGP", "USD", FxF.Day, default)).Code);
        await Confirmed();
        Assert.Equal(MasterFxClosingRateReadService.BaseCurrency, (await Svc().ResolveAsync(FxF.Co, "USD", "usd", FxF.Day, default)).Code);
        Assert.True((await Svc().ResolveAsync(OtherCo, "EGP", "USD", FxF.Day, default)).Resolved);   // each company sees its own
    }

    [Fact] public async Task A_missing_or_blank_base_currency_is_refused_before_any_rate_selection()
    {
        await Confirmed(cur: "USD");
        // F9: with a confirmed USD rate stored, a null/blank/malformed base used to skip the base-currency refusal and resolve; now it refuses, including for the currency that would be the base
        foreach (var bad in new string?[] { null, "", "  ", "EG", "EGPX", "E1P" })
            Assert.Equal(MasterFxClosingRateReadService.BaseCurrencyMissing, (await Svc().ResolveAsync(FxF.Co, bad, "USD", FxF.Day, default)).Code);
        Assert.Equal(MasterFxClosingRateReadService.BaseCurrencyMissing, (await Svc().ResolveAsync(FxF.Co, null, "EGP", FxF.Day, default)).Code);
        Assert.True((await Svc().ResolveAsync(FxF.Co, " egp ", "USD", FxF.Day, default)).Resolved);   // a valid base (trimmed, case-insensitive) resolves
        Assert.Equal(MasterFxClosingRateReadService.BaseCurrency, (await Svc().ResolveAsync(FxF.Co, "usd", "USD", FxF.Day, default)).Code);
    }

    private sealed class Authority(bool yes) : IFxClosingRateReadAuthority { public Task<bool> MayReadClosingRatesAsync(Guid a, Guid c, CancellationToken ct) => Task.FromResult(yes); }

    [Fact] public async Task The_actor_entry_point_denies_without_an_actor_or_an_independent_authority_grant()
    {
        await Confirmed();
        var actor = Guid.NewGuid();
        Assert.Equal(MasterFxClosingRateReadService.ReadNotAuthorized, (await new MasterFxClosingRateReadService(_store).ResolveForActorAsync(actor, FxF.Co, "EGP", "USD", FxF.Day, default)).Code);   // no authority configured
        var svc = new MasterFxClosingRateReadService(_store, null, new Authority(true));
        Assert.Equal(MasterFxClosingRateReadService.ReadNotAuthorized, (await svc.ResolveForActorAsync(Guid.Empty, FxF.Co, "EGP", "USD", FxF.Day, default)).Code);
        Assert.Equal(MasterFxClosingRateReadService.ReadNotAuthorized, (await new MasterFxClosingRateReadService(_store, null, new Authority(false)).ResolveForActorAsync(actor, FxF.Co, "EGP", "USD", FxF.Day, default)).Code);
        Assert.True((await svc.ResolveForActorAsync(actor, FxF.Co, "EGP", "USD", FxF.Day, default)).Resolved);
    }

    [Fact] public async Task Invalid_input_is_refused_and_two_confirmed_rates_cannot_coexist()
    {
        foreach (var bad in new[] { null, "", "US", "USDX", "U5D" }) Assert.Equal(FxRateCodes.CurrencyInvalid, (await Svc().ResolveAsync(FxF.Co, "EGP", bad, FxF.Day, default)).Code);
        Assert.Equal(FxRateCodes.RateNotFound, (await Svc().ResolveAsync(Guid.Empty, "EGP", "USD", FxF.Day, default)).Code);
        await Confirmed();
        var second = (await _decisions.ProposeAsync(FxF.Co, FxF.Maker, "USD", FxRateKind.Closing, 53m, FxF.Day, _src.Id, null, "ev-3", null, default)).Rate!;
        Assert.Equal(FxRateCodes.DuplicateConfirmed, (await _decisions.ConfirmAsync(FxF.Co, second.Id, FxF.Checker, true, null, default)).Code);   // the store keeps the single confirmed rate
    }

    [Fact] public async Task An_estimated_rate_is_refused_while_the_FXQ6_code_is_unregistered_and_needs_its_note_and_an_independent_confirmer_when_it_is()
    {
        var est = new FxRateRecord(Guid.NewGuid(), FxF.Co, "USD", FxRateKind.Estimated, 50m, FxF.Day, null, null, "ev", "method: average of two quotes", FxF.Maker, FxF.T0, FxRateStatus.Proposed, null, null, null, null, null, 1);
        await _store.AddAsync(est, default);
        await _store.UpdateAsync(est with { Status = FxRateStatus.Confirmed, DecidedBy = FxF.Checker, DecidedAtUtc = FxF.T0.AddMinutes(1), Revision = 2 }, default);   // the store alone would allow it; the read path must not
        Assert.Equal(FxQ6Codes.EstimatedConfirmationNotEnabled, (await Svc().ResolveAsync(FxF.Co, "EGP", "USD", FxF.Day, default)).Code);
        var ok = await Svc(new OpenRegistry()).ResolveAsync(FxF.Co, "EGP", "USD", FxF.Day, default);
        Assert.True(ok.Resolved, ok.Code); Assert.Equal(FxRateKind.Estimated, ok.Read!.Record.Kind);
    }

    [Fact] public async Task A_spot_rate_never_satisfies_a_closing_read()
    {
        var spot = new FxRateRecord(Guid.NewGuid(), FxF.Co, "USD", FxRateKind.Spot, 50m, FxF.Day, _src.Id, null, "ev", null, FxF.Maker, FxF.T0, FxRateStatus.Proposed, null, null, null, null, null, 1);
        await _store.AddAsync(spot, default);
        Assert.Equal(FxClosingRateResolver.Missing, (await Svc().ResolveAsync(FxF.Co, "EGP", "USD", FxF.Day, default)).Code);
    }
}
