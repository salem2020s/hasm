using System.Numerics;

namespace Hasm.Infrastructure.CommercialAccounting;

/// <summary>One stored (or proposed) reconciliation link of ONE delivery line, in chronological order: quantity, released amount, final flag.</summary>
public sealed record ReconciledLinkState(decimal Quantity, decimal Amount, bool Final);

/// <summary>The judgment of one delivery line's reconciliation sequence: Ok (Refusal null) or the stable code of the FIRST violated rule.</summary>
public sealed record ReconciliationJudgment(string? Refusal)
{
    public bool IsOk => Refusal is null;
}

/// <summary>
/// PURE judge of a delivery line's reconciliation sequence (Phase 3.13 S4d-6a; design 3.3 and the invariant I2): the independent re-check that the SERVICE (6d) and the report run over what the planner produced or what is stored, because the database (6c) enforces only the bounds and the final equality, not the cumulative-rounding amount of a non-final link.
/// Rules, in order: every link quantity is above zero (an AMOUNT of zero is legitimate: with cumulative rounding qty 5 / net 3 releases 1, 0, 1, 0, 1 over five 1-unit links; design 3.4 item 2 says the line guard refuses a zero amount, a conflict reported to 6c); the cumulative quantity never exceeds the recognized quantity and the cumulative amount never exceeds the recognized net (<c>accounting_reconciliation_exceeds_recognized</c>);
/// every link's amount is exactly the cumulative release of the method (<c>accounting_unbilled_inconsistent</c>); <c>final</c> is exactly "cumulative quantity = recognized quantity", and a final link leaves the cumulative amount equal to the recognized net, so no residual can strand in unbilled.
/// Malformed input (negative, scale) throws. Reads nothing; returns data only.
/// </summary>
public static class CommercialReconciliationJudge
{
    public static ReconciliationJudgment Judge(decimal recognizedQuantity, decimal recognizedNet, int minorUnits, IReadOnlyList<ReconciledLinkState> chronologicalLinks)
    {
        ArgumentNullException.ThrowIfNull(chronologicalLinks);
        if (minorUnits is < 0 or > 8) throw new ArgumentOutOfRangeException(nameof(minorUnits));
        var q = CommercialReconciliationPlanner.Qty(recognizedQuantity); var net = CommercialReconciliationPlanner.Money(recognizedNet, minorUnits);
        if (q.IsZero) throw new ArgumentException("The recognized quantity must be above zero.", nameof(recognizedQuantity));
        BigInteger cq = 0, ca = 0;
        foreach (var link in chronologicalLinks)
        {
            ArgumentNullException.ThrowIfNull(link);
            var lq = CommercialReconciliationPlanner.Qty(link.Quantity); var la = CommercialReconciliationPlanner.Money(link.Amount, minorUnits);
            if (lq.IsZero) return new(CommercialReconciliationRefusals.UnbilledInconsistent);
            var next = cq + lq;
            if (next > q || ca + la > net) return new(CommercialReconciliationRefusals.ExceedsRecognized);
            var expected = CommercialReconciliationPlanner.Cumulative(net, next, q) - CommercialReconciliationPlanner.Cumulative(net, cq, q);
            if (la != expected) return new(CommercialReconciliationRefusals.UnbilledInconsistent);
            cq = next; ca += la;
            if (link.Final != (cq == q)) return new(CommercialReconciliationRefusals.UnbilledInconsistent);
            if (cq == q && ca != net) return new(CommercialReconciliationRefusals.UnbilledInconsistent);
        }
        return new(null);
    }
}
