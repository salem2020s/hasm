using Hasm.Infrastructure.BankReconciliation;
using Hasm.Infrastructure.InterBranch;
using Hasm.Infrastructure.Recurring;
using Xunit;

namespace Hasm.Infrastructure.Tests;

public class B6PureDomainTests
{
    private static readonly MatchParameters P = new(3, 4, true);
    private static Guid G(int n) => new(n, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
    private static DateOnly D(int day) => new(2026, 3, day);

    [Fact]
    public void ExactOneToOneAndReferencePreferred()
    {
        var s = new[] { new StatementLine(G(1), D(10), 100m, "USD", "INV-7") };
        var l = new[] { new LedgerCandidate(G(10), D(10), 100m, "USD", null), new LedgerCandidate(G(11), D(12), 100m, "USD", "inv-7") };
        var r = StatementMatcher.Suggest(s, l, P);
        var m = Assert.Single(r);
        Assert.Equal(MatchKind.OneToOne, m.Kind);
        Assert.Equal(G(11), m.LedgerLineIds[0]);
        Assert.True(m.ReferenceAgrees);
    }

    [Fact]
    public void OneToManyAndLineUsedOnce()
    {
        var s = new[] { new StatementLine(G(1), D(10), 100m, "USD", null), new StatementLine(G(2), D(10), 100m, "USD", null) };
        var l = new[] { new LedgerCandidate(G(10), D(10), 60m, "USD", null), new LedgerCandidate(G(11), D(10), 40m, "USD", null) };
        var r = StatementMatcher.Suggest(s, l, P);
        var m = Assert.Single(r);
        Assert.Equal(MatchKind.OneToMany, m.Kind);
        Assert.Equal(0m, m.Difference);
    }

    [Fact]
    public void CurrencySignAndWindowRespected_PartialShowsDifference()
    {
        var s = new[] { new StatementLine(G(1), D(10), 100m, "USD", "R1"), new StatementLine(G(2), D(10), -50m, "USD", null) };
        var l = new[] { new LedgerCandidate(G(10), D(10), 100m, "EUR", null), new LedgerCandidate(G(11), D(20), -50m, "USD", null), new LedgerCandidate(G(12), D(11), 70m, "USD", "R1") };
        var r = StatementMatcher.Suggest(s, l, P);
        var m = Assert.Single(r);
        Assert.Equal(MatchKind.Partial, m.Kind);
        Assert.Equal(30m, m.Difference);
        Assert.Empty(StatementMatcher.Suggest(s, l, P with { AllowPartial = false }));
    }

    [Fact]
    public void InvalidParametersRefused() =>
        Assert.Throws<ArgumentException>(() => StatementMatcher.Suggest([], [], new MatchParameters(-1, 3, false)));

    [Fact]
    public void MonthlyCycleDoesNotDriftFromMonthEnd()
    {
        var rule = new RecurrenceRule(RecurrenceUnit.Month, 1, new DateOnly(2026, 1, 31), null);
        Assert.Equal(new DateOnly(2026, 2, 28), RecurrenceSchedule.CycleDate(rule, 1));
        Assert.Equal(new DateOnly(2026, 3, 31), RecurrenceSchedule.CycleDate(rule, 2));
    }

    [Fact]
    public void DueCyclesSkipRunBoundCatchUpAndHonourEnd()
    {
        var rule = new RecurrenceRule(RecurrenceUnit.Week, 1, new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 22));
        var due = RecurrenceSchedule.DueCycles(rule, new DateOnly(2026, 6, 1), new HashSet<int> { 1 }, 2, out var truncated);
        Assert.Equal([0, 2], due);
        Assert.True(truncated);
        var all = RecurrenceSchedule.DueCycles(rule, new DateOnly(2026, 6, 1), new HashSet<int> { 1 }, 10, out truncated);
        Assert.Equal([0, 2, 3], all);
        Assert.False(truncated);
        Assert.Null(RecurrenceSchedule.CycleDate(rule, 4));
        Assert.Empty(RecurrenceSchedule.DueCycles(rule, new DateOnly(2026, 2, 1), new HashSet<int>(), 5, out _));
    }

    [Fact]
    public void IdempotencyKeyStable() =>
        Assert.Equal(RecurrenceSchedule.IdempotencyKey(G(5), 3), RecurrenceSchedule.IdempotencyKey(G(5), 3));

    [Fact]
    public void ClearingNetsToZeroOrShowsDifference()
    {
        Guid acc = G(1), other = G(2), b1 = G(10), b2 = G(11);
        var lines = new[]
        {
            new ClearingLine(acc, b1, "USD", 100m, 0m), new ClearingLine(acc, b2, "USD", 0m, 100m),
            new ClearingLine(acc, b1, "EUR", 10m, 0m), new ClearingLine(other, b1, "USD", 5m, 0m),
        };
        var r = ClearingBalanceReport.Compute(lines, new HashSet<Guid> { acc });
        Assert.Equal(2, r.Count);
        Assert.True(r.Single(x => x.Currency == "USD").NetsToZero);
        Assert.False(r.Single(x => x.Currency == "EUR").NetsToZero);
    }
}
