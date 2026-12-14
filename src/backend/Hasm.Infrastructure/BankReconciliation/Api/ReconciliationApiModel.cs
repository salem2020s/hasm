using System.Globalization;

namespace Hasm.Infrastructure.BankReconciliation.Api;

/// <summary>
/// The principal of the CURRENT request for the reconciliation manager (V-36 condition 1): user and company from the server-side session, permissions from the database. Scoped, empty until the endpoint gate fills it.
/// The held-permission set is built by the API layer from <see cref="ReconciliationApiPermissions.Served"/> only, so <c>close</c> and <c>decide</c> can never be present on this path.
/// </summary>
public sealed class HttpReconciliationPrincipalSource : IReconciliationPrincipalSource
{
    public ReconciliationPrincipal? Current { get; set; }
}

public static class ReconciliationApiPermissions
{
    /// <summary>Permissions this API can ever exercise. Close and DecideLine are deliberately absent (owner/lead-reserved: N-320-3, V-37).</summary>
    public static readonly string[] Served =
    [
        ReconciliationPermissions.View, ReconciliationPermissions.Import, ReconciliationPermissions.Match,
        ReconciliationPermissions.Review, ReconciliationPermissions.AcknowledgeFlag,
    ];

    /// <summary>The codes that must be registered in the PermissionCatalog before the API is enabled (View already is).</summary>
    public static readonly string[] MustBeRegistered = [ReconciliationPermissions.Import, ReconciliationPermissions.Match, ReconciliationPermissions.Review, ReconciliationPermissions.AcknowledgeFlag];
}

/// <summary>True when the registered source store is a real one. <see cref="NoStatementSourceStore"/> (or none) means import answers 501.</summary>
public static class StatementSourceStoreProbe
{
    public static bool IsConfigured(IStatementSourceStore? store) => store is not null and not NoStatementSourceStore;
}

/// <summary>Wire shapes (camelCase JSON, exact decimals as JSON numbers). Plain projections of the engine views: no logic.</summary>
public static class ReconciliationApiBodies
{
    public static object Session(ReconciliationSessionView s) => new
    {
        id = s.Id, bankAccountId = s.BankAccountId, state = ReconciliationStateMachine.StateOf(s).ToString().ToLowerInvariant(), isOpen = s.IsOpen,
        openedBy = s.OpenedBy, openedAtUtc = s.OpenedAtUtc, reviewedBy = s.ReviewedBy, closedBy = s.ClosedBy, closedAtUtc = s.ClosedAtUtc, revision = s.Revision,
    };

    public static object Match(BankMatchView m) => new
    {
        id = m.Id, sessionId = m.SessionId, statementLineId = m.StatementLineId, journalLineId = m.JournalLineId, matchedAmount = m.MatchedAmount,
        matchedBy = m.MatchedBy, matchedAtUtc = m.MatchedAtUtc, voidedBy = m.VoidedBy, voidedAtUtc = m.VoidedAtUtc, isVoided = m.VoidedAtUtc is not null,
    };

    public static object Flag(BankMatchFlagView f) => new
    {
        id = f.Id, matchId = f.MatchId, sessionId = f.SessionId, journalLineId = f.JournalLineId, isOpen = f.IsOpen, recordedBy = f.RecordedBy, recordedAtUtc = f.RecordedAtUtc,
        reviewedBy = f.ReviewedBy, reviewedAtUtc = f.ReviewedAtUtc, reviewNote = f.ReviewNote,
    };

    public static object Import(StatementImportResult r) => new
    {
        importId = r.ImportId, supplied = r.Supplied, created = r.Created, accepted = r.Accepted, duplicates = r.Duplicates, inReview = r.InReview,
        lines = r.Outcomes.Select(o => new { lineNo = o.LineNo, lineId = o.LineId, disposition = o.Disposition, basis = o.Basis, relatedLineId = o.RelatedLineId }),
    };

    public static object StatementLine(StatementLine l) => new { id = l.Id, date = l.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), amount = l.Amount, currency = l.Currency, reference = l.Reference };

    public static object Suggestion(MatchSuggestion s) => new
    {
        statementLineId = s.StatementLineId, ledgerLineIds = s.LedgerLineIds, kind = s.Kind.ToString().ToLowerInvariant(), matchedTotal = s.MatchedTotal, difference = s.Difference, referenceAgrees = s.ReferenceAgrees,
    };

    public static object Difference(CurrencyDifference d) => new
    {
        currency = d.Currency, unmatchedStatementNet = d.UnmatchedStatementNet, unmatchedLedgerNet = d.UnmatchedLedgerNet, unmatchedStatementLines = d.UnmatchedStatementLines,
        unmatchedLedgerLines = d.UnmatchedLedgerLines, difference = d.Difference, isFullyMatched = d.IsFullyMatched,
    };

    public static object Review(ReconciliationReview r) => new { session = Session(r.Session), newFlags = r.NewFlags, openFlags = r.OpenFlags };
}
