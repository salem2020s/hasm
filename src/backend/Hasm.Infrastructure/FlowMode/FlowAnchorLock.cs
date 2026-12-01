using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using Anchor = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompanyFlowAnchor;
using Policy = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompanyFlowModePolicy;
using TypeFlow = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialTypeFlow;

namespace Hasm.Infrastructure.FlowMode;

/// <summary>Raised when the anchor of a flow is requested in a way the lock order of the design forbids (after the audit advisory lock) or the flow does not exist. A programming error, never a user condition.</summary>
public sealed class FlowAnchorLockException(string code, string message) : InvalidOperationException(message)
{
    public string Code { get; } = code;
}

public enum FlowAnchorMode { Share, Update }

/// <summary>
/// THE ONE entry that takes the anchor row of a business flow (docs/PHASE-3.13-G7-DESIGN.md section 3, D-317): the policy approval takes it <c>FOR UPDATE</c>, the approval of a flow-bearing document takes it <c>FOR SHARE</c>,
/// both through this method and nowhere else (a source test pins that). ONE SQL statement takes the row lock AND sets the transaction-local marker <c>hasm.g7_anchor_locked.&lt;flow&gt;</c> from the locked row, so the marker
/// can never exist without the lock in the same transaction and subtransaction, and no <c>EXCEPTION</c> block or second round trip sits between them (review 5, L1). The PostgreSQL guards G7a and G7b only READ the marker (equality
/// comparison) and refuse with <c>flow_anchor_not_locked</c> when it is missing: they request no lock themselves. The design put this in a SQL function; the migration guard forbids <c>set_config</c> in a migration (verified in
/// <c>MigrationGuard</c>), so the single entry is this single statement instead (D-317), with the same semantics.
/// LOCK ORDER RULE (testable, enforced here): the anchor is never requested after the audit advisory lock has been taken. The audit lock is taken at the first audit append of a transaction, so a work unit that already holds
/// an audit receipt is refused. PostgreSQL lets a compatible FOR SHARE requester proceed past a queued FOR UPDATE waiter, so a waiting policy approval can be starved by a steady stream of document approvals (review 5, L2); policy
/// approval is a rare administrative operation and the caller may retry; no lock timeout is set here.
/// </summary>
public static class FlowAnchorLock
{
    public const string MarkerPrefix = "hasm.g7_anchor_locked.";

    public static async Task LockAsync(CompanyAuditedWork work, string flow, FlowAnchorMode mode, CancellationToken ct = default)
    {
        if (!BusinessFlows.IsKnown(flow)) throw new FlowAnchorLockException("unknown_flow", $"unknown business flow '{flow}'");
        if (work.Receipts.Count > 0) throw new FlowAnchorLockException("flow_anchor_requested_after_audit", "the flow anchor is never requested after the audit advisory lock has been taken");
        var clause = mode == FlowAnchorMode.Update ? "FOR UPDATE" : "FOR SHARE";
        var value = mode == FlowAnchorMode.Update ? "update" : "share";
        await using var cmd = new NpgsqlCommand(
            $"WITH l AS (SELECT a.{Anchor.Flow} AS flow FROM {Anchor.Table} a WHERE a.{Anchor.Flow} = @flow {clause}) SELECT set_config('{MarkerPrefix}' || l.flow, @mode, true) FROM l", work.Connection, work.Transaction);
        cmd.Parameters.AddWithValue("flow", flow); cmd.Parameters.AddWithValue("mode", value);
        var set = await cmd.ExecuteScalarAsync(ct);
        if (set as string != value) throw new FlowAnchorLockException("flow_anchor_missing", $"the anchor row of flow '{flow}' does not exist");
    }

    /// <summary>The flow of a document type, or null when the type has no flow row (G7 is then dormant for it). A plain read: no lock.</summary>
    public static async Task<string?> FlowOfTypeAsync(NpgsqlConnection conn, NpgsqlTransaction? tx, string docType, CancellationToken ct = default)
    {
        await using var cmd = new NpgsqlCommand($"SELECT t.{TypeFlow.Flow} FROM {TypeFlow.Table} t WHERE t.{TypeFlow.DocType} = @t", conn, tx);
        cmd.Parameters.AddWithValue("t", docType);
        return await cmd.ExecuteScalarAsync(ct) as string;
    }

    /// <summary>
    /// The EARLY policy check of the submit (design decision 4/5: the approval-time guard G7b is the authority): the stable refusal code when the flow of a first-movement document (role 1 or 2) has no approved policy
    /// (<c>flow_mode_policy_missing</c>) or does not allow its mode (<c>mode_not_allowed_by_company_policy</c>), else null. A plain read, NO lock (no new lock-order edge); a document whose type has no flow is not judged.
    /// </summary>
    public static async Task<string?> EarlyRefusalAsync(NpgsqlConnection conn, NpgsqlTransaction? tx, string docType, short role, short mode, CancellationToken ct = default)
    {
        if (role is not (1 or 2)) return null;
        if (await FlowOfTypeAsync(conn, tx, docType, ct) is not { } flow) return null;
        await using var cmd = new NpgsqlCommand($"SELECT p.{Policy.AllowDirect}, p.{Policy.AllowSeparate} FROM {Policy.Table} p WHERE p.{Policy.Flow} = @f ORDER BY p.{Policy.Version} DESC LIMIT 1", conn, tx);
        cmd.Parameters.AddWithValue("f", flow);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return "flow_mode_policy_missing";
        return (mode == 1 && !r.GetBoolean(0)) || (mode == 2 && !r.GetBoolean(1)) ? "mode_not_allowed_by_company_policy" : null;
    }
}
