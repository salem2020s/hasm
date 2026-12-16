using Hasm.Infrastructure.Ledger.Fx;
using Hasm.Infrastructure.Ledger.FxRates;

namespace Hasm.Infrastructure.Tests.FxRates;

/// <summary>M-FX-04: classification read and decision service over the write-once log. No PostgreSQL claim (N-1).</summary>
public class MasterFxClassificationFlowTests
{
    private sealed class OpenRegistry : IFxQ6CodeRegistry { public bool IsRegistered(FxQ6Action a) => true; }

    private static readonly Guid Acc = Guid.NewGuid(), Maker = Guid.NewGuid(), Checker = Guid.NewGuid();
    private static readonly DateOnly D = new(2026, 12, 31);
    private readonly InMemoryFxClassificationStore _store = new();

    private MasterFxClassificationService Closed() => new(_store);
    private sealed class Holder(bool yes) : IFxApprovalCodeHolder { public Task<bool> HoldsAsync(Guid a, FxQ6Action x, CancellationToken ct) => Task.FromResult(yes); }
    private MasterFxClassificationService Open() => new(_store, new OpenRegistry(), new Holder(true));
    private static FxClassificationRow Row(FxClassificationValue c, DateOnly? from = null, Guid? approver = null, string basis = "reviewed by finance") =>
        new(Acc, from ?? new DateOnly(2026, 1, 1), c, basis, Maker, approver ?? Checker, DateTimeOffset.UnixEpoch);

    [Fact] public async Task Unclassified_input_is_refused_and_the_display_name_is_never_read()
    {
        var r = await Closed().ClassifyAsync(Acc, D, new FxAccountFacts(DisplayName: "Customer advances - receivable cash bank"), default);
        Assert.False(r.Ok); Assert.Equal(FxMonetaryClassificationDeriver.Unclassified, r.Code);
        Assert.False((await Closed().ClassifyAsync(Acc, D, null, default)).Ok);
        Assert.False((await Closed().ClassifyAsync(Guid.Empty, D, new FxAccountFacts(IsReceivableOrPayable: true), default)).Ok);
    }

    [Fact] public async Task Contractual_facts_classify_and_an_advance_follows_the_approved_contract_as_non_monetary()
    {
        Assert.Equal(FxAccountClass.Monetary, (await Closed().ClassifyAsync(Acc, D, new FxAccountFacts(IsReceivableOrPayable: true), default)).Class);
        Assert.Equal(FxAccountClass.Monetary, (await Closed().ClassifyAsync(Acc, D, new FxAccountFacts(IsForeignCashOrBank: true), default)).Class);
        var adv = await Closed().ClassifyAsync(Acc, D, new FxAccountFacts(IsReceivableOrPayable: true, IsAdvanceForGoodsOrServices: true), default);
        Assert.Equal(FxAccountClass.NonMonetary, adv.Class); Assert.Equal("advance_for_goods", adv.Basis);
    }

    [Fact] public async Task Approval_is_closed_without_the_registered_code_before_any_write()
    {
        var closed = await new MasterFxClassificationService(_store, null, new Holder(true)).RecordAsync(Checker, Row(FxClassificationValue.Monetary), default);   // even a holder that says yes: the registry decides first
        Assert.False(closed.Ok); Assert.Equal(FxQ6Codes.ClassificationApprovalNotEnabled, closed.Code); Assert.Equal(0, _store.Log.Count);
        var noCode = await new MasterFxClassificationService(_store, new OpenRegistry(), new Holder(false)).RecordAsync(Checker, Row(FxClassificationValue.Monetary), default);   // registered but not held
        Assert.Equal(FxQ6Codes.ClassificationApprovalNotEnabled, noCode.Code); Assert.Equal(0, _store.Log.Count);
    }

    [Fact] public async Task A_caller_cannot_assert_authority_no_holder_anonymous_actor_or_a_different_approver_is_refused()
    {
        var noHolder = await new MasterFxClassificationService(_store, new OpenRegistry()).RecordAsync(Checker, Row(FxClassificationValue.Monetary), default);
        Assert.Equal(FxQ6Codes.ClassificationApprovalNotEnabled, noHolder.Code);
        Assert.Equal(FxQ6Codes.ClassificationApprovalNotEnabled, (await Open().RecordAsync(Guid.Empty, Row(FxClassificationValue.Monetary), default)).Code);
        Assert.Equal(MasterFxClassificationService.ActorNotApprover, (await Open().RecordAsync(Guid.NewGuid(), Row(FxClassificationValue.Monetary), default)).Code);   // holds the code but is not the named approver
        Assert.Equal(0, _store.Log.Count);
    }

    [Fact] public async Task With_the_code_a_row_is_written_once_with_an_independent_approver_and_a_basis()
    {
        Assert.True((await Open().RecordAsync(Checker, Row(FxClassificationValue.NonMonetary), default)).Ok);
        Assert.Equal(FxRateCodes.ClassificationExists, (await Open().RecordAsync(Checker, Row(FxClassificationValue.Monetary), default)).Code);   // same account and date: never changed
        Assert.Equal(FxRateCodes.ClassificationSelfApproval, (await Open().RecordAsync(Maker, Row(FxClassificationValue.Monetary, new DateOnly(2027, 1, 1), Maker), default)).Code);
        Assert.Equal(FxRateCodes.ClassificationInvalid, (await Open().RecordAsync(Checker, Row(FxClassificationValue.Monetary, new DateOnly(2027, 1, 1), basis: " "), default)).Code);
        Assert.Equal(FxRateCodes.ClassificationInvalid, (await Open().RecordAsync(Checker, Row(FxClassificationValue.Monetary) with { AccountId = Guid.Empty }, default)).Code);
        Assert.Equal(1, _store.Log.Count);
    }

    [Fact] public async Task A_stored_row_is_in_force_from_its_date_and_a_change_is_a_later_row()
    {
        await Open().RecordAsync(Checker, Row(FxClassificationValue.Monetary, new DateOnly(2026, 1, 1)), default);
        await Open().RecordAsync(Checker, Row(FxClassificationValue.NonMonetary, new DateOnly(2026, 7, 1)), default);
        var s = Closed();
        Assert.Equal("stored_approved", (await s.ClassifyAsync(Acc, new DateOnly(2026, 3, 1), null, default)).Basis);
        Assert.Equal(FxAccountClass.Monetary, (await s.ClassifyAsync(Acc, new DateOnly(2026, 3, 1), null, default)).Class);
        Assert.Equal(FxAccountClass.NonMonetary, (await s.ClassifyAsync(Acc, new DateOnly(2026, 8, 1), null, default)).Class);
        Assert.False((await s.ClassifyAsync(Acc, new DateOnly(2025, 12, 31), null, default)).Ok);   // before the first row: unclassified
        Assert.Throws<FxRuleViolationException>(() => _store.Log.Update(Acc, new DateOnly(2026, 1, 1)));
    }

    [Fact] public async Task A_stored_class_that_contradicts_the_contractual_facts_is_refused()
    {
        await Open().RecordAsync(Checker, Row(FxClassificationValue.Monetary), default);
        var r =await Closed().ClassifyAsync(Acc, D, new FxAccountFacts(IsAdvanceForGoodsOrServices: true), default);
        Assert.False(r.Ok); Assert.Equal(MasterFxClassificationService.Conflict, r.Code);
        Assert.True((await Closed().ClassifyAsync(Acc, D, new FxAccountFacts(IsReceivableOrPayable: true), default)).Ok);   // agreeing facts are fine
    }
}
