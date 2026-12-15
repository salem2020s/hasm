using Hasm.Infrastructure.Sales.Returns;

namespace Hasm.Infrastructure.Tests.Sales;

public class SalesReturnProportionalPlanTests
{
    private static readonly Guid Cust = Guid.NewGuid();
    private static SalesReturnOriginal O(decimal qty, decimal returned = 0m, bool tracked = false) => new(Guid.NewGuid(), 1, Cust, "JOD", true, qty, returned, tracked);
    private static SalesReturnRequest Rq(decimal q) => new(Cust, "JOD", true, q);
    private static readonly SalesReturnAmounts Orig = new(100.000m, 16.000m, 5.000m), Zero = new(0m, 0m, 0m);

    [Fact] public void Non_final_share_is_proportional() { var r = SalesReturnProportionalPlan.Plan(O(4m), Rq(1m), Orig, Zero, 3, true); Assert.True(r.Accepted); Assert.Equal(new SalesReturnAmounts(25.000m, 4.000m, 1.250m), r.Amounts); Assert.False(r.IsFinalReturn); }
    [Fact] public void Non_final_rounds_half_away_from_zero() { var r = SalesReturnProportionalPlan.Plan(O(8m), Rq(1m), new(0.004m, 0.0m, 0.0m), Zero, 3, true); Assert.Equal(0.001m, r.Amounts!.Net); var r2 = SalesReturnProportionalPlan.Plan(O(8m), Rq(1m), new(0.012m, 0m, 0m), Zero, 3, true); Assert.Equal(0.002m, r2.Amounts!.Net); }
    [Fact] public void Final_return_takes_exact_remainder() { var r = SalesReturnProportionalPlan.Plan(O(3m, 2m), Rq(1m), new(10.000m, 0m, 0m), new(6.670m, 0m, 0m), 3, true); Assert.True(r.IsFinalReturn); Assert.Equal(3.330m, r.Amounts!.Net); }
    [Fact]
    public void Thousand_random_splits_sum_to_original_exactly()
    {
        var rnd = new Random(20261215);
        for (var n = 0; n < 1000; n++)
        {
            var qty = rnd.Next(1, 50); var o = new SalesReturnAmounts(rnd.Next(1, 1_000_000) / 1000m, rnd.Next(0, 200_000) / 1000m, rnd.Next(0, 100_000) / 1000m);
            decimal returned = 0, sn = 0, st = 0, sd = 0; var taken = new SalesReturnAmounts(0m, 0m, 0m);
            while (returned < qty)
            {
                var take = Math.Min(qty - returned, rnd.Next(1, qty + 1));
                var r = SalesReturnProportionalPlan.Plan(O(qty, returned), Rq(take), o, taken, 3, true);
                Assert.True(r.Accepted, r.RefusalCode);
                sn += r.Amounts!.Net; st += r.Amounts.Tax; sd += r.Amounts.Discount; returned += take; taken = new(sn, st, sd);
            }
            Assert.Equal(o, new SalesReturnAmounts(sn, st, sd));
        }
    }
    [Fact] public void Cost_not_provable_refused() { Assert.Equal("sales_return_cost_not_provable", SalesReturnProportionalPlan.Plan(O(4m), Rq(1m), Orig, Zero, 3, false).RefusalCode); }
    [Fact] public void Over_return_refused_via_existing_eligibility() { Assert.Equal("quantity_exceeds_returnable", SalesReturnProportionalPlan.Plan(O(4m, 3m), Rq(2m), Orig, Zero, 3, true).RefusalCode); }
    [Fact] public void Tracked_still_refused_by_existing_check() { Assert.Equal("tracked_item_not_supported_yet", SalesReturnProportionalPlan.Plan(O(4m, 0m, true), Rq(1m), Orig, Zero, 3, true).RefusalCode); }
    [Fact] public void Missing_original_refused() { Assert.Equal("original_document_required", SalesReturnProportionalPlan.Plan(null, Rq(1m), Orig, Zero, 3, true).RefusalCode); }
    [Fact] public void Invalid_amounts_refused() { Assert.Equal("sales_return_amounts_invalid", SalesReturnProportionalPlan.Plan(O(4m), Rq(1m), new(-1m, 0m, 0m), Zero, 3, true).RefusalCode); Assert.Equal("sales_return_amounts_invalid", SalesReturnProportionalPlan.Plan(O(4m, 1m), Rq(1m), Orig, new(200m, 0m, 0m), 3, true).RefusalCode); Assert.Equal("sales_return_amounts_invalid", SalesReturnProportionalPlan.Plan(O(4m), Rq(1m), Orig, Zero, 9, true).RefusalCode); }
    [Fact] public void Full_single_return_equals_original() { var r = SalesReturnProportionalPlan.Plan(O(4m), Rq(4m), Orig, Zero, 3, true); Assert.Equal(Orig, r.Amounts); Assert.True(r.IsFinalReturn); }
}
