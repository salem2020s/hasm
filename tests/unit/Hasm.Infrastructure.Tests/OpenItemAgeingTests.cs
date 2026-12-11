using Hasm.Infrastructure.Receivables;
using Xunit;

namespace Hasm.Infrastructure.Tests;

public class OpenItemAgeingTests
{
    private static readonly Guid P1 = new("00000000-0000-0000-0000-000000000001"), P2 = new("00000000-0000-0000-0000-000000000002");
    private static readonly DateOnly AsOf = new(2026, 12, 31);
    private static OpenItem Item(Guid party, string cur, DateOnly? due, decimal amount, decimal allocated = 0m, DateOnly? date = null) =>
        new(Guid.NewGuid(), "t", "N1", party, Guid.Empty, cur, date ?? new DateOnly(2026, 1, 1), due, amount, allocated);

    [Theory]
    [InlineData(0, 0)] [InlineData(-5, 0)] [InlineData(1, 1)] [InlineData(30, 1)] [InlineData(31, 2)] [InlineData(60, 2)] [InlineData(61, 3)] [InlineData(90, 3)] [InlineData(91, 4)] [InlineData(4000, 4)]
    public void Days_past_due_fall_into_the_default_bands(int late, int expected) =>
        Assert.Equal(expected, AgeingBuckets.Default.IndexOf(AsOf.AddDays(-late), AsOf));

    [Theory]
    [InlineData(new int[0])] [InlineData(new[] { 0, 30 })] [InlineData(new[] { 30, 30 })] [InlineData(new[] { 60, 30 })] [InlineData(new[] { -1 })]
    public void Invalid_bucket_configurations_are_refused(int[] bounds) => Assert.Equal("ageing_buckets_invalid", new AgeingBuckets(bounds).Validate());

    [Fact]
    public void Custom_bounds_are_a_display_setting_and_open_amounts_are_aged_per_party_and_currency()
    {
        var items = new[]
        {
            Item(P1, "JOD", AsOf.AddDays(10), 100m),                 // not yet due
            Item(P1, "JOD", AsOf.AddDays(-5), 50m, 20m),             // open 30, band 1 (<= 15)
            Item(P1, "JOD", AsOf.AddDays(-40), 7m),                  // beyond the last bound (15)
            Item(P1, "JOD", null, 9m),                               // no due date: listed, never aged
            Item(P1, "USD", AsOf.AddDays(-1), 1m),                   // another currency: its own row
            Item(P2, "JOD", AsOf.AddDays(-5), 10m, 10m),             // nothing open: left out
            Item(P2, "JOD", AsOf.AddDays(-5), 4m, date: AsOf.AddDays(1)),   // dated after the as-of date: left out
        };
        var r = AgeingCalculator.Build(items, AsOf, new AgeingBuckets([15]));
        Assert.Equal([("JOD", P1), ("USD", P1)], r.Rows.Select(x => (x.Currency, x.PartyId)));
        Assert.Equal([100m, 30m, 7m], r.Rows[0].Buckets); Assert.Equal(9m, r.Rows[0].NoDueDate); Assert.Equal(146m, r.Rows[0].Total);
        Assert.Equal([0m, 1m, 0m], r.Rows[1].Buckets);
        Assert.Equal(["JOD", "USD"], r.CurrencyTotals.Select(x => x.Currency));
        Assert.All(r.CurrencyTotals, t => Assert.Equal(Guid.Empty, t.PartyId));
    }

    [Fact]
    public void An_inconsistent_item_fails_closed()
    {
        Assert.Equal(OpenItemRules.AllocationExceedsAmount, Assert.Throws<OpenItemException>(() => AgeingCalculator.Build([Item(P1, "JOD", AsOf, 5m, 6m)], AsOf)).Code);
        Assert.Equal(OpenItemRules.NegativeAmount, OpenItemRules.Check(Item(P1, "JOD", AsOf, -1m)));
        Assert.Equal(OpenItemRules.NegativeAllocation, OpenItemRules.Check(Item(P1, "JOD", AsOf, 1m, -1m)));
        Assert.Equal(OpenItemRules.CurrencyInvalid, OpenItemRules.Check(Item(P1, "", AsOf, 1m)));
        Assert.Throws<ArgumentException>(() => AgeingCalculator.Build([], AsOf, new AgeingBuckets([])));
    }

    [Fact]
    public void Open_amount_is_the_document_amount_minus_the_allocated_total() => Assert.Equal(30m, Item(P1, "JOD", AsOf, 50m, 20m).OpenAmount);

    [Fact]
    public async Task No_allocation_source_exists_yet_so_the_total_is_zero() =>
        Assert.Empty(await OpenItemAllocations.None.TotalsAsync(Guid.NewGuid(), [Guid.NewGuid()]));

    [Fact]
    public void A_statement_has_an_opening_balance_a_deterministic_running_balance_and_refuses_mixed_currencies()
    {
        var a = Guid.Parse("00000000-0000-0000-0000-00000000000a"); var b = Guid.Parse("00000000-0000-0000-0000-00000000000b");
        var entries = new[]
        {
            new StatementEntry(new(2026, 1, 5), a, "A", "JOD", 100m),
            new StatementEntry(new(2026, 2, 10), b, "B", "JOD", -30m),
            new StatementEntry(new(2026, 2, 10), a, "A", "jod", 10m),
            new StatementEntry(new(2026, 3, 1), a, "C", "JOD", 5m),
        };
        var s = StatementBuilder.Build(P1, "JOD", entries, new(2026, 2, 1), new(2026, 2, 28));
        Assert.Equal(100m, s.Opening);
        Assert.Equal(["A", "B"], s.Lines.Select(l => l.Entry.Reference));
        Assert.Equal([110m, 80m], s.Lines.Select(l => l.RunningBalance));
        Assert.Equal(80m, s.Closing);
        Assert.Equal(StatementBuilder.MixedCurrency, Assert.Throws<ArgumentException>(() => StatementBuilder.Build(P1, "USD", entries, new(2026, 2, 1), new(2026, 2, 28))).Message);
        Assert.Equal(StatementBuilder.PeriodInvalid, Assert.Throws<ArgumentException>(() => StatementBuilder.Build(P1, "JOD", entries, new(2026, 2, 2), new(2026, 2, 1))).Message);
    }
}
