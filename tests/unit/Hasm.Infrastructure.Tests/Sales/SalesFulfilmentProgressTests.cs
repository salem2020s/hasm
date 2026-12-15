using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.Sales;

namespace Hasm.Infrastructure.Tests.Sales;

public class SalesFulfilmentProgressTests
{
    private static OrderLineFulfilmentInput L(decimal ordered, decimal[]? del = null, decimal[]? inv = null, int no = 1) => new(no, ordered, del ?? [], inv ?? []);
    private static OrderLineProgress P(OrderLineFulfilmentInput l, CommercialMode m = CommercialMode.Separate) { var r = SalesFulfilmentProgress.Line(l, m); Assert.True(r.Accepted, r.RefusalCode); return r.Progress!; }

    [Fact] public void Nothing_delivered() { var p = P(L(10m)); Assert.Equal(10m, p.RemainingToDeliver); Assert.Equal(10m, p.RemainingToInvoice); Assert.False(p.FinalDelivery); }
    [Fact] public void Partial_deliveries_sum_exactly() { var p = P(L(1m, [0.3333333333m, 0.3333333333m, 0.3333333334m])); Assert.Equal(1m, p.Delivered); Assert.Equal(0m, p.RemainingToDeliver); Assert.True(p.FinalDelivery); }
    [Fact] public void Partial_then_not_final() { var p = P(L(10m, [4m])); Assert.Equal(6m, p.RemainingToDeliver); Assert.False(p.FinalDelivery); }
    [Fact] public void Over_delivery_refused_not_clamped() { var r = SalesFulfilmentProgress.Line(L(10m, [6m, 4.0000000001m]), CommercialMode.Separate); Assert.Equal("delivered_exceeds_ordered", r.RefusalCode); Assert.Null(r.Progress); }
    [Fact] public void Invoiced_cannot_exceed_delivered_in_separate_mode() { Assert.Equal("invoiced_exceeds_delivered", SalesFulfilmentProgress.Line(L(10m, [3m], [4m]), CommercialMode.Separate).RefusalCode); }
    [Fact] public void Direct_mode_may_invoice_without_delivery() { var p = P(L(10m, null, [10m]), CommercialMode.Direct); Assert.Equal(0m, p.RemainingToInvoice); }
    [Fact] public void Invoiced_over_ordered_refused() { Assert.Equal("invoiced_exceeds_ordered", SalesFulfilmentProgress.Line(L(10m, null, [10.5m]), CommercialMode.Direct).RefusalCode); }
    [Fact] public void Non_positive_quantities_refused() { Assert.Equal("quantity_not_positive", SalesFulfilmentProgress.Line(L(0m), CommercialMode.Direct).RefusalCode); Assert.Equal("quantity_not_positive", SalesFulfilmentProgress.Line(L(5m, [-1m]), CommercialMode.Direct).RefusalCode); }
    [Fact] public void Remaining_to_invoice_tracks_invoices() { Assert.Equal(7m, P(L(10m, [5m], [3m])).RemainingToInvoice); }
    [Fact] public void Lines_ordered_by_line_number() { var r = SalesFulfilmentProgress.Calculate([L(1m, no: 3), L(1m, no: 1)], CommercialMode.Direct); Assert.Equal([1, 3], r.Select(x => x.LineNo)); }
    [Fact]
    public void Property_random_partial_splits_sum_to_order()
    {
        var rnd = new Random(20261215);
        for (var n = 0; n < 300; n++)
        {
            var ordered = rnd.Next(1, 100000) / 100m; var parts = new List<decimal>(); var left = ordered;
            while (left > 0) { var take = Math.Min(left, Math.Max(0.01m, rnd.Next(1, 5000) / 100m)); parts.Add(take); left -= take; }
            var p = P(L(ordered, [.. parts]), CommercialMode.Separate);
            Assert.Equal(ordered, p.Delivered); Assert.Equal(0m, p.RemainingToDeliver); Assert.True(p.FinalDelivery);
        }
    }
}
