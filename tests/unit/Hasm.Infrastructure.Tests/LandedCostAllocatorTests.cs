using Hasm.Infrastructure.Purchasing;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 3.15 S10 L1 gates: the contract's own worked example (section 13.1), invariants K1, K2, K3, K4, K14, K15, K16 and the refusal gates. Pure; no database.</summary>
public class LandedCostAllocatorTests
{
    private static readonly Guid Rcpt = Guid.NewGuid();
    private static AllocationLine L(int no, decimal amount, decimal qty, string unit = "pcs", bool neg = false, decimal? ex = null, Guid? doc = null) => new(no, doc ?? Rcpt, amount, qty, unit, neg, ex);
    private static LandedCharge C(decimal amount, AllocationBase b = AllocationBase.Value, bool late = false) => new(amount, 2, b, !late, false, true, true, 1000000m, 0m);
    private static readonly AllocationLine[] Section13 = [L(1, 100m, 10m), L(2, 300m, 20m), L(3, 50m, 5m)];

    [Fact]
    public void Contract_example_13_1_freight_37_by_value()
    {
        var r = LandedCostAllocator.Allocate(C(37m), Section13);
        Assert.Equal([8.22m, 24.67m, 4.11m], r.Shares!.Select(s => s.Share));
        Assert.Equal([108.22m, 324.67m, 54.11m], r.Shares!.Select(s => s.LineAmount));
        Assert.Equal(487m, r.Shares!.Sum(s => s.LineAmount));
    }

    [Fact]
    public void Contract_example_13_1_discount_9_by_value()
    {
        var r = LandedCostAllocator.Allocate(C(-9m), Section13);
        Assert.Equal([-2m, -6m, -1m], r.Shares!.Select(s => s.Share));
        Assert.Equal([98m, 294m, 49m], r.Shares!.Select(s => s.LineAmount));
    }

    [Fact]
    public void Contract_example_13_1_freight_and_discount_together_give_106_22_318_67_53_11()
    {
        var f = LandedCostAllocator.Allocate(C(37m), Section13).Shares!;
        var d = LandedCostAllocator.Allocate(C(-9m), Section13).Shares!;
        Assert.Equal([106.22m, 318.67m, 53.11m], Section13.Select((l, i) => l.GoodsAmount + f[i].Share + d[i].Share));
    }

    [Theory]
    [InlineData("0.01")]
    [InlineData("1")]
    [InlineData("37")]
    [InlineData("-37")]
    [InlineData("123456.79")]
    public void K1_K15_shares_sum_exactly_each_within_floor_and_floor_plus_one_minor_unit(string charge)
    {
        var amount = decimal.Parse(charge);
        var r = LandedCostAllocator.Allocate(C(amount) with { SourceTotal = 1e9m }, [L(1, 333.33m, 3m), L(2, 666.67m, 7m), L(3, 0.01m, 1m), L(4, 1000m, 2m)]);
        if (!r.Accepted) { Assert.Equal(LandedCostRefusal.ReductionExceedsLineAmount, r.RefusalCode); Assert.True(amount < 0m); return; }
        Assert.Equal(amount, r.Shares!.Sum(s => s.Share));
        var total = 333.33m + 666.67m + 0.01m + 1000m;
        foreach (var (s, b) in r.Shares!.Zip(new[] { 333.33m, 666.67m, 0.01m, 1000m }))
        {
            var exact = Math.Abs(amount) * b / total;
            var floor = decimal.Floor(exact * 100m) / 100m;
            Assert.InRange(Math.Abs(s.Share), floor, floor + 0.01m);
        }
    }

    [Fact]
    public void K2_deterministic_independent_of_input_order()
    {
        var a = LandedCostAllocator.Allocate(C(37m), Section13).Shares;
        var b = LandedCostAllocator.Allocate(C(37m), [Section13[2], Section13[0], Section13[1]]).Shares;
        Assert.Equal(a, b);
    }

    [Fact]
    public void K3_equal_fractions_tie_goes_to_the_lower_line_number()
    {
        var r = LandedCostAllocator.Allocate(C(0.01m), [L(2, 10m, 1m), L(1, 10m, 1m)]);
        Assert.Equal([(1, 0.01m), (2, 0m)], r.Shares!.Select(s => (s.LineNo, s.Share)));
    }

    [Fact]
    public void Quantity_base_needs_one_unit_and_explicit_shares_must_sum()
    {
        Assert.Equal(LandedCostRefusal.AllocationBaseMixedUnits, LandedCostAllocator.Allocate(C(10m, AllocationBase.Quantity), [L(1, 1m, 1m, "kg"), L(2, 1m, 1m, "pcs")]).RefusalCode);
        Assert.Equal([2m, 8m], LandedCostAllocator.Allocate(C(10m, AllocationBase.Quantity), [L(1, 1m, 1m), L(2, 1m, 4m)]).Shares!.Select(s => s.Share));
        Assert.Equal(LandedCostRefusal.ExplicitSharesDoNotSum, LandedCostAllocator.Allocate(C(10m, AllocationBase.Explicit), [L(1, 1m, 1m, ex: 4m), L(2, 1m, 1m, ex: 5m)]).RefusalCode);
        Assert.Equal([4m, 6m], LandedCostAllocator.Allocate(C(10m, AllocationBase.Explicit), [L(1, 1m, 1m, ex: 4m), L(2, 1m, 1m, ex: 6m)]).Shares!.Select(s => s.Share));
    }

    [Fact]
    public void A_reduction_never_takes_a_line_below_zero()
    {
        Assert.Equal(LandedCostRefusal.ReductionExceedsLineAmount, LandedCostAllocator.Allocate(C(-100m), [L(1, 10m, 1m), L(2, 10m, 1m)]).RefusalCode);
    }

    [Fact]
    public void Gates_K4_K14_K16_late_fx_negative_stock_and_receipt_scope()
    {
        Assert.Equal(LandedCostRefusal.ChargeTypeNotApproved, LandedCostAllocator.Allocate(C(1m) with { TypeApproved = false }, Section13).RefusalCode);
        Assert.Equal(LandedCostRefusal.SourceDocumentMissing, LandedCostAllocator.Allocate(C(1m) with { HasSourceDocument = false }, Section13).RefusalCode);
        Assert.Equal(LandedCostRefusal.SourceAlreadyUsedBeyondTotal, LandedCostAllocator.Allocate(C(10m) with { SourceTotal = 15m, SourceAlreadyCharged = 6m }, Section13).RefusalCode);
        Assert.True(LandedCostAllocator.Allocate(C(10m) with { SourceTotal = 16m, SourceAlreadyCharged = 6m }, Section13).Accepted);
        Assert.Equal(LandedCostRefusal.LateChargeNotSupported, LandedCostAllocator.Allocate(C(1m, late: true), Section13).RefusalCode);
        Assert.Equal(LandedCostRefusal.ForeignCurrencyChargeNotSupported, LandedCostAllocator.Allocate(C(1m) with { IsForeignCurrency = true }, Section13).RefusalCode);
        Assert.Equal(LandedCostRefusal.NegativeStockLine, LandedCostAllocator.Allocate(C(1m), [L(1, 1m, 1m, neg: true)]).RefusalCode);
        Assert.Equal(LandedCostRefusal.ChargeAcrossReceipts, LandedCostAllocator.Allocate(C(1m), [L(1, 1m, 1m), L(2, 1m, 1m, doc: Guid.NewGuid())]).RefusalCode);
        Assert.Equal(LandedCostRefusal.NoAllocableLine, LandedCostAllocator.Allocate(C(1m), []).RefusalCode);
        Assert.Equal(LandedCostRefusal.NoAllocableLine, LandedCostAllocator.Allocate(C(1m), [L(1, 0m, 1m)]).RefusalCode);
        Assert.Equal(LandedCostRefusal.AmountNotInMinorUnits, LandedCostAllocator.Allocate(C(1.005m), Section13).RefusalCode);
    }

    [Fact]
    public void A_free_goods_line_receives_nothing_by_value()
    {
        var r = LandedCostAllocator.Allocate(C(10m), [L(1, 0m, 5m), L(2, 100m, 5m)]);
        Assert.Equal([0m, 10m], r.Shares!.Select(s => s.Share));
    }

    [Fact]
    public void M2_exact_ties_use_integer_remainders_0_44_over_10_7_1_gives_0_25_0_17_0_02()
    {
        var r = LandedCostAllocator.Allocate(C(0.44m), [L(1, 10m, 1m), L(2, 7m, 1m), L(3, 1m, 1m)]);
        Assert.Equal([0.25m, 0.17m, 0.02m], r.Shares!.Select(x => x.Share));
    }

    [Fact]
    public void Brute_force_against_exact_integer_arithmetic_floor_plus_largest_remainder_lower_line_first()
    {
        var rnd = new Random(20261211);
        for (var n = 0; n < 3000; n++)
        {
            var count = rnd.Next(1, 7);
            var goods = Enumerable.Range(0, count).Select(_ => rnd.Next(1, 100000) / 100m).ToArray();
            var units = rnd.Next(1, 1000000);
            var lines = goods.Select((g, i) => L(i + 1, g, 1m)).ToArray();
            var res = LandedCostAllocator.Allocate(C(units / 100m) with { SourceTotal = 1e9m }, lines);
            Assert.True(res.Accepted);
            var bs = goods.Select(g => (long)(g * 100m)).ToArray();
            var total = bs.Sum();
            var floors = bs.Select(b => (long)units * b / total).ToArray();
            var rems = bs.Select(b => (long)units * b % total).ToArray();
            var missing = units - floors.Sum();
            foreach (var i in Enumerable.Range(0, count).OrderByDescending(i => rems[i]).ThenBy(i => i).Take((int)missing)) floors[i]++;
            Assert.Equal(floors.Select(f => f / 100m), res.Shares!.Select(x => x.Share));
        }
    }
}
