using Hasm.Infrastructure.Sales;
using Hasm.Infrastructure.Sales.Returns;
using Xunit;

namespace Hasm.Infrastructure.Tests.Sales;

public sealed class SalesReturnLineagePropertyTests
{
    private static readonly Guid Cust = Guid.NewGuid(), Item = Guid.NewGuid(), Doc = Guid.NewGuid();

    private static SalesReturnOriginal Orig(decimal qty, decimal returned = 0m, bool tracked = true, bool final = true) => new(Doc, 1, Cust, "USD", final, qty, returned, tracked);
    private static SalesReturnRequest Req(decimal qty, bool open = true) => new(Cust, "USD", open, qty);
    private static SalesTrackedPlanResult Plan(SalesReturnOriginal? o, SalesReturnRequest r, IReadOnlyList<SalesDeliveredIdentity> d, IReadOnlyList<SalesTrackingRow> rows, IReadOnlyList<SalesSerialFact>? ser = null) =>
        SalesReturnLineagePlanner.Plan(o, r, Item, d, rows, ser ?? []);

    [Fact]
    public void A_lot_return_within_what_the_original_delivered_plans_inflows()
    {
        var r = Plan(Orig(10m), Req(4m), [new("L1", null, 10m, 0m)], [new("L1", null, 4m)]);
        Assert.True(r.Accepted, r.RefusalCode);
        Assert.Equal([new SalesTrackingMovement(1, Item, "L1", null, 4m, 1)], r.Plan!.Movements);
    }

    [Fact]
    public void A_serial_return_needs_the_serial_to_be_out_of_stock_and_delivered_by_the_original()
    {
        var delivered = new SalesDeliveredIdentity[] { new(null, "S1", 1m, 0m) };
        var rows = new SalesTrackingRow[] { new(null, "S1", 1m) };
        Assert.True(Plan(Orig(1m), Req(1m), delivered, rows, [new(Item, "S1", false, null, null)]).Accepted);
        Assert.Equal(SalesReturnLineageRefusal.SerialAlreadyInStock, Plan(Orig(1m), Req(1m), delivered, rows, [new(Item, "S1", true, Guid.NewGuid(), null)]).RefusalCode);
        Assert.Equal(SalesTrackedRefusal.SerialNotFound, Plan(Orig(1m), Req(1m), delivered, rows).RefusalCode);
        Assert.Equal(SalesReturnLineageRefusal.RowNotDelivered, Plan(Orig(1m), Req(1m), delivered, [new(null, "S9", 1m)], [new(Item, "S9", false, null, null)]).RefusalCode);
        Assert.Equal(SalesReturnLineageRefusal.ExceedsDelivered, Plan(Orig(1m), Req(1m), [new(null, "S1", 1m, 1m)], rows, [new(Item, "S1", false, null, null)]).RefusalCode);
    }

    [Fact]
    public void Eligibility_rules_still_apply_first_and_the_tracked_refusal_is_the_one_being_completed()
    {
        var d = new SalesDeliveredIdentity[] { new("L1", null, 10m, 0m) }; var rows = new SalesTrackingRow[] { new("L1", null, 1m) };
        Assert.Equal(SalesReturnRefusal.OriginalRequired, Plan(null, Req(1m), d, rows).RefusalCode);
        Assert.Equal(SalesReturnRefusal.OriginalNotFinal, Plan(Orig(10m, final: false), Req(1m), d, rows).RefusalCode);
        Assert.Equal(SalesReturnRefusal.PeriodNotOpen, Plan(Orig(10m), Req(1m, open: false), d, rows).RefusalCode);
        Assert.Equal(SalesReturnRefusal.QuantityExceedsReturnable, Plan(Orig(10m, returned: 9m), Req(2m), d, [new("L1", null, 2m)]).RefusalCode);
        Assert.Equal(SalesReturnRefusal.NonPositiveQuantity, Plan(Orig(10m), Req(0m), d, rows).RefusalCode);
        Assert.Equal(SalesReturnRefusal.PartyDiffers, Plan(Orig(10m), new(Guid.NewGuid(), "USD", true, 1m), d, rows).RefusalCode);
    }

    [Fact]
    public void Rows_are_required_shaped_and_must_add_up_to_the_returned_quantity()
    {
        var d = new SalesDeliveredIdentity[] { new("L1", null, 10m, 0m) };
        Assert.Equal(SalesTrackedRefusal.TrackingRowsRequired, Plan(Orig(10m), Req(1m), d, []).RefusalCode);
        Assert.Equal(SalesTrackedRefusal.RowShapeInvalid, Plan(Orig(10m), Req(1m), d, [new("L1", "S1", 1m)]).RefusalCode);
        Assert.Equal(SalesTrackedRefusal.QuantityMismatch, Plan(Orig(10m), Req(2m), d, [new("L1", null, 1m)]).RefusalCode);
        Assert.Equal(SalesTrackedRefusal.SerialQuantityNotOne, Plan(Orig(10m), Req(2m), d, [new(null, "S1", 2m)]).RefusalCode);
    }

    [Fact]
    public void An_untracked_original_takes_no_rows_and_plans_nothing()
    {
        Assert.Empty(Plan(Orig(5m, tracked: false), Req(2m), [], []).Plan!.Movements);
        Assert.Equal(SalesReturnLineageRefusal.RowsOnUntrackedOriginal, Plan(Orig(5m, tracked: false), Req(2m), [], [new("L1", null, 2m)]).RefusalCode);
    }

    [Fact]
    public void Property_a_series_of_returns_never_returns_more_than_delivered_per_lot_and_ends_exactly_at_the_delivered_quantity()
    {
        var rnd = new Random(31);
        for (var iter = 0; iter < 200; iter++)
        {
            var lots = Enumerable.Range(1, rnd.Next(1, 4)).Select(i => ($"L{i}", (decimal)rnd.Next(1, 20))).ToList();
            var total = lots.Sum(l => l.Item2);
            var returned = lots.ToDictionary(l => l.Item1, _ => 0m);
            decimal done = 0m;
            while (done < total)
            {
                var open = lots.Where(l => returned[l.Item1] < l.Item2).ToList();
                var pick = open[rnd.Next(open.Count)];
                var q = rnd.Next(1, (int)(pick.Item2 - returned[pick.Item1]) + 1);
                var delivered = lots.Select(l => new SalesDeliveredIdentity(l.Item1, null, l.Item2, returned[l.Item1])).ToList();
                var res = Plan(Orig(total, done), Req(q), delivered, [new(pick.Item1, null, q)]);
                Assert.True(res.Accepted, res.RefusalCode);
                Assert.Equal(q, res.Plan!.Movements.Sum(m => m.Quantity));
                Assert.All(res.Plan.Movements, m => Assert.Equal(1, m.Direction));
                // one unit more of the same lot is refused once the lot is exhausted
                returned[pick.Item1] += q; done += q;
                if (returned[pick.Item1] == pick.Item2)
                {
                    var again = lots.Select(l => new SalesDeliveredIdentity(l.Item1, null, l.Item2, returned[l.Item1])).ToList();
                    if (done < total) Assert.Equal(SalesReturnLineageRefusal.ExceedsDelivered, Plan(Orig(total, done), Req(1m), again, [new(pick.Item1, null, 1m)]).RefusalCode);
                }
            }
            Assert.Equal(total, done);
            Assert.Equal(SalesReturnRefusal.QuantityExceedsReturnable, Plan(Orig(total, total), Req(1m), [], [new("L1", null, 1m)]).RefusalCode);
        }
    }
}
