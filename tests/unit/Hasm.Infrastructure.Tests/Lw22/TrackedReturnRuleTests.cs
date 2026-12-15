using Hasm.Infrastructure.Inventory.TrackedReturns;
using Xunit;

namespace Hasm.Infrastructure.Tests.Lw22;

public sealed class TrackedReturnRuleTests
{
    private static readonly Guid Cust = Guid.NewGuid();
    private static readonly DateOnly Today = new(2026, 6, 1);
    private static TrackedDispatchFact Lot(decimal disp = 10m, decimal ret = 0m, DateOnly? exp = null, Guid? cust = null) => new(cust ?? Cust, TrackingKind.Lot, "LOT-1", disp, ret, exp);
    private static TrackedReturnRequest Req(decimal q = 2m, string? id = "LOT-1", TrackingKind k = TrackingKind.Lot, DateOnly? d = null, Guid? cust = null) => new(cust ?? Cust, k, id, q, d ?? Today);

    [Fact]
    public void An_in_date_lot_returns_saleable_and_the_day_before_expiry_is_in_date()
    {
        Assert.Equal(ReturnDisposition.Saleable, TrackedReturnRule.Decide(Lot(), Req()).Disposition);
        Assert.Equal(ReturnDisposition.Saleable, TrackedReturnRule.Decide(Lot(exp: Today.AddDays(1)), Req()).Disposition);
    }

    [Fact]
    public void The_expiry_day_itself_is_expired_and_the_return_is_refused_at_receipt()
    {
        var d = TrackedReturnRule.Decide(Lot(exp: Today), Req());
        Assert.False(d.Accepted);
        Assert.Equal("receipt_expired", d.RefusalCode);
        Assert.Null(d.Disposition);
    }

    [Fact]
    public void Expired_goods_are_refused_never_accepted_back_in_any_disposition()
    {
        var d = TrackedReturnRule.Decide(Lot(exp: Today.AddDays(-1)), Req());
        Assert.False(d.Accepted);
        Assert.Equal(TrackedReturnRefusal.ReceiptExpired, d.RefusalCode);
    }

    [Fact]
    public void The_operative_date_is_the_later_of_the_effective_and_posting_dates()
    {
        var exp = Today.AddDays(5);
        Assert.True(TrackedReturnRule.Decide(Lot(exp: exp), Req(d: Today) with { PostingDate = Today.AddDays(4) }).Accepted);
        Assert.Equal("receipt_expired", TrackedReturnRule.Decide(Lot(exp: exp), Req(d: Today) with { PostingDate = exp }).RefusalCode);
        Assert.Equal("receipt_expired", TrackedReturnRule.Decide(Lot(exp: exp), Req(d: exp) with { PostingDate = Today }).RefusalCode);
        Assert.True(TrackedReturnRule.Decide(Lot(exp: exp), Req(d: Today.AddDays(4)) with { PostingDate = Today }).Accepted);
    }

    [Fact]
    public void Lineage_is_required_and_the_server_never_picks_a_lot()
    {
        Assert.Equal(TrackedReturnRefusal.LineageRequired, TrackedReturnRule.Decide(Lot(), Req(id: null)).RefusalCode);
        Assert.Equal(TrackedReturnRefusal.LineageRequired, TrackedReturnRule.Decide(Lot(), Req(id: "  ")).RefusalCode);
        Assert.Equal(TrackedReturnRefusal.LineageRequired, TrackedReturnRule.Decide(Lot(), Req(id: "LOT-2")).RefusalCode);
        Assert.Equal(TrackedReturnRefusal.LineageRequired, TrackedReturnRule.Decide(null, Req()).RefusalCode);
        Assert.Equal(TrackedReturnRefusal.LineageRequired, TrackedReturnRule.Decide(Lot(), Req(k: TrackingKind.Serial)).RefusalCode);
    }

    [Fact]
    public void A_unit_dispatched_to_another_customer_is_refused()
    {
        Assert.Equal(TrackedReturnRefusal.NotDispatchedToCustomer, TrackedReturnRule.Decide(Lot(cust: Guid.NewGuid()), Req()).RefusalCode);
    }

    [Fact]
    public void The_quantity_cannot_exceed_dispatched_minus_returned_and_a_serial_is_exactly_one()
    {
        Assert.True(TrackedReturnRule.Decide(Lot(10m, 8m), Req(2m)).Accepted);
        Assert.Equal(TrackedReturnRefusal.QuantityExceedsDispatched, TrackedReturnRule.Decide(Lot(10m, 8m), Req(2.5m)).RefusalCode);
        Assert.Equal(TrackedReturnRefusal.NonPositiveQuantity, TrackedReturnRule.Decide(Lot(), Req(0m)).RefusalCode);
        var serial = new TrackedDispatchFact(Cust, TrackingKind.Serial, "SN-9", 1m, 0m, null);
        Assert.True(TrackedReturnRule.Decide(serial, Req(1m, "SN-9", TrackingKind.Serial)).Accepted);
        Assert.Equal(TrackedReturnRefusal.SerialQuantityMustBeOne, TrackedReturnRule.Decide(serial, Req(2m, "SN-9", TrackingKind.Serial)).RefusalCode);
        var returned = new TrackedDispatchFact(Cust, TrackingKind.Serial, "SN-9", 1m, 1m, null);
        Assert.Equal(TrackedReturnRefusal.QuantityExceedsDispatched, TrackedReturnRule.Decide(returned, Req(1m, "SN-9", TrackingKind.Serial)).RefusalCode);
    }
}
