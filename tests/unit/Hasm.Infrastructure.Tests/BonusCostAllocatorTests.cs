using Hasm.Infrastructure.Commercial;

namespace Hasm.Infrastructure.Tests;

/// <summary>Same-purchase bonus allocation (Phase 3.13 S5b Part B, OR-18; docs/PHASE-3.13-S5B-DESIGN.md section 8 and 10). Pure, unit only (no database).</summary>
public class BonusCostAllocatorTests
{
    private static readonly Guid Item = Guid.NewGuid(), Unit = Guid.NewGuid(), Wh = Guid.NewGuid();

    private static BonusLineInput Paid(int no, decimal qty, decimal net, decimal tax = 0m, Guid? item = null, Guid? unit = null, Guid? wh = null) => new(no, item ?? Item, unit ?? Unit, wh ?? Wh, qty, net, tax);
    private static BonusLineInput Bonus(int no, decimal qty, Guid? item = null, Guid? unit = null, Guid? wh = null, decimal tax = 0m) => new(no, item ?? Item, unit ?? Unit, wh ?? Wh, qty, 0m, tax);

    [Fact]
    public void BonusUnits_SamePurchase_CostSpreadOverTotalQuantity()
    {
        var r = BonusCostAllocator.Allocate([Paid(1, 100, 1000.00m), Bonus(2, 10)], 2);
        Assert.True(r.Accepted);
        Assert.Equal([(1, 909.09m), (2, 90.91m)], r.Amounts.Select(a => (a.SourceLineNo, a.Amount)));   // the design example: 909.09 + remainder 90.91
        Assert.Equal(1000.00m, r.Amounts.Sum(a => a.Amount));
    }

    [Fact]
    public void BonusUnits_UnitCostNotRoundedBeforeMultiply()
    {
        // 110 units for 1,000.00 as ONE line group of paid 100 + bonus 10; issuing 55 of the 110 costs 500.00 (not 9.09 x 55 = 499.95, and 999.90 total would lose 0.10)
        var r = BonusCostAllocator.Allocate([Paid(1, 100, 1000.00m), Bonus(2, 10)], 2);
        Assert.Equal(1000.00m, r.Amounts.Sum(a => a.Amount));
        Assert.NotEqual(999.90m, r.Amounts.Sum(a => a.Amount));
    }

    [Fact]
    public void The_remainder_goes_to_the_last_line_and_the_group_sum_is_exact_for_random_splits_and_every_money_decimal()
    {
        var rnd = new Random(20261216);
        for (var decimals = 0; decimals <= 4; decimals++)
            for (var round = 0; round < 400; round++)
            {
                var paidQty = rnd.Next(1, 500); var bonusQty1 = rnd.Next(1, 60); var bonusQty2 = rnd.Next(0, 2) == 0 ? 0 : rnd.Next(1, 60);
                var step = (decimal)Math.Pow(10, -decimals);
                var total = (rnd.Next(1000, 900000)) * step;
                var lines = new List<BonusLineInput> { Paid(1, paidQty, total), Bonus(2, bonusQty1) };
                if (bonusQty2 > 0) lines.Add(Bonus(3, bonusQty2));
                var r = BonusCostAllocator.Allocate(lines, decimals);
                Assert.True(r.Accepted, $"decimals {decimals} round {round}");
                Assert.Equal(total, r.Amounts.Sum(a => a.Amount));
                Assert.All(r.Amounts, a => Assert.True(a.Amount > 0m));
                // each non-last line is within half a minor unit of its exact share (the bound of design 8.2 item 4a)
                var whole = paidQty + bonusQty1 + bonusQty2;
                for (var i = 0; i < lines.Count - 1; i++)
                    Assert.True(Math.Abs(r.Amounts[i].Amount - total * lines[i].Quantity / whole) <= step / 2m + 1e-12m);
                Assert.True(Math.Abs(r.Amounts[^1].Amount - total * lines[^1].Quantity / whole) <= step * (lines.Count - 1) / 2m + 1e-12m);
            }
    }

    [Fact]
    public void Half_away_from_zero_is_the_one_rounding_rule()
    {
        // 0.10 over 4 units: the paid share of 3 units is exactly 0.075 -> 0.08 (half away from zero), the last takes 0.02
        var r = BonusCostAllocator.Allocate([Paid(1, 3, 0.10m), Bonus(2, 1)], 2);
        Assert.True(r.Accepted);
        Assert.Equal([0.08m, 0.02m], r.Amounts.Select(a => a.Amount));
    }

    [Fact]
    public void A_purchase_without_a_bonus_line_allocates_nothing_and_is_accepted_as_empty()
    {
        var r = BonusCostAllocator.Allocate([Paid(1, 10, 50m), Paid(2, 5, 25m, item: Guid.NewGuid())], 2);
        Assert.True(r.Accepted); Assert.Empty(r.Amounts);
    }

    [Fact]
    public void Only_the_group_lines_get_an_amount_and_other_lines_are_left_to_the_normal_source()
    {
        var other = Guid.NewGuid();
        var r = BonusCostAllocator.Allocate([Paid(1, 100, 1000m), Paid(2, 5, 25m, item: other), Bonus(3, 10)], 2);
        Assert.True(r.Accepted);
        Assert.Equal([1, 3], r.Amounts.Select(a => a.SourceLineNo));
    }

    [Fact]
    public void Two_paid_lines_of_one_group_at_the_same_unit_price_are_accepted_and_at_different_prices_refused()
    {
        var ok = BonusCostAllocator.Allocate([Paid(1, 100, 1000m), Paid(2, 50, 500m), Bonus(3, 10)], 2);
        Assert.True(ok.Accepted);
        Assert.Equal(1500m, ok.Amounts.Sum(a => a.Amount));
        Assert.False(BonusCostAllocator.Allocate([Paid(1, 100, 1000m), Paid(2, 50, 600m), Bonus(3, 10)], 2).Accepted);
    }

    [Fact]
    public void Equal_unit_prices_are_compared_exactly_not_by_division()
    {
        // 100/3 and 200/6 are the same price: exact cross-multiplication accepts it
        var r = BonusCostAllocator.Allocate([Paid(1, 3, 100m), Paid(2, 6, 200m), Bonus(3, 1)], 2);
        Assert.True(r.Accepted);
        Assert.Equal(300m, r.Amounts.Sum(a => a.Amount));
        var bad = BonusCostAllocator.Allocate([Paid(1, 3, 100m), Paid(2, 6, 200.01m), Bonus(3, 1)], 2);
        Assert.False(bad.Accepted);
    }

    [Theory]
    [InlineData("no_paid_line")]
    [InlineData("different_item")]
    [InlineData("different_unit")]
    [InlineData("different_warehouse")]
    [InlineData("bonus_with_tax")]
    [InlineData("all_zero")]
    [InlineData("more_than_three_lines")]
    [InlineData("zero_quantity")]
    [InlineData("negative_net")]
    [InlineData("duplicate_line_no")]
    [InlineData("total_beyond_money_decimals")]
    [InlineData("quantity_beyond_six_decimals")]
    [InlineData("remainder_not_positive")]
    public void Everything_not_provable_is_refused_receipt_amount_required(string kind)
    {
        var lines = kind switch
        {
            "no_paid_line" => new[] { Bonus(1, 10) },
            "different_item" => [Paid(1, 100, 1000m), Bonus(2, 10, item: Guid.NewGuid())],
            "different_unit" => [Paid(1, 100, 1000m), Bonus(2, 10, unit: Guid.NewGuid())],
            "different_warehouse" => [Paid(1, 100, 1000m), Bonus(2, 10, wh: Guid.NewGuid())],
            "bonus_with_tax" => [Paid(1, 100, 1000m), Bonus(2, 10, tax: 1m)],
            "all_zero" => [Bonus(1, 5), Bonus(2, 5)],
            "more_than_three_lines" => [Paid(1, 100, 1000m), Bonus(2, 1), Bonus(3, 1), Bonus(4, 1)],
            "zero_quantity" => [Paid(1, 100, 1000m), Bonus(2, 0)],
            "negative_net" => [Paid(1, 100, -5m), Bonus(2, 10)],
            "duplicate_line_no" => [Paid(1, 100, 1000m), Bonus(1, 10)],
            "total_beyond_money_decimals" => [Paid(1, 100, 1000.001m), Bonus(2, 10)],
            "quantity_beyond_six_decimals" => [Paid(1, 100, 1000m), Bonus(2, 0.0000001m)],
            // 0.01 over 1 paid + 1 bonus + 1 bonus: shares round to 0.00, so the amounts would not be strictly positive
            "remainder_not_positive" => [Paid(1, 1, 0.01m), Bonus(2, 1000), Bonus(3, 1000)],
            _ => throw new ArgumentOutOfRangeException(kind)
        };
        var r = BonusCostAllocator.Allocate(lines, 2);
        Assert.False(r.Accepted);
        Assert.Equal("receipt_amount_required", r.RefusalCode);
        Assert.Empty(r.Amounts);
    }

    [Fact]
    public void Null_lines_and_an_invalid_money_scale_are_refused()
    {
        Assert.False(BonusCostAllocator.Allocate(null, 2).Accepted);
        Assert.False(BonusCostAllocator.Allocate([Paid(1, 1, 1m), Bonus(2, 1)], -1).Accepted);
        Assert.False(BonusCostAllocator.Allocate([Paid(1, 1, 1m), Bonus(2, 1)], 7).Accepted);
    }

    [Fact]
    public void A_gift_without_any_paid_line_stays_refused_and_a_missing_price_is_not_read_as_zero()
    {
        // S3e/D-422: a zero-value receipt that is not a bonus of a paid line of the same purchase stays refused; the allocator never invents a paid line
        Assert.False(BonusCostAllocator.Allocate([Bonus(1, 3)], 2).Accepted);
        // a line the caller could not price is simply not passed: with only a bonus line the group is refused (no paid line), never valued at 0
        Assert.False(BonusCostAllocator.Allocate([Bonus(1, 3), Paid(2, 2, 10m, item: Guid.NewGuid())], 2).Accepted);
    }
}
