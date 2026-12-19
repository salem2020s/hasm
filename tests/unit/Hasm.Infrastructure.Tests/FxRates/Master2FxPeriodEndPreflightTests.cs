using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Ledger.Fx;
using Hasm.Infrastructure.Ledger.FxRates;

namespace Hasm.Infrastructure.Tests.FxRates;

/// <summary>M2-FXS-03 LOCAL EVIDENCE (D-671): independent per-position period-end preflight over the real actor-authorized preparation and closing-rate read service on the reference store. Read-only, non-posting, nothing netted.</summary>
public class Master2FxPeriodEndPreflightTests
{
    private readonly InMemoryFxRateRecordStore _store = new(() => FxF.T0.AddHours(1));
    private readonly FxRateDecisionService _decisions;
    private readonly FxRateSource _src = FxF.Source();
    private static readonly Guid Actor = Guid.NewGuid(), A1 = Guid.NewGuid(), A2 = Guid.NewGuid(), A3 = Guid.NewGuid();
    private static readonly HashSet<string> None = [];

    public Master2FxPeriodEndPreflightTests() { _store.AddSourceAsync(_src, default).GetAwaiter().GetResult(); _decisions = new FxRateDecisionService(_store); }

    private async Task Confirm(string cur, FxRateKind kind, decimal rate)
    {
        var p = (await _decisions.ProposeAsync(FxF.Co, FxF.Maker, cur, kind, rate, FxF.Day, _src.Id, null, "ev-" + cur, kind == FxRateKind.Estimated ? "method" : null, default)).Rate;
        if (p is not null) await _decisions.ConfirmAsync(FxF.Co, p.Id, FxF.Checker, true, null, default);
    }

    private sealed class Authority(bool yes) : IFxClosingRateReadAuthority { public int Calls; public Task<bool> MayReadClosingRatesAsync(Guid a, Guid c, CancellationToken ct) { Calls++; return Task.FromResult(yes); } }
    private Master2FxPeriodEndPreflight Pre(bool authorized = true, Authority? a = null) => new(new MasterFxRemeasurementPreparation(new MasterFxClosingRateReadService(_store, null, a ?? new Authority(authorized))));
    private static Master2FxPosition P(Guid acc, string cur = "USD", decimal foreign = 100m, decimal carrying = 5000m, string party = "cust-1", FxScopeFacts? scope = null, DateOnly? day = null, Guid? co = null) =>
        new(new FxRemeasurementInput(co ?? FxF.Co, "EGP", day ?? FxF.Day, cur, acc, party, FxItemSide.Asset, foreign, carrying, 2), scope ?? new FxScopeFacts());
    private Task<Master2FxPreflightReport> Run(Master2FxPeriodEndPreflight p, IReadOnlySet<string>? applied, params Master2FxPosition[] positions) => p.RunAsync(Actor, FxF.Co, FxF.Day, positions, applied ?? None, default);

    [Fact]
    public async Task Every_position_is_prepared_independently_and_a_refused_one_never_changes_another()
    {
        await Confirm("USD", FxRateKind.Closing, 52m);   // EUR has no rate
        var r = await Run(Pre(), null, P(A1), P(A2, "EUR"), P(A3, scope: new FxScopeFacts(HyperinflationaryCurrency: true)));
        Assert.Equal(3, r.Positions.Count);
        Assert.True(r.Positions[0].Accepted); Assert.Equal(200m, r.Positions[0].Preparation!.Delta.Delta);
        Assert.Equal([FxClosingRateResolver.Missing], r.Positions[1].Codes);
        Assert.Equal([FxUnsupportedScopeGuard.Hyperinflation], r.Positions[2].Codes);
        // the accepted outcome is exactly what it is without the refused neighbours
        var alone = await Run(Pre(), null, P(A1));
        Assert.Equal(alone.Positions[0].Preparation!.Delta, r.Positions[0].Preparation!.Delta);
        Assert.Null(r.PostingRefusalCode);
    }

    [Fact]
    public async Task Positions_are_never_netted_and_the_report_carries_no_total()
    {
        await Confirm("USD", FxRateKind.Closing, 52m);
        var up = P(A1, carrying: 5000m); var down = P(A2, carrying: 5400m);   // +200 and -200 deltas on different accounts
        var r = await Run(Pre(), null, up, down);
        Assert.Equal([200m, -200m], r.Positions.Select(p => p.Preparation!.Delta.Delta).ToArray());
        Assert.Equal(2, r.Positions.Count(p => p.Accepted));
        Assert.Null(typeof(Master2FxPreflightReport).GetProperty("Total"));
    }

    [Fact]
    public async Task An_already_applied_run_key_is_reported_and_other_positions_are_not_flagged()
    {
        await Confirm("USD", FxRateKind.Closing, 52m);
        var key = FxRemeasurementPlanner.Key(FxF.Co, FxF.Day, "USD", A1, "cust-1").Text;
        var r = await Run(Pre(), new HashSet<string> { key }, P(A1), P(A2));
        Assert.True(r.Positions[0].AlreadyApplied); Assert.False(r.Positions[1].AlreadyApplied); Assert.Equal(key, r.Positions[0].RunKey);
    }

    [Fact]
    public async Task A_rounding_residual_stays_typed_separate_from_gain_and_blocks_posting_with_the_owner_code()
    {
        await Confirm("USD", FxRateKind.Closing, 52m);
        var r = await Run(Pre(), null, P(A1, foreign: 0m, carrying: 0.02m), P(A2));
        var res = r.Positions[0];
        Assert.True(res.HasRoundingResidual); Assert.Equal(FxRemainderClass.RoundingResidual, res.Preparation!.ResidualClass);
        Assert.Equal(-0.02m, res.Preparation.RoundingResidual); Assert.Equal(0m, res.Preparation.Delta.Gain);
        Assert.Equal("fx_residual_treatment_not_decided", r.PostingRefusalCode);
        Assert.False(r.Positions[1].HasRoundingResidual);
    }

    [Fact]
    public async Task Estimated_rates_and_every_unsupported_scope_refuse_with_their_stable_codes()
    {
        await Confirm("USD", FxRateKind.Estimated, 52m);
        Assert.False((await Run(Pre(), null, P(A1))).Positions[0].Accepted);   // estimated stays refused (D-671)
        await Confirm("EUR", FxRateKind.Closing, 60m);
        var scopes = new (FxScopeFacts Scope, string Code)[]
        {
            (new(FunctionalCurrencyDiffersFromBase: true), FxUnsupportedScopeGuard.FunctionalCurrency), (new(HyperinflationaryCurrency: true), FxUnsupportedScopeGuard.Hyperinflation),
            (new(YearEndForeignPosition: true), FxUnsupportedScopeGuard.YearEndPosition), (new(UnclassifiedAccountRemeasurement: true), FxUnsupportedScopeGuard.Unclassified),
            (new(Hedge: true), FxUnsupportedScopeGuard.HedgeCode),
        };
        var r = await Run(Pre(), null, [.. scopes.Select((s, i) => P(Guid.NewGuid(), "EUR", scope: s.Scope, party: "p" + i))]);
        for (var i = 0; i < scopes.Length; i++) Assert.Contains(scopes[i].Code, r.Positions[i].Codes);
        Assert.All(r.Positions, p => Assert.False(p.Accepted));
    }

    [Fact]
    public async Task Another_company_another_period_end_and_duplicate_positions_are_refused_never_re_dated_or_merged()
    {
        await Confirm("USD", FxRateKind.Closing, 52m);
        var r = await Run(Pre(), null, P(A1, co: Guid.NewGuid()), P(A2, day: FxF.Day.AddDays(-1)), P(A3), P(A3));
        Assert.Equal([Master2FxPeriodEndPreflight.WrongCompany], r.Positions[0].Codes);
        Assert.Equal([Master2FxPeriodEndPreflight.WrongPeriodEnd], r.Positions[1].Codes);
        Assert.Equal([Master2FxPeriodEndPreflight.DuplicatePosition], r.Positions[2].Codes);
        Assert.Equal([Master2FxPeriodEndPreflight.DuplicatePosition], r.Positions[3].Codes);
        Assert.Equal(FxF.Day, r.PeriodEnd);
    }

    [Fact]
    public async Task The_actor_authority_is_required_and_a_failing_position_is_isolated_without_an_exception_text()
    {
        await Confirm("USD", FxRateKind.Closing, 52m);
        var denied = await Run(Pre(authorized: false), null, P(A1), P(A2));
        Assert.All(denied.Positions, p => Assert.Equal([MasterFxClosingRateReadService.ReadNotAuthorized], p.Codes));
        var a = new Authority(true);
        await Run(Pre(a: a), null, P(A1), P(A2));
        Assert.Equal(2, a.Calls);   // the actor entry is used once per position
        // a null position and an invalid key are refused individually
        var r = await Pre().RunAsync(Actor, FxF.Co, FxF.Day, [P(A1), null!, P(A2, party: " ")], None, default);
        Assert.True(r.Positions[0].Accepted); Assert.False(r.Positions[1].Accepted); Assert.Equal([FxRemeasurementPlanner.KeyInvalid], r.Positions[2].Codes);
        var many = Enumerable.Range(0, Master2FxPeriodEndPreflight.MaxPositions + 1).Select(_ => P(Guid.NewGuid())).ToArray();
        Assert.Equal([Master2FxPeriodEndPreflight.TooManyPositions], (await Run(Pre(), null, many)).Positions.Single().Codes);
    }
}
