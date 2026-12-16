using Hasm.Infrastructure.Costing;

namespace Hasm.Infrastructure.Tests.Costing;

/// <summary>Phase 3.8D workstream CI: the pure grouping of approved compensation lines into journals and the line-equality check made before commit. No database.</summary>
public class CompensationJournalBucketsTests
{
    private static readonly Guid Plan = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Cogs = Guid.NewGuid(), Inv = Guid.NewGuid(), B1 = Guid.NewGuid(), B2 = Guid.NewGuid(), P1 = Guid.NewGuid(), P2 = Guid.NewGuid();
    private static CompensationLine Dr(string date, Guid? period, Guid branch, decimal v) => new(Guid.NewGuid(), DateOnly.Parse(date), period, branch, Cogs, v, 0m);
    private static CompensationLine Cr(string date, Guid? period, Guid branch, decimal v) => new(Guid.NewGuid(), DateOnly.Parse(date), period, branch, Inv, 0m, v);

    [Fact]
    public void No_lines_give_no_bucket() => Assert.Empty(CompensationJournalBuckets.Group(Plan, []));

    [Fact]
    public void One_journal_per_date_and_period_in_date_order_with_stable_numbers_and_system_source_keys()
    {
        var buckets = CompensationJournalBuckets.Group(Plan, [Dr("2026-04-05", P2, B1, 8m), Cr("2026-04-05", P2, B1, 8m), Dr("2026-03-12", P1, B1, 20m), Cr("2026-03-12", P1, B1, 20m), Dr("2026-03-12", P1, B1, 5m), Cr("2026-03-12", P1, B1, 5m)]);
        Assert.Equal(2, buckets.Length);
        Assert.Equal([1, 2], buckets.Select(b => b.BucketNo));
        Assert.Equal([new DateOnly(2026, 3, 12), new DateOnly(2026, 4, 5)], buckets.Select(b => b.Date));
        Assert.Equal([4, 2], buckets.Select(b => b.Lines.Length));
        Assert.Equal($"stock-compensation:{Plan:D}:1", buckets[0].SourceKey);
        Assert.Equal($"stock-compensation:{Plan:D}:2", buckets[1].SourceKey);
        Assert.All(buckets, b => Assert.True(b.SourceKey.Length <= 100));
        Assert.Equal(CompensationJournalBuckets.Group(Plan, [Dr("2026-04-05", P2, B1, 8m), Cr("2026-04-05", P2, B1, 8m), Dr("2026-03-12", P1, B1, 20m), Cr("2026-03-12", P1, B1, 20m), Dr("2026-03-12", P1, B1, 5m), Cr("2026-03-12", P1, B1, 5m)]).Select(b => b.SourceKey), buckets.Select(b => b.SourceKey));
    }

    [Fact]
    public void Lines_keep_their_own_branch_account_and_amount_and_the_header_branch_is_the_first_lines()
    {
        var buckets = CompensationJournalBuckets.Group(Plan, [Dr("2026-03-12", P1, B2, 20m), Cr("2026-03-12", P1, B1, 20m)]);
        var b = Assert.Single(buckets);
        Assert.Equal(B2, b.BranchId);
        Assert.Equal([(Cogs, B2, 20m, 0m), (Inv, B1, 0m, 20m)], b.Lines.Select(l => (l.AccountId, l.BranchId, l.Debit, l.Credit)));
    }

    [Fact]
    public void A_group_that_does_not_balance_is_refused()
    {
        var e = Assert.Throws<CostingException>(() => CompensationJournalBuckets.Group(Plan, [Dr("2026-03-12", P1, B1, 20m), Cr("2026-03-12", P1, B1, 19.99m)]));
        Assert.Equal("compensation_bucket_unbalanced", e.Code);
        // two dates that balance only across each other are two groups, each unbalanced: refused too (no netting across dates)
        Assert.Throws<CostingException>(() => CompensationJournalBuckets.Group(Plan, [Dr("2026-03-12", P1, B1, 20m), Cr("2026-03-13", P1, B1, 20m)]));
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
        var b = Assert.Single(CompensationJournalBuckets.Group(Plan, [Dr("2026-03-12", P1, B1, 20m), Cr("2026-03-12", P1, B1, 20m)]));
        Assert.True(CompensationJournalBuckets.Equal(b, [(Inv, B1, 0m, 20.00m), (Cogs, B1, 20.0000m, 0m)]));
        Assert.False(CompensationJournalBuckets.Equal(b, [(Cogs, B1, 20m, 0m)]));                                   // missing line
        Assert.False(CompensationJournalBuckets.Equal(b, [(Cogs, B1, 20m, 0m), (Inv, B1, 0m, 20m), (Inv, B1, 0m, 0.01m)]));   // extra line
        Assert.False(CompensationJournalBuckets.Equal(b, [(Cogs, B1, 20m, 0m), (Inv, B1, 0m, 20.01m)]));           // altered amount
        Assert.False(CompensationJournalBuckets.Equal(b, [(Cogs, B2, 20m, 0m), (Inv, B1, 0m, 20m)]));              // altered branch
        Assert.False(CompensationJournalBuckets.Equal(b, [(Inv, B1, 20m, 0m), (Cogs, B1, 0m, 20m)]));              // debit and credit swapped
    }
}
