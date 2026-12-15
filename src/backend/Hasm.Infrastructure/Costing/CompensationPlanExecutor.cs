using System.Collections.Immutable;
using System.Globalization;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.Ledger;
using Npgsql;
using NpgsqlTypes;
using AC = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account;
using AU = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using B = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Branch;
using CL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompensationPlanLine;
using CP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompensationPlan;
using CX = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompensationPlanExecution;
using EN = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostEntry;
using FP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.FiscalPeriod;
using GR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemGroup;
using I = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Item;
using IS = Hasm.Infrastructure.CompanyDatabase.CompanySchema.InventorySettings;
using LY = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostLayer;
using PO = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostPosition;
using RGR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReplayExecutionGrant;
using RGU = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReplayGrantUse;
using W = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Warehouse;

namespace Hasm.Infrastructure.Costing;

/// <summary>
/// The signed execution grant as the executor uploads it (T2 design 4.4 and section 5, resolution (i)): every column of the grant row the client supplies. The executor writes it unchanged, in the execution transaction, before
/// the execution row; the database verifies it at insert (company migration 0038) and again at commit, together with the epoch digest it signs (0043). The executor never signs anything.
/// </summary>
internal sealed record ReplayExecutionGrantInput(Guid Id, string KeyId, Guid PlanId, Guid ExecutorUserId, Guid SignerUserId, long NotBefore, long NotAfter, string EpochDigest, string Attestation, byte[] Signature);

/// <summary>The result of an execution: the execution row. <see cref="Replayed"/> is true when the plan had already been executed and nothing was written (N21).</summary>
internal sealed record PlanExecutionView(Guid ExecutionId, Guid PlanId, Guid PostingId, Guid ExecutedBy, bool Replayed);

/// <summary>
/// The compensation journals of an execution (executor plan section 4, E3 and CI). Slice E3 ships ONLY the refusing default (<see cref="RefusingCompensationJournalWriter"/>): a plan with compensation lines is refused
/// (<c>compensation_not_integrated</c>, fail closed); a plan without lines executes cost-only. The real writer is the CI workstream; the database (T2 slice A4) refuses a plan with lines regardless while no journal is linked.
/// </summary>
internal interface ICompensationJournalWriter
{
    /// <summary>Whether this writer can write the journals of a plan with <paramref name="lineCount"/> compensation lines (asked before any lock is taken).</summary>
    bool CanWrite(int lineCount);

    /// <summary>Writes the compensation journals of the execution inside its transaction, or throws a <see cref="CostingException"/> (the whole execution then rolls back).</summary>
    Task WriteAsync(CompanyAuditedWork work, Guid planId, Guid executionId, int lineCount, CancellationToken ct);
}

/// <summary>The default compensation journal writer: writes nothing and refuses every plan that has compensation lines. Registered nowhere; the executor uses it unless a writer is passed.</summary>
internal sealed class RefusingCompensationJournalWriter : ICompensationJournalWriter
{
    internal static readonly RefusingCompensationJournalWriter Instance = new();
    private RefusingCompensationJournalWriter() { }
    public bool CanWrite(int lineCount) => lineCount == 0;
    public Task WriteAsync(CompanyAuditedWork work, Guid planId, Guid executionId, int lineCount, CancellationToken ct) =>
        lineCount == 0 ? Task.CompletedTask : throw new CostingException("compensation_not_integrated");
}

/// <summary>
/// Phase 3.8D executor slice E3: the orchestration of ONE replay epoch (design section 5; executor plan sections 3, 4 E3, 6 and 6.1). INTERNAL, UNREGISTERED, no endpoint, no caller: nothing in production composition
/// constructs it, and the per-company runtime role holds no INSERT on the execution tables, so it cannot write in production (executor plan section 5). One company transaction, READ COMMITTED, all or nothing:
/// <list type="number">
/// <item>idempotency (an execution of the plan exists: it is returned, nothing is written);</item>
/// <item>every lock of the protocol of section 6.1 (L1 to L9), before any audit append;</item>
/// <item>the re-plan on this same transaction under the executor's live permissions, with the approval's planner core; a fingerprint or closure difference rolls the transaction back FIRST and marks the plan stale
/// afterwards in its own short transaction; the epoch is derived from the re-planned snapshot and its T2 digest must equal the signed grant's;</item>
/// <item>the grant, the audit event 1154 (subject the plan, target the execution), the execution row and the grant use;</item>
/// <item>the stornos (global descending order), through the guarded engine writer;</item>
/// <item>the event, through the NORMAL posting path (<c>PostInWorkAsync</c>, its own savepoint) with the scope;</item>
/// <item>the rebooks (ascending (date, original entry)) and the lineage;</item>
/// <item>verification of every closure position against the derived end state, the compensation journals (refusing default), and the plan marked executed; the deferred database checks of 0036 and 0043 run at commit.</item>
/// </list>
/// It invents no accounting: every amount, date, sequence and layer comes from the approved plan's derivation (E1, E1b), and the database rebuilds the epoch text at commit and compares it with the signed digest. Costs of
/// posted movements outside the epoch are never touched.
/// </summary>
internal sealed class CompensationPlanExecutor(CompanyDatabaseResolver resolver, AccessService access, CompanyAuditedTransactions transactions, CostFlowSnapshotService planner,
    InventoryCostingService costing, StockPostingService posting, TimeProvider clock, ICompensationJournalWriter? journals = null)
{
    private readonly ICompensationJournalWriter journals = journals ?? RefusingCompensationJournalWriter.Instance;

    /// <summary>TEST SEAM (internal): awaited at each named step of the execution transaction (and with <c>"stale"</c> inside the stale-marking transaction), so tests can pause the executor, inject a failure or record what is
    /// locked. Null in every non-test use.</summary>
    internal Func<string, CompanyAuditedWork, Task>? StepProbe { get; set; }

    private Task Probe(string step, CompanyAuditedWork work) => StepProbe is { } p ? p(step, work) : Task.CompletedTask;

    private static ConfigResult<PlanExecutionView> Fail(ConfigStatus status, string code) => ConfigResult<PlanExecutionView>.Fail(status, code);

    private sealed class Replayed(PlanExecutionView view) : Exception { internal PlanExecutionView View { get; } = view; }
    private sealed class Refused(ConfigStatus status, string code) : Exception(code) { internal ConfigStatus Status { get; } = status; internal string Code { get; } = code; }
    private sealed class StaleSignal : Exception;

    // ---------------------------------------------------------------------------------------------------------------- the entry point
    internal async Task<ConfigResult<PlanExecutionView>> ExecuteAsync(Guid user, Guid company, Guid planId, ReplayExecutionGrantInput? grant, CancellationToken ct = default)
    {
        if (user == Guid.Empty || company == Guid.Empty || planId == Guid.Empty) return Fail(ConfigStatus.Invalid, "invalid_plan_input");
        StoredCompensationPlan? plan;
        PlanExecutionView? existing;
        int lineCount;
        await using (var conn = await resolver.OpenAsync(company, ct))
        {
            plan = await CompensationPlanStore.LoadAsync(conn, null, planId, false, ct);
            if (plan is null) return Fail(ConfigStatus.NotFound, "plan_not_found");
            if (!await access.IsAllowedAsync(user, company, PermissionCatalog.Codes.CompensationPlansExecute, ScopeTarget.Warehouse(plan.WarehouseId), ct)) return Fail(ConfigStatus.Forbidden, "forbidden");
            existing = await ReadExecutionAsync(conn, null, planId, ct);
            lineCount = await LineCountAsync(conn, planId, ct);
        }
        if (existing is not null) return ConfigResult<PlanExecutionView>.Ok(existing with { Replayed = true });       // N21: the plan was executed; nothing is written, whatever grant is presented
        if (plan.Status == CompensationPlanStore.Stale) return Fail(ConfigStatus.Conflict, "plan_stale");
        if (plan.Status != CompensationPlanStore.Approved) return Fail(ConfigStatus.Conflict, "plan_not_approved");
        if (plan.CreatedBy == user) return Fail(ConfigStatus.Conflict, "executor_not_independent");                // X3: the executor differs from the creator (0036 repeats it); the approver may execute (design 4)
        if (!journals.CanWrite(lineCount)) return Fail(ConfigStatus.Conflict, "compensation_not_integrated");     // fail closed before any lock (the database, slice A4, refuses it too)
        if (grant is null) return Fail(ConfigStatus.Conflict, "grant_required");                                    // T2: no execution without a signed grant (0043 refuses it at commit)
        if (grant.PlanId != planId || grant.ExecutorUserId != user) return Fail(ConfigStatus.Conflict, "grant_does_not_match_the_execution");
        var proposal = CompensationPlanBinding.Proposal(plan.Payload);
        if (proposal is null || proposal.Lines.Length != 1) return Fail(ConfigStatus.Conflict, "plan_payload_invalid");

        // the event document: approved at the planned revision, not posted, one line (the planner's shape: one proposal line is one document line)
        var state = await CompensationPlanStore.ReadDocumentAsync(resolver, company, plan.DocumentId, ct);
        if (state is null || state.Status != 3 || state.Revision != plan.DocumentRevision) return Fail(ConfigStatus.Conflict, "document_not_approved");
        if (state.Posted) return Fail(ConfigStatus.Conflict, "document_already_posted");

        try
        {
            return await transactions.ExecuteAsync<ConfigResult<PlanExecutionView>>(company, work => RunAsync(work, user, plan, proposal, grant, lineCount, ct), ct);
        }
        catch (Replayed r) { return ConfigResult<PlanExecutionView>.Ok(r.View with { Replayed = true }); }
        catch (StaleSignal)
        {
            // the execution transaction is rolled back (the exception left ExecuteAsync without a commit); only now the plan is marked stale, in its own transaction
            await MarkStaleAsync(user, company, plan, ct);
            return Fail(ConfigStatus.Conflict, "plan_stale");
        }
        catch (Refused r) { return Fail(r.Status, r.Code); }
        catch (CostingException e) { return Fail(ConfigStatus.Conflict, e.Code); }
        catch (StockDocumentService.Abort e) { return e.To<PlanExecutionView>(); }
        catch (JournalService.Abort e) { return e.To<PlanExecutionView>(); }
        catch (PostgresException e) when (e.SqlState is PostgresErrorCodes.DeadlockDetected or PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.LockNotAvailable)
        {
            return Fail(ConfigStatus.Conflict, "execution_retry");                                                      // transient: everything rolled back, the plan is unchanged, the grant unused
        }
        catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.RaiseException) { return Fail(ConfigStatus.Conflict, DatabaseCode(e.MessageText)); }
    }

    private static readonly Regex LeadingCode = new("^[a-z][a-z0-9_]{2,80}", RegexOptions.CultureInvariant);

    /// <summary>The refusal of a database rule as a stable code: the rule's own leading snake_case code when it has one (grant_*, epoch_differs_from_the_signed_epoch, document_bound_to_plan, plan_on_epoch_position,
    /// period_not_open, ...), the creator rule as executor_not_independent, anything else as execution_refused_by_database. Never a success.</summary>
    internal static string DatabaseCode(string message)
    {
        if (message.Contains("never executed by its creator", StringComparison.Ordinal)) return "executor_not_independent";
        var m = LeadingCode.Match(message);
        return m.Success && m.Value.Contains('_', StringComparison.Ordinal) && (m.Length == message.Length || message[m.Length] is ':' or ' ') && !message.StartsWith("a ", StringComparison.Ordinal) ? m.Value : "execution_refused_by_database";
    }

    // ---------------------------------------------------------------------------------------------------------------- the execution transaction
    private async Task<ConfigResult<PlanExecutionView>> RunAsync(CompanyAuditedWork work, Guid user, StoredCompensationPlan plan, ProposedFlowOperation proposal, ReplayExecutionGrantInput grant, int lineCount, CancellationToken ct)
    {
        await using (var q = new NpgsqlCommand("SHOW transaction_isolation", work.Connection, work.Transaction))
            if (!string.Equals(await q.ExecuteScalarAsync(ct) as string, "read committed", StringComparison.Ordinal)) throw new Refused(ConfigStatus.Conflict, "replan_isolation_unsupported");

        // ---- step 2: every lock, in the fixed order of section 6.1, before any audit append
        var (doc, locked) = await LockAllAsync(work, plan, proposal, ct);
        await Probe("locked", work);

        // ---- step 1 again under the plan lock (a concurrent executor committed while this one waited): return it, write nothing
        if (await ReadExecutionAsync(work.Connection, work.Transaction, plan.Id, ct) is { } done) throw new Replayed(done);
        if (locked.Revision != plan.Revision || locked.Status != CompensationPlanStore.Approved)
            throw new Refused(ConfigStatus.Conflict, locked.Status == CompensationPlanStore.Stale ? "plan_stale" : locked.Status == CompensationPlanStore.Approved ? "revision_mismatch" : "plan_not_approved");
        if (doc.Status != 3 || doc.Revision != plan.DocumentRevision || doc.Lines.Count != 1) throw new Refused(ConfigStatus.Conflict, doc.Lines.Count != 1 ? "document_plan_mismatch" : "document_not_approved");

        // ---- step 3: the re-plan on THIS transaction, under the executor's live permissions, with the approval's planner core
        var replan = await planner.LoadCompensationPlanInWorkAsync(work, user, plan.ItemId, [plan.WarehouseId], proposal, ct);
        if (!replan.IsOk) throw new Refused(replan.Status, replan.Code!);                                             // permission, budget, unsupported history: never stale
        var result = replan.Value!.Result; var snapshot = replan.Value.Snapshot;
        var fresh = CompensationPlanBinding.Fingerprint(work.CompanyId, plan.ItemId, result);
        var closure = CompensationPlanBinding.Closure(plan.ItemId, result);
        if (!CompensationPlanBinding.Matches(locked, fresh, CompensationPlanBinding.ClosureHash(closure))) throw new StaleSignal();
        if (result.Plan.Lines.Length != lineCount || !journals.CanWrite(result.Plan.Lines.Length)) throw new Refused(ConfigStatus.Conflict, "compensation_not_integrated");
        var schedule = EpochSchedule.Derive(snapshot, result.Comparison, ct);
        var content = EpochContent.Derive(snapshot, schedule, ct);
        var text = EpochText.FromEpoch(snapshot, schedule, content, plan.Id, user);
        if (!string.Equals(EpochText.Build(text).Digest, grant.EpochDigest, StringComparison.Ordinal)) throw new Refused(ConfigStatus.Conflict, "epoch_differs_from_the_signed_epoch");
        await Probe("replanned", work);

        // ---- step 4: the grant, the audit event, the execution row, the grant use
        var executionId = Guid.NewGuid(); var postingId = Guid.NewGuid();
        await InsertGrantAsync(work, grant, ct);
        var receipt = await work.AppendAuditAsync(new AuditEventData(CostingAuditEvents.PlanExecuted, user, executionId, plan.Id,
            $"execution={executionId:D}; posting={postingId:D}; grant={grant.Id:D}; epoch={grant.EpochDigest}; closure={locked.ClosureHash}"), ct);
        Guid auditEventId;
        await using (var q = new NpgsqlCommand($"SELECT {AU.EventId} FROM {AU.Table} WHERE {AU.StreamKey} = @k AND {AU.Seq} = @s", work.Connection, work.Transaction))
        {
            q.Parameters.AddWithValue("k", receipt.StreamKey); q.Parameters.AddWithValue("s", receipt.Seq);
            auditEventId = (Guid)(await q.ExecuteScalarAsync(ct))!;
        }
        await using (var q = new NpgsqlCommand($"INSERT INTO {CX.Table} ({CX.Id}, {CX.PlanId}, {CX.PostingId}, {CX.AuditEventId}, {CX.ExecutedBy}, {CX.ExecutedAtUtc}) VALUES (@id, @plan, @posting, @audit, @by, @at)", work.Connection, work.Transaction))
        {
            q.Parameters.AddWithValue("id", executionId); q.Parameters.AddWithValue("plan", plan.Id); q.Parameters.AddWithValue("posting", postingId); q.Parameters.AddWithValue("audit", auditEventId);
            q.Parameters.AddWithValue("by", user); q.Parameters.AddWithValue("at", clock.GetUtcNow());
            await q.ExecuteNonQueryAsync(ct);
        }
        await using (var q = new NpgsqlCommand($"INSERT INTO {RGU.Table} ({RGU.ExecutionId}, {RGU.GrantId}) VALUES (@x, @g)", work.Connection, work.Transaction))
        {
            q.Parameters.AddWithValue("x", executionId); q.Parameters.AddWithValue("g", grant.Id);
            await q.ExecuteNonQueryAsync(ct);
        }
        await Probe("audited", work);

        var scope = EpochWriteScope.EpochWriteScopeFactory.Create(work, executionId);
        var written = new Dictionary<(int Operation, int Entry), long>();
        // ---- step 5: the stornos (the schedule's order: global descending)
        for (var i = 0; i < schedule.Operations.Length; i++)
        {
            if (schedule.Operations[i].Role != EpochRole.Storno) continue;
            await WriteOperationAsync(work, scope, plan.ItemId, schedule, content, text, i, user, written, ct);
            await Probe("storno:" + i.ToString(CultureInfo.InvariantCulture), work);
        }
        // ---- step 6: the event, through the normal posting path with the scope (its own savepoint)
        var eventIndex = Enumerable.Range(0, schedule.Operations.Length).Single(i => schedule.Operations[i].Role == EpochRole.Event);
        var input = proposal.Kind == CostOperationKind.Receipt ? new StockPostInput([new StockPostLineInput(doc.Lines[0].LineNo, proposal.Lines[0].ReceiptAmount)]) : null;
        var view = await posting.PostInWorkAsync(work, user, doc.Id, plan.DocumentRevision, input, ct, null, scope);
        if (view.Id != postingId) throw new CostingException("epoch_event_posting_mismatch");
        var eventEntries = new List<long>();
        await using (var q = new NpgsqlCommand($"SELECT {EN.Id} FROM {EN.Table} WHERE {EN.OperationId} = @o ORDER BY {EN.Id}", work.Connection, work.Transaction))
        {
            q.Parameters.AddWithValue("o", view.CostOperationId);
            await using var r = await q.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) eventEntries.Add(r.GetInt64(0));
        }
        if (eventEntries.Count != schedule.Operations[eventIndex].Entries.Length) throw new CostingException("epoch_schedule_inconsistent");
        for (var n = 0; n < eventEntries.Count; n++) written[(eventIndex, n)] = eventEntries[n];
        await Probe("event", work);
        // ---- step 7: the rebooks (ascending (date, original entry)), then the lineage
        for (var i = 0; i < schedule.Operations.Length; i++)
        {
            if (schedule.Operations[i].Role != EpochRole.Rebook) continue;
            await WriteOperationAsync(work, scope, plan.ItemId, schedule, content, text, i, user, written, ct);
            await Probe("rebook:" + i.ToString(CultureInfo.InvariantCulture), work);
        }
        await costing.WriteEpochLineageAsync(work, scope, schedule.Lineage, written, ct);
        await Probe("lineage", work);

        // ---- step 8: verification against the derived end state, the compensation journals, the executed status
        await VerifyAsync(work, plan.ItemId, content, ct);
        // Q-R7 (D-646, review M-2): the per-entry reservation check is skipped inside the epoch; every touched position is checked once, here, so a plan that leaves reserved stock uncovered is refused and rolled back
        await costing.EnsureReservationsCoveredAsync(work, scope, plan.ItemId, schedule.Operations.SelectMany(o => o.Entries).Select(e => e.WarehouseId), ct);
        await Probe("verified", work);
        await journals.WriteAsync(work, plan.Id, executionId, lineCount, ct);
        await using (var q = new NpgsqlCommand($"UPDATE {CP.Table} SET {CP.Status} = @s, {CP.Revision} = {CP.Revision} + 1, {CP.UpdatedAtUtc} = @at WHERE {CP.Id} = @id AND {CP.Revision} = @rev AND {CP.Status} = @approved", work.Connection, work.Transaction))
        {
            q.Parameters.AddWithValue("s", CompensationPlanStore.Executed); q.Parameters.AddWithValue("at", clock.GetUtcNow()); q.Parameters.AddWithValue("id", plan.Id);
            q.Parameters.AddWithValue("rev", locked.Revision); q.Parameters.AddWithValue("approved", CompensationPlanStore.Approved);
            if (await q.ExecuteNonQueryAsync(ct) != 1) throw new CostingException("revision_mismatch");
        }
        await Probe("executed", work);
        return ConfigResult<PlanExecutionView>.Ok(new PlanExecutionView(executionId, plan.Id, postingId, user, false));
    }

    private async Task WriteOperationAsync(CompanyAuditedWork work, EpochWriteScope scope, Guid item, EpochScheduleResult schedule, EpochContentResult content, EpochTextInput text, int index, Guid user,
        Dictionary<(int Operation, int Entry), long> written, CancellationToken ct)
    {
        var o = text.Operations[index];
        var ids = await costing.WriteEpochOperationAsync(work, scope, item, schedule.Operations[index], [.. content.Entries.Where(e => e.Operation == index)], o.Key, o.SourceType!, user, ct);
        for (var n = 0; n < ids.Count; n++) written[(index, n)] = ids[n];
    }

    // ---------------------------------------------------------------------------------------------------------------- step 2: the lock protocol (executor plan section 6.1, D-562)
    private static async Task<(StockDocumentView Doc, StoredCompensationPlan Locked)> LockAllAsync(CompanyAuditedWork work, StoredCompensationPlan plan, ProposedFlowOperation proposal, CancellationToken ct)
    {
        async Task Exec(string sql, params (string Name, object Value)[] args)
        {
            await using var q = new NpgsqlCommand(sql, work.Connection, work.Transaction);
            foreach (var (n, v) in args) q.Parameters.AddWithValue(n, v);
            await using var r = await q.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) { }
        }
        // L1: the company posting/structure lock, the first lock of every stock writer
        await Exec("SELECT pg_advisory_xact_lock(@a, @b)", ("a", CompanyBranchService.LockKey1), ("b", CompanyBranchService.LockKey2));
        // L2: the event document
        var doc = await StockDocumentService.Load(work.Connection, work.Transaction, plan.DocumentId, true, ct) ?? throw new Refused(ConfigStatus.Conflict, "document_not_approved");
        // L3: the warehouses of the document and of the closure, then their branches
        var warehouses = plan.Closure.Select(c => c.Warehouse).Concat(new[] { doc.SourceWarehouseId, doc.TargetWarehouseId }.Where(w => w is not null).Select(w => w!.Value)).Distinct().Order().ToArray();
        var branches = new List<Guid>();
        await using (var q = new NpgsqlCommand($"SELECT {W.BranchId} FROM {W.Table} WHERE {W.Id} = ANY(@ids) ORDER BY {W.Id} FOR SHARE", work.Connection, work.Transaction))
        {
            q.Parameters.Add(new NpgsqlParameter("ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = warehouses });
            await using var r = await q.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) branches.Add(r.GetGuid(0));
        }
        await Exec($"SELECT 1 FROM {B.Table} WHERE {B.Id} = ANY(@ids) ORDER BY {B.Id} FOR SHARE", ("ids", branches.Append(doc.BranchId).Distinct().Order().ToArray()));
        // L4: the item, its group chain, the inventory settings row (items precede positions, as in the posting and in an item master change)
        Guid? group;
        await using (var q = new NpgsqlCommand($"SELECT {I.GroupId} FROM {I.Table} WHERE {I.Id} = @i FOR SHARE", work.Connection, work.Transaction))
        {
            q.Parameters.AddWithValue("i", plan.ItemId);
            group = await q.ExecuteScalarAsync(ct) as Guid?;
        }
        var groups = new List<Guid>();
        for (var g = group; g is { } gid && groups.Count < 32 && !groups.Contains(gid);)
        {
            groups.Add(gid);
            await using var q = new NpgsqlCommand($"SELECT {GR.ParentId} FROM {GR.Table} WHERE {GR.Id} = @g FOR SHARE", work.Connection, work.Transaction);
            q.Parameters.AddWithValue("g", gid);
            g = await q.ExecuteScalarAsync(ct) as Guid?;
        }
        await Exec($"SELECT 1 FROM {IS.Table} FOR SHARE");
        // L5: the fiscal periods of every date the epoch can write: from the event date to the latest entry date of the closure (every rewritten entry lies in that range), by start date
        var last = proposal.EffectiveDate;
        await using (var q = new NpgsqlCommand($"SELECT max({PO.LastEffectiveDate}) FROM {PO.Table} WHERE {PO.ItemId} = @i AND {PO.WarehouseId} = ANY(@ws)", work.Connection, work.Transaction))
        {
            q.Parameters.AddWithValue("i", plan.ItemId);
            q.Parameters.Add(new NpgsqlParameter("ws", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = plan.Closure.Select(c => c.Warehouse).ToArray() });
            await using var r = await q.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct) && !r.IsDBNull(0) && r.GetFieldValue<DateOnly>(0) is var d && d > last) last = d;
        }
        await Exec($"SELECT 1 FROM {FP.Table} WHERE {FP.StartDate} <= @to AND {FP.EndDate} >= @from ORDER BY {FP.StartDate} FOR SHARE", ("from", proposal.EffectiveDate), ("to", last));
        // L6: the accounts the event posting books (the resolved inventory-accounting configuration of the item's group); none when no configuration exists (the posting then refuses a valued event itself)
        if (group is { } itemGroup)
        {
            ResolvedInventoryAccounts? resolved = null;
            try { resolved = await InventoryAccountingService.ResolveAsync(work, itemGroup, ct); }
            catch (InvalidOperationException) { }
            if (resolved is not null)
            {
                var accounts = new Guid?[] { resolved.InventoryAccountId, resolved.ReceiptCounterAccountId, resolved.IssueCounterAccountId, resolved.AdjustmentCounterAccountId, resolved.ObligationAccountId, resolved.VarianceAccountId }
                    .Where(a => a is not null).Select(a => a!.Value).Distinct().Order().ToArray();
                await Exec($"SELECT 1 FROM {AC.Table} WHERE {AC.Id} = ANY(@ids) ORDER BY {AC.Id} FOR SHARE", ("ids", accounts));
            }
        }
        // L7: the existing positions of the closure, in the engine's order (warehouse, item)
        foreach (var (item, warehouse) in plan.Closure.OrderBy(c => c.Warehouse).ThenBy(c => c.Item))
            await Exec($"SELECT 1 FROM {PO.Table} WHERE {PO.ItemId} = @i AND {PO.WarehouseId} = @w FOR UPDATE", ("i", item), ("w", warehouse));
        // L8: the plan row
        var locked = await CompensationPlanStore.LoadAsync(work.Connection, work.Transaction, plan.Id, true, ct) ?? throw new Refused(ConfigStatus.NotFound, "plan_not_found");
        // L9: the costing engine's operation-key lock of the event (re-entrant: the engine takes it again inside the posting)
        await Exec("SELECT pg_advisory_xact_lock(@a, hashtext(@k))", ("a", 0x48435354), ("k", "epoch:" + plan.Id.ToString("D", CultureInfo.InvariantCulture) + ":2"));
        return (doc, locked);
    }

    // ---------------------------------------------------------------------------------------------------------------- step 4 and step 8 helpers
    private static async Task InsertGrantAsync(CompanyAuditedWork work, ReplayExecutionGrantInput g, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand($"INSERT INTO {RGR.Table} ({RGR.Id}, {RGR.KeyId}, {RGR.PlanId}, {RGR.ExecutorUserId}, {RGR.SignerUserId}, {RGR.NotBefore}, {RGR.NotAfter}, {RGR.EpochDigest}, {RGR.Attestation}, {RGR.Signature}) " +
            "VALUES (@id, @key, @plan, @executor, @signer, @nb, @na, @epoch, @attestation, @signature)", work.Connection, work.Transaction);
        q.Parameters.AddWithValue("id", g.Id); q.Parameters.AddWithValue("key", g.KeyId); q.Parameters.AddWithValue("plan", g.PlanId); q.Parameters.AddWithValue("executor", g.ExecutorUserId);
        q.Parameters.AddWithValue("signer", g.SignerUserId); q.Parameters.AddWithValue("nb", g.NotBefore); q.Parameters.AddWithValue("na", g.NotAfter); q.Parameters.AddWithValue("epoch", g.EpochDigest);
        q.Parameters.AddWithValue("attestation", g.Attestation); q.Parameters.Add(new NpgsqlParameter("signature", NpgsqlDbType.Bytea) { Value = g.Signature });
        await q.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Step 8: every closure position ends at exactly the derived state (quantity, value, last sequence, open layers); a mismatch rolls everything back (<c>epoch_verification_failed</c>).</summary>
    private static async Task VerifyAsync(CompanyAuditedWork work, Guid item, EpochContentResult content, CancellationToken ct)
    {
        foreach (var t in content.Positions)
        {
            await using var q = new NpgsqlCommand($"SELECT p.{PO.Quantity}, p.{PO.Value}, p.{PO.LastSeq}, (SELECT count(*) FROM {LY.Table} l WHERE l.{LY.ItemId} = p.{PO.ItemId} AND l.{LY.WarehouseId} = p.{PO.WarehouseId} AND l.{LY.RemainingQuantity} > 0) " +
                $"FROM {PO.Table} p WHERE p.{PO.ItemId} = @i AND p.{PO.WarehouseId} = @w", work.Connection, work.Transaction);
            q.Parameters.AddWithValue("i", item); q.Parameters.AddWithValue("w", t.WarehouseId);
            await using var r = await q.ExecuteReaderAsync(ct);
            var ok = await r.ReadAsync(ct)
                ? (r.GetDecimal(0), r.GetDecimal(1), r.GetInt64(2), r.GetInt64(3)) == (t.Quantity, t.Value, t.LastSequence, (long)t.OpenLayers)
                : (t.Quantity, t.Value, t.LastSequence, t.OpenLayers) == (0m, 0m, 0L, 0);
            if (!ok) throw new CostingException("epoch_verification_failed", $"{item}/{t.WarehouseId}");
        }
    }

    private static async Task<PlanExecutionView?> ReadExecutionAsync(NpgsqlConnection conn, NpgsqlTransaction? tx, Guid planId, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand($"SELECT {CX.Id}, {CX.PostingId}, {CX.ExecutedBy} FROM {CX.Table} WHERE {CX.PlanId} = @p", conn, tx);
        q.Parameters.AddWithValue("p", planId);
        await using var r = await q.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? new PlanExecutionView(r.GetGuid(0), planId, r.GetGuid(1), r.GetGuid(2), false) : null;
    }

    private static async Task<int> LineCountAsync(NpgsqlConnection conn, Guid planId, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand($"SELECT count(*) FROM {CL.Table} WHERE {CL.PlanId} = @p", conn);
        q.Parameters.AddWithValue("p", planId);
        return Convert.ToInt32(await q.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture);
    }

    // ---------------------------------------------------------------------------------------------------------------- stale, after the rollback
    /// <summary>Marks an APPROVED plan stale in its OWN short transaction, after the execution transaction was rolled back (so it never waits on a plan row the execution still holds). The revision and the Approved status are
    /// re-checked under this transaction's plan lock; a concurrent change wins and nothing is marked. A failure here changes nothing and the caller still answers <c>plan_stale</c> (rollback matrix row (i)).</summary>
    private async Task MarkStaleAsync(Guid user, Guid company, StoredCompensationPlan plan, CancellationToken ct)
    {
        try
        {
            await transactions.ExecuteAsync<bool>(company, async work =>
            {
                var locked = await CompensationPlanStore.LoadAsync(work.Connection, work.Transaction, plan.Id, true, ct);
                if (locked is null || locked.Revision != plan.Revision || locked.Status != CompensationPlanStore.Approved) throw new CostingException("revision_mismatch");
                var now = clock.GetUtcNow();
                await using (var q = new NpgsqlCommand($"UPDATE {CP.Table} SET {CP.Status} = @s, {CP.Revision} = {CP.Revision} + 1, {CP.UpdatedAtUtc} = @at WHERE {CP.Id} = @id AND {CP.Revision} = @rev", work.Connection, work.Transaction))
                {
                    q.Parameters.AddWithValue("s", CompensationPlanStore.Stale); q.Parameters.AddWithValue("at", now); q.Parameters.AddWithValue("id", plan.Id); q.Parameters.AddWithValue("rev", locked.Revision);
                    if (await q.ExecuteNonQueryAsync(ct) != 1) throw new CostingException("revision_mismatch");
                }
                await CompensationPlanStore.AddEventAsync(work, plan.Id, CompensationPlanStore.EventStaled, user, "the plan no longer matches the planner at execution", now, ct);
                await Probe("stale", work);
                await work.AppendAuditAsync(new AuditEventData(CostingAuditEvents.PlanStaled, user, null, plan.Id, "fingerprint or closure mismatch at execution"), ct);
                return true;
            }, ct);
        }
        catch (Exception) when (!ct.IsCancellationRequested) { /* changed concurrently or the stale transaction failed: nothing is marked, the answer stays plan_stale */ }
    }
}
