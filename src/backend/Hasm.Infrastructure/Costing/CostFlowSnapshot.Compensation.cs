using System.Collections.Immutable;
using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using SP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockPosting;

namespace Hasm.Infrastructure.Costing;

/// <summary>Everything a later approval needs to bind, from ONE read-only snapshot. NOT an approval or execution token; nothing is written.</summary>
/// <summary>Phase 3.8D E3: the planner result together with the snapshot it was computed from (the executor derives the epoch from exactly that snapshot).</summary>
internal sealed record CompensationReplan(CompensationPlanResult Result, CostFlowSnapshot Snapshot);

internal sealed record CompensationPlanResult(CostFlowComparisonResult Comparison, ClassificationEvidence Evidence, CompensationPlan Plan,
    ImmutableArray<CostFiscalPeriodEvidence> Periods, string PlanFingerprint, CostMethod Method, string CurrencyCode, int MoneyDecimals, ImmutableArray<Guid> PositionWarehouses);

internal sealed partial class CostFlowSnapshotService
{
    private ClassificationEvidenceService? classification;

    /// <summary>
    /// Read-only back-dated planning for ONE item over its warehouse roots (matrix cells M1/M2, working baseline of the 3.8D decisions): the authorized
    /// consistent history snapshot, the comparison with the proposed ordinary event, the classification evidence of the postings whose cost changes, the
    /// compensation calculation and the fiscal check of every compensation date, all in ONE RepeatableRead read-only transaction with one command budget.
    /// Authorization: stock balance view on every warehouse root, plus the ledger permissions of the classification evidence for every member of the closure
    /// (any invisible member is one indistinguishable forbidden); both are re-checked live at the end. Every unsupported or inconsistent case fails closed.
    /// No journal, approval, persistence or execution exists here.
    /// </summary>
    internal async Task<ConfigResult<CompensationPlanResult>> LoadCompensationPlanAsync(Guid user, Guid company, Guid item, ImmutableArray<Guid> warehouses,
        ProposedFlowOperation proposal, CancellationToken ct = default)
    {
        var planned = await PlanAsync(user, company, item, warehouses, proposal, null, ct);
        return planned.IsOk ? ConfigResult<CompensationPlanResult>.Ok(planned.Value!.Result) : ConfigResult<CompensationPlanResult>.Fail(planned.Status, planned.Code!);
    }

    /// <summary>
    /// Phase 3.8D executor slice E3, the re-plan overload (executor plan section 4, E3, contract L3): the SAME planner core as the approval (the same code computes the comparison, the evidence, the compensation lines, the
    /// fiscal evidence and so the seven fingerprints and the closure), run on the executor's OWN connection and transaction (it opens no company connection), after the executor's step 2 locks are held, under the executor's
    /// LIVE permissions and with the same command budget mechanism. The transaction must be READ COMMITTED (refused otherwise with <c>replan_isolation_unsupported</c>): consistency comes from the locks the executor holds, not
    /// from a snapshot. Returns the planner result and the snapshot it was computed from (the epoch is derived from exactly that snapshot). Nothing is written.
    /// </summary>
    internal async Task<ConfigResult<CompensationReplan>> LoadCompensationPlanInWorkAsync(CompanyAuditedWork work, Guid user, Guid item, ImmutableArray<Guid> warehouses,
        ProposedFlowOperation proposal, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(work);
        await using (var q = new NpgsqlCommand("SHOW transaction_isolation", work.Connection, work.Transaction))
            if (!string.Equals(await q.ExecuteScalarAsync(ct) as string, "read committed", StringComparison.Ordinal)) throw new CostingException("replan_isolation_unsupported");
        return await PlanAsync(user, work.CompanyId, item, warehouses, proposal, work, ct);
    }

    private Task<ConfigResult<CompensationReplan>> PlanAsync(Guid user, Guid company, Guid item, ImmutableArray<Guid> warehouses,
        ProposedFlowOperation proposal, CompanyAuditedWork? work, CancellationToken ct)
    {
        ClassificationEvidenceService.Loaded? loaded = null;
        var evidenceService = classification ??= new ClassificationEvidenceService(resolver, access);
        return RunBoundedReadAsync(user, company, async (budget, scopes, token) =>
        {
            if (item == Guid.Empty || warehouses.IsDefaultOrEmpty || warehouses.Distinct().Count() != warehouses.Length || warehouses.Any(w => w == Guid.Empty))
                return ConfigResult<CompensationReplan>.Fail(ConfigStatus.Conflict, "invalid_impact_roots");
            var permissions = await access.GetEffectivePermissionsAsync(user, company, budget.Sql.Reserve, token);
            if (!ClassificationEvidenceService.Bootstrap(permissions)) throw new Denied();
            foreach (var root in warehouses)
            {
                if (scopes.Add(root) && !await Can(user, company, root, budget.Sql, token)) throw new Denied();
                budget.Position(item, root);
            }
            if (work is not null) return await PlanCoreAsync(work.Connection, work.Transaction, company, item, warehouses, proposal, permissions, budget, scopes, user, l => loaded = l, evidenceService, token);
            await using var conn = await resolver.OpenAsync(company, budget.Sql.Reserve, token);
            budget.Sql.Reserve(2);
            await using var tx = await conn.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
            await using (var q = budget.Command("SET TRANSACTION READ ONLY", conn, tx)) await q.ExecuteNonQueryAsync(token);
            if (SnapshotEstablished is { } observe) await observe(conn, tx, token);
            return await PlanCoreAsync(conn, tx, company, item, warehouses, proposal, permissions, budget, scopes, user, l => loaded = l, evidenceService, token);
        }, async (budget, token) =>
        {
            // Final live recheck of the ledger permissions on success AND on caught failures (stock roots are rechecked by RunBoundedReadAsync itself).
            var fresh = await access.GetEffectivePermissionsAsync(user, company, budget.Sql.Reserve, token);
            if (!ClassificationEvidenceService.Bootstrap(fresh)) return false;
            if (loaded is not null)
            {
                try { ClassificationEvidenceService.Authorize(fresh, loaded); }
                catch (ClassificationEvidenceService.Denied) { return false; }
            }
            return true;
        }, ct);
    }

    /// <summary>The planner core shared by the approval (its own read-only snapshot) and the executor's re-plan (the executor's locked transaction): one code path computes every fingerprint and the closure.</summary>
    private async Task<ConfigResult<CompensationReplan>> PlanCoreAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Guid company, Guid item, ImmutableArray<Guid> warehouses, ProposedFlowOperation proposal,
        EffectivePermissions permissions, Budget budget, HashSet<Guid> scopes, Guid user, Action<ClassificationEvidenceService.Loaded> setLoaded, ClassificationEvidenceService evidenceService, CancellationToken token)
    {
        var snapshots = await ReadItemsInTransactionAsync(conn, tx, company, [new CostFlowItemRoots(item, warehouses)], scopes,
            w => Can(user, company, w, budget.Sql, token), budget, null, token);
        if (!snapshots.IsOk) return ConfigResult<CompensationReplan>.Fail(snapshots.Status, snapshots.Code!);
        var comparison = CostFlowComparison.Calculate(snapshots.Value[0], proposal, token);

        // The postings of every operation whose cost changed (a change without its posting is refused by the calculator as unavailable).
        var operations = comparison.Changes.Select(c => c.OperationId).Distinct().ToArray();
        var postingIds = new List<Guid>();
        // A diagnostic that depends on the posting table is only specific for a caller who can see everything; otherwise it is the single forbidden.
        Exception Masked(Exception specific) => ClassificationEvidenceService.FullyVisible(permissions) ? specific : new Denied();
        if (operations.Length > 0)
        {
            try
            {
            await using var q = budget.Command($"SELECT {SP.Id} FROM {SP.Table} WHERE {SP.CostOperationId}=ANY(@ops) LIMIT @limit", conn, tx);
            q.Parameters.AddWithValue("ops", operations); q.Parameters.AddWithValue("limit", operations.Length + 1);
            await using var r = await q.ExecuteReaderAsync(token);
            while (await r.ReadAsync(token))
            {
                if (postingIds.Count == operations.Length) throw Masked(Inconsistent());   // one posting per cost operation
                postingIds.Add(r.GetGuid(0));
            }
            }
            catch (ReadCommandBudgetException) when (!ClassificationEvidenceService.FullyVisible(permissions)) { throw new Denied(); }
            if (postingIds.Count == 0) throw Masked(new CostingException("classification_unavailable"));   // changed operations without any posting
        }
        ClassificationEvidence evidence;
        if (postingIds.Count == 0) evidence = new([], [], [], [], [], "no-postings");   // only when nothing changed at all
        else
        {
            try
            {
                var read = await evidenceService.ReadInTransactionAsync(conn, tx, company, [.. postingIds], permissions, budget.Sql, setLoaded, token);
                evidence = read.Evidence;
            }
            catch (ClassificationEvidenceService.Denied) { throw new Denied(); }
            catch (ClassificationEvidenceService.Refusal refusal) { throw new CostingException(refusal.Code); }
        }
        var plan = CompensationCalculator.Calculate(company, comparison.ComparisonFingerprint, comparison.Changes, evidence);

        // Dates that must lie in an Open period: the proposed event, EVERY changed history entry (even without a ledger line, even if only its
        // trajectory changed) and every compensation line. Nothing is moved to another date.
        var entryDates = new Dictionary<long, DateOnly>();
        foreach (var entry in snapshots.Value[0].Entries) if (!entryDates.TryAdd(entry.Id, entry.Date)) throw Inconsistent();
        var dateSet = new HashSet<DateOnly>(plan.Lines.Select(l => l.Date)) { proposal.EffectiveDate };
        foreach (var change in comparison.Changes) dateSet.Add(entryDates.TryGetValue(change.EntryId, out var changed) ? changed : throw Inconsistent());
        var dates = dateSet.Order().ToArray();
        var periods = await ReadPeriodRows(conn, tx, dates, budget, token);
        CompensationDateGuard.Validate(plan, periods);   // includes ValidateDates for the compensation dates
        CompensationDateGuard.ValidateDates(dates, periods);
        var used = periods.Where(p => dates.Any(d => p.Start <= d && d <= p.End)).OrderBy(p => p.Start).ToImmutableArray();

        var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
            { Contract = "stock-compensation-plan-result-v1", Company = company, Plan = plan.Fingerprint, Periods = used }, ClassificationEvidenceService.Canonical))).ToLowerInvariant();
        token.ThrowIfCancellationRequested();
        var head = snapshots.Value[0];
        return ConfigResult<CompensationReplan>.Ok(new(new(comparison, evidence, plan, used, fingerprint, head.Method, head.CurrencyCode, head.MoneyDecimals, [.. head.Positions.Select(p => p.WarehouseId).Order()]), head));
    }
}
