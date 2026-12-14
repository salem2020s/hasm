using Hasm.Infrastructure.Purchasing;

namespace Hasm.Infrastructure.Tests;

/// <summary>Owner decision E-5 (D-605): the receipt-matched clearing journal is never dated before the receipt recognition journal; same date, earlier date, cross-period and closed-period cases.</summary>
public class ClearingDatePolicyTests
{
    private static readonly Guid Rc = Guid.NewGuid(), Rc2 = Guid.NewGuid();
    private static ClearingPeriod P(int month, bool open = true) => new(new DateOnly(2026, month, 1), new DateOnly(2026, month, 1).AddMonths(1).AddDays(-1), open);
    private static ReceiptRecognitionFact Fact(Guid id, DateOnly d, ClearingPeriod p) => new(id, d, p);

    [Fact] public void Same_date_is_accepted() => Assert.True(ClearingDatePolicy.Evaluate(new(2026, 3, 10), P(3), [Fact(Rc, new(2026, 3, 10), P(3))]).Accepted);
    [Fact] public void Later_date_in_the_same_period_is_accepted() => Assert.True(ClearingDatePolicy.Evaluate(new(2026, 3, 20), P(3), [Fact(Rc, new(2026, 3, 10), P(3))]).Accepted);

    [Fact]
    public void Earlier_date_in_the_same_period_is_refused()
    {
        var r = ClearingDatePolicy.Evaluate(new(2026, 3, 9), P(3), [Fact(Rc, new(2026, 3, 10), P(3))]);
        Assert.Equal(ClearingDateRefusal.ClearingBeforeReceiptRecognition, r.RefusalCode);
        Assert.Equal(Rc, r.RefusedReceiptDocumentId);
    }

    [Fact] public void Cross_period_later_open_period_is_accepted() => Assert.True(ClearingDatePolicy.Evaluate(new(2026, 4, 2), P(4), [Fact(Rc, new(2026, 3, 31), P(3, open: false))]).Accepted);
    [Fact] public void Earlier_period_is_refused() => Assert.Equal(ClearingDateRefusal.ClearingBeforeReceiptRecognition, ClearingDatePolicy.Evaluate(new(2026, 2, 28), P(2), [Fact(Rc, new(2026, 3, 1), P(3))]).RefusalCode);

    [Fact]
    public void Earlier_period_with_a_later_date_still_refused_when_periods_are_not_calendar_months()
    {
        // an irregular period table: the clearing date is later than the recognition date but belongs to an EARLIER period start (overlap in a mis-ordered calendar): refused by the period test
        var early = new ClearingPeriod(new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), true);
        var late = new ClearingPeriod(new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 30), true);
        Assert.Equal(ClearingDateRefusal.ClearingPeriodBeforeReceiptPeriod, ClearingDatePolicy.Evaluate(new(2026, 6, 15), early, [Fact(Rc, new(2026, 6, 10), late)]).RefusalCode);
    }

    [Fact] public void Closed_clearing_period_is_refused_and_never_reopened() => Assert.Equal(ClearingDateRefusal.ClearingPeriodNotOpen, ClearingDatePolicy.Evaluate(new(2026, 5, 3), P(5, open: false), [Fact(Rc, new(2026, 3, 10), P(3))]).RefusalCode);
    [Fact] public void Missing_recognition_date_fails_closed() => Assert.Equal(ClearingDateRefusal.ReceiptRecognitionUnknown, ClearingDatePolicy.Evaluate(new(2026, 3, 10), P(3), [new(Rc, null, null)]).RefusalCode);

    [Fact]
    public void Every_receipt_of_the_invoice_is_tested_and_the_first_failure_by_id_is_reported()
    {
        var ids = new[] { Rc, Rc2 }.OrderBy(x => x).ToArray();
        var r = ClearingDatePolicy.Evaluate(new(2026, 3, 10), P(3), [Fact(ids[1], new(2026, 3, 15), P(3)), Fact(ids[0], new(2026, 3, 12), P(3))]);
        Assert.Equal(ids[0], r.RefusedReceiptDocumentId);
    }

    [Fact] public void A_clearing_date_outside_its_period_is_a_stable_refusal_not_an_exception() => Assert.Equal(ClearingDateRefusal.ClearingDateOutsidePeriod, ClearingDatePolicy.Evaluate(new(2026, 4, 1), P(3), []).RefusalCode);
}
