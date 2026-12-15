using Hasm.Infrastructure.Ledger.Fx;
using Hasm.Infrastructure.Ledger.FxRates;
using Xunit;

namespace Hasm.Infrastructure.Tests.FxRates;

internal static class FxF
{
    public static readonly Guid Co = Guid.Parse("00000000-0000-0000-0000-0000000000c1");
    public static readonly Guid Maker = Guid.Parse("00000000-0000-0000-0000-00000000000a");
    public static readonly Guid Checker = Guid.Parse("00000000-0000-0000-0000-00000000000b");
    public static readonly DateOnly Day = new(2026, 12, 31);
    public static readonly DateTimeOffset T0 = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);

    public static FxRateSource Source(string code = "CBE", Guid? id = null) =>
        new(id ?? Guid.NewGuid(), code, "ar", "en", null, true, 1, Maker, T0, T0);

    public static FxRateRecord Proposal(FxRateKind kind = FxRateKind.Closing, Guid? source = null, string cur = "USD", decimal rate = 50m, DateOnly? day = null) =>
        new(Guid.NewGuid(), Co, cur, kind, rate, day ?? Day, kind == FxRateKind.Estimated ? null : source, null, "ev-1", kind == FxRateKind.Estimated ? "note" : null,
            Maker, T0, FxRateStatus.Proposed, null, null, null, null, null, 1);
}

public sealed class FxRateSourceModelTests
{
    [Theory]
    [InlineData("CBE", true)]
    [InlineData("A.b", false)]
    [InlineData("", false)]
    [InlineData("-X", false)]
    [InlineData("A1234567890123456789012345678901", false)]
    public void Source_code_pattern(string code, bool ok) =>
        Assert.Equal(ok, FxRateSourceRules.ValidateSource(new(code, "ar", "en", null)) is null);

    [Fact]
    public void Source_names_must_be_trimmed_and_bounded()
    {
        Assert.Equal(FxRateCodes.SourceNameInvalid, FxRateSourceRules.ValidateSource(new("CBE", " ar", "en", null)));
        Assert.Equal(FxRateCodes.SourceNameInvalid, FxRateSourceRules.ValidateSource(new("CBE", "ar", new string('x', 121), null)));
        Assert.Equal(FxRateCodes.SourceDescriptionInvalid, FxRateSourceRules.ValidateSource(new("CBE", "ar", "en", "")));
    }

    [Fact]
    public void Kind_table_has_three_rows_with_the_register_semantics()
    {
        Assert.Equal(3, FxRateKindTable.All.Count);
        Assert.True(FxRateKindTable.Find(FxRateKind.Spot)!.FeedsPostingRate);
        Assert.False(FxRateKindTable.Find(FxRateKind.Closing)!.FeedsPostingRate);
        Assert.True(FxRateKindTable.Find(FxRateKind.Estimated)!.IsEstimate);
        Assert.Null(FxRateKindTable.Find((FxRateKind)9));
    }

    [Fact]
    public void Observed_rate_needs_source_and_evidence_estimated_needs_note_and_evidence()
    {
        Assert.Equal(FxRateCodes.ObservedNeedsSourceAndEvidence, FxRateSourceRules.ValidateProposal(FxF.Proposal(FxRateKind.Closing)));
        Assert.Null(FxRateSourceRules.ValidateProposal(FxF.Proposal(FxRateKind.Closing, Guid.NewGuid())));
        Assert.Null(FxRateSourceRules.ValidateProposal(FxF.Proposal(FxRateKind.Estimated)));
        Assert.Equal(FxRateCodes.EstimatedNeedsNoteAndEvidence, FxRateSourceRules.ValidateProposal(FxF.Proposal(FxRateKind.Estimated) with { EstimateNote = null }));
        Assert.Equal(FxRateCodes.ObservedNeedsSourceAndEvidence, FxRateSourceRules.ValidateProposal(FxF.Proposal(FxRateKind.Spot, Guid.NewGuid()) with { EstimateNote = "n" }));
    }

    [Theory]
    [InlineData("usd")]
    [InlineData("US")]
    [InlineData("US1")]
    public void Currency_is_three_capitals(string cur) =>
        Assert.Equal(FxRateCodes.CurrencyInvalid, FxRateSourceRules.ValidateProposal(FxF.Proposal(FxRateKind.Estimated, null, cur)));

    [Fact]
    public void Rate_must_be_positive_and_kind_known()
    {
        Assert.Equal(FxRateCodes.RateInvalid, FxRateSourceRules.ValidateProposal(FxF.Proposal(FxRateKind.Estimated, null, "USD", 0m)));
        Assert.Equal(FxRateCodes.KindInvalid, FxRateSourceRules.ValidateProposal(FxF.Proposal(FxRateKind.Estimated) with { Kind = (FxRateKind)7 }));
    }

    [Fact]
    public void Proposal_must_start_proposed_at_revision_one()
    {
        Assert.Equal(FxRateCodes.NotProposed, FxRateSourceRules.ValidateProposal(FxF.Proposal(FxRateKind.Estimated) with { Revision = 2 }));
        Assert.Equal(FxRateCodes.NotProposed, FxRateSourceRules.ValidateProposal(FxF.Proposal(FxRateKind.Estimated) with { Status = FxRateStatus.Confirmed }));
    }

    [Fact]
    public async Task Source_store_unique_code_never_deleted()
    {
        var s = new InMemoryFxRateRecordStore();
        Assert.True(await s.AddSourceAsync(FxF.Source(), default));
        Assert.False(await s.AddSourceAsync(FxF.Source(), default));
        Assert.Throws<FxRuleViolationException>(() => s.Delete(Guid.NewGuid()));
        await Assert.ThrowsAsync<FxRuleViolationException>(() => s.AddSourceAsync(FxF.Source("bad code"), default));
    }

    [Fact]
    public void Classification_is_written_once_and_needs_an_independent_approver()
    {
        var log = new InMemoryFxClassificationLog();
        var acc = Guid.NewGuid();
        var row = new FxClassificationRow(acc, FxF.Day, FxClassificationValue.Monetary, "basis", FxF.Maker, FxF.Checker, FxF.T0);
        Assert.True(log.TryAdd(row));
        Assert.False(log.TryAdd(row with { Class = FxClassificationValue.NonMonetary }));
        Assert.Equal(FxClassificationValue.Monetary, log.Effective(acc, FxF.Day)!.Class);
        Assert.Null(log.Effective(acc, FxF.Day.AddDays(-1)));
        Assert.Throws<FxRuleViolationException>(() => log.Update(acc, FxF.Day));
        Assert.Throws<FxRuleViolationException>(() => log.Delete(acc, FxF.Day));
        Assert.Throws<FxRuleViolationException>(() => log.TryAdd(row with { EffectiveFrom = FxF.Day.AddDays(1), ApprovedBy = FxF.Maker }));
        Assert.Throws<FxRuleViolationException>(() => log.TryAdd(row with { EffectiveFrom = FxF.Day.AddDays(2), Class = (FxClassificationValue)3 }));
        Assert.Throws<FxRuleViolationException>(() => log.TryAdd(row with { EffectiveFrom = FxF.Day.AddDays(3), Basis = "" }));
    }

    [Fact]
    public void A_later_row_supersedes_by_date_without_changing_the_old_one()
    {
        var log = new InMemoryFxClassificationLog();
        var acc = Guid.NewGuid();
        log.TryAdd(new(acc, FxF.Day, FxClassificationValue.Monetary, "b", FxF.Maker, FxF.Checker, FxF.T0));
        log.TryAdd(new(acc, FxF.Day.AddDays(30), FxClassificationValue.NonMonetary, "b", FxF.Maker, FxF.Checker, FxF.T0));
        Assert.Equal(FxClassificationValue.Monetary, log.Effective(acc, FxF.Day.AddDays(29))!.Class);
        Assert.Equal(FxClassificationValue.NonMonetary, log.Effective(acc, FxF.Day.AddDays(30))!.Class);
    }
}
