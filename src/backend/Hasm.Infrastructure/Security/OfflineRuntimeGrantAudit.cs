using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Backup;

namespace Hasm.Infrastructure.Security;

/// <summary>
/// Audit event codes of the offline runtime-account grant commands (<c>grant-system-runtime</c>, <c>grant-company-runtime</c>; the follow-up recorded in
/// docs/PHASE-4.1.md and finding F-392). Block 2400-2409 (allocated in docs/INTEGRATION-STATUS.md). All four go to the SYSTEM stream: the company grant
/// cannot use the company's business stream because that stream is read and written with the very runtime credential being granted.
/// </summary>
public static class OfflineRuntimeGrantAuditEvents
{
    /// <summary>The system runtime grant was applied (committed in the same transaction as this event).</summary>
    public const short SystemRuntimeGranted = 2400;
    /// <summary>The system runtime grant was refused; nothing was changed.</summary>
    public const short SystemRuntimeGrantRefused = 2401;
    /// <summary>A company runtime grant ran (the detail says whether the login was verified).</summary>
    public const short CompanyRuntimeGranted = 2402;
    /// <summary>A company runtime grant was refused or failed (the detail outcome says refused, failed_partial or failed).</summary>
    public const short CompanyRuntimeGrantRefused = 2403;
}

/// <summary>
/// Writes the audit event of an offline runtime grant: no actor user (the tool acts through the privileged account), the operator in the ONE existing format
/// (<see cref="OfflineOperator"/>), codes and flags only: never a role name, a physical database name, a credential or any secret.
/// </summary>
public static class OfflineRuntimeGrantAudit
{
    public static string GrantedDetail(string scope, int violations, string operatorName, bool? roleCreated = null, bool? credentialWritten = null, bool? loginVerified = null)
    {
        // A company grant whose login could not be verified exits 1: the outcome word says so instead of a plain "granted".
        var d = $"runtime grant scope: {scope}; outcome: {(loginVerified == false ? "granted_login_not_verified" : "granted")}";
        if (scope == "system") d += $"; violations: {violations}";
        if (roleCreated is { } r) d += $"; role_created: {(r ? "yes" : "no")}";
        if (credentialWritten is { } c) d += $"; credential_written: {(c ? "yes" : "no")}";
        if (loginVerified is { } l) d += $"; login_verified: {(l ? "yes" : "no")}";
        return OfflineOperator.Append(d, operatorName);
    }

    /// <summary><paramref name="outcome"/> is "refused" (nothing changed), "failed_partial" (a step already changed state, e.g. credential_install_failed after the role password changed) or "failed".</summary>
    public static string RefusedDetail(string scope, string? code, string operatorName, string outcome = "refused")
    {
        var safe = string.IsNullOrEmpty(code) || code.Length > 64 || !code.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '_' or '-' or '.') ? "refused" : code;
        return OfflineOperator.Append($"runtime grant scope: {scope}; outcome: {outcome}; code: {safe}", operatorName);
    }

    /// <summary>
    /// Validates the whole audit setup BEFORE anything is granted, with exactly the checks of a real write: configuration valid, active key loadable, checkpoint store writable and the system stream
    /// head sound and anchored. It appends a probe event inside a transaction that is ROLLED BACK (nothing is stored or anchored). Throws the same audit exceptions a real write would.
    /// </summary>
    public static async Task PreflightAsync(string systemConnectionString, AuditTrail trail, CancellationToken ct = default)
    {
        await using var conn = new Npgsql.NpgsqlConnection(systemConnectionString);
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        await trail.AppendAsync(conn, tx, AuditStream.System, AuditCanonical.FromMicros(AuditCanonical.ToMicros(DateTimeOffset.UtcNow)),
            new AuditEventData(OfflineRuntimeGrantAuditEvents.SystemRuntimeGranted, Detail: "preflight (rolled back)"), ct);
        await tx.RollbackAsync(ct);
    }

    /// <summary>Appends one event to the system stream in its own transaction (throws when the trail is unavailable: the caller fails closed).</summary>
    public static async Task WriteAsync(string systemConnectionString, AuditTrail trail, short eventType, string detail, Guid? subjectId = null, CancellationToken ct = default)
    {
        if (eventType is < OfflineRuntimeGrantAuditEvents.SystemRuntimeGranted or > OfflineRuntimeGrantAuditEvents.CompanyRuntimeGrantRefused)
            throw new ArgumentOutOfRangeException(nameof(eventType));
        await using var conn = new Npgsql.NpgsqlConnection(systemConnectionString);
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        var receipt = await trail.AppendAsync(conn, tx, AuditStream.System, AuditCanonical.FromMicros(AuditCanonical.ToMicros(DateTimeOffset.UtcNow)),
            new AuditEventData(eventType, SubjectId: subjectId, Detail: detail), ct);
        await trail.CommitAsync(tx, receipt, ct);
    }
}
