using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Infrastructure.BankReconciliation;

/// <summary>V-36 condition 1: the authenticated principal. Produced ONLY by the host's authentication (a later slice); the manager never accepts an actor or a company id from a caller.</summary>
public sealed record ReconciliationPrincipal(Guid UserId, Guid CompanyId, IReadOnlySet<string> Permissions);

public interface IReconciliationPrincipalSource
{
    /// <summary>The authenticated principal of the current operation, or null when there is none.</summary>
    ReconciliationPrincipal? Current { get; }
}

/// <summary>The default: no principal, so every operation is refused (fail closed).</summary>
public sealed class NoReconciliationPrincipalSource : IReconciliationPrincipalSource
{
    public ReconciliationPrincipal? Current => null;
}

/// <summary>V-36 condition 2: durable retention of the ORIGINAL source bytes (evidence) under their SHA-256. The returned hash is what the store itself computed over what it kept; the manager compares it with its own.</summary>
public interface IStatementSourceStore
{
    Task<string> RetainAsync(Guid companyId, string sha256, byte[] source, short sourceFormat, string parserVersion, CancellationToken ct);
}

/// <summary>No store registered: retention fails, so no import can happen (fail closed).</summary>
public sealed class NoStatementSourceStore : IStatementSourceStore
{
    public Task<string> RetainAsync(Guid companyId, string sha256, byte[] source, short sourceFormat, string parserVersion, CancellationToken ct) =>
        throw new InvalidOperationException("no statement source store is registered");
}

/// <summary>The operations of <see cref="BankReconciliationService"/> the manager needs; READ-ONLY on posted ledger lines, no posting operation exists on this port.</summary>
public interface IReconciliationPort
{
    Task<ReconciliationSessionView?> GetSessionAsync(Guid companyId, Guid sessionId, CancellationToken ct);
    Task<BankMatchView?> GetMatchAsync(Guid companyId, Guid matchId, CancellationToken ct);
    Task<ConfigResult<ReconciliationSessionView>> OpenSessionAsync(Guid actor, Guid companyId, Guid bankAccountId, CancellationToken ct);
    Task<ConfigResult<StatementImportResult>> ImportAsync(Guid actor, Guid companyId, Guid bankAccountId, string fileSha256, IReadOnlyList<StatementLineInput> lines, string? statementNo, short sourceFormat, string parserVersion, CancellationToken ct);
    Task<ConfigResult<BankMatchView>> MatchAsync(Guid actor, Guid companyId, Guid sessionId, Guid statementLineId, Guid journalLineId, decimal amount, CancellationToken ct);
    Task<ConfigResult<BankMatchView>> VoidMatchAsync(Guid actor, Guid companyId, Guid matchId, CancellationToken ct);
    Task<ConfigResult<int>> RecordReversalFlagsAsync(Guid actor, Guid companyId, Guid? bankAccountId, CancellationToken ct);
    Task<IReadOnlyList<BankMatchFlagView>> ListFlagsAsync(Guid companyId, Guid? bankAccountId, bool onlyOpen, CancellationToken ct);
    Task<ConfigResult<BankMatchFlagView>> AcknowledgeReversalAsync(Guid actor, Guid companyId, Guid flagId, string note, CancellationToken ct);
    Task<ConfigResult<ReconciliationSessionView>> ReviewSessionAsync(Guid actor, Guid companyId, Guid sessionId, long expectedRevision, CancellationToken ct);
    Task<ConfigResult<ReconciliationSessionView>> CloseSessionAsync(Guid actor, Guid companyId, Guid sessionId, long expectedRevision, CancellationToken ct);
    Task<IReadOnlyList<StatementLine>> UnmatchedStatementLinesAsync(Guid companyId, Guid bankAccountId, CancellationToken ct);
    Task<IReadOnlyList<LedgerCandidate>> UnmatchedLedgerLinesAsync(Guid companyId, Guid bankAccountId, CancellationToken ct);
    /// <summary>FIN-12: the active matches of one session of one bank account (scope applied by the read itself).</summary>
    Task<IReadOnlyList<BankMatchView>> ListMatchesAsync(Guid companyId, Guid bankAccountId, Guid sessionId, CancellationToken ct);
    // C2 contract reads (R-4, R-1, R-2). Default implementations keep test doubles compiling; the PostgreSQL adapter overrides all three.
    /// <summary>R-4: the original import of the file with this hash for this bank account, or null.</summary>
    Task<StatementImportRef?> FindImportByFileAsync(Guid companyId, Guid bankAccountId, string fileSha256, CancellationToken ct) => Task.FromResult<StatementImportRef?>(null);
    /// <summary>R-1: the id of the open session of the bank account, or null.</summary>
    Task<Guid?> FindOpenSessionIdAsync(Guid companyId, Guid bankAccountId, CancellationToken ct) => Task.FromResult<Guid?>(null);
    /// <summary>R-2: date and reference of both lines of the active matches of a session.</summary>
    Task<IReadOnlyList<MatchLineInfo>> ListMatchLinesAsync(Guid companyId, Guid bankAccountId, Guid sessionId, CancellationToken ct) => Task.FromResult<IReadOnlyList<MatchLineInfo>>([]);
}

/// <summary>Adapter of the PostgreSQL service to the port. No logic.</summary>
public sealed class BankReconciliationServicePort(BankReconciliationService s) : IReconciliationPort
{
    public Task<ReconciliationSessionView?> GetSessionAsync(Guid companyId, Guid sessionId, CancellationToken ct) => s.GetSessionAsync(companyId, sessionId, ct);
    public Task<BankMatchView?> GetMatchAsync(Guid companyId, Guid matchId, CancellationToken ct) => s.GetMatchAsync(companyId, matchId, ct);
    public Task<ConfigResult<ReconciliationSessionView>> OpenSessionAsync(Guid actor, Guid companyId, Guid bankAccountId, CancellationToken ct) => s.OpenSessionAsync(actor, companyId, bankAccountId, ct);
    public Task<ConfigResult<StatementImportResult>> ImportAsync(Guid actor, Guid companyId, Guid bankAccountId, string fileSha256, IReadOnlyList<StatementLineInput> lines, string? statementNo, short sourceFormat, string parserVersion, CancellationToken ct) => s.ImportAsync(actor, companyId, bankAccountId, fileSha256, lines, statementNo, sourceFormat, parserVersion, ct);
    public Task<ConfigResult<BankMatchView>> MatchAsync(Guid actor, Guid companyId, Guid sessionId, Guid statementLineId, Guid journalLineId, decimal amount, CancellationToken ct) => s.MatchAsync(actor, companyId, sessionId, statementLineId, journalLineId, amount, ct);
    public Task<ConfigResult<BankMatchView>> VoidMatchAsync(Guid actor, Guid companyId, Guid matchId, CancellationToken ct) => s.VoidMatchAsync(actor, companyId, matchId, ct);
    public Task<ConfigResult<int>> RecordReversalFlagsAsync(Guid actor, Guid companyId, Guid? bankAccountId, CancellationToken ct) => s.RecordReversalFlagsAsync(actor, companyId, bankAccountId, ct);
    public Task<IReadOnlyList<BankMatchFlagView>> ListFlagsAsync(Guid companyId, Guid? bankAccountId, bool onlyOpen, CancellationToken ct) => s.ListFlagsAsync(companyId, bankAccountId, onlyOpen, null, ct);
    public Task<ConfigResult<BankMatchFlagView>> AcknowledgeReversalAsync(Guid actor, Guid companyId, Guid flagId, string note, CancellationToken ct) => s.AcknowledgeReversalAsync(actor, companyId, flagId, note, ct);
    public Task<ConfigResult<ReconciliationSessionView>> ReviewSessionAsync(Guid actor, Guid companyId, Guid sessionId, long expectedRevision, CancellationToken ct) => s.ReviewSessionAsync(actor, companyId, sessionId, expectedRevision, ct);
    public Task<ConfigResult<ReconciliationSessionView>> CloseSessionAsync(Guid actor, Guid companyId, Guid sessionId, long expectedRevision, CancellationToken ct) => s.CloseSessionAsync(actor, companyId, sessionId, expectedRevision, ct);
    public Task<IReadOnlyList<StatementLine>> UnmatchedStatementLinesAsync(Guid companyId, Guid bankAccountId, CancellationToken ct) => s.UnmatchedStatementLinesAsync(companyId, bankAccountId, ct);
    public Task<IReadOnlyList<LedgerCandidate>> UnmatchedLedgerLinesAsync(Guid companyId, Guid bankAccountId, CancellationToken ct) => s.UnmatchedLedgerLinesAsync(companyId, bankAccountId, ct);
    public Task<IReadOnlyList<BankMatchView>> ListMatchesAsync(Guid companyId, Guid bankAccountId, Guid sessionId, CancellationToken ct) => s.ListMatchesAsync(companyId, bankAccountId, sessionId, ct);
    public Task<StatementImportRef?> FindImportByFileAsync(Guid companyId, Guid bankAccountId, string fileSha256, CancellationToken ct) => s.FindImportByFileAsync(companyId, bankAccountId, fileSha256, ct);
    public Task<Guid?> FindOpenSessionIdAsync(Guid companyId, Guid bankAccountId, CancellationToken ct) => s.FindOpenSessionIdAsync(companyId, bankAccountId, ct);
    public Task<IReadOnlyList<MatchLineInfo>> ListMatchLinesAsync(Guid companyId, Guid bankAccountId, Guid sessionId, CancellationToken ct) => s.ListMatchLinesAsync(companyId, bankAccountId, sessionId, ct);
}

public sealed record ReconciliationReview(ReconciliationSessionView Session, int NewFlags, int OpenFlags);

/// <summary>
/// Phase 3.20: the session lifecycle with the five V-36 B.8 activation conditions as code. Wired behind the reconciliation endpoints (import stays 501 until a production source store is registered; the permission codes are held by no preset role, so nothing is usable until a role is granted); it posts NOTHING (the port has no posting operation) and never writes off a difference.
/// (1) every operation binds to an authenticated principal and an explicit permission (the actor and company come from the principal, never from an argument; no principal = refused);
/// (2) an import hashes the ORIGINAL source bytes itself, retains them (retention before import; a failed retention refuses the import) and imports only what the parser derived from those bytes;
/// (3) the statement number is taken only from the parsed source and must be evidenced in every raw record (no argument can supply it);
/// (4) a reviewed session is frozen and there is NO forced-closure path: no method closes an unreviewed session, ignores a flag or accepts a "force" argument; corrections are the open design V-37;
/// (5) the reversal-flag scan runs at review and at close and a scan failure or an open flag refuses the close (fail closed).
/// PostgreSQL remains the final judge of every invariant; the checks here only refuse early and make the conditions testable.
/// </summary>
public sealed class ReconciliationSessionManager(IReconciliationPort port, IReconciliationPrincipalSource principals, IStatementSourceStore sources)
{
    public const long MaxSourceBytes = 10L * 1024 * 1024;

    private static ConfigResult<T> Refuse<T>(ConfigStatus s, string code) => ConfigResult<T>.Fail(s, code);

    private ReconciliationPrincipal? Authorize(string permission, out string? refusal)
    {
        var p = principals.Current;
        refusal = null;
        if (p is null || p.UserId == Guid.Empty || p.CompanyId == Guid.Empty || p.Permissions is null) { refusal = "principal_required"; return null; }
        if (!p.Permissions.Contains(permission)) { refusal = "permission_denied"; return null; }
        return p;
    }

    public async Task<ConfigResult<ReconciliationSessionView>> OpenSessionAsync(Guid bankAccountId, CancellationToken ct = default)
    {
        var p = Authorize(ReconciliationPermissions.Match, out var why);
        if (p is null) return Refuse<ReconciliationSessionView>(ConfigStatus.Forbidden, why!);
        return await port.OpenSessionAsync(p.UserId, p.CompanyId, bankAccountId, ct);
    }

    /// <summary>Condition 2 and 3: imports a canonical-CSV statement from its ORIGINAL bytes. Only format 1 is supported here: the MT940 and CAMT.053 parsed model carries no per-record source text, so those formats are refused (fail closed) until an adapter decision is recorded.</summary>
    public async Task<ConfigResult<StatementImportResult>> ImportStatementAsync(Guid bankAccountId, byte[] source, CancellationToken ct = default)
    {
        var p = Authorize(ReconciliationPermissions.Import, out var why);
        if (p is null) return Refuse<StatementImportResult>(ConfigStatus.Forbidden, why!);
        if (bankAccountId == Guid.Empty || source is null || source.Length == 0 || source.Length > MaxSourceBytes) return Refuse<StatementImportResult>(ConfigStatus.Invalid, "statement_invalid");
        var hash = BankReconciliationService.FileHash(source);   // computed here from the bytes, never taken from the caller
        var parsed = CanonicalCsvParser.ParseBytes(source);
        if (!parsed.IsOk || parsed.Lines.Count == 0) return Refuse<StatementImportResult>(ConfigStatus.Invalid, "statement_unparsable");
        if (parsed.FileSha256 != hash) return Refuse<StatementImportResult>(ConfigStatus.Conflict, "statement_hash_mismatch");
        var statementNo = string.IsNullOrWhiteSpace(parsed.StatementNo) ? null : parsed.StatementNo.Trim();
        if (statementNo is not null && !parsed.Lines.All(l => l.RawRecord is { } raw && raw.Contains(statementNo, StringComparison.Ordinal)))
            return Refuse<StatementImportResult>(ConfigStatus.Invalid, "statement_number_not_evidenced");
        try
        {
            var kept = await sources.RetainAsync(p.CompanyId, hash, source, SourceFormats.Csv, CanonicalCsvParser.Version, ct);
            if (!string.Equals(kept, hash, StringComparison.Ordinal)) return Refuse<StatementImportResult>(ConfigStatus.Conflict, "source_retention_mismatch");
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception) { return Refuse<StatementImportResult>(ConfigStatus.PreconditionFailed, "source_retention_failed"); }
        return await port.ImportAsync(p.UserId, p.CompanyId, bankAccountId, hash, parsed.Lines, statementNo, SourceFormats.Csv, CanonicalCsvParser.Version, ct);
    }

    /// <summary>Suggestions via <see cref="StatementMatcher"/> over unmatched statement lines and POSTED ledger lines (read only).</summary>
    public async Task<ConfigResult<IReadOnlyList<MatchSuggestion>>> SuggestAsync(Guid bankAccountId, MatchParameters parameters, CancellationToken ct = default)
    {
        var p = Authorize(ReconciliationPermissions.View, out var why);
        if (p is null) return Refuse<IReadOnlyList<MatchSuggestion>>(ConfigStatus.Forbidden, why!);
        if (bankAccountId == Guid.Empty || parameters is null || !parameters.IsValid) return Refuse<IReadOnlyList<MatchSuggestion>>(ConfigStatus.Invalid, "match_parameters_invalid");
        var s = await port.UnmatchedStatementLinesAsync(p.CompanyId, bankAccountId, ct);
        var l = await port.UnmatchedLedgerLinesAsync(p.CompanyId, bankAccountId, ct);
        return ConfigResult<IReadOnlyList<MatchSuggestion>>.Ok(StatementMatcher.Suggest(s, l, parameters));
    }

    public async Task<ConfigResult<IReadOnlyList<CurrencyDifference>>> DifferenceAsync(Guid bankAccountId, CancellationToken ct = default)
    {
        var p = Authorize(ReconciliationPermissions.View, out var why);
        if (p is null) return Refuse<IReadOnlyList<CurrencyDifference>>(ConfigStatus.Forbidden, why!);
        if (bankAccountId == Guid.Empty) return Refuse<IReadOnlyList<CurrencyDifference>>(ConfigStatus.Invalid, "session_invalid");
        var s = await port.UnmatchedStatementLinesAsync(p.CompanyId, bankAccountId, ct);
        var l = await port.UnmatchedLedgerLinesAsync(p.CompanyId, bankAccountId, ct);
        return ConfigResult<IReadOnlyList<CurrencyDifference>>.Ok(ReconciliationDifference.Compute(s, l));
    }

    public async Task<ConfigResult<BankMatchView>> MatchAsync(Guid sessionId, Guid statementLineId, Guid journalLineId, decimal amount, CancellationToken ct = default)
    {
        var p = Authorize(ReconciliationPermissions.Match, out var why);
        if (p is null) return Refuse<BankMatchView>(ConfigStatus.Forbidden, why!);
        if (sessionId == Guid.Empty || statementLineId == Guid.Empty || journalLineId == Guid.Empty || amount <= 0 || decimal.Round(amount, 4) != amount || amount >= 1e16m) return Refuse<BankMatchView>(ConfigStatus.Invalid, "match_invalid");
        var session = await port.GetSessionAsync(p.CompanyId, sessionId, ct);
        if (session is null) return Refuse<BankMatchView>(ConfigStatus.NotFound, "session_not_found");
        if (ReconciliationStateMachine.Refusal(ReconciliationStateMachine.StateOf(session), ReconciliationAction.Match) is { } r) return Refuse<BankMatchView>(ConfigStatus.Conflict, r);
        return await port.MatchAsync(p.UserId, p.CompanyId, sessionId, statementLineId, journalLineId, amount, ct);
    }

    public async Task<ConfigResult<BankMatchView>> UnmatchAsync(Guid matchId, CancellationToken ct = default)
    {
        var p = Authorize(ReconciliationPermissions.Match, out var why);
        if (p is null) return Refuse<BankMatchView>(ConfigStatus.Forbidden, why!);
        if (matchId == Guid.Empty) return Refuse<BankMatchView>(ConfigStatus.Invalid, "match_invalid");
        var match = await port.GetMatchAsync(p.CompanyId, matchId, ct);
        if (match is null) return Refuse<BankMatchView>(ConfigStatus.NotFound, "match_not_found");
        var session = await port.GetSessionAsync(p.CompanyId, match.SessionId, ct);
        if (session is null) return Refuse<BankMatchView>(ConfigStatus.NotFound, "session_not_found");
        if (ReconciliationStateMachine.Refusal(ReconciliationStateMachine.StateOf(session), ReconciliationAction.VoidMatch) is { } r) return Refuse<BankMatchView>(ConfigStatus.Conflict, r);
        return await port.VoidMatchAsync(p.UserId, p.CompanyId, matchId, ct);
    }

    /// <summary>Condition 5 (review): the reversal scan runs first; its failure refuses the review. The reviewer must not be the opener (early check; PostgreSQL also refuses matchers and the later closer).</summary>
    public async Task<ConfigResult<ReconciliationReview>> ReviewAsync(Guid sessionId, long expectedRevision, CancellationToken ct = default)
    {
        var p = Authorize(ReconciliationPermissions.Review, out var why);
        if (p is null) return Refuse<ReconciliationReview>(ConfigStatus.Forbidden, why!);
        if (sessionId == Guid.Empty) return Refuse<ReconciliationReview>(ConfigStatus.Invalid, "session_invalid");
        var session = await port.GetSessionAsync(p.CompanyId, sessionId, ct);
        if (session is null) return Refuse<ReconciliationReview>(ConfigStatus.NotFound, "session_not_found");
        if (ReconciliationStateMachine.Refusal(ReconciliationStateMachine.StateOf(session), ReconciliationAction.Review) is { } r) return Refuse<ReconciliationReview>(ConfigStatus.Conflict, r);
        if (session.OpenedBy == p.UserId) return Refuse<ReconciliationReview>(ConfigStatus.Conflict, "reviewer_not_independent");
        var scan = await port.RecordReversalFlagsAsync(p.UserId, p.CompanyId, session.BankAccountId, ct);
        if (!scan.IsOk) return Refuse<ReconciliationReview>(scan.Status, scan.Code ?? "reversal_scan_failed");
        var reviewed = await port.ReviewSessionAsync(p.UserId, p.CompanyId, sessionId, expectedRevision, ct);
        if (!reviewed.IsOk || reviewed.Value is null) return Refuse<ReconciliationReview>(reviewed.Status, reviewed.Code ?? "review_refused");
        var open = (await port.ListFlagsAsync(p.CompanyId, session.BankAccountId, true, ct)).Count;
        return ConfigResult<ReconciliationReview>.Ok(new ReconciliationReview(reviewed.Value, scan.Value, open));
    }

    /// <summary>Conditions 4 and 5 (close): only a REVIEWED session, by another user than the reviewer, after a successful scan and with no open reversal flag. There is no force option and no alternative path: a session that cannot close stays open or reviewed (corrections are V-37).</summary>
    public async Task<ConfigResult<ReconciliationSessionView>> CloseAsync(Guid sessionId, long expectedRevision, CancellationToken ct = default)
    {
        var p = Authorize(ReconciliationPermissions.Close, out var why);
        if (p is null) return Refuse<ReconciliationSessionView>(ConfigStatus.Forbidden, why!);
        if (sessionId == Guid.Empty) return Refuse<ReconciliationSessionView>(ConfigStatus.Invalid, "session_invalid");
        var session = await port.GetSessionAsync(p.CompanyId, sessionId, ct);
        if (session is null) return Refuse<ReconciliationSessionView>(ConfigStatus.NotFound, "session_not_found");
        if (ReconciliationStateMachine.Refusal(ReconciliationStateMachine.StateOf(session), ReconciliationAction.Close) is { } r) return Refuse<ReconciliationSessionView>(ConfigStatus.Conflict, r);
        if (session.ReviewedBy == p.UserId) return Refuse<ReconciliationSessionView>(ConfigStatus.Conflict, "closer_must_differ");
        var scan = await port.RecordReversalFlagsAsync(p.UserId, p.CompanyId, session.BankAccountId, ct);
        if (!scan.IsOk) return Refuse<ReconciliationSessionView>(scan.Status, scan.Code ?? "reversal_scan_failed");
        if ((await port.ListFlagsAsync(p.CompanyId, session.BankAccountId, true, ct)).Count > 0) return Refuse<ReconciliationSessionView>(ConfigStatus.Conflict, "reversal_flag_open");
        return await port.CloseSessionAsync(p.UserId, p.CompanyId, sessionId, expectedRevision, ct);
    }

    public async Task<ConfigResult<BankMatchFlagView>> AcknowledgeReversalAsync(Guid flagId, string note, CancellationToken ct = default)
    {
        var p = Authorize(ReconciliationPermissions.AcknowledgeFlag, out var why);
        if (p is null) return Refuse<BankMatchFlagView>(ConfigStatus.Forbidden, why!);
        return await port.AcknowledgeReversalAsync(p.UserId, p.CompanyId, flagId, note, ct);
    }
}
