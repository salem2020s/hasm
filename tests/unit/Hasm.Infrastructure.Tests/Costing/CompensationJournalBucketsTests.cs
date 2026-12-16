using Hasm.Infrastructure.Costing;

namespace Hasm.Infrastructure.Tests.Costing;

/// <summary>Phase 3.8D workstream CI: the pure grouping of approved compensation lines into journals (ONE per affected original posting, ruling CI-Q2) and the line-equality check made before commit. No database.</summary>
public class CompensationJournalBucketsTests
{
    private static readonly Guid Plan = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Cogs = Guid.NewGuid(), Inv = Guid.NewGuid(), B1 = Guid.NewGuid(), B2 = Guid.NewGuid(), P1 = Guid.NewGuid(), P2 = Guid.NewGuid();
    private static CompensationLine Dr(Guid posting, string date, Guid? period, Guid branch, decimal v) => new(posting, DateOnly.Parse(date), period, branch, Cogs, v, 0m);
    private static CompensationLine Cr(Guid posting, string date, Guid? period, Guid branch, decimal v) => new(posting, DateOnly.Parse(date), period, branch, Inv, 0m, v);

    [Fact]
    public void No_lines_give_no_bucket() => Assert.Empty(CompensationJournalBuckets.Group(Plan, []));

    [Fact]
    public void One_journal_per_original_posting_in_date_order_even_on_the_same_date_with_system_source_keys()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), c = Guid.NewGuid();
        var lines = new[] { Dr(a, "2026-04-05", P2, B1, 8m), Cr(a, "2026-04-05", P2, B1, 8m), Dr(b, "2026-03-12", P1, B1, 20m), Cr(b, "2026-03-12", P1, B1, 20m), Dr(c, "2026-03-12", P1, B1, 5m), Cr(c, "2026-03-12", P1, B1, 5m) };
        var buckets = CompensationJournalBuckets.Group(Plan, lines);
        Assert.Equal([b, c, a], buckets.Select(x => x.PostingId));                       // date, then plan order: the two postings of one date stay two journals
        Assert.Equal([1, 2, 3], buckets.Select(x => x.BucketNo));
        Assert.All(buckets, x => Assert.Equal(2, x.Lines.Length));
        Assert.Equal([$"stock-compensation:{Plan:D}:1", $"stock-compensation:{Plan:D}:2", $"stock-compensation:{Plan:D}:3"], buckets.Select(x => x.SourceKey));
        Assert.All(buckets, x => Assert.True(x.SourceKey.Length <= 100));
        Assert.Equal(buckets.Select(x => x.SourceKey), CompensationJournalBuckets.Group(Plan, lines).Select(x => x.SourceKey));   // deterministic
    }

    [Fact]
    public void Multi_date_and_multi_period_plans_give_one_journal_each_dated_at_its_original_operation()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid();
        var buckets = CompensationJournalBuckets.Group(Plan, [Dr(a, "2026-03-31", P1, B1, 3m), Cr(a, "2026-03-31", P1, B1, 3m), Dr(b, "2026-04-01", P2, B1, 4m), Cr(b, "2026-04-01", P2, B1, 4m)]);
        Assert.Equal([(new DateOnly(2026, 3, 31), (Guid?)P1), (new DateOnly(2026, 4, 1), (Guid?)P2)], buckets.Select(x => (x.Date, x.PeriodId)));
    }

    [Fact]
    public void The_header_branch_is_the_original_journals_when_supplied_else_the_debit_lines_and_lines_keep_their_own_branch()
    {
        var posting = Guid.NewGuid();
        var lines = new[] { Cr(posting, "2026-03-12", P1, B1, 20m), Dr(posting, "2026-03-12", P1, B2, 20m) };
        var fallback = Assert.Single(CompensationJournalBuckets.Group(Plan, lines));
        Assert.Equal(B2, fallback.BranchId);                                              // the debit line's branch
        var supplied = Assert.Single(CompensationJournalBuckets.Group(Plan, lines, new Dictionary<Guid, Guid> { [posting] = B1 }));
        Assert.Equal(B1, supplied.BranchId);
        Assert.Equal([(Inv, B1, 0m, 20m), (Cogs, B2, 20m, 0m)], supplied.Lines.Select(l => (l.AccountId, l.BranchId, l.Debit, l.Credit)));
    }

    [Fact]
    public void An_unbalanced_or_mixed_posting_is_refused_and_nothing_is_netted_across_postings()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid();
        Assert.Equal("compensation_bucket_unbalanced", Assert.Throws<CostingException>(() => CompensationJournalBuckets.Group(Plan, [Dr(a, "2026-03-12", P1, B1, 20m), Cr(a, "2026-03-12", P1, B1, 19.99m)])).Code);
        Assert.Equal("compensation_bucket_unbalanced", Assert.Throws<CostingException>(() => CompensationJournalBuckets.Group(Plan, [Dr(a, "2026-03-12", P1, B1, 20m), Cr(b, "2026-03-12", P1, B1, 20m)])).Code);   // balances only across postings
        Assert.Equal("compensation_bucket_mixed", Assert.Throws<CostingException>(() => CompensationJournalBuckets.Group(Plan, [Dr(a, "2026-03-12", P1, B1, 20m), Cr(a, "2026-03-13", P1, B1, 20m)])).Code);
        Assert.Equal("compensation_bucket_mixed", Assert.Throws<CostingException>(() => CompensationJournalBuckets.Group(Plan, [Dr(a, "2026-03-12", P1, B1, 20m), Cr(a, "2026-03-12", P2, B1, 20m)])).Code);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(5, 5)]
    [InlineData(-1, 0)]
    [InlineData(0, -1)]
    public void A_line_that_is_not_exactly_one_positive_side_is_refused(int debit, int credit) =>
        Assert.Equal("compensation_line_invalid", Assert.Throws<CostingException>(() => CompensationJournalBuckets.Group(Plan, [new CompensationLine(Guid.NewGuid(), new DateOnly(2026, 3, 12), P1, B1, Cogs, debit, credit)])).Code);

    [Fact]
    public void Line_equality_is_a_multiset_comparison_that_ignores_scale_and_order_and_refuses_any_difference()
    {
        var p = Guid.NewGuid();
        var b = Assert.Single(CompensationJournalBuckets.Group(Plan, [Dr(p, "2026-03-12", P1, B1, 20m), Cr(p, "2026-03-12", P1, B1, 20m)]));
        Assert.True(CompensationJournalBuckets.Equal(b, [(Inv, B1, 0m, 20.00m), (Cogs, B1, 20.0000m, 0m)]));
        Assert.False(CompensationJournalBuckets.Equal(b, [(Cogs, B1, 20m, 0m)]));
        Assert.False(CompensationJournalBuckets.Equal(b, [(Cogs, B1, 20m, 0m), (Inv, B1, 0m, 20m), (Inv, B1, 0m, 0.01m)]));
        Assert.False(CompensationJournalBuckets.Equal(b, [(Cogs, B1, 20m, 0m), (Inv, B1, 0m, 20.01m)]));
        Assert.False(CompensationJournalBuckets.Equal(b, [(Cogs, B2, 20m, 0m), (Inv, B1, 0m, 20m)]));
        Assert.False(CompensationJournalBuckets.Equal(b, [(Inv, B1, 20m, 0m), (Cogs, B1, 0m, 20m)]));
    }
}
