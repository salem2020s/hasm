using System.Security.Cryptography;
using System.Text;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Backup;
using Hasm.Infrastructure.Backup.Cutover;
using Hasm.Infrastructure.Security;
using Npgsql;

namespace Hasm.Infrastructure.Approvals;

/// <summary>
/// T-IDN-004 (Phase 4.1 S8, D-656): the approval payload of <c>encryption.key.retire</c>. Bound to the exact key id and to the exact set of backup roots the retirement report was evaluated over, so an approval for one key (or for
/// a report over other roots) cannot retire another. Canonical JSON, fixed property order, ids and digests only: never key material.
/// </summary>
public static class KeyRetireApprovalPayload
{
    public const string Kind = "encryption-key-retire";

    /// <summary>SHA-256 (lowercase hex) of the sorted, distinct, ordinal root list, each root length-prefixed (<c>&lt;utf8 byte count&gt;:&lt;root&gt;;</c>).</summary>
    public static string RootsDigest(IReadOnlyCollection<string> backupRoots)
    {
        if (backupRoots.Count == 0 || backupRoots.Any(string.IsNullOrWhiteSpace)) throw new ArgumentException("At least one backup root is required.", nameof(backupRoots));
        // length-prefixed (not delimiter-joined) so that no root containing a separator character can collide with another list
        var text = string.Concat(backupRoots.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Select(r => Encoding.UTF8.GetByteCount(r).ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + r + ";"));
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }

    public static ApprovalPayload For(string keyId, IReadOnlyCollection<string> backupRoots)
    {
        if (!KekRing.IsValidKeyId(keyId)) throw new ArgumentException("Not a valid key id.", nameof(keyId));
        return ApprovalPayload.Custom($"{{\"kind\":\"{Kind}\",\"key\":\"{keyId}\",\"roots\":\"{RootsDigest(backupRoots)}\"}}", "key:" + keyId);
    }
}

/// <summary>
/// The approval payload of <c>restore.execute</c> (PHASE-4.3 slice 7, D-144): the company, the source run, the set's signed manifest hash, the copy's tag and migration level, the restored business-stream head, the live stream's verdict
/// and head at request time and the hash of the typed acknowledgement. Every digest is 64 lowercase hex characters. The consumer rebuilds it from ITS OWN facts; the hash must equal the approved one.
/// </summary>
public static class RestoreExecuteApprovalPayload
{
    public const string Kind = "restore-execute";

    public static ApprovalPayload For(Guid companyId, string runId, string manifestSha256, string copyTag, int copyMigrationLevel, long restoredHeadSeq, string restoredHeadHash,
        string liveVerdict, long liveHeadSeq, string liveHeadHash, string acknowledgementSha256)
    {
        if (companyId == Guid.Empty) throw new ArgumentException("A company id is required.", nameof(companyId));
        if (!BackupRunFiles.IsRunId(runId)) throw new ArgumentException("Not a run id.", nameof(runId));
        foreach (var (name, v) in new[] { (nameof(manifestSha256), manifestSha256), (nameof(restoredHeadHash), restoredHeadHash), (nameof(liveHeadHash), liveHeadHash), (nameof(acknowledgementSha256), acknowledgementSha256) })
            if (!IsDigest(v)) throw new ArgumentException("A digest is 64 lowercase hex characters.", name);
        if (copyTag.Length is 0 or > 64 || !copyTag.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-')) throw new ArgumentException("A database tag is a short identifier.", nameof(copyTag));
        if (liveVerdict.Length is 0 or > 32 || !liveVerdict.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-')) throw new ArgumentException("A verdict is a short identifier.", nameof(liveVerdict));
        if (copyMigrationLevel < 0 || restoredHeadSeq < 0 || liveHeadSeq < 0) throw new ArgumentOutOfRangeException(nameof(copyMigrationLevel));
        var json = $"{{\"kind\":\"{Kind}\",\"company\":\"{companyId:D}\",\"run\":\"{runId}\",\"manifest\":\"{manifestSha256}\",\"copy\":\"{copyTag}\",\"level\":{copyMigrationLevel},"
                 + $"\"restoredSeq\":{restoredHeadSeq},\"restoredHead\":\"{restoredHeadHash}\",\"liveVerdict\":\"{liveVerdict}\",\"liveSeq\":{liveHeadSeq},\"liveHead\":\"{liveHeadHash}\",\"ack\":\"{acknowledgementSha256}\"}}";
        return ApprovalPayload.Custom(json, "restore:" + companyId.ToString("D"));
    }

    private static bool IsDigest(string v) => v.Length == 64 && v.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
}

/// <summary>The consumer's side of the framework: consumes the Approved request for this operation and payload (single use) and returns the framework's stable refusal code, or null when consumed.</summary>
public interface IApprovalClaimPort
{
    Task<string?> ClaimAsync(ApprovalOperation operation, ApprovalPayload payload, CancellationToken ct);
}

/// <summary>The production port: one system-database transaction that claims the request and commits the claim with its audit event (the framework's Executed event carries ids and the executor only). The executing user is REQUIRED and may be neither the approver nor the target (audit 5.2 SA-01).</summary>
public sealed class ApprovalServiceClaimPort(ApprovalService approvals, AuditTrail trail, string systemConnectionString, Guid requestId, string executedBy, Guid executorUserId) : IApprovalClaimPort
{
    public async Task<string?> ClaimAsync(ApprovalOperation operation, ApprovalPayload payload, CancellationToken ct)
    {
        if (executorUserId == Guid.Empty) return "executor_required";   // before any connection is opened (IDN-004 L-6)
        await using var conn = new NpgsqlConnection(systemConnectionString);
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        var claim = new ApprovalClaim(approvals, requestId, executedBy) { ExecutorUserId = executorUserId };
        var result = await approvals.ClaimAsync(conn, tx, claim, operation, payload, ct);
        if (!result.IsOk) return result.Code ?? "approval_refused";
        await trail.CommitAsync(tx, result.Value!, ct);
        return null;
    }
}

/// <summary>A port that always refuses (no operator proof, no request id): fail closed, never touches a database.</summary>
public sealed class RefusingApprovalClaimPort(string code) : IApprovalClaimPort
{
    public Task<string?> ClaimAsync(ApprovalOperation operation, ApprovalPayload payload, CancellationToken ct) => Task.FromResult<string?>(code);
}

/// <summary>Outcome of an approval-gated check: <see cref="Code"/> null means the approval was consumed and the caller may proceed.</summary>
public sealed record GatedApprovalOutcome(string? Code)
{
    public bool Allowed => Code is null;
    public static GatedApprovalOutcome Allow { get; } = new((string?)null);
    public static GatedApprovalOutcome Refuse(string code) => new(code);
}

/// <summary>
/// The gate every retirement of an encryption master key must pass (Phase 4.1 S8; D-080(6), D-181). Order, fail closed, nothing is consumed before the cheap refusals:
/// (1) the operation must be wired (<see cref="ApprovalOperationPolicy.Wired"/>; false today, so production refuses <c>operation_not_wired</c>);
/// (2) a freshly evaluated report (the re-check the report's scope limits require) must be complete, name the key and call it retirable;
/// (3) the approval is claimed against a payload rebuilt from this key and these roots (independent approver, expiry, replay and payload binding are enforced by <see cref="ApprovalService.ClaimAsync"/>).
/// This gate retires nothing: it authorises, and the caller performs the retirement. STATUS PARTIAL: the gate is built and tested but not wired into any command (no retirement command exists yet).
/// </summary>
public sealed class KeyRetirementApprovalGate(IApprovalClaimPort port, TimeProvider clock, Func<bool>? operationWired = null)
{
    /// <summary>The oldest a retirement report may be when the gate is called (a report is a statement about one moment only; retiring must follow a fresh re-check). Not an accounting rule: a configurable engineering default, 15 minutes.</summary>
    public static readonly TimeSpan MaxReportAge = TimeSpan.FromMinutes(15);

    private readonly Func<bool> wired = operationWired ?? (() => ApprovalOperationPolicy.For(ApprovalOperation.EncryptionKeyRetire).Wired);

    public async Task<GatedApprovalOutcome> AuthorizeAsync(KeyRetirementReport freshReport, string keyId, IReadOnlyCollection<string> backupRoots, CancellationToken ct = default)
    {
        if (!wired()) return GatedApprovalOutcome.Refuse("operation_not_wired");
        if (!KekRing.IsValidKeyId(keyId)) return GatedApprovalOutcome.Refuse("key_id_invalid");
        if (backupRoots.Count == 0) return GatedApprovalOutcome.Refuse("no_backup_root");
        if (backupRoots.Any(string.IsNullOrWhiteSpace)) return GatedApprovalOutcome.Refuse("backup_root_invalid");
        var roots = backupRoots.ToHashSet(StringComparer.Ordinal);
        if (!roots.SetEquals(freshReport.BackupRootsScanned)) return GatedApprovalOutcome.Refuse("report_roots_mismatch");
        var age = clock.GetUtcNow() - freshReport.GeneratedUtc;
        if (age > MaxReportAge || age < TimeSpan.FromMinutes(-1)) return GatedApprovalOutcome.Refuse("report_stale");   // also a report dated in the future (beyond one minute of clock skew)
        if (!freshReport.Complete || !freshReport.BackupScopeAttested) return GatedApprovalOutcome.Refuse("report_incomplete");
        var entry = freshReport.Keys.FirstOrDefault(k => string.Equals(k.KeyId, keyId, StringComparison.Ordinal));
        if (entry is not { Present: true, Retirable: true }) return GatedApprovalOutcome.Refuse("key_not_retirable");
        var code = await port.ClaimAsync(ApprovalOperation.EncryptionKeyRetire, KeyRetireApprovalPayload.For(keyId, roots), ct);
        return code is null ? GatedApprovalOutcome.Allow : GatedApprovalOutcome.Refuse(code);
    }
}

/// <summary>
/// The gate of the live restore cutover (<c>restore.execute</c>, PHASE-4.3 slice 7, D-144). Closed twice: the cutover code gate (<c>restore_cutover_unavailable</c>, <see cref="RestoreSafeguards.CutoverAvailable"/>, today false) and the
/// operation wiring (<c>operation_not_wired</c>). The claim happens at the START of execution and a reversed cutover leaves the approval consumed (D-144 deviation from the retry rule of PHASE-4.1 section 7): <see cref="ApprovalIsSingleUseEvenOnReversal"/>.
/// This gate switches nothing. STATUS PARTIAL: built and tested, not wired into any command (the restore-cutover commands are closed); the claim and the cutover state are not one transaction yet (D-144 target, slice 7b).
/// </summary>
public sealed class RestoreExecuteApprovalGate(IApprovalClaimPort port, Func<bool>? cutoverAvailable = null, Func<bool>? operationWired = null)
{
    public const bool ApprovalIsSingleUseEvenOnReversal = true;

    private readonly Func<bool> available = cutoverAvailable ?? (() => RestoreSafeguards.CutoverAvailable);
    private readonly Func<bool> wired = operationWired ?? (() => ApprovalOperationPolicy.For(ApprovalOperation.RestoreExecute).Wired);

    public async Task<GatedApprovalOutcome> AuthorizeAsync(ApprovalPayload rebuiltPayload, CancellationToken ct = default)
    {
        if (!available()) return GatedApprovalOutcome.Refuse(CutoverGate.RefusalCode);
        if (!wired()) return GatedApprovalOutcome.Refuse("operation_not_wired");
        var code = await port.ClaimAsync(ApprovalOperation.RestoreExecute, rebuiltPayload, ct);
        return code is null ? GatedApprovalOutcome.Allow : GatedApprovalOutcome.Refuse(code);
    }
}
