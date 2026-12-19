using Hasm.Infrastructure.Ledger.Fx;
using Hasm.Infrastructure.Ledger.FxRates;
using Xunit;

namespace Hasm.Infrastructure.Tests.FxRates;

public sealed class FxQ6RefusalTests
{
    private sealed class Registry(bool value) : IFxQ6CodeRegistry { public bool IsRegistered(FxQ6Action a) => value; }

    [Theory]
    [InlineData(FxQ6Action.ClassificationApprove, FxQ6Codes.ClassificationApprovalNotEnabled)]
    [InlineData(FxQ6Action.SpotRateConfirm, FxQ6Codes.SpotConfirmationNotEnabled)]
    [InlineData(FxQ6Action.EstimatedRateConfirm, FxQ6Codes.EstimatedConfirmationNotEnabled)]
    public void Unregistered_codes_refuse_even_when_the_caller_claims_the_permission(FxQ6Action a, string code)
    {
        Assert.Equal(code, FxQ6Refusal.Check(UnregisteredFxQ6CodeRegistry.Instance, a, true));
        Assert.Equal(code, FxQ6Refusal.Check(null, a, true));
    }

    [Fact]
    public void A_registered_code_alone_is_not_enough_the_caller_must_hold_it()
    {
        Assert.NotNull(FxQ6Refusal.Check(new Registry(true), FxQ6Action.SpotRateConfirm, false));
        Assert.Null(FxQ6Refusal.Check(new Registry(true), FxQ6Action.SpotRateConfirm, true));
    }

    [Fact]
    public void Undefined_action_is_refused() => Assert.NotNull(FxQ6Refusal.Check(new Registry(true), (FxQ6Action)99, false));

    [Fact]
    public void Only_spot_and_estimated_are_gated()
    {
        Assert.Equal(FxQ6Action.SpotRateConfirm, FxQ6Refusal.ActionForConfirm(FxRateKind.Spot));
        Assert.Equal(FxQ6Action.EstimatedRateConfirm, FxQ6Refusal.ActionForConfirm(FxRateKind.Estimated));
        Assert.Null(FxQ6Refusal.ActionForConfirm(FxRateKind.Closing));
    }

    [Theory]
    [InlineData(FxRateKind.Spot, FxQ6Codes.SpotConfirmationNotEnabled)]
    [InlineData(FxRateKind.Estimated, FxQ6Codes.EstimatedConfirmationNotEnabled)]
    public async Task Default_service_refuses_confirmation_and_writes_nothing(FxRateKind kind, string code)
    {
        var store = new InMemoryFxRateRecordStore(() => FxF.T0);
        var src = FxF.Source(); await store.AddSourceAsync(src, default);
        var svc = new FxRateDecisionService(store);
        var p = await svc.ProposeAsync(FxF.Co, FxF.Maker, "USD", kind, 50m, FxF.Day, kind == FxRateKind.Estimated ? null : src.Id, null, "ev", kind == FxRateKind.Estimated ? "n" : null, default);
        Assert.True(p.Ok, p.Code);
        var r = await svc.ConfirmAsync(FxF.Co, p.Rate!.Id, FxF.Checker, true, null, default);
        Assert.Equal(code, r.Code);
        Assert.Equal(FxRateStatus.Proposed, (await store.GetAsync(FxF.Co, p.Rate.Id, default))!.Status);
    }

    [Fact]
    public async Task Supersede_confirmation_of_a_spot_rate_is_also_refused_atomically()
    {
        var store = new InMemoryFxRateRecordStore(() => FxF.T0);
        var src = FxF.Source(); await store.AddSourceAsync(src, default);
        var oldRate = FxF.Proposal(FxRateKind.Spot, src.Id);
        await store.AddAsync(oldRate, default);
        store.AddPostingRate(7, "USD", 50m, FxF.Day);
        await store.UpdateAsync(oldRate with { Status = FxRateStatus.Confirmed, DecidedBy = FxF.Checker, DecidedAtUtc = FxF.T0, PostingRateLink = 7, Revision = 2 }, default);
        var nw = FxF.Proposal(FxRateKind.Spot, src.Id, "USD", 51m);
        await store.AddAsync(nw, default);
        var res = await new FxRateSupersedeService(store).SupersedeAsync(FxF.Co, oldRate.Id, nw.Id, FxF.Checker, true, 8, default);
        Assert.Equal(FxQ6Codes.SpotConfirmationNotEnabled, res.Code);
        Assert.Equal(FxRateStatus.Confirmed, (await store.GetAsync(FxF.Co, oldRate.Id, default))!.Status);
        Assert.Equal(FxRateStatus.Proposed, (await store.GetAsync(FxF.Co, nw.Id, default))!.Status);
    }

    [Fact]
    public async Task Closing_confirmation_is_not_q6_gated_but_needs_its_own_permission()
    {
        var store = new InMemoryFxRateRecordStore(() => FxF.T0);
        var src = FxF.Source(); await store.AddSourceAsync(src, default);
        var svc = new FxRateDecisionService(store);
        var p = await svc.ProposeAsync(FxF.Co, FxF.Maker, "USD", FxRateKind.Closing, 50m, FxF.Day, src.Id, null, "ev", null, default);
        Assert.Equal(FxRateCodes.NotPermitted, (await svc.ConfirmAsync(FxF.Co, p.Rate!.Id, FxF.Checker, false, null, default)).Code);
        Assert.True((await svc.ConfirmAsync(FxF.Co, p.Rate.Id, FxF.Checker, true, null, default)).Ok);
    }
}
