namespace Hasm.Infrastructure.Inventory.CostOfSales;

/// <summary>One cost-of-sales effect read from the costing ledger (a COGS recognition is positive, a return reversal negative). Amounts are in the company base currency.</summary>
public sealed record CostOfSalesLedgerLine(DateOnly Date, Guid ItemId, decimal Amount, bool IsReversal);

/// <summary>Why a statement is not applicable (Q-INV-015: "not applicable", never zero). InvalidLedgerData: an in-period line contradicts the sign contract (positive reversal or negative recognition); no total is produced.</summary>
public enum CostOfSalesNotApplicableReason { None = 0, NoCostingData = 1, InvalidPeriod = 2, InvalidLedgerData = 3 }

/// <summary>The derived statement: applicable with a total and per-item lines, or not applicable with a reason and NO numeric total.</summary>
public sealed record CostOfSalesStatement(bool Applicable, CostOfSalesNotApplicableReason Reason, decimal? Total, IReadOnlyList<CostOfSalesItemLine> Items);

public sealed record CostOfSalesItemLine(Guid ItemId, decimal Amount);

/// <summary>
/// LW-M28 M-A / T-INV-010: a pure read-only derivation of the cost-of-sales statement from costing-ledger lines. It posts nothing and opens no gate. With no line in the period the statement is NOT APPLICABLE and carries no
/// total (a null, never 0): an absent figure must not read as a computed zero. Lines outside the period are ignored; a reversal line is expected to carry the negative effect, so a net of zero from real lines is still applicable.
/// </summary>
public static class CostOfSalesDerivation
{
    public static CostOfSalesStatement Derive(IEnumerable<CostOfSalesLedgerLine> ledger, DateOnly from, DateOnly to)
    {
        ArgumentNullException.ThrowIfNull(ledger);
        if (to < from) return new CostOfSalesStatement(false, CostOfSalesNotApplicableReason.InvalidPeriod, null, []);
        var inPeriod = ledger.Where(l => l.Date >= from && l.Date <= to).ToList();
        if (inPeriod.Count == 0) return new CostOfSalesStatement(false, CostOfSalesNotApplicableReason.NoCostingData, null, []);
        // fail closed: a recognition must not be negative and a reversal must not be positive; netting contradictory lines would silently misstate the total (zero amounts keep their existing meaning)
        if (inPeriod.Any(l => (l.IsReversal && l.Amount > 0m) || (!l.IsReversal && l.Amount < 0m))) return new CostOfSalesStatement(false, CostOfSalesNotApplicableReason.InvalidLedgerData, null, []);
        var items = inPeriod.GroupBy(l => l.ItemId).Select(g => new CostOfSalesItemLine(g.Key, g.Sum(l => l.Amount))).OrderBy(i => i.ItemId).ToList();
        return new CostOfSalesStatement(true, CostOfSalesNotApplicableReason.None, items.Sum(i => i.Amount), items);
    }
}
