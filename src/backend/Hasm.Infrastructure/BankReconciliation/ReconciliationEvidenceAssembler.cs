namespace Hasm.Infrastructure.BankReconciliation;

/// <summary>Why an evidence set could not be assembled for sealing (stable codes; nothing is sealed on a refusal).</summary>
public sealed record EvidenceAssemblyResult(bool Ok, string? Error = null, ReconciliationEvidence? Evidence = null, string? Seal = null);

/// <summary>
/// FIN-15 (T-CASH-006 close application PREPARATION, D-648 section 4; pure, no storage, no route, no DI, no posting): assembles the <see cref="ReconciliationEvidence"/> of a session that is being CLOSED from facts the existing read port already returns
/// (the session row, its ACTIVE matches via <see cref="IReconciliationPort.ListMatchesAsync"/>, the per-currency differences, the ids of open reversal flags, the SHA-256 of the retained statement sources) and computes the seal of
/// <see cref="ReconciliationEvidenceSeal"/>. Fail closed: a session that is not closed or lacks its reviewer or closer, a reviewer who closed it, a match of another session, a voided match among the active ones, an open flag (a clean scan is a close precondition,
/// V-36 condition 5) or a malformed source hash refuses the assembly. Persisting the seal needs the S1 sibling table (migration request, not installed); until then nothing stores it. Differences are only reported, never written off (no posting).
/// Voided matches are not part of the sealed set: the matches of a closed session are immutable (migration 0074), so the active set is the evidence.
/// </summary>
public static class ReconciliationEvidenceAssembler
{
    public static EvidenceAssemblyResult Assemble(ReconciliationSessionView session, IReadOnlyList<BankMatchView> activeMatches, IReadOnlyList<CurrencyDifference> differences, IReadOnlyList<Guid> openFlagIds, IReadOnlyList<string> sourceFileHashes)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(activeMatches); ArgumentNullException.ThrowIfNull(differences); ArgumentNullException.ThrowIfNull(openFlagIds); ArgumentNullException.ThrowIfNull(sourceFileHashes);
        if (session.IsOpen || session.ClosedBy is not { } closer || session.ClosedBy == Guid.Empty) return Refuse("session_not_closed");
        if (session.ReviewedBy is not { } reviewer || reviewer == Guid.Empty) return Refuse("session_not_reviewed");
        if (reviewer == closer) return Refuse("closer_must_differ");
        if (openFlagIds.Count > 0) return Refuse("reversal_flag_open");
        if (activeMatches.Any(m => m.SessionId != session.Id)) return Refuse("match_of_another_session");
        if (activeMatches.Any(m => m.VoidedBy is not null || m.VoidedAtUtc is not null)) return Refuse("voided_match_in_active_set");
        if (activeMatches.Select(m => m.Id).Distinct().Count() != activeMatches.Count) return Refuse("duplicate_match");
        if (sourceFileHashes.Any(h => h is null || h.Length != 64 || !h.All(Uri.IsHexDigit))) return Refuse("source_hash_invalid");
        if (differences.Any(d => d.Currency is null || d.Currency.Length != 3 || !d.Currency.All(char.IsAsciiLetterUpper)) || differences.Select(d => d.Currency).Distinct(StringComparer.Ordinal).Count() != differences.Count) return Refuse("difference_invalid");
        var evidence = new ReconciliationEvidence(session.Id, session.BankAccountId, session.Revision, session.OpenedBy, reviewer, closer, [.. sourceFileHashes],
            [.. activeMatches.Select(m => new ReconciliationEvidenceItem(m.StatementLineId, m.JournalLineId, m.MatchedAmount, false))], [.. differences], [.. openFlagIds]);
        return new(true, null, evidence, ReconciliationEvidenceSeal.Compute(evidence));
    }

    private static EvidenceAssemblyResult Refuse(string code) => new(false, code);
}
