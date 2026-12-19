namespace Hasm.Infrastructure.Purchasing;

/// <summary>An open register item reduced to what K13 needs: charge type and signed amount (cost positive, reduction negative).</summary>
public sealed record LandedCostOpenItem(string ChargeType, decimal SignedAmount);

public sealed record LandedCostClearingTypeResult(string ChargeType, decimal LedgerBalance, decimal RegisterSignedSum, decimal Difference, bool Holds, bool UnknownToRegister);

public sealed record LandedCostClearingReport(IReadOnlyList<LandedCostClearingTypeResult> Types, bool Holds);

/// <summary>
/// B2-PUR-3 (contract section 9, K13): per charge type, the amount held on the clearing account (a PARAMETER, same signing: cost positive, reduction negative) equals the signed sum of the register's open items of that type.
/// A type present only on the ledger side is reported (UnknownToRegister), never ignored. Reads no ledger.
/// </summary>
public static class LandedCostClearingReconciliation
{
    public static LandedCostClearingReport Reconcile(IReadOnlyDictionary<string, decimal> clearingBalanceByType, IEnumerable<LandedCostOpenItem> openItems)
    {
        ArgumentNullException.ThrowIfNull(clearingBalanceByType); ArgumentNullException.ThrowIfNull(openItems);
        var reg = openItems.GroupBy(i => i.ChargeType, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Sum(i => i.SignedAmount), StringComparer.Ordinal);
        var types = clearingBalanceByType.Keys.Concat(reg.Keys).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
            .Select(t =>
            {
                var l = clearingBalanceByType.TryGetValue(t, out var lb) ? lb : 0m;
                var known = reg.TryGetValue(t, out var rs);
                var r = known ? rs : 0m;
                return new LandedCostClearingTypeResult(t, l, r, l - r, l == r, !known);
            }).ToList();
        return new(types, types.All(t => t.Holds));
    }
}
