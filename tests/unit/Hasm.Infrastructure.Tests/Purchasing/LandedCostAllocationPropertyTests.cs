using Hasm.Infrastructure.Purchasing;
using Xunit;

namespace Hasm.Infrastructure.Tests.Purchasing;

/// <summary>
/// Property tests of the landed-cost allocation (docs/PHASE-3.15-LANDED-COST-CONTRACT.md section 6, D-258 LQ-3 deterministic value-based allocation, K1..K3). The only recorded rounding rule is the contract's: floor per line on |C| in minor units, the missing minor units
/// one each to the largest fractions, the lower line number first on a tie, the sign restored. The currency minor units are the configuration (0..6); no second rounding rule is approved, so none is offered.
/// Seeded random inputs: every run is the same.
/// </summary>
public sealed class LandedCostAllocationPropertyTests
{
    private static readonly Guid Receipt = Guid.NewGuid();

    private static LandedCharge Charge(decimal amount, int minor, AllocationBase b = AllocationBase.Value) =>
        new(amount, minor, b, true, false, true, true, 1_000_000_000m, 0m);

    private static List<AllocationLine> Lines(Random rnd, int n, int minor, bool uniformUnit = true)
    {
        var l = new List<AllocationLine>();
        for (var i = 1; i <= n; i++)
            l.Add(new(i, Receipt, (decimal)rnd.Next(1, 5_000_000) / 100m,(decimal)rnd.Next(1, 500) / 4m, uniformUnit ? "PCS" : (i % 2 == 0 ? "PCS" : "KG"), false));
        return l;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(6)]
    public void Shares_sum_exactly_to_the_signed_charge_and_stay_within_one_minor_unit_of_the_exact_share(int minor)
    {
        var rnd = new Random(1000 + minor);
        var unit = 1m / (decimal)Math.Pow(10, minor);
        for (var iter = 0; iter < 300; iter++)
        {
            var n = rnd.Next(1, 9);
            var lines = Lines(rnd, n, minor);
            var amount = rnd.Next(1, 9_000_000) * unit * (rnd.Next(4) == 0 ? -1m : 1m);
            foreach (var b in new[] { AllocationBase.Value, AllocationBase.Quantity })
            {
                var res = LandedCostAllocator.Allocate(Charge(amount, minor, b), lines);
                if (!res.Accepted)
                {
                    Assert.Equal(LandedCostRefusal.ReductionExceedsLineAmount, res.RefusalCode);   // only a reduction may be refused here
                    Assert.True(amount < 0m);
                    continue;
                }
                Assert.Equal(amount, res.Shares!.Sum(s => s.Share));
                var total = lines.Sum(l => b == AllocationBase.Value ? l.GoodsAmount : l.BaseQuantity);
                foreach (var (lineNo, share, lineAmount) in res.Shares!)
                {
                    var line = lines.Single(x => x.LineNo == lineNo);
                    var basis = b == AllocationBase.Value ? line.GoodsAmount : line.BaseQuantity;
                    var exact = amount * basis / total;
                    Assert.True(Math.Abs(share - exact) < unit, $"share {share} exact {exact}");
                    Assert.Equal(line.GoodsAmount + share, lineAmount);   // K3: goods amount plus share
                    Assert.True(Math.Sign(share) == Math.Sign(amount) || share == 0m);
                }
            }
        }
    }

    [Fact]
    public void The_result_does_not_depend_on_the_order_of_the_input_lines()
    {
        var rnd = new Random(7);
        for (var iter = 0; iter < 200; iter++)
        {
            var lines = Lines(rnd, rnd.Next(2, 8), 2);
            var shuffled = lines.OrderBy(_ => rnd.Next()).ToList();
            var c = Charge(Math.Round((decimal)rnd.Next(1, 9_000_000) / 100m, 2), 2);
            var a = LandedCostAllocator.Allocate(c, lines); var b = LandedCostAllocator.Allocate(c, shuffled);
            Assert.True(a.Accepted && b.Accepted);
            Assert.Equal(a.Shares, b.Shares);
        }
    }

    [Fact]
    public void A_negative_charge_mirrors_the_positive_allocation_share_for_share_when_accepted()
    {
        var rnd = new Random(11);
        for (var iter = 0; iter < 200; iter++)
        {
            var lines = Lines(rnd, rnd.Next(1, 7), 2);
            var amount = Math.Round((decimal)rnd.Next(1, 100_000) / 100m, 2);
            var pos = LandedCostAllocator.Allocate(Charge(amount, 2), lines);
            var neg = LandedCostAllocator.Allocate(Charge(-amount, 2), lines);
            Assert.True(pos.Accepted);
            if (!neg.Accepted) { Assert.Equal(LandedCostRefusal.ReductionExceedsLineAmount, neg.RefusalCode); continue; }
            Assert.Equal(pos.Shares!.Select(s => -s.Share), neg.Shares!.Select(s => s.Share));
        }
    }

    [Fact]
    public void A_tie_in_the_fractions_gives_the_missing_unit_to_the_lower_line_number()
    {
        // 0.01 over two equal lines: exact 0.005 each, fractions tie, the single missing unit goes to line 1
        var lines = new List<AllocationLine> { new(2, Receipt, 10m, 1m, "PCS", false), new(1, Receipt, 10m, 1m, "PCS", false) };
        var r = LandedCostAllocator.Allocate(Charge(0.01m, 2), lines);
        Assert.Equal([(1, 0.01m, 10.01m), (2, 0m, 10m)], r.Shares!);
        // 0.02 over three equal lines: floors 0, remainders equal, the two missing units go to lines 1 and 2
        var three = Enumerable.Range(1, 3).Select(i => new AllocationLine(i, Receipt, 5m, 1m, "PCS", false)).ToList();
        Assert.Equal([0.01m, 0.01m, 0m], LandedCostAllocator.Allocate(Charge(0.02m, 2), three).Shares!.Select(s => s.Share));
    }

    [Fact]
    public void Contract_worked_example_sums_to_the_cost()
    {
        // contract section 6 example: 37.00 over goods 100/300/50 (base 450.00): line amounts 108.22 / 324.67 / 54.11, total 487.00
        var lines = new List<AllocationLine> { new(1, Receipt, 100m, 10m, "PCS", false), new(2, Receipt, 300m, 20m, "PCS", false), new(3, Receipt, 50m, 5m, "PCS", false) };
        var r = LandedCostAllocator.Allocate(Charge(37m, 2), lines);
        Assert.Equal([108.22m, 324.67m, 54.11m], r.Shares!.Select(s => s.LineAmount));
        Assert.Equal(487.00m, r.Shares!.Sum(s => s.LineAmount));
    }

    [Fact]
    public void Explicit_shares_are_taken_as_entered_and_must_sum_to_the_charge()
    {
        var ok = new List<AllocationLine> { new(1, Receipt, 10m, 1m, "PCS", false, 7.00m), new(2, Receipt, 10m, 1m, "PCS", false, 3.00m) };
        Assert.Equal([7.00m, 3.00m], LandedCostAllocator.Allocate(Charge(10m, 2, AllocationBase.Explicit), ok).Shares!.Select(s => s.Share));
        var off = new List<AllocationLine> { new(1, Receipt, 10m, 1m, "PCS", false, 7.00m), new(2, Receipt, 10m, 1m, "PCS", false, 2.99m) };
        Assert.Equal(LandedCostRefusal.ExplicitSharesDoNotSum, LandedCostAllocator.Allocate(Charge(10m, 2, AllocationBase.Explicit), off).RefusalCode);
    }

    [Fact]
    public void Refusal_gates_produce_no_shares_and_never_partially_allocate()
    {
        var one = new List<AllocationLine> { new(1, Receipt, 100m, 1m, "PCS", false) };
        var ok = Charge(10m, 2);
        Assert.Equal(LandedCostRefusal.ChargeTypeNotApproved, LandedCostAllocator.Allocate(ok with { TypeApproved = false }, one).RefusalCode);
        Assert.Equal(LandedCostRefusal.SourceDocumentMissing, LandedCostAllocator.Allocate(ok with { HasSourceDocument = false }, one).RefusalCode);
        Assert.Equal(LandedCostRefusal.LateChargeNotSupported, LandedCostAllocator.Allocate(ok with { IsAtReceipt = false }, one).RefusalCode);
        Assert.Equal(LandedCostRefusal.ForeignCurrencyChargeNotSupported, LandedCostAllocator.Allocate(ok with { IsForeignCurrency = true }, one).RefusalCode);
        Assert.Equal(LandedCostRefusal.AmountNotInMinorUnits, LandedCostAllocator.Allocate(Charge(10.005m, 2), one).RefusalCode);
        Assert.Equal(LandedCostRefusal.SourceAlreadyUsedBeyondTotal, LandedCostAllocator.Allocate(ok with { SourceTotal = 10m, SourceAlreadyCharged = 0.01m }, one).RefusalCode);
        Assert.Equal(LandedCostRefusal.NoAllocableLine, LandedCostAllocator.Allocate(ok, []).RefusalCode);
        Assert.Equal(LandedCostRefusal.ChargeAcrossReceipts, LandedCostAllocator.Allocate(ok, [one[0], new(2, Guid.NewGuid(), 1m, 1m, "PCS", false)]).RefusalCode);
        Assert.Equal(LandedCostRefusal.NegativeStockLine, LandedCostAllocator.Allocate(ok, [new(1, Receipt, 1m, 1m, "PCS", true)]).RefusalCode);
        Assert.Equal(LandedCostRefusal.AllocationBaseMixedUnits, LandedCostAllocator.Allocate(Charge(10m, 2, AllocationBase.Quantity), [one[0], new(2, Receipt, 1m, 1m, "KG", false)]).RefusalCode);
        Assert.Equal(LandedCostRefusal.ReductionExceedsLineAmount, LandedCostAllocator.Allocate(Charge(-200m, 2), one).RefusalCode);
        Assert.All(new[] { LandedCostAllocator.Allocate(ok with { TypeApproved = false }, one) }, r => Assert.Null(r.Shares));
    }

    [Fact]
    public void Allocation_is_deterministic()
    {
        var rnd = new Random(3);
        var lines = Lines(rnd, 6, 2);
        var c = Charge(123.45m, 2);
        Assert.Equal(LandedCostAllocator.Allocate(c, lines).Shares, LandedCostAllocator.Allocate(c, lines).Shares);
    }
}
