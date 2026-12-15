using Hasm.Infrastructure.Sales.Returns;
using Xunit;

namespace Hasm.Infrastructure.Tests.Lw22;

public sealed class SalesReturnEligibilityTests
{
    private static readonly Guid Cust = Guid.NewGuid();
    private static SalesReturnOriginal Orig(decimal qty = 10m, decimal returned = 0m, bool final = true, bool tracked = false, string cur = "USD", Guid? cust = null) => new(Guid.NewGuid(), 1, cust ?? Cust, cur, final, qty, returned, tracked);
    private static SalesReturnRequest Req(decimal q = 4m, bool open = true, string cur = "USD", Guid? cust = null) => new(cust ?? Cust, cur, open, q);

    [Fact]
    public void A_valid_return_is_eligible_and_reports_what_remains()
    {
        var r = SalesReturnEligibilityCheck.Check(Orig(10m, 3m), Req(4m));
        Assert.True(r.Eligible);
        Assert.Equal(3m, r.RemainingAfter);
        Assert.Null(r.RefusalCode);
    }

    [Fact]
    public void Returning_exactly_the_remainder_is_allowed_one_more_is_not()
    {
        Assert.True(SalesReturnEligibilityCheck.Check(Orig(10m, 6m), Req(4m)).Eligible);
        var over = SalesReturnEligibilityCheck.Check(Orig(10m, 6m), Req(4.0001m));
        Assert.Equal((false, SalesReturnRefusal.QuantityExceedsReturnable, 4m), (over.Eligible, over.RefusalCode, over.RemainingAfter));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void A_non_positive_quantity_is_refused(int q) =>
        Assert.Equal(SalesReturnRefusal.NonPositiveQuantity, SalesReturnEligibilityCheck.Check(Orig(), Req(q)).RefusalCode);

    [Fact]
    public void Every_other_refusal_has_its_stable_code()
    {
        Assert.Equal(SalesReturnRefusal.OriginalRequired, SalesReturnEligibilityCheck.Check(null, Req()).RefusalCode);
        Assert.Equal(SalesReturnRefusal.OriginalNotFinal, SalesReturnEligibilityCheck.Check(Orig(final: false), Req()).RefusalCode);
        Assert.Equal(SalesReturnRefusal.PartyDiffers, SalesReturnEligibilityCheck.Check(Orig(), Req(cust: Guid.NewGuid())).RefusalCode);
        Assert.Equal(SalesReturnRefusal.CurrencyDiffers, SalesReturnEligibilityCheck.Check(Orig(), Req(cur: "EUR")).RefusalCode);
        Assert.Equal(SalesReturnRefusal.PeriodNotOpen, SalesReturnEligibilityCheck.Check(Orig(), Req(open: false)).RefusalCode);
        Assert.Equal(SalesReturnRefusal.TrackedItemNotSupported, SalesReturnEligibilityCheck.Check(Orig(tracked: true), Req()).RefusalCode);
        Assert.Equal(SalesReturnRefusal.OriginalInconsistent, SalesReturnEligibilityCheck.Check(Orig(10m, 11m), Req()).RefusalCode);
        Assert.Equal(SalesReturnRefusal.OriginalInconsistent, SalesReturnEligibilityCheck.Check(Orig(0m), Req()).RefusalCode);
    }

    [Fact]
    public void A_fully_returned_line_refuses_any_further_return_and_reports_zero_remaining()
    {
        var r = SalesReturnEligibilityCheck.Check(Orig(10m, 10m), Req(0.0001m));
        Assert.Equal((false, SalesReturnRefusal.QuantityExceedsReturnable, 0m), (r.Eligible, r.RefusalCode, r.RemainingAfter));
    }

    [Fact]
    public void Sequential_partial_returns_never_exceed_the_sold_quantity()
    {
        decimal returned = 0m;
        foreach (var q in new[] { 3m, 3m, 3m })
        {
            var r = SalesReturnEligibilityCheck.Check(Orig(10m, returned), Req(q));
            Assert.True(r.Eligible);
            returned += q;
            Assert.Equal(10m - returned, r.RemainingAfter);
        }
        // 9 of 10 returned; a replay of the same 3 is refused, the last 1 is accepted.
        Assert.Equal(SalesReturnRefusal.QuantityExceedsReturnable, SalesReturnEligibilityCheck.Check(Orig(10m, returned), Req(3m)).RefusalCode);
        Assert.Equal(0m, SalesReturnEligibilityCheck.Check(Orig(10m, returned), Req(1m)).RemainingAfter);
    }

    [Fact]
    public void The_currency_comparison_is_exact_and_a_negative_returned_quantity_is_an_inconsistent_original()
    {
        Assert.Equal(SalesReturnRefusal.CurrencyDiffers, SalesReturnEligibilityCheck.Check(Orig(), Req(cur: "usd")).RefusalCode);
        Assert.Equal(SalesReturnRefusal.OriginalInconsistent, SalesReturnEligibilityCheck.Check(Orig(10m, -1m), Req()).RefusalCode);
    }

    [Fact]
    public void Refusal_precedence_is_stable_and_refusals_after_the_original_checks_report_the_remainder()
    {
        // not final wins over every request defect
        Assert.Equal(SalesReturnRefusal.OriginalNotFinal, SalesReturnEligibilityCheck.Check(Orig(final: false, tracked: true), Req(-1m, open: false, cur: "EUR", cust: Guid.NewGuid())).RefusalCode);
        // inconsistent original wins over request defects
        Assert.Equal(SalesReturnRefusal.OriginalInconsistent, SalesReturnEligibilityCheck.Check(Orig(10m, 12m), Req(-1m)).RefusalCode);
        // quantity, then party, then currency, then tracked, then period, then returnable
        Assert.Equal(SalesReturnRefusal.NonPositiveQuantity, SalesReturnEligibilityCheck.Check(Orig(tracked: true), Req(0m, open: false, cur: "EUR", cust: Guid.NewGuid())).RefusalCode);
        Assert.Equal(SalesReturnRefusal.PartyDiffers, SalesReturnEligibilityCheck.Check(Orig(tracked: true), Req(open: false, cur: "EUR", cust: Guid.NewGuid())).RefusalCode);
        Assert.Equal(SalesReturnRefusal.CurrencyDiffers, SalesReturnEligibilityCheck.Check(Orig(tracked: true), Req(open: false, cur: "EUR")).RefusalCode);
        Assert.Equal(SalesReturnRefusal.TrackedItemNotSupported, SalesReturnEligibilityCheck.Check(Orig(tracked: true), Req(99m, open: false)).RefusalCode);
        var period = SalesReturnEligibilityCheck.Check(Orig(10m, 4m), Req(99m, open: false));
        Assert.Equal((SalesReturnRefusal.PeriodNotOpen, 6m), (period.RefusalCode, period.RemainingAfter));
    }

    [Fact]
    public void A_null_request_is_a_programming_error()
    {
        Assert.Throws<ArgumentNullException>(() => SalesReturnEligibilityCheck.Check(Orig(), null!));
    }

    [Fact]
    public void The_check_is_pure_it_carries_no_journal_or_amount_shape()
    {
        var names = typeof(SalesReturnEligibility).GetProperties().Select(p => p.Name).Order().ToArray();
        Assert.Equal(["Eligible", "RefusalCode", "RemainingAfter"], names);
    }
}
