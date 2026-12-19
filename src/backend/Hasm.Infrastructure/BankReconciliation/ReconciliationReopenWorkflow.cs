using System.Security.Cryptography;
using System.Text;

namespace Hasm.Infrastructure.BankReconciliation;

/// <summary>D-648 / V-37 (PROPOSED-INERT): codes of the close and reopen workflow. Defined here only (NOT in PermissionCatalog, no preset, no DI, no route) so nothing can grant them before the catalogue slice and the migration authorization. Close reuses <see cref="ReconciliationPermissions.Close"/>.</summary>
public static class ReconciliationReopenPermissions
{
    public const string RequestReopen = "company.reconciliation.reopen";
    public const string ApproveReopen = "company.reconciliation.approve";
}

/// <summary>Lifecycle of a reopen request. Terminal: Rejected, Cancelled, Expired, Executed.</summary>
public enum ReopenRequestStatus { Pending, Approved, Rejected, Cancelled, Expired, Executed }

/// <summary>Immutable evidence bound at close: the SHA-256 seal. A reopen request is bound to the seal, so it cannot be applied to a session whose evidence differs.</summary>
public sealed record ReconciliationEvidenceItem(Guid StatementLineId, Guid JournalLineId, decimal Amount, bool Voided);

public sealed record ReconciliationEvidence(Guid SessionId, Guid BankAccountId, long Revision, Guid OpenedBy, Guid ReviewedBy, Guid ClosedBy, IReadOnlyList<string> SourceFileHashes,
    IReadOnlyList<ReconciliationEvidenceItem> Matches, IReadOnlyList<CurrencyDifference> Differences, IReadOnlyList<Guid> OpenFlagIds);

public static class ReconciliationEvidenceSeal
{
    /// <summary>Canonical text (fixed order, invariant culture, ordinal sorting of every collection) then SHA-256, lowercase hex. Deterministic and independent of input order.</summary>
    public static string Compute(ReconciliationEvidence e)
    {
        ArgumentNullException.ThrowIfNull(e);
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        var sb = new StringBuilder("hasm-recon-seal-v1\n");
        sb.Append("session:").Append(e.SessionId.ToString("D")).Append("\nbank:").Append(e.BankAccountId.ToString("D")).Append("\nrev:").Append(e.Revision.ToString(inv))
          .Append("\nopened:").Append(e.OpenedBy.ToString("D")).Append("\nreviewed:").Append(e.ReviewedBy.ToString("D")).Append("\nclosed:").Append(e.ClosedBy.ToString("D")).Append('\n');
        foreach (var h in e.SourceFileHashes) if (h is null || h.Length != 64 || !h.All(Uri.IsHexDigit)) throw new ArgumentException("a source file hash is 64 hex characters", nameof(e));
        foreach (var d in e.Differences) if (d.Currency is null || d.Currency.Length != 3 || !d.Currency.All(char.IsAsciiLetterUpper)) throw new ArgumentException("a currency is a three-letter upper-case code", nameof(e));
        foreach (var h in e.SourceFileHashes.Select(x => x.ToLowerInvariant()).OrderBy(x => x, StringComparer.Ordinal)) sb.Append("src:").Append(h).Append('\n');
        foreach (var m in e.Matches.OrderBy(x => x.StatementLineId).ThenBy(x => x.JournalLineId).ThenBy(x => x.Amount).ThenBy(x => x.Voided))
            sb.Append("match:").Append(m.StatementLineId.ToString("D")).Append(',').Append(m.JournalLineId.ToString("D")).Append(',').Append(m.Amount.ToString("0.############################", inv)).Append(',').Append(m.Voided ? 1 : 0).Append('\n');
        foreach (var d in e.Differences.OrderBy(x => x.Currency, StringComparer.Ordinal))
            sb.Append("diff:").Append(d.Currency).Append(',').Append(d.UnmatchedStatementNet.ToString("0.############################", inv)).Append(',').Append(d.UnmatchedLedgerNet.ToString("0.############################", inv)).Append(',').Append(d.UnmatchedStatementLines).Append(',').Append(d.UnmatchedLedgerLines).Append('\n');
        foreach (var f in e.OpenFlagIds.OrderBy(x => x)) sb.Append("flag:").Append(f.ToString("D")).Append('\n');
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()))).ToLowerInvariant();
    }
}

public sealed record ReopenRequest(Guid Id, Guid SessionId, string SealHash, Guid RequestedBy, string Reason, DateTimeOffset RequestedAtUtc, DateTimeOffset ExpiresAtUtc, ReopenRequestStatus Status,
    Guid? DecidedBy = null, string? DecisionNote = null, Guid? SuccessorSessionId = null);

/// <summary>Immutable audit entry (append-only in the port). Never carries statement content, only ids, codes and the seal.</summary>
public sealed record ReconciliationAuditEntry(string Event, Guid SessionId, Guid Actor, DateTimeOffset AtUtc, string Detail);

/// <summary>The persistence port of the PROPOSED workflow. Only an in-memory implementation exists; a PostgreSQL one needs the migration request in the design.</summary>
public interface IReconciliationReopenPort
{
    ReconciliationEvidence? GetClosedEvidence(Guid sessionId);
    string? GetStoredSeal(Guid sessionId);
    ReopenRequest? Get(Guid requestId);
    /// <summary>True when a Pending or Approved request of the session exists whose expiry is after <paramref name="nowUtc"/> (expired ones are never live).</summary>
    bool HasLiveRequest(Guid sessionId, DateTimeOffset nowUtc);
    /// <summary>True when an Executed request of the session exists: the closed session is Superseded (design section 3, derived) and has a successor, so it is never reopened a second time (FIN-14). An implementation must answer from durable state; there is deliberately no default.</summary>
    bool HasExecutedRequest(Guid sessionId);
    /// <summary>Marks every Pending or Approved request of the session that expired at or before <paramref name="nowUtc"/> as Expired (idempotent).</summary>
    void ExpireStale(Guid sessionId, DateTimeOffset nowUtc);
    /// <summary>Atomic insert: false when a live request of the session already exists (the future PostgreSQL implementation is a partial unique index).</summary>
    bool TryInsert(ReopenRequest r);
    /// <summary>Atomic compare-and-set of the status: applies <paramref name="updated"/> only when the stored status still equals <paramref name="expected"/>; false means another actor won the race.</summary>
    bool TryTransition(Guid requestId, ReopenRequestStatus expected, ReopenRequest updated);
    /// <summary>
    /// ATOMIC execution (FIN-14): in ONE transaction compare-and-set the request Approved to Executed AND create the successor session (seeded with the closed session's active matches as proposals only), linking both; returns the successor id.
    /// Null means another actor won the race, the request is no longer Approved, OR the session already has an Executed request (the contract is per SESSION, not only per request: a closed session is superseded once, so the durable implementation must also refuse then, e.g. a unique constraint on the executed session; the pre-check HasExecutedRequest is not atomic): NOTHING was created (a lost race must never leave an orphan successor). The closed session row is never updated.
    /// </summary>
    Guid? TryExecute(Guid requestId, Guid closedSessionId);
    void Append(ReconciliationAuditEntry e);
}

public interface IReconciliationFiscalPeriodProbe
{
    /// <summary>True when any statement date or matched ledger line of the session lies in a period that is Final Closed or in a closed year (fail closed: unknown = true).</summary>
    bool TouchesFinalClosedPeriod(Guid sessionId);
}

public sealed record ReopenResult(bool Ok, string? Error = null, ReopenRequest? Request = null);

/// <summary>D-648 (PROPOSED-INERT, gate OFF): request, approve, execute reopening of a CLOSED reconciliation session. It never touches a fiscal period, never posts, never edits the closed session: execution creates a SUCCESSOR session; the closed one and its sealed evidence stay forever. Not registered in DI, no route.</summary>
public sealed class ReconciliationReopenWorkflow(IReconciliationReopenPort port, IReconciliationFiscalPeriodProbe periods, Func<DateTimeOffset> clock, bool gateEnabled = false)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(72);
    public const int MinReasonLength = 20, MaxReasonLength = 500;

    private static ReopenResult Refuse(string code) => new(false, code);

    public ReopenResult Request(Guid actor, ISet<string> permissions, Guid sessionId, string? reason)
    {
        if (!gateEnabled) return Refuse("reopen_not_enabled");
        if (actor == Guid.Empty) return Refuse("principal_required");
        if (!permissions.Contains(ReconciliationReopenPermissions.RequestReopen)) return Refuse("permission_denied");
        var evidence = port.GetClosedEvidence(sessionId);
        if (evidence is null) return Refuse("session_not_closed");
        var r = reason?.Trim() ?? "";
        if (r.Length < MinReasonLength || r.Length > MaxReasonLength) return Refuse("reason_invalid");
        var stored = port.GetStoredSeal(sessionId);
        if (stored is null || !string.Equals(stored, ReconciliationEvidenceSeal.Compute(evidence), StringComparison.Ordinal))
        { Audit("reopen_integrity_refused", sessionId, actor, "seal_mismatch"); return Refuse("evidence_seal_mismatch"); }
        if (port.HasExecutedRequest(sessionId)) { Audit("reopen_refused", sessionId, actor, "session_superseded"); return Refuse("session_superseded"); }
        if (periods.TouchesFinalClosedPeriod(sessionId)) { Audit("reopen_refused", sessionId, actor, "final_closed_period"); return Refuse("period_final_closed"); }
        var now = clock();
        port.ExpireStale(sessionId, now);
        if (port.HasLiveRequest(sessionId, now)) return Refuse("reopen_already_requested");
        var req = new ReopenRequest(Guid.NewGuid(), sessionId, stored, actor, r, now, now + Lifetime, ReopenRequestStatus.Pending);
        if (!port.TryInsert(req)) return Refuse("reopen_already_requested");
        Audit("reopen_requested", sessionId, actor, $"request={req.Id:D};seal={stored}");
        return new(true, null, req);
    }

    public ReopenResult Decide(Guid actor, ISet<string> permissions, Guid requestId, bool approve, string? note)
    {
        if (!gateEnabled) return Refuse("reopen_not_enabled");
        if (actor == Guid.Empty) return Refuse("principal_required");
        if (!permissions.Contains(ReconciliationReopenPermissions.ApproveReopen)) return Refuse("permission_denied");
        var req = port.Get(requestId);
        if (req is null) return Refuse("request_not_found");
        if (req.Status != ReopenRequestStatus.Pending) return Refuse("request_not_pending");
        if (clock() >= req.ExpiresAtUtc) { port.TryTransition(req.Id, req.Status, req with { Status = ReopenRequestStatus.Expired }); Audit("reopen_expired", req.SessionId, actor, $"request={req.Id:D}"); return Refuse("request_expired"); }
        if (actor == req.RequestedBy) { Audit("reopen_refused", req.SessionId, actor, "self_approval"); return Refuse("approver_not_independent"); }
        var n = note?.Trim() ?? "";
        if (n.Length is < 1 or > MaxReasonLength) return Refuse("note_invalid");
        var done = req with { Status = approve ? ReopenRequestStatus.Approved : ReopenRequestStatus.Rejected, DecidedBy = actor, DecisionNote = n };
        if (!port.TryTransition(req.Id, ReopenRequestStatus.Pending, done)) return Refuse("request_not_pending");
        Audit(approve ? "reopen_approved" : "reopen_rejected", req.SessionId, actor, $"request={req.Id:D}");
        return new(true, null, done);
    }

    /// <summary>Cancels a Pending or Approved request. Only a holder of the request permission may cancel; the decision of an approver is never altered, the request just ends (terminal).</summary>
    public ReopenResult Cancel(Guid actor, ISet<string> permissions, Guid requestId, string? note)
    {
        if (!gateEnabled) return Refuse("reopen_not_enabled");
        if (actor == Guid.Empty) return Refuse("principal_required");
        if (!permissions.Contains(ReconciliationReopenPermissions.RequestReopen)) return Refuse("permission_denied");
        var req = port.Get(requestId);
        if (req is null) return Refuse("request_not_found");
        if (req.Status is not (ReopenRequestStatus.Pending or ReopenRequestStatus.Approved)) return Refuse("request_not_cancellable");
        var n = note?.Trim() ?? "";
        if (n.Length is < 1 or > MaxReasonLength) return Refuse("note_invalid");
        var done = req with { Status = ReopenRequestStatus.Cancelled, DecisionNote = req.DecisionNote ?? n };
        if (!port.TryTransition(req.Id, req.Status, done)) return Refuse("request_not_cancellable");
        Audit("reopen_cancelled", req.SessionId, actor, $"request={req.Id:D}");
        return new(true, null, done);
    }

    /// <summary>Executes an approved request. The seal and the periods are re-checked at execution time (state may have changed since approval). The approval is not re-checked beyond the stored Approved status; the status change is a compare-and-set so a request executes at most once.</summary>
    public ReopenResult Execute(Guid actor, ISet<string> permissions, Guid requestId)
    {
        if (!gateEnabled) return Refuse("reopen_not_enabled");
        if (actor == Guid.Empty) return Refuse("principal_required");
        if (!permissions.Contains(ReconciliationReopenPermissions.RequestReopen)) return Refuse("permission_denied");
        var req = port.Get(requestId);
        if (req is null) return Refuse("request_not_found");
        if (req.Status != ReopenRequestStatus.Approved) return Refuse("request_not_approved");
        if (clock() >= req.ExpiresAtUtc) { port.TryTransition(req.Id, req.Status, req with { Status = ReopenRequestStatus.Expired }); Audit("reopen_expired", req.SessionId, actor, $"request={req.Id:D}"); return Refuse("request_expired"); }
        var evidence = port.GetClosedEvidence(req.SessionId);
        if (evidence is null || !string.Equals(port.GetStoredSeal(req.SessionId), req.SealHash, StringComparison.Ordinal) || !string.Equals(ReconciliationEvidenceSeal.Compute(evidence), req.SealHash, StringComparison.Ordinal))
        { Audit("reopen_integrity_refused", req.SessionId, actor, "seal_mismatch"); return Refuse("evidence_seal_mismatch"); }
        if (periods.TouchesFinalClosedPeriod(req.SessionId)) { Audit("reopen_refused", req.SessionId, actor, "final_closed_period"); return Refuse("period_final_closed"); }
        if (port.HasExecutedRequest(req.SessionId)) { Audit("reopen_refused", req.SessionId, actor, "session_superseded"); return Refuse("session_superseded"); }
        if (port.TryExecute(req.Id, req.SessionId) is not { } successor) return Refuse("request_not_approved");   // lost race: nothing was created
        var done = req with { Status = ReopenRequestStatus.Executed, SuccessorSessionId = successor };
        Audit("reopen_executed", req.SessionId, actor, $"request={req.Id:D};successor={successor:D}");
        return new(true, null, done);
    }

    private void Audit(string ev, Guid session, Guid actor, string detail) => port.Append(new(ev, session, actor, clock(), detail));
}
