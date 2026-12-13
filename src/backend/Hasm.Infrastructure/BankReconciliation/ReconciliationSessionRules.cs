namespace Hasm.Infrastructure.BankReconciliation;

/// <summary>Phase 3.20 (V-36 B.8): permission codes of the reconciliation management slice. Defined here (not in PermissionCatalog, no preset and no module lists them) so that nothing can grant them before the activation slice registers them. Fail closed: an operation needs its code explicitly.</summary>
public static class ReconciliationPermissions
{
    public const string View = "company.reconciliation.view";                 // the existing, already catalogued read code
    public const string Import = "company.reconciliation.import";
    public const string Match = "company.reconciliation.match";
    public const string Review = "company.reconciliation.review";
    public const string Close = "company.reconciliation.close";
    public const string AcknowledgeFlag = "company.reconciliation.acknowledge";
    public const string DecideLine = "company.reconciliation.decide";
}

/// <summary>The lifecycle of one session. There is NO edge from Open to Closed (a close needs the independent review first) and NO edge out of Closed or back from Reviewed: the owner withdrew every forced-closure fallback (V-36 condition 4).</summary>
public enum ReconciliationSessionState { Open, Reviewed, Closed }

public enum ReconciliationAction { Match, VoidMatch, Review, Close, AcknowledgeFlag }

public static class ReconciliationStateMachine
{
    public static ReconciliationSessionState StateOf(ReconciliationSessionView s) =>
        !s.IsOpen ? ReconciliationSessionState.Closed : s.ReviewedBy is null ? ReconciliationSessionState.Open : ReconciliationSessionState.Reviewed;

    /// <summary>Explicit allow-list. Everything not listed is refused with a stable code (default deny). Acknowledging a reversal flag does not change the session, so it is allowed in Open and Reviewed and also Closed (PostgreSQL refuses the closer; the closed session itself is never changed).</summary>
    public static string? Refusal(ReconciliationSessionState state, ReconciliationAction action) => (state, action) switch
    {
        (ReconciliationSessionState.Open, ReconciliationAction.Match) => null,
        (ReconciliationSessionState.Open, ReconciliationAction.VoidMatch) => null,
        (ReconciliationSessionState.Open, ReconciliationAction.Review) => null,
        (ReconciliationSessionState.Open, ReconciliationAction.Close) => "session_not_reviewed",
        (ReconciliationSessionState.Open, ReconciliationAction.AcknowledgeFlag) => null,
        (ReconciliationSessionState.Reviewed, ReconciliationAction.Close) => null,
        (ReconciliationSessionState.Reviewed, ReconciliationAction.AcknowledgeFlag) => null,
        (ReconciliationSessionState.Reviewed, ReconciliationAction.Review) => "session_already_reviewed",
        (ReconciliationSessionState.Reviewed, ReconciliationAction.Match or ReconciliationAction.VoidMatch) => "session_reviewed",
        (ReconciliationSessionState.Closed, ReconciliationAction.AcknowledgeFlag) => null,
        (ReconciliationSessionState.Closed, _) => "session_closed",
        _ => "transition_not_allowed",
    };
}

/// <summary>Exact-decimal difference of one currency: unmatched statement lines against unmatched posted ledger lines (both signed, positive = money in). Pure. No tolerance, no write-off, no posting: the difference is only shown.</summary>
public sealed record CurrencyDifference(string Currency, decimal UnmatchedStatementNet, decimal UnmatchedLedgerNet, int UnmatchedStatementLines, int UnmatchedLedgerLines)
{
    /// <summary>Statement net minus ledger net of the still-unmatched remainders.</summary>
    public decimal Difference => UnmatchedStatementNet - UnmatchedLedgerNet;
    public bool IsFullyMatched => UnmatchedStatementLines == 0 && UnmatchedLedgerLines == 0;
}

public static class ReconciliationDifference
{
    public static IReadOnlyList<CurrencyDifference> Compute(IEnumerable<StatementLine> unmatchedStatement, IEnumerable<LedgerCandidate> unmatchedLedger)
    {
        ArgumentNullException.ThrowIfNull(unmatchedStatement);
        ArgumentNullException.ThrowIfNull(unmatchedLedger);
        var s = unmatchedStatement.Where(x => x.Amount != 0).GroupBy(x => x.Currency, StringComparer.Ordinal).ToDictionary(g => g.Key, g => (Net: g.Sum(x => x.Amount), N: g.Count()), StringComparer.Ordinal);
        var l = unmatchedLedger.Where(x => x.RemainingAmount != 0).GroupBy(x => x.Currency, StringComparer.Ordinal).ToDictionary(g => g.Key, g => (Net: g.Sum(x => x.RemainingAmount), N: g.Count()), StringComparer.Ordinal);
        return s.Keys.Union(l.Keys, StringComparer.Ordinal).OrderBy(c => c, StringComparer.Ordinal)
            .Select(c => new CurrencyDifference(c, s.TryGetValue(c, out var a) ? a.Net : 0m, l.TryGetValue(c, out var b) ? b.Net : 0m, s.TryGetValue(c, out a) ? a.N : 0, l.TryGetValue(c, out b) ? b.N : 0)).ToList();
    }
}
