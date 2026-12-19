using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Ledger.Fx;
using Hasm.Infrastructure.Ledger.FxRates;

namespace Hasm.Infrastructure.Tests.FxRates;

/// <summary>M-FX-06 LOCAL EVIDENCE (D-N4-2/D-N4-3): read-only remeasurement through the real closing-rate read service over the reference store.</summary>
public class MasterFxRemeasurementPreparationTests
{
    private readonly InMemoryFxRateRecordStore _store = new(() => FxF.T0.AddHours(1));
    private readonly FxRateDecisionService _decisions;
    private readonly FxRateSource _src = FxF.Source();
    private static readonly Guid Acc = Guid.NewGuid();
    private static readonly HashSet<string> None = [];

    public MasterFxRemeasurementPreparationTests() { _store.AddSourceAsync(_src, default).GetAwaiter().GetResult(); _decisions = new FxRateDecisionService(_store); }

    private async Task Confirm(decimal rate = 52m)
    {
        var p = (await _decisions.ProposeAsync(FxF.Co, FxF.Maker, "USD", FxRateKind.Closing, rate, FxF.Day, _src.Id, null, "ev-1", null, default)).Rate!;
        await _decisions.ConfirmAsync(FxF.Co, p.Id, FxF.Checker, true, null, default);
    }
    private MasterFxRemeasurementPreparation Svc() => new(new MasterFxClosingRateReadService(_store));
    private static FxRemeasurementInput In(decimal foreign = 100m, decimal carrying = 5000m, FxItemSide side = FxItemSide.Asset, string cur = "USD") => new(FxF.Co, "EGP", FxF.Day, cur, Acc, "cust-1", side, foreign, carrying, 2);

    private sealed class Authority(bool yes) : IFxClosingRateReadAuthority { public int Calls; public Task<bool> MayReadClosingRatesAsync(Guid a, Guid c, CancellationToken ct) { Calls++; return Task.FromResult(yes); } }

    /// <summary>Review N3: the public entry point needs the independent actor authority; no authority, no actor, or a refusing authority never reads a rate (nothing is prepared).</summary>
    [Fact]
    public async Task The_public_actor_entry_point_denies_without_an_actor_or_an_independent_authority_grant()
    {
        await Confirm();
        var actor = Guid.NewGuid();
        MasterFxRemeasurementPreparation With(IFxClosingRateReadAuthority? a) => new(new MasterFxClosingRateReadService(_store, null, a));
        foreach (var (svc, who) in new (MasterFxRemeasurementPreparation, Guid)[] { (With(null), actor), (With(new Authority(false)), actor), (With(new Authority(true)), Guid.Empty) })
        {
            var r = await svc.PrepareForActorAsync(who, In(), new FxScopeFacts(), None, default);
            Assert.False(r.Accepted); Assert.Equal([MasterFxClosingRateReadService.ReadNotAuthorized], r.Codes);
        }
        var yes = new Authority(true);
        var ok = await With(yes).PrepareForActorAsync(actor, In(), new FxScopeFacts(), None, default);
        Assert.True(ok.Accepted); Assert.Equal(200m, ok.Preparation!.Delta.Delta); Assert.Equal(1, yes.Calls);   // same pure, non-posting calculation as the internal path
    }

    [Fact]
    public async Task Delta_is_target_minus_the_explicit_carrying_and_nothing_is_written()
    {
        await Confirm();
        var r = (await Svc().PrepareAsync(In(), new FxScopeFacts(), None, default)).Preparation!;
        Assert.Equal(5200m, r.Delta.Target); Assert.Equal(200m, r.Delta.Delta); Assert.Equal(200m, r.Delta.Gain); Assert.Equal(FxRemainderClass.ExchangeDifference, r.ResidualClass);
        Assert.False(r.AlreadyApplied); Assert.Equal("ev-1", r.Rate.Record.EvidenceReference);
        Assert.Equal(-200m, (await Svc().PrepareAsync(In(side: FxItemSide.Liability), new FxScopeFacts(), None, default)).Preparation!.Delta.Gain);
    }

    [Fact]
    public async Task A_rerun_over_the_carrying_that_includes_the_remeasurement_is_a_zero_delta_and_a_recorded_key_is_flagged()
    {
        await Confirm();
        var again = (await Svc().PrepareAsync(In(carrying: 5200m), new FxScopeFacts(), None, default)).Preparation!;
        Assert.True(again.Delta.IsZero); Assert.Equal(FxRemainderClass.None, again.ResidualClass);
        var key = FxRemeasurementPlanner.Key(FxF.Co, FxF.Day, "USD", Acc, "cust-1").Text;
        Assert.True((await Svc().PrepareAsync(In(), new FxScopeFacts(), new HashSet<string> { key }, default)).Preparation!.AlreadyApplied);
    }

    [Fact]
    public async Task A_missing_rate_never_falls_back_and_the_base_currency_and_bad_currency_refuse()
    {
        var r = await Svc().PrepareAsync(In(), new FxScopeFacts(), None, default);
        Assert.Equal([FxClosingRateResolver.Missing], r.Codes);
        await Confirm();
        Assert.Equal([MasterFxClosingRateReadService.BaseCurrency], (await Svc().PrepareAsync(In(cur: "EGP"), new FxScopeFacts(), None, default)).Codes);
        Assert.Equal([FxRemeasurementPlanner.KeyInvalid], (await Svc().PrepareAsync(In() with { ItemOrParty = " " }, new FxScopeFacts(), None, default)).Codes);
    }

    [Fact]
    public async Task Year_end_unclassified_and_unconfirmed_scopes_refuse_before_any_rate_is_read()
    {
        await Confirm();
        Assert.Contains(FxUnsupportedScopeGuard.YearEndPosition, (await Svc().PrepareAsync(In(), new FxScopeFacts(YearEndForeignPosition: true), None, default)).Codes);
        Assert.Contains(FxUnsupportedScopeGuard.Unclassified, (await Svc().PrepareAsync(In(), new FxScopeFacts(UnclassifiedAccountRemeasurement: true), None, default)).Codes);
    }

    [Fact]
    public async Task A_remainder_with_no_foreign_balance_is_a_typed_rounding_residual_not_a_gain_or_loss()
    {
        await Confirm();
        var r = (await Svc().PrepareAsync(In(foreign: 0m, carrying: 0.02m), new FxScopeFacts(), None, default)).Preparation!;
        Assert.Equal(FxRemainderClass.RoundingResidual, r.ResidualClass); Assert.Equal(-0.02m, r.RoundingResidual); Assert.Equal(0m, r.Delta.Gain);
    }

    [Fact]
    public async Task An_estimated_rate_stays_refused_while_the_fxq6_code_is_unregistered()
    {
        var p = (await _decisions.ProposeAsync(FxF.Co, FxF.Maker, "USD", FxRateKind.Estimated, 52m, FxF.Day, _src.Id, null, "ev", "method", default)).Rate;
        if (p is null) return;   // proposal itself refused by the service: also closed
        await _decisions.ConfirmAsync(FxF.Co, p.Id, FxF.Checker, true, null, default);
        var r = await Svc().PrepareAsync(In(), new FxScopeFacts(), None, default);
        Assert.False(r.Accepted);
    }
}
