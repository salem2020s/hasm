using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Ledger.Fx;

namespace Hasm.Infrastructure.Tests;

/// <summary>CU-10 (D-649): inert FX contract behaviour. Pure unit tests; no database.</summary>
public class FxContractCu10Tests
{
    private static readonly Guid Maker = Guid.NewGuid(), Checker = Guid.NewGuid(), Acct = Guid.NewGuid();
    private static FxSourcedRate R(FxRateKind k = FxRateKind.Closing, FxRateStatus s = FxRateStatus.Proposed, decimal rate = 1.2m, long id = 1, string? ev = null, string? note = null, long? sup = null)
        => new(id, "USD", k, rate, new DateOnly(2026, 12, 31), Maker, s, s == FxRateStatus.Confirmed ? Checker : null, ev, note, sup);

    private sealed class Rates(FxSourcedRate? r) : IFxClosingRateSource { public FxSourcedRate? FindConfirmedClosing(string c, DateOnly d) => r; }
    private sealed class Cls(FxClassificationConfig? c) : IFxClassificationStore { public FxClassificationConfig? LoadApproved() => c; }
    private static FxClassificationConfig Cfg(FxAccountClass c, Guid? approver = null) => new([new FxClassificationEntry(Acct, c, new DateOnly(2026, 1, 1), Maker, approver ?? Checker)]);
    private static readonly Guid Run1 = Guid.NewGuid(), Run2 = Guid.NewGuid();
    private static FxOpenBalance Bal(decimal foreign = 100m, decimal carrying = 100m) => new(Acct, "USD", FxItemSide.Asset, foreign, carrying);

    [Fact] public void Maker_cannot_confirm_own_rate() => Assert.Equal(FxRateIssue.SelfConfirmation, FxRateControl.CheckConfirmation(R(), Maker, true, []));
    [Fact] public void Independent_confirmer_with_permission_is_accepted() => Assert.Equal(FxRateIssue.None, FxRateControl.CheckConfirmation(R(), Checker, true, []));
    [Fact] public void Confirmer_without_permission_is_refused() => Assert.Equal(FxRateIssue.NotPermitted, FxRateControl.CheckConfirmation(R(), Checker, false, []));
    [Fact] public void Already_confirmed_rate_cannot_be_confirmed_again() => Assert.Equal(FxRateIssue.NotProposed, FxRateControl.CheckConfirmation(R(s: FxRateStatus.Confirmed), Checker, true, []));

    [Fact] public void Duplicate_active_rate_is_refused() => Assert.Equal(FxRateIssue.DuplicateActive, FxRateControl.CheckEntry(R(id: 2), [R(id: 1, s: FxRateStatus.Confirmed)]));
    [Fact] public void Proposed_rate_is_not_active() => Assert.Equal(FxRateIssue.None, FxRateControl.CheckEntry(R(id: 2), [R(id: 1)]));
    [Fact] public void Correction_naming_the_confirmed_rate_is_allowed() => Assert.Equal(FxRateIssue.None, FxRateControl.CheckEntry(R(id: 2, sup: 1), [R(id: 1, s: FxRateStatus.Confirmed)]));
    [Fact] public void Confirmation_rechecks_active_conflict() { Assert.Equal(FxRateIssue.DuplicateActive, FxRateControl.CheckConfirmation(R(id: 2), Checker, true, [R(id: 1, s: FxRateStatus.Confirmed)])); Assert.Equal(FxRateIssue.None, FxRateControl.CheckConfirmation(R(id: 2, sup: 1), Checker, true, [R(id: 1, s: FxRateStatus.Confirmed)])); }
    [Fact] public void Rejection_needs_independent_decider_and_note() { Assert.Equal(FxRateIssue.RejectionNeedsNote, FxRateControl.CheckRejection(R(), Checker, true, " ")); Assert.Equal(FxRateIssue.SelfConfirmation, FxRateControl.CheckRejection(R(), Maker, true, "x")); Assert.Equal(FxRateIssue.None, FxRateControl.CheckRejection(R(), Checker, true, "wrong source")); }
    [Fact] public void Superseded_rate_does_not_block_a_new_one() => Assert.Equal(FxRateIssue.None, FxRateControl.CheckEntry(R(id: 2), [R(id: 1, s: FxRateStatus.Superseded)]));
    [Fact] public void Different_kind_same_day_is_not_a_duplicate() => Assert.Equal(FxRateIssue.None, FxRateControl.CheckEntry(R(FxRateKind.Spot, id: 2), [R(id: 1)]));
    [Fact] public void Invalid_rate_is_refused() => Assert.Equal(FxRateIssue.InvalidRate, FxRateControl.CheckEntry(R(rate: 0m), []));
    [Fact] public void Estimated_rate_needs_evidence_and_method() { Assert.Equal(FxRateIssue.EstimatedNeedsEvidence, FxRateControl.CheckEntry(R(FxRateKind.Estimated), [])); Assert.Equal(FxRateIssue.None, FxRateControl.CheckEntry(R(FxRateKind.Estimated, ev: "doc-1", note: "method"), [])); Assert.Equal(FxRateIssue.EstimatedNeedsEvidence, FxRateControl.CheckEntry(R(FxRateKind.Estimated, ev: "doc-1"), [])); Assert.Equal(FxRateIssue.EstimatedNeedsEvidence, FxRateControl.CheckEntry(R(FxRateKind.Estimated, note: "m"), [])); }
    [Fact] public void Only_confirmed_closing_rates_drive_revaluation()
    {
        Assert.True(FxRateControl.UsableForRevaluation(R(s: FxRateStatus.Confirmed)));
        Assert.False(FxRateControl.UsableForRevaluation(R()));
        Assert.False(FxRateControl.UsableForRevaluation(R(FxRateKind.Estimated, FxRateStatus.Confirmed, ev: "e", note: "n")));
        Assert.False(FxRateControl.UsableForRevaluation(R(FxRateKind.Spot, FxRateStatus.Confirmed)));
    }

    [Fact] public void Gate_default_is_off() => Assert.False(new FxRevaluationGate().Enabled);
    [Fact] public void Gate_off_blocks_without_reading_ports()
        => Assert.Equal(FxRevaluationBlock.GateOff, new FxRevaluationService(new(), new Cls(null), new Rates(null)).Plan([Bal()], new(2026, 12, 31), 2, Run1, true, Run2, true).Block);
    [Fact] public void Missing_approved_classification_fails_closed()
        => Assert.Equal(FxRevaluationBlock.NoApprovedClassification, new FxRevaluationService(new() { Enabled = true }, new Cls(null), new Rates(R(s: FxRateStatus.Confirmed))).Plan([Bal()], new(2026, 12, 31), 2, Run1, true, Run2, true).Block);
    [Fact] public void Unclassified_account_fails_closed_and_names_the_account()
    {
        var p = new FxRevaluationService(new() { Enabled = true }, new Cls(new([])), new Rates(R(s: FxRateStatus.Confirmed))).Plan([Bal()], new(2026, 12, 31), 2, Run1, true, Run2, true);
        Assert.Equal(FxRevaluationBlock.UnclassifiedAccount, p.Block); Assert.Equal(Acct, p.BlockedAccount); Assert.Empty(p.Lines);
    }
    [Fact] public void Unconfirmed_closing_rate_fails_closed()
        => Assert.Equal(FxRevaluationBlock.MissingConfirmedClosingRate, new FxRevaluationService(new() { Enabled = true }, new Cls(Cfg(FxAccountClass.Monetary)), new Rates(R())).Plan([Bal()], new(2026, 12, 31), 2, Run1, true, Run2, true).Block);
    [Fact] public void Delta_is_closing_value_minus_current_carrying()
    {
        var p = new FxRevaluationService(new() { Enabled = true }, new Cls(Cfg(FxAccountClass.Monetary)), new Rates(R(s: FxRateStatus.Confirmed, rate: 1.25m))).Plan([Bal(100m, 120m)], new(2026, 12, 31), 2, Run1, true, Run2, true);
        Assert.Equal(FxRevaluationBlock.None, p.Block); Assert.Equal(5m, Assert.Single(p.Lines).Delta); Assert.Equal(5m, p.NetGain);
    }
    [Fact] public void Rerun_after_applying_delta_yields_no_further_line()
    {
        var svc = new FxRevaluationService(new() { Enabled = true }, new Cls(Cfg(FxAccountClass.Monetary)), new Rates(R(s: FxRateStatus.Confirmed, rate: 1.25m)));
        Assert.Empty(svc.Plan([Bal(100m, 125m)], new(2026, 12, 31), 2, Run1, true, Run2, true).Lines);
    }
    [Fact] public void Liability_loss_sign_is_reversed()
    {
        var b = new FxOpenBalance(Acct, "USD", FxItemSide.Liability, 100m, 120m);
        var p = new FxRevaluationService(new() { Enabled = true }, new Cls(Cfg(FxAccountClass.Monetary)), new Rates(R(s: FxRateStatus.Confirmed, rate: 1.25m))).Plan([b], new(2026, 12, 31), 2, Run1, true, Run2, true);
        Assert.Equal(-5m, p.Lines[0].Delta);
    }
    [Theory] [InlineData(FxAccountClass.NonMonetary)] [InlineData(FxAccountClass.Excluded)]
    public void Non_monetary_and_excluded_are_never_remeasured(FxAccountClass c)
        => Assert.Empty(new FxRevaluationService(new() { Enabled = true }, new Cls(Cfg(c)), new Rates(R(s: FxRateStatus.Confirmed, rate: 2m))).Plan([Bal()], new(2026, 12, 31), 2, Run1, true, Run2, true).Lines);

    [Fact] public void Residual_release_sums_exactly_to_carrying()
    {
        var rel = FxResidual.ReleaseSchedule(3m, 100m, [1m, 1m, 1m], 2);
        Assert.Equal(100m, rel.Sum()); Assert.Equal(33.33m, rel[0]); Assert.Equal(33.34m, rel[1]); Assert.Equal(33.33m, rel[2]);
    }
    [Fact] public void Presentation_translation_rounds_half_away_from_zero_and_rejects_bad_rate()
    {
        Assert.Equal(0.01m, FxPresentationTranslation.Translate(0.5m, 0.01m, 2, false));
        Assert.Equal(-0.01m, FxPresentationTranslation.Translate(-0.5m, 0.01m, 2, false));
        Assert.Throws<InvalidExchangeRateException>(() => FxPresentationTranslation.Translate(1m, 0m, 2, false));
    }

    [Fact] public void Rate_for_other_currency_or_other_date_fails_closed()
    {
        var eur = R(s: FxRateStatus.Confirmed) with { CurrencyCode = "EUR" };
        var old = R(s: FxRateStatus.Confirmed) with { EffectiveDate = new DateOnly(2025, 12, 31) };
        foreach (var r in new[] { eur, old })
            Assert.Equal(FxRevaluationBlock.MissingConfirmedClosingRate, new FxRevaluationService(new() { Enabled = true }, new Cls(Cfg(FxAccountClass.Monetary)), new Rates(r)).Plan([Bal()], new(2026, 12, 31), 2, Run1, true, Run2, true).Block);
    }
    [Fact] public void Requester_equal_to_approver_blocks_the_run()
        => Assert.Equal(FxRevaluationBlock.SeparationOfDuties, new FxRevaluationService(new() { Enabled = true }, new Cls(Cfg(FxAccountClass.Monetary)), new Rates(R(s: FxRateStatus.Confirmed))).Plan([Bal()], new(2026, 12, 31), 2, Run1, true, Run1, true).Block);
    [Fact] public void Negative_balance_returns_a_block_not_an_exception()
        => Assert.Equal(FxRevaluationBlock.InvalidBalance, new FxRevaluationService(new() { Enabled = true }, new Cls(Cfg(FxAccountClass.Monetary)), new Rates(R(s: FxRateStatus.Confirmed))).Plan([Bal(-1m, 10m)], new(2026, 12, 31), 2, Run1, true, Run2, true).Block);
    [Fact] public void Classification_without_independent_approver_or_before_effective_date_is_unclassified()
    {
        Assert.False(new FxClassificationConfig([new FxClassificationEntry(Acct, FxAccountClass.Monetary, new DateOnly(2026, 1, 1), Maker, null)]).TryClassify(Acct, new DateOnly(2026, 12, 31), out _));
        Assert.False(new FxClassificationConfig([new FxClassificationEntry(Acct, FxAccountClass.Monetary, new DateOnly(2026, 1, 1), Maker, Maker)]).TryClassify(Acct, new DateOnly(2026, 12, 31), out _));
        Assert.False(Cfg(FxAccountClass.Monetary).TryClassify(Acct, new DateOnly(2025, 12, 31), out _));
        Assert.True(Cfg(FxAccountClass.Monetary).TryClassify(Acct, new DateOnly(2026, 12, 31), out var c)); Assert.Equal(FxAccountClass.Monetary, c);
    }
    [Fact] public void Confirmed_rate_without_independent_confirmer_is_not_usable()
    {
        Assert.False(FxRateControl.UsableForRevaluation(R(s: FxRateStatus.Confirmed) with { ConfirmedBy = null }));
        Assert.False(FxRateControl.UsableForRevaluation(R(s: FxRateStatus.Confirmed) with { ConfirmedBy = Maker }));
    }
    [Fact] public void Presentation_translation_fails_closed_for_hyperinflationary_currency()
        => Assert.Throws<FxPresentationBlockedException>(() => FxPresentationTranslation.Translate(1m, 1m, 2, true));

    [Fact] public void Conflicting_approved_classes_on_same_date_fail_closed_regardless_of_order()
    {
        var d = new DateOnly(2026, 1, 1);
        FxClassificationEntry E(FxAccountClass c) => new(Acct, c, d, Maker, Checker);
        Assert.False(new FxClassificationConfig([E(FxAccountClass.Monetary), E(FxAccountClass.NonMonetary)]).TryClassify(Acct, d, out _));
        Assert.False(new FxClassificationConfig([E(FxAccountClass.NonMonetary), E(FxAccountClass.Monetary)]).TryClassify(Acct, d, out _));
        Assert.True(new FxClassificationConfig([E(FxAccountClass.Monetary), E(FxAccountClass.Monetary)]).TryClassify(Acct, d, out _));
    }
    [Fact] public void Supersession_target_must_exist_be_confirmed_and_share_the_key()
    {
        Assert.Equal(FxRateIssue.InvalidSupersession, FxRateControl.CheckEntry(R(id: 2, sup: 9), [R(id: 1, s: FxRateStatus.Confirmed)]));
        Assert.Equal(FxRateIssue.InvalidSupersession, FxRateControl.CheckEntry(R(id: 2, sup: 1), [R(id: 1)]));
        Assert.Equal(FxRateIssue.InvalidSupersession, FxRateControl.CheckEntry(R(id: 2, sup: 1), [R(id: 1, s: FxRateStatus.Confirmed) with { CurrencyCode = "EUR" }]));
        Assert.Equal(FxRateIssue.InvalidSupersession, FxRateControl.CheckConfirmation(R(id: 2, sup: 9), Checker, true, [R(id: 1, s: FxRateStatus.Confirmed)]));
    }
    [Fact] public void Closing_approve_does_not_confirm_spot_or_estimated_rates()
    {
        Assert.Equal(FxRateIssue.NotPermitted, FxRateControl.CheckConfirmation(R(FxRateKind.Spot), Checker, true, []));
        Assert.Equal(FxRateIssue.NotPermitted, FxRateControl.CheckConfirmation(R(FxRateKind.Estimated, ev: "e", note: "n"), Checker, true, []));
    }
    [Fact] public void Run_without_the_request_or_approve_permission_is_blocked()
    {
        var svc = new FxRevaluationService(new() { Enabled = true }, new Cls(Cfg(FxAccountClass.Monetary)), new Rates(R(s: FxRateStatus.Confirmed)));
        Assert.Equal(FxRevaluationBlock.SeparationOfDuties, svc.Plan([Bal()], new(2026, 12, 31), 2, Run1, false, Run2, true).Block);
        Assert.Equal(FxRevaluationBlock.SeparationOfDuties, svc.Plan([Bal()], new(2026, 12, 31), 2, Run1, true, Run2, false).Block);
    }
}
