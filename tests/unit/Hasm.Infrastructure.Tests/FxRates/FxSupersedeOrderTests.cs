using Hasm.Infrastructure.Ledger.Fx;
using Hasm.Infrastructure.Ledger.FxRates;
using Xunit;

namespace Hasm.Infrastructure.Tests.FxRates;

public sealed class FxSupersedeOrderTests
{
    private static async Task<(InMemoryFxRateRecordStore store, FxRateSupersedeService sup, FxRateRecord old, FxRateRecord nw)> Arrange()
    {
        var store = new InMemoryFxRateRecordStore(() => FxF.T0.AddHours(1));
        var src = FxF.Source(); await store.AddSourceAsync(src, default);
        var dec = new FxRateDecisionService(store);
        var o = (await dec.ProposeAsync(FxF.Co, FxF.Maker, "USD", FxRateKind.Closing, 50m, FxF.Day, src.Id, null, "ev", null, default)).Rate!;
        var oc = (await dec.ConfirmAsync(FxF.Co, o.Id, FxF.Checker, true, null, default)).Rate!;
        var n = (await dec.ProposeAsync(FxF.Co, FxF.Maker, "USD", FxRateKind.Closing, 51m, FxF.Day, src.Id, null, "ev2", null, default)).Rate!;
        return (store, new FxRateSupersedeService(store), oc, n);
    }

    [Fact]
    public async Task Supersede_is_old_two_to_three_then_new_one_to_two_atomically()
    {
        var (store, sup, o, n) = await Arrange();
        var r = await sup.SupersedeAsync(FxF.Co, o.Id, n.Id, FxF.Checker, true, null, default);
        Assert.True(r.Ok, r.Code);
        var oo = (await store.GetAsync(FxF.Co, o.Id, default))!; var nn = (await store.GetAsync(FxF.Co, n.Id, default))!;
        Assert.Equal(FxRateStatus.Superseded, oo.Status); Assert.Equal(n.Id, oo.SupersededBy);
        Assert.Equal(FxRateStatus.Confirmed, nn.Status);
        Assert.Equal(o.DecidedBy, oo.DecidedBy);   // old evidence untouched
    }

    [Fact]
    public async Task Confirming_the_new_rate_first_is_refused_by_the_unique_confirmed_rule()
    {
        var (store, _, o, n) = await Arrange();
        var dec = new FxRateDecisionService(store);
        Assert.Equal(FxRateCodes.DuplicateConfirmed, (await dec.ConfirmAsync(FxF.Co, n.Id, FxF.Checker, true, null, default)).Code);
    }

    [Fact]
    public async Task A_rate_cannot_supersede_itself()
    {
        var (_, sup, o, _) = await Arrange();
        Assert.Equal(FxRateCodes.SupersedeSelf, (await sup.SupersedeAsync(FxF.Co, o.Id, o.Id, FxF.Checker, true, null, default)).Code);
    }

    [Fact]
    public async Task Currency_kind_or_date_mismatch_is_refused_and_nothing_changes()
    {
        var (store, sup, o, _) = await Arrange();
        var src = (await store.GetAsync(FxF.Co, o.Id, default))!.SourceId;
        foreach (var other in new[] { FxF.Proposal(FxRateKind.Closing, src, "EUR"), FxF.Proposal(FxRateKind.Closing, src, "USD", 52m, FxF.Day.AddDays(1)), FxF.Proposal(FxRateKind.Estimated) with { CurrencyCode = "USD" } })
        {
            await store.AddAsync(other, default);
            Assert.Equal(FxRateCodes.SupersedeInvalid, (await sup.SupersedeAsync(FxF.Co, o.Id, other.Id, FxF.Checker, true, null, default)).Code);
        }
        Assert.Equal(FxRateStatus.Confirmed, (await store.GetAsync(FxF.Co, o.Id, default))!.Status);
    }

    [Fact]
    public async Task Superseding_needs_a_confirmed_old_rate_and_a_proposed_new_one()
    {
        var (store, sup, o, n) = await Arrange();
        Assert.Equal(FxRateCodes.SupersedeInvalid, (await sup.SupersedeAsync(FxF.Co, n.Id, o.Id, FxF.Checker, true, null, default)).Code);
        Assert.Equal(FxRateCodes.RateNotFound, (await sup.SupersedeAsync(FxF.Co, o.Id, Guid.NewGuid(), FxF.Checker, true, null, default)).Code);
        Assert.Equal(FxRateCodes.RateNotFound, (await sup.SupersedeAsync(Guid.NewGuid(), o.Id, n.Id, FxF.Checker, true, null, default)).Code);
        Assert.True((await sup.SupersedeAsync(FxF.Co, o.Id, n.Id, FxF.Checker, true, null, default)).Ok);
        Assert.Equal(FxRateCodes.SupersedeInvalid, (await sup.SupersedeAsync(FxF.Co, o.Id, n.Id, FxF.Checker, true, null, default)).Code);
    }

    [Fact]
    public async Task Maker_checker_and_permission_apply_to_the_new_rate()
    {
        var (_, sup, o, n) = await Arrange();
        Assert.Equal(FxRateCodes.SelfDecision, (await sup.SupersedeAsync(FxF.Co, o.Id, n.Id, FxF.Maker, true, null, default)).Code);
        Assert.Equal(FxRateCodes.NotPermitted, (await sup.SupersedeAsync(FxF.Co, o.Id, n.Id, FxF.Checker, false, null, default)).Code);
    }

    [Fact]
    public async Task Failure_in_the_second_step_rolls_back_the_first()
    {
        // link on a closing rate violates the link rule at step 2: the old 2 to 3 must be rolled back
        var (store, sup, o, n) = await Arrange();
        var r = await sup.SupersedeAsync(FxF.Co, o.Id, n.Id, FxF.Checker, true, 99, default);
        Assert.Equal(FxRateCodes.LinkRule, r.Code);
        Assert.Equal(FxRateStatus.Confirmed, (await store.GetAsync(FxF.Co, o.Id, default))!.Status);
        Assert.Equal(FxRateStatus.Proposed, (await store.GetAsync(FxF.Co, n.Id, default))!.Status);
    }

    [Fact]
    public async Task Deferred_check_rejects_a_superseded_rate_whose_superseding_rate_is_not_confirmed()
    {
        var (store, _, o, n) = await Arrange();
        await Assert.ThrowsAsync<FxRuleViolationException>(() => store.InTransactionAsync(async () =>
        {
            await store.UpdateAsync(o with { Status = FxRateStatus.Superseded, SupersededBy = n.Id, Revision = o.Revision + 1 }, default);
            return 0;   // new rate never confirmed: commit check fails
        }, default));
        Assert.Equal(FxRateStatus.Confirmed, (await store.GetAsync(FxF.Co, o.Id, default))!.Status);
    }
}
