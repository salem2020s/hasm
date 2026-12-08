using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Companies;
using Hasm.Infrastructure.Configuration;
using Hasm.Infrastructure.Costing;
using Npgsql;
using CP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostPosition;
using I = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Item;
using TB = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemTrackingBalance;
using ISR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemSerial;
using TG = Hasm.Infrastructure.CompanyDatabase.CompanySchema.TrackingGate;

namespace Hasm.Infrastructure.Inventory;

/// <summary>Business audit events of the tracking activation gate (Phase 3.8C S2f, D-482). 1190 and 1191 (1180-1189 is the negative-stock block, 1170-1179 the stocktake block).</summary>
public static class TrackingAuditEvents
{
    /// <summary>The gate was switched ON (detail: the operator's reason and the revision after the change).</summary>
    public const short GateActivated = 1190;
    /// <summary>An activation was refused (detail: the stable code, the reason given and how many items or discrepancies stood in the way).</summary>
    public const short GateActivationRefused = 1191;
}

/// <summary>Stable codes of the activation action.</summary>
public static class TrackingActivationCodes
{
    public const string PreCheckNotEmpty = "tracking_activation_precheck_not_empty";
    public const string ReconciliationFailed = "tracking_activation_reconciliation_failed";
    /// <summary>Activation is intentionally refused until the owner answers OQ-3 (plan section 11; D-256 CQ-10/11; D-482).</summary>
    public const string OpenDecisionOq3 = "tracking_activation_awaits_owner_decision_oq3";
}

/// <summary>
/// The ONE explicit guard for the owner's open question OQ-3 (how goods whose accounting treatment the model cannot represent are identified as unsupported; plan S2f precondition, section 11). It is NOT answered: a later slice that
/// implements the owner's answer flips this single value (D-482). Until then <see cref="TrackingActivationService.ActivateAsync"/> refuses every activation, whatever else is clean.
/// </summary>
internal static class TrackingActivationPolicy
{
    internal static bool Oq3Answered => false;
}

/// <summary>One line of the CQ-15 pre-check: an item that is already flagged as tracked and holds stock in a warehouse which tracking does not account for (a legacy item: tracked quantity differs from the cost position quantity).</summary>
public sealed record TrackingLegacyStock(Guid ItemId, string ItemCode, Guid WarehouseId, decimal PositionQuantity, decimal TrackedQuantity);

public enum TrackingActivationOutcome { Activated, AlreadyActive, RefusedPreCheck, RefusedReconciliation, RefusedOpenDecision, CompanyUnavailable }

public sealed record TrackingActivationResult(TrackingActivationOutcome Outcome, IReadOnlyList<TrackingLegacyStock> Legacy, IReadOnlyList<CostDiscrepancy> Discrepancies, long Revision);

/// <summary>
/// The audited ACTIVATION of tracked-item posting for one company (plan section 3 rule 4, slice S2f, D-256 CQ-14 and CQ-15; D-482). It is an OFFLINE operator action: the only caller is the owner-run <c>Hasm.Admin</c> tool, on the company OWNER connection,
/// because the gate writer is granted to no runtime role (S2a). No endpoint, no UI, no seed, no preset and no default calls it, and nothing activates a company by itself.
/// <list type="bullet">
/// <item>Fail closed: in ONE transaction the gate row is locked, then (1) the CQ-15 pre-check list must be empty (tracked items that already hold stock without tracking: their flags are switched OFF through the existing writers first, which unfreezes the stock; no "assign tracking" document exists),
/// (2) the whole-assembly reconciliation must report nothing; only then the guarded writer sets the gate. A refusal changes nothing in the gate and is audited in its own committed transaction.</item>
/// <item>Already ON: nothing changes and nothing is audited (idempotent). Switching the gate OFF again is not offered: tracked stock would become unpostable.</item>
/// <item>The checks and the change share one REPEATABLE READ snapshot. A flag cannot become ON for an item with stock, and while the gate is OFF a tracked item cannot be posted at all, so the state the checks saw cannot be made worse by a concurrent writer before the commit.</item>
/// </list>
/// </summary>
public sealed class TrackingActivationService(HasmDatabaseOptions options, CompanyRegistry registry, AuditTrail trail, TimeProvider clock)
{
    /// <summary>TEST SEAM (internal; Hasm.Admin and the production wiring cannot reach it): replaces the OQ-3 guard so tests can exercise the remaining checks. Never set outside tests.</summary>
    internal Func<bool>? Oq3AnsweredForTests { get; init; }
    private bool Oq3Answered => Oq3AnsweredForTests?.Invoke() ?? TrackingActivationPolicy.Oq3Answered;

    /// <summary>The CQ-15 pre-check, read-only (tracked items with stock the tracking ledger does not account for).</summary>
    public async Task<IReadOnlyList<TrackingLegacyStock>?> PreCheckAsync(Guid companyId, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(companyId, ct);
        return conn is null ? null : await ListLegacyAsync(conn, ct);
    }

    internal static async Task<IReadOnlyList<TrackingLegacyStock>> ListLegacyAsync(NpgsqlConnection conn, CancellationToken ct)
    {
        var found = new List<TrackingLegacyStock>();
        await using var q = new NpgsqlCommand(
            $"SELECT it.{I.Id}, it.{I.Code}, p.{CP.WarehouseId}, p.{CP.Quantity}, " +
            $"(SELECT coalesce(sum(b.{TB.Quantity}), 0) FROM {TB.Table} b WHERE b.{TB.ItemId} = it.{I.Id} AND b.{TB.WarehouseId} = p.{CP.WarehouseId}) + " +
            $"(SELECT count(*) FROM {ISR.Table} s WHERE s.{ISR.ItemId} = it.{I.Id} AND s.{ISR.State} = 1 AND s.{ISR.WarehouseId} = p.{CP.WarehouseId}) tracked " +
            $"FROM {CP.Table} p JOIN {I.Table} it ON it.{I.Id} = p.{CP.ItemId} " +
            $"WHERE (it.{I.IsLot} OR it.{I.IsSerial} OR it.{I.HasExpiry}) AND p.{CP.Quantity} <> 0 " +
            $"AND p.{CP.Quantity} <> (SELECT coalesce(sum(b.{TB.Quantity}), 0) FROM {TB.Table} b WHERE b.{TB.ItemId} = it.{I.Id} AND b.{TB.WarehouseId} = p.{CP.WarehouseId}) + " +
            $"(SELECT count(*) FROM {ISR.Table} s WHERE s.{ISR.ItemId} = it.{I.Id} AND s.{ISR.State} = 1 AND s.{ISR.WarehouseId} = p.{CP.WarehouseId}) " +
            $"ORDER BY it.{I.Code}, p.{CP.WarehouseId}", conn);
        await using var r = await q.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) found.Add(new TrackingLegacyStock(r.GetGuid(0), r.GetString(1), r.GetGuid(2), r.GetDecimal(3), r.GetDecimal(4)));
        return found;
    }

    /// <summary>Activates tracked-item posting for the company, or refuses (see the class remarks). <paramref name="reason"/> is mandatory and is written to the audit event.</summary>
    public async Task<TrackingActivationResult> ActivateAsync(Guid companyId, string reason, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new ArgumentException("A reason is required.", nameof(reason));
        reason = reason.Trim();
        await using var conn = await OpenAsync(companyId, ct);
        if (conn is null) return new TrackingActivationResult(TrackingActivationOutcome.CompanyUnavailable, [], [], 0);
        await using var tx = await conn.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        var work = new CompanyAuditedWork(companyId, conn, tx, trail, clock);

        bool active; long revision;
        await using (var q = new NpgsqlCommand($"SELECT {TG.Active}, {TG.Revision} FROM {TG.Table} WHERE {TG.Id} = 1 FOR UPDATE", conn, tx))
        await using (var r = await q.ExecuteReaderAsync(ct)) { await r.ReadAsync(ct); active = r.GetBoolean(0); revision = r.GetInt64(1); }
        if (active) return new TrackingActivationResult(TrackingActivationOutcome.AlreadyActive, [], [], revision);

        if (!Oq3Answered)
        {
            await tx.RollbackAsync(ct);
            await AuditRefusalAsync(companyId, conn, TrackingActivationCodes.OpenDecisionOq3, reason, 0, ct);
            return new TrackingActivationResult(TrackingActivationOutcome.RefusedOpenDecision, [], [], revision);
        }
        var legacy = await ListLegacyAsync(conn, ct);
        IReadOnlyList<CostDiscrepancy> discrepancies = legacy.Count == 0 ? await InventoryCostingService.ReconcileAsync(conn, ct) : [];
        if (legacy.Count > 0 || discrepancies.Count > 0)
        {
            await tx.RollbackAsync(ct);
            var code = legacy.Count > 0 ? TrackingActivationCodes.PreCheckNotEmpty : TrackingActivationCodes.ReconciliationFailed;
            await AuditRefusalAsync(companyId, conn, code, reason, legacy.Count > 0 ? legacy.Count : discrepancies.Count, ct);
            return new TrackingActivationResult(legacy.Count > 0 ? TrackingActivationOutcome.RefusedPreCheck : TrackingActivationOutcome.RefusedReconciliation, legacy, discrepancies, revision);
        }

        await using (var set = new NpgsqlCommand($"SELECT {TG.FnSet}(true)", conn, tx)) await set.ExecuteScalarAsync(ct);
        await using (var q = new NpgsqlCommand($"SELECT {TG.Revision} FROM {TG.Table} WHERE {TG.Id} = 1", conn, tx)) revision = (long)(await q.ExecuteScalarAsync(ct))!;
        await work.AppendAuditAsync(new AuditEventData(TrackingAuditEvents.GateActivated, null, null, companyId, Truncate($"reason={reason}; revision={revision}")), ct);
        await trail.CommitAsync(tx, work.Receipts, ct);
        return new TrackingActivationResult(TrackingActivationOutcome.Activated, [], [], revision);
    }

    private async Task AuditRefusalAsync(Guid companyId, NpgsqlConnection conn, string code, string reason, int count, CancellationToken ct)
    {
        await using var tx = await conn.BeginTransactionAsync(ct);
        var work = new CompanyAuditedWork(companyId, conn, tx, trail, clock);
        await work.AppendAuditAsync(new AuditEventData(TrackingAuditEvents.GateActivationRefused, null, null, companyId, Truncate($"code={code}; count={count}; reason={reason}")), ct);
        await trail.CommitAsync(tx, work.Receipts, ct);
    }

    private static string Truncate(string s) => s.Length <= AuditEventData.MaxDetailLength ? s : s[..AuditEventData.MaxDetailLength];

    /// <summary>Opens the company OWNER connection of a Ready company; null when the company is unknown or not Ready.</summary>
    private async Task<NpgsqlConnection?> OpenAsync(Guid companyId, CancellationToken ct)
    {
        var rec = await registry.GetAsync(companyId, ct);
        if (rec is null || rec.State != ProvisioningState.Ready) return null;
        var conn = new NpgsqlConnection(options.BuildCompanyAdminConnectionString(rec.PhysicalDatabaseName));
        await conn.OpenAsync(ct);
        return conn;
    }
}
