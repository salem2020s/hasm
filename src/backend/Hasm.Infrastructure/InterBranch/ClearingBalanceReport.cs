namespace Hasm.Infrastructure.InterBranch;

/// <summary>Phase 3.22(b): pure "clearing nets to zero" computation over already-read posted journal lines of the clearing accounts. The clearing-account mapping is an open owner question (AR-35), so the caller supplies the account ids; this code assumes nothing.</summary>
public sealed record ClearingLine(Guid AccountId, Guid BranchId, string Currency, decimal Debit, decimal Credit);

public sealed record ClearingBalance(Guid AccountId, Guid BranchId, string Currency, decimal Net);

public sealed record ClearingNetting(Guid AccountId, string Currency, decimal Total, IReadOnlyList<ClearingBalance> ByBranch)
{
    public bool NetsToZero => Total == 0;
}

public static class ClearingBalanceReport
{
    /// <summary>Per clearing account and currency: net (debit minus credit) by branch and the total across branches. A non-zero total is shown, never adjusted. Only the supplied clearing accounts are included.</summary>
    public static IReadOnlyList<ClearingNetting> Compute(IEnumerable<ClearingLine> lines, IReadOnlySet<Guid> clearingAccounts)
    {
        ArgumentNullException.ThrowIfNull(clearingAccounts);
        return lines.Where(l => clearingAccounts.Contains(l.AccountId))
            .GroupBy(l => (l.AccountId, l.Currency))
            .OrderBy(g => g.Key.AccountId).ThenBy(g => g.Key.Currency, StringComparer.Ordinal)
            .Select(g =>
            {
                var by = g.GroupBy(l => l.BranchId).OrderBy(b => b.Key)
                    .Select(b => new ClearingBalance(g.Key.AccountId, b.Key, g.Key.Currency, b.Sum(l => l.Debit - l.Credit))).ToList();
                return new ClearingNetting(g.Key.AccountId, g.Key.Currency, by.Sum(b => b.Net), by);
            }).ToList();
    }
}
