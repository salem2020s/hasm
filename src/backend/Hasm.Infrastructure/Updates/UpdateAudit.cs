using Hasm.Infrastructure.Audit;
using Npgsql;

namespace Hasm.Infrastructure.Updates;

/// <summary>
/// SYSTEM-stream audit event codes of Phase 4.4 (signed manual updates): the block 2030-2039 allocated to Phase 4.4 in <c>docs/INTEGRATION-STATUS.md</c>. Persisted codes: never renumber, never reuse.
/// The detail carries the update id, versions, database TAGS and stable codes only, never a physical database name, a path or a secret.
/// </summary>
public static class UpdateAuditEvents
{
    /// <summary>D-175 step 3: written BEFORE the copies are taken, so the copies contain it.</summary>
    public const short UpdateStarted = 2030;
    /// <summary>D-176: written when the health check passed and BEFORE reopening; the first audit write after the copies (the point of no return).</summary>
    public const short UpdateApplied = 2031;
    /// <summary>D-176: written after a rollback settled (the failed step and its stable code).</summary>
    public const short UpdateRolledBack = 2032;
    /// <summary>D-176: the named administrator committed an Applied update.</summary>
    public const short UpdateCommitted = 2033;
    /// <summary>D-176: the pre-update copies and the previous version were released by the named administrator.</summary>
    public const short UpdateReleased = 2034;
    /// <summary>A step before the copies changed nothing durable and the update was refused (or the approval was refused before any change).</summary>
    public const short UpdateRefused = 2035;

    /// <summary>LB-1 (g): a rollback itself failed (a compensation step failed); the operator must act. Detail: update id, the step whose compensation failed and its stable code.</summary>
    public const short UpdateRollbackFailed = 2036;

    public static bool IsUpdateEvent(short code) => code is >= 2030 and <= 2039;
}

/// <summary>The one writer of the update events: appends one event to the system stream in its own transaction and commits it (anchoring the head). Throws when the audit trail is unavailable; the caller fails closed.</summary>
public interface IUpdateAuditWriter
{
    Task WriteAsync(short eventType, string detail, CancellationToken ct);
}

public sealed class SystemStreamUpdateAuditWriter(string systemConnectionString, AuditTrail trail) : IUpdateAuditWriter
{
    public async Task WriteAsync(short eventType, string detail, CancellationToken ct)
    {
        if (!UpdateAuditEvents.IsUpdateEvent(eventType)) throw new ArgumentOutOfRangeException(nameof(eventType), "Update audit events use the block 2030-2039.");
        if (detail.Length > AuditEventData.MaxDetailLength) detail = detail[..AuditEventData.MaxDetailLength];
        await using var conn = new NpgsqlConnection(systemConnectionString);
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        var receipt = await trail.AppendAsync(conn, tx, AuditStream.System, AuditCanonical.FromMicros(AuditCanonical.ToMicros(DateTimeOffset.UtcNow)), new AuditEventData(eventType, Detail: detail), ct);
        await trail.CommitAsync(tx, receipt, ct);
    }
}
