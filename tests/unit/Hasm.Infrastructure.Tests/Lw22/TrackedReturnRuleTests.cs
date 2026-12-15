using Hasm.Infrastructure.Inventory.TrackedReturns;
using Xunit;

namespace Hasm.Infrastructure.Tests.Lw22;

public sealed class TrackedReturnRuleTests
{
    private static readonly Guid Cust = Guid.NewGuid();
    private static readonly DateOnly Today = new(2026, 6, 1);
    private static TrackedDispatchFact Lot(decimal disp = 10m, decimal ret = 0m, DateOnly? exp = null, Guid? cust = null) => new(cust ?? Cust, TrackingKind.Lot, "LOT-1", disp, ret, exp);
    private static DateTime At(DateOnly d) => d.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc);
    private static TrackedReturnRequest Req(decimal q = 2m, string? id = "LOT-1", TrackingKind k = TrackingKind.Lot, DateOnly? d = null, Guid? cust = null) => new(cust ?? Cust, k, id, q, d ?? Today, At(d ?? Today));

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
        Assert.True(TrackedReturnRule.Decide(Lot(exp: exp), Req(d: Today) with { PostedAtUtc = At(Today.AddDays(4)) }).Accepted);
        Assert.Equal("receipt_expired", TrackedReturnRule.Decide(Lot(exp: exp), Req(d: Today) with { PostedAtUtc = At(exp) }).RefusalCode);
        Assert.Equal("receipt_expired", TrackedReturnRule.Decide(Lot(exp: exp), Req(d: exp) with { PostedAtUtc = At(Today) }).RefusalCode);
        Assert.True(TrackedReturnRule.Decide(Lot(exp: exp), Req(d: Today.AddDays(4)) with { PostedAtUtc = At(Today) }).Accepted);
    }

    [Fact]
    public void A_serial_with_an_expiry_follows_the_same_boundary_including_posting_on_the_expiry_day()
    {
        TrackedDispatchFact Ser(DateOnly? exp) => new(Cust, TrackingKind.Serial, "SN-1", 1m, 0m, exp);
        Assert.True(TrackedReturnRule.Decide(Ser(Today.AddDays(1)), Req(1m, "SN-1", TrackingKind.Serial)).Accepted);
        var onDay = TrackedReturnRule.Decide(Ser(Today), Req(1m, "SN-1", TrackingKind.Serial));
        Assert.Equal(TrackedReturnRefusal.ReceiptExpired, onDay.RefusalCode);
        // posting date LATER than the return date crosses the expiry: only the posting-date leg makes this refusal
        Assert.Equal(TrackedReturnRefusal.ReceiptExpired, TrackedReturnRule.Decide(Ser(Today.AddDays(1)), Req(1m, "SN-1", TrackingKind.Serial) with { PostedAtUtc = At(Today.AddDays(2)) }).RefusalCode);
    }

    [Theory]
    [InlineData(DateTimeKind.Local)]
    [InlineData(DateTimeKind.Unspecified)]
    public void A_posting_instant_that_is_not_UTC_is_rejected(DateTimeKind kind)
    {
        var r = Req() with { PostedAtUtc = DateTime.SpecifyKind(At(Today), kind) };
        Assert.Throws<ArgumentException>(() => TrackedReturnRule.Decide(Lot(), r));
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
    public void The_identifier_is_trimmed_but_otherwise_matched_exactly()
    {
        Assert.True(TrackedReturnRule.Decide(Lot(), Req(id: "  LOT-1 ")).Accepted);
        Assert.Equal(TrackedReturnRefusal.LineageRequired, TrackedReturnRule.Decide(Lot(), Req(id: "lot-1")).RefusalCode);
        Assert.Equal(TrackedReturnRefusal.LineageRequired, TrackedReturnRule.Decide(Lot(), Req(id: "LOT-1x")).RefusalCode);
    }

    [Fact]
    public void A_refusal_carries_no_disposition_and_an_acceptance_carries_no_refusal_code()
    {
        var refused = TrackedReturnRule.Decide(Lot(), Req(0m));
        Assert.Equal((false, null), (refused.Accepted, refused.Disposition));
        var ok = TrackedReturnRule.Decide(Lot(), Req());
        Assert.Equal((true, null), (ok.Accepted, ok.RefusalCode));
    }

    [Fact]
    public void Refusal_precedence_is_quantity_then_lineage_then_customer_then_serial_then_balance()
    {
        // Every defect at once: the non-positive quantity is reported first.
        Assert.Equal(TrackedReturnRefusal.NonPositiveQuantity, TrackedReturnRule.Decide(Lot(cust: Guid.NewGuid()), Req(-1m, "nope")).RefusalCode);
        // Wrong lot AND other customer: lineage wins, so another customer's lot is not even confirmed to exist.
        Assert.Equal(TrackedReturnRefusal.LineageRequired, TrackedReturnRule.Decide(Lot(cust: Guid.NewGuid()), Req(id: "nope")).RefusalCode);
        // Other customer AND over-quantity: the customer refusal wins.
        Assert.Equal(TrackedReturnRefusal.NotDispatchedToCustomer, TrackedReturnRule.Decide(Lot(cust: Guid.NewGuid()), Req(99m)).RefusalCode);
        // Serial of 2 on a serial already returned: the quantity-shape refusal wins over balance.
        var returned = new TrackedDispatchFact(Cust, TrackingKind.Serial, "SN-9", 1m, 1m, null);
        Assert.Equal(TrackedReturnRefusal.SerialQuantityMustBeOne, TrackedReturnRule.Decide(returned, Req(2m, "SN-9", TrackingKind.Serial)).RefusalCode);
    }

    [Fact]
    public void Returning_exactly_the_remaining_quantity_is_accepted_and_a_second_full_return_is_refused()
    {
        Assert.True(TrackedReturnRule.Decide(Lot(10m, 7m), Req(3m)).Accepted);
        // After that return the recorded returned quantity is 10; any further return is refused (no double return).
        Assert.Equal(TrackedReturnRefusal.QuantityExceedsDispatched, TrackedReturnRule.Decide(Lot(10m, 10m), Req(0.001m)).RefusalCode);
        // Fractional lot quantities are honoured exactly.
        Assert.True(TrackedReturnRule.Decide(Lot(10m, 9.5m), Req(0.5m)).Accepted);
        Assert.Equal(TrackedReturnRefusal.QuantityExceedsDispatched, TrackedReturnRule.Decide(Lot(10m, 9.5m), Req(0.501m)).RefusalCode);
    }

    [Fact]
    public void A_corrupt_negative_returned_quantity_fails_closed()
    {
        Assert.Equal(TrackedReturnRefusal.QuantityExceedsDispatched, TrackedReturnRule.Decide(Lot(10m, -5m), Req(1m)).RefusalCode);
    }

    [Fact]
    public void An_expired_over_quantity_return_is_refused_and_an_expired_partial_or_serial_is_refused_at_receipt()
    {
        var expired = Today.AddDays(-30);
        Assert.Equal(TrackedReturnRefusal.QuantityExceedsDispatched, TrackedReturnRule.Decide(Lot(10m, 9m, expired), Req(2m)).RefusalCode);
        var partial = TrackedReturnRule.Decide(Lot(10m, 5m, expired), Req(5m));
        // D-256 CQ-3/CQ-13, D-481: expired stock is refused at receipt (corrected rule; the earlier NotSaleable acceptance is gone).
        Assert.False(partial.Accepted);
        Assert.Equal(TrackedReturnRefusal.ReceiptExpired, partial.RefusalCode);
        // A serial with an expiry follows the same rule.
        var serial = new TrackedDispatchFact(Cust, TrackingKind.Serial, "SN-9", 1m, 0m, expired);
        var serialDecision = TrackedReturnRule.Decide(serial, Req(1m, "SN-9", TrackingKind.Serial));
        Assert.False(serialDecision.Accepted);
        Assert.Equal(TrackedReturnRefusal.ReceiptExpired, serialDecision.RefusalCode);
    }

    [Fact]
    public void A_null_request_is_a_programming_error()
    {
        Assert.Throws<ArgumentNullException>(() => TrackedReturnRule.Decide(Lot(), null!));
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
