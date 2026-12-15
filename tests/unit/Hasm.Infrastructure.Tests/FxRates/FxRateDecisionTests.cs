using Hasm.Infrastructure.Ledger.Fx;
using Hasm.Infrastructure.Ledger.FxRates;
using Xunit;

namespace Hasm.Infrastructure.Tests.FxRates;

public sealed class FxRateDecisionTests
{
    private sealed class OpenRegistry : IFxQ6CodeRegistry { public bool IsRegistered(FxQ6Action a) => true; }

    private static async Task<(InMemoryFxRateRecordStore store, FxRateDecisionService svc, FxRateSource src)> Arrange(bool q6Open = false)
    {
        var store = new InMemoryFxRateRecordStore(() => FxF.T0.AddHours(1));
        var src = FxF.Source(); await store.AddSourceAsync(src, default);
        return (store, new FxRateDecisionService(store, q6Open ? new OpenRegistry() : null), src);
    }

    [Fact]
    public async Task Propose_unknown_or_inactive_source_is_refused()
    {
        var (store, svc, _) = await Arrange();
        Assert.Equal(FxRateCodes.SourceNotFound, (await svc.ProposeAsync(FxF.Co, FxF.Maker, "USD", FxRateKind.Closing, 50m, FxF.Day, Guid.NewGuid(), null, "ev", null, default)).Code);
        var inactive = FxF.Source("OLD") with { Active = false };
        await store.AddSourceAsync(inactive, default);
        Assert.Equal(FxRateCodes.SourceNotFound, (await svc.ProposeAsync(FxF.Co, FxF.Maker, "USD", FxRateKind.Closing, 50m, FxF.Day, inactive.Id, null, "ev", null, default)).Code);
        Assert.Equal(0, store.RateCount);
    }

    [Fact]
    public async Task Propose_applies_kind_dependent_rules()
    {
        var (_, svc, src) = await Arrange();
        Assert.Equal(FxRateCodes.ObservedNeedsSourceAndEvidence, (await svc.ProposeAsync(FxF.Co, FxF.Maker, "USD", FxRateKind.Closing, 50m, FxF.Day, null, null, "ev", null, default)).Code);
        Assert.Equal(FxRateCodes.EstimatedNeedsNoteAndEvidence, (await svc.ProposeAsync(FxF.Co, FxF.Maker, "USD", FxRateKind.Estimated, 50m, FxF.Day, null, null, "ev", null, default)).Code);
        Assert.True((await svc.ProposeAsync(FxF.Co, FxF.Maker, "USD", FxRateKind.Closing, 50m, FxF.Day, src.Id, null, "ev", null, default)).Ok);
    }

    [Fact]
    public async Task Confirm_closing_independent_decider_stamps_store_clock()
    {
        var (store, svc, src) = await Arrange();
        var p = (await svc.ProposeAsync(FxF.Co, FxF.Maker, "USD", FxRateKind.Closing, 50m, FxF.Day, src.Id, null, "ev", null, default)).Rate!;
        Assert.Equal(FxRateCodes.SelfDecision, (await svc.ConfirmAsync(FxF.Co, p.Id, FxF.Maker, true, null, default)).Code);
        var c = await svc.ConfirmAsync(FxF.Co, p.Id, FxF.Checker, true, null, default);
        Assert.True(c.Ok);
        Assert.Equal(FxRateStatus.Confirmed, c.Rate!.Status);
        Assert.Equal(store.NowUtc, c.Rate.DecidedAtUtc);
        Assert.Equal(2, c.Rate.Revision);
        Assert.Equal(FxRateCodes.NotProposed, (await svc.ConfirmAsync(FxF.Co, p.Id, FxF.Checker, true, null, default)).Code);
    }

    [Fact]
    public async Task Company_scoped_not_found()
    {
        var (_, svc, src) = await Arrange();
        var p = (await svc.ProposeAsync(FxF.Co, FxF.Maker, "USD", FxRateKind.Closing, 50m, FxF.Day, src.Id, null, "ev", null, default)).Rate!;
        Assert.Equal(FxRateCodes.RateNotFound, (await svc.ConfirmAsync(Guid.NewGuid(), p.Id, FxF.Checker, true, null, default)).Code);
    }

    [Fact]
    public async Task Second_confirmed_rate_for_same_currency_kind_date_is_refused()
    {
        var (_, svc, src) = await Arrange();
        var a = (await svc.ProposeAsync(FxF.Co, FxF.Maker, "USD", FxRateKind.Closing, 50m, FxF.Day, src.Id, null, "ev", null, default)).Rate!;
        var b = (await svc.ProposeAsync(FxF.Co, FxF.Maker, "USD", FxRateKind.Closing, 51m, FxF.Day, src.Id, null, "ev", null, default)).Rate!;
        Assert.True((await svc.ConfirmAsync(FxF.Co, a.Id, FxF.Checker, true, null, default)).Ok);
        Assert.Equal(FxRateCodes.DuplicateConfirmed, (await svc.ConfirmAsync(FxF.Co, b.Id, FxF.Checker, true, null, default)).Code);
    }

    [Fact]
    public async Task Different_date_or_kind_or_currency_confirm_independently()
    {
        var (_, svc, src) = await Arrange();
        foreach (var (cur, day) in new[] { ("USD", FxF.Day), ("USD", FxF.Day.AddDays(1)), ("EUR", FxF.Day) })
        {
            var p = (await svc.ProposeAsync(FxF.Co, FxF.Maker, cur, FxRateKind.Closing, 50m, day, src.Id, null, "ev", null, default)).Rate!;
            Assert.True((await svc.ConfirmAsync(FxF.Co, p.Id, FxF.Checker, true, null, default)).Ok);
        }
    }

    [Fact]
    public async Task Link_rule_spot_needs_a_matching_posting_rate_closing_must_not_have_one()
    {
        var (store, svc, src) = await Arrange(q6Open: true);
        var spot = (await svc.ProposeAsync(FxF.Co, FxF.Maker, "USD", FxRateKind.Spot, 50m, FxF.Day, src.Id, null, "ev", null, default)).Rate!;
        Assert.Equal(FxRateCodes.LinkRule, (await svc.ConfirmAsync(FxF.Co, spot.Id, FxF.Checker, true, null, default)).Code);
        Assert.Equal("linked_posting_rate_must_match", (await svc.ConfirmAsync(FxF.Co, spot.Id, FxF.Checker, true, 5, default)).Code);
        store.AddPostingRate(5, "USD", 50m, FxF.Day);
        Assert.True((await svc.ConfirmAsync(FxF.Co, spot.Id, FxF.Checker, true, 5, default)).Ok);
        var closing = (await svc.ProposeAsync(FxF.Co, FxF.Maker, "USD", FxRateKind.Closing, 50m, FxF.Day, src.Id, null, "ev", null, default)).Rate!;
        Assert.Equal(FxRateCodes.LinkRule, (await svc.ConfirmAsync(FxF.Co, closing.Id, FxF.Checker, true, 5, default)).Code);
    }

    [Fact]
    public async Task Posting_rate_link_is_unique()
    {
        var (store, svc, src) = await Arrange(q6Open: true);
        store.AddPostingRate(5, "USD", 50m, FxF.Day);
        var a = (await svc.ProposeAsync(FxF.Co, FxF.Maker, "USD", FxRateKind.Spot, 50m, FxF.Day, src.Id, null, "ev", null, default)).Rate!;
        Assert.True((await svc.ConfirmAsync(FxF.Co, a.Id, FxF.Checker, true, 5, default)).Ok);
    }

    [Fact]
    public async Task Reject_needs_note_independent_decider_and_is_final()
    {
        var (_, svc, src) = await Arrange();
        var p = (await svc.ProposeAsync(FxF.Co, FxF.Maker, "USD", FxRateKind.Closing, 50m, FxF.Day, src.Id, null, "ev", null, default)).Rate!;
        Assert.Equal(FxRateCodes.DecisionNoteRequired, (await svc.RejectAsync(FxF.Co, p.Id, FxF.Checker, true, null, default)).Code);
        Assert.Equal(FxRateCodes.DecisionNoteRequired, (await svc.RejectAsync(FxF.Co, p.Id, FxF.Checker, true, new string('x', 501), default)).Code);
        Assert.Equal(FxRateCodes.SelfDecision, (await svc.RejectAsync(FxF.Co, p.Id, FxF.Maker, true, "no", default)).Code);
        Assert.Equal(FxRateCodes.NotPermitted, (await svc.RejectAsync(FxF.Co, p.Id, FxF.Checker, false, "no", default)).Code);
        var r = await svc.RejectAsync(FxF.Co, p.Id, FxF.Checker, true, "wrong source", default);
        Assert.Equal(FxRateStatus.Rejected, r.Rate!.Status);
        Assert.Equal(FxRateCodes.NotProposed, (await svc.ConfirmAsync(FxF.Co, p.Id, FxF.Checker, true, null, default)).Code);
    }

    [Fact]
    public async Task Store_guard_refuses_illegal_updates()
    {
        var (store, svc, src) = await Arrange();
        var p = (await svc.ProposeAsync(FxF.Co, FxF.Maker, "USD", FxRateKind.Closing, 50m, FxF.Day, src.Id, null, "ev", null, default)).Rate!;
        await Assert.ThrowsAsync<FxRuleViolationException>(() => store.UpdateAsync(p with { Rate = 99m, Status = FxRateStatus.Confirmed, DecidedBy = FxF.Checker, DecidedAtUtc = FxF.T0, Revision = 2 }, default));   // content frozen
        await Assert.ThrowsAsync<FxRuleViolationException>(() => store.UpdateAsync(p with { Status = FxRateStatus.Confirmed, DecidedBy = FxF.Checker, DecidedAtUtc = FxF.T0, Revision = 3 }, default));   // revision +1
        await Assert.ThrowsAsync<FxRuleViolationException>(() => store.UpdateAsync(p with { Status = FxRateStatus.Superseded, DecidedBy = FxF.Checker, DecidedAtUtc = FxF.T0, SupersededBy = Guid.NewGuid(), Revision = 2 }, default));   // 1 to 3
        await Assert.ThrowsAsync<FxRuleViolationException>(() => store.UpdateAsync(p with { Status = FxRateStatus.Confirmed, DecidedBy = FxF.Maker, DecidedAtUtc = FxF.T0, Revision = 2 }, default));   // self
        await Assert.ThrowsAsync<FxRuleViolationException>(() => store.UpdateAsync(p with { Status = FxRateStatus.Confirmed, DecidedBy = FxF.Checker, DecidedAtUtc = FxF.T0.AddDays(5), Revision = 2 }, default));   // future
        await Assert.ThrowsAsync<FxRuleViolationException>(() => store.UpdateAsync(p with { Status = FxRateStatus.Confirmed, DecidedBy = FxF.Checker, DecidedAtUtc = FxF.T0.AddHours(-1), Revision = 2 }, default));   // before entry
        Assert.Throws<FxRuleViolationException>(() => store.Delete(p.Id));
        Assert.Equal(FxRateStatus.Proposed, (await store.GetAsync(FxF.Co, p.Id, default))!.Status);
    }

    [Fact]
    public async Task Decided_evidence_never_changes_and_confirmed_cannot_return_to_proposed()
    {
        var (store, svc, src) = await Arrange();
        var p = (await svc.ProposeAsync(FxF.Co, FxF.Maker, "USD", FxRateKind.Closing, 50m, FxF.Day, src.Id, null, "ev", null, default)).Rate!;
        var c = (await svc.ConfirmAsync(FxF.Co, p.Id, FxF.Checker, true, null, default)).Rate!;
        await Assert.ThrowsAsync<FxRuleViolationException>(() => store.UpdateAsync(c with { Status = FxRateStatus.Proposed, DecidedBy = null, DecidedAtUtc = null, Revision = 3 }, default));
        await Assert.ThrowsAsync<FxRuleViolationException>(() => store.UpdateAsync(c with { Status = FxRateStatus.Rejected, DecisionNote = "x", Revision = 3 }, default));
    }
}
