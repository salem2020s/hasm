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
        foreach (var h in e.SourceFileHashes.OrderBy(x => x, StringComparer.Ordinal)) sb.Append("src:").Append(h).Append('\n');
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
    bool HasLiveRequest(Guid sessionId);
    void Save(ReopenRequest r);
    Guid CreateSuccessorSession(Guid closedSessionId);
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
        if (port.HasLiveRequest(sessionId)) return Refuse("reopen_already_requested");
        if (periods.TouchesFinalClosedPeriod(sessionId)) { Audit("reopen_refused", sessionId, actor, "final_closed_period"); return Refuse("period_final_closed"); }
        var now = clock();
        var req = new ReopenRequest(Guid.NewGuid(), sessionId, stored, actor, r, now, now + Lifetime, ReopenRequestStatus.Pending);
        port.Save(req);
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
        if (clock() >= req.ExpiresAtUtc) { port.Save(req with { Status = ReopenRequestStatus.Expired }); Audit("reopen_expired", req.SessionId, actor, $"request={req.Id:D}"); return Refuse("request_expired"); }
        if (actor == req.RequestedBy) { Audit("reopen_refused", req.SessionId, actor, "self_approval"); return Refuse("approver_not_independent"); }
        var n = note?.Trim() ?? "";
        if (n.Length is < 1 or > MaxReasonLength) return Refuse("note_invalid");
        var done = req with { Status = approve ? ReopenRequestStatus.Approved : ReopenRequestStatus.Rejected, DecidedBy = actor, DecisionNote = n };
        port.Save(done);
        Audit(approve ? "reopen_approved" : "reopen_rejected", req.SessionId, actor, $"request={req.Id:D}");
        return new(true, null, done);
    }

    /// <summary>Executes an approved request. Re-checks the seal and the periods at execution time (state may have changed since approval). The executor may be the requester but never the approver's decision is changed; the approver must still hold the approve permission is not re-required (decision is recorded).</summary>
    public ReopenResult Execute(Guid actor, ISet<string> permissions, Guid requestId)
    {
        if (!gateEnabled) return Refuse("reopen_not_enabled");
        if (actor == Guid.Empty) return Refuse("principal_required");
        if (!permissions.Contains(ReconciliationReopenPermissions.RequestReopen)) return Refuse("permission_denied");
        var req = port.Get(requestId);
        if (req is null) return Refuse("request_not_found");
        if (req.Status != ReopenRequestStatus.Approved) return Refuse("request_not_approved");
        if (clock() >= req.ExpiresAtUtc) { port.Save(req with { Status = ReopenRequestStatus.Expired }); Audit("reopen_expired", req.SessionId, actor, $"request={req.Id:D}"); return Refuse("request_expired"); }
        var evidence = port.GetClosedEvidence(req.SessionId);
        if (evidence is null || !string.Equals(port.GetStoredSeal(req.SessionId), req.SealHash, StringComparison.Ordinal) || !string.Equals(ReconciliationEvidenceSeal.Compute(evidence), req.SealHash, StringComparison.Ordinal))
        { Audit("reopen_integrity_refused", req.SessionId, actor, "seal_mismatch"); return Refuse("evidence_seal_mismatch"); }
        if (periods.TouchesFinalClosedPeriod(req.SessionId)) { Audit("reopen_refused", req.SessionId, actor, "final_closed_period"); return Refuse("period_final_closed"); }
        var successor = port.CreateSuccessorSession(req.SessionId);
        var done = req with { Status = ReopenRequestStatus.Executed, SuccessorSessionId = successor };
        port.Save(done);
        Audit("reopen_executed", req.SessionId, actor, $"request={req.Id:D};successor={successor:D}");
        return new(true, null, done);
    }

    private void Audit(string ev, Guid session, Guid actor, string detail) => port.Append(new(ev, session, actor, clock(), detail));
}
