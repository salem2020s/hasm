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
    private MasterFxClassificationService Open() => new(_store, new OpenRegistry());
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
        var closed = await Closed().RecordAsync(Row(FxClassificationValue.Monetary), true, default);   // the caller says it holds the code; the registry decides first
        Assert.False(closed.Ok); Assert.Equal(FxQ6Codes.ClassificationApprovalNotEnabled, closed.Code); Assert.Equal(0, _store.Log.Count);
        var noCode = await Open().RecordAsync(Row(FxClassificationValue.Monetary), false, default);   // registered but not held
        Assert.Equal(FxQ6Codes.ClassificationApprovalNotEnabled, noCode.Code); Assert.Equal(0, _store.Log.Count);
    }

    [Fact] public async Task With_the_code_a_row_is_written_once_with_an_independent_approver_and_a_basis()
    {
        Assert.True((await Open().RecordAsync(Row(FxClassificationValue.NonMonetary), true, default)).Ok);
        Assert.Equal(FxRateCodes.ClassificationExists, (await Open().RecordAsync(Row(FxClassificationValue.Monetary), true, default)).Code);   // same account and date: never changed
        Assert.Equal(FxRateCodes.ClassificationSelfApproval, (await Open().RecordAsync(Row(FxClassificationValue.Monetary, new DateOnly(2027, 1, 1), Maker), true, default)).Code);
        Assert.Equal(FxRateCodes.ClassificationInvalid, (await Open().RecordAsync(Row(FxClassificationValue.Monetary, new DateOnly(2027, 1, 1), basis: " "), true, default)).Code);
        Assert.Equal(FxRateCodes.ClassificationInvalid, (await Open().RecordAsync(Row(FxClassificationValue.Monetary) with { AccountId = Guid.Empty }, true, default)).Code);
        Assert.Equal(1, _store.Log.Count);
    }

    [Fact] public async Task A_stored_row_is_in_force_from_its_date_and_a_change_is_a_later_row()
    {
        await Open().RecordAsync(Row(FxClassificationValue.Monetary, new DateOnly(2026, 1, 1)), true, default);
        await Open().RecordAsync(Row(FxClassificationValue.NonMonetary, new DateOnly(2026, 7, 1)), true, default);
        var s = Closed();
        Assert.Equal("stored_approved", (await s.ClassifyAsync(Acc, new DateOnly(2026, 3, 1), null, default)).Basis);
        Assert.Equal(FxAccountClass.Monetary, (await s.ClassifyAsync(Acc, new DateOnly(2026, 3, 1), null, default)).Class);
        Assert.Equal(FxAccountClass.NonMonetary, (await s.ClassifyAsync(Acc, new DateOnly(2026, 8, 1), null, default)).Class);
        Assert.False((await s.ClassifyAsync(Acc, new DateOnly(2025, 12, 31), null, default)).Ok);   // before the first row: unclassified
        Assert.Throws<FxRuleViolationException>(() => _store.Log.Update(Acc, new DateOnly(2026, 1, 1)));
    }

    [Fact] public async Task A_stored_class_that_contradicts_the_contractual_facts_is_refused()
    {
        await Open().RecordAsync(Row(FxClassificationValue.Monetary), true, default);
        var r = await Closed().ClassifyAsync(Acc, D, new FxAccountFacts(IsAdvanceForGoodsOrServices: true), default);
        Assert.False(r.Ok); Assert.Equal(MasterFxClassificationService.Conflict, r.Code);
        Assert.True((await Closed().ClassifyAsync(Acc, D, new FxAccountFacts(IsReceivableOrPayable: true), default)).Ok);   // agreeing facts are fine
    }
}
