using System.Collections.Immutable;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Costing;
using Hasm.Infrastructure.Identity;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.Ledger;
using Npgsql;
using AU = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using B = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Branch;
using CC = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostConsumption;
using CL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompensationPlanLine;
using CP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompensationPlan;
using CX = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompensationPlanExecution;
using EL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.EpochEntryLineage;
using EM = Hasm.Infrastructure.CompanyDatabase.CompanySchema.EpochMember;
using EN = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostEntry;
using FP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.FiscalPeriod;
using I = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Item;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using LY = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostLayer;
using OP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostOperation;
using PO = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostPosition;
using RGR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReplayExecutionGrant;
using RGU = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReplayGrantUse;
using SP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockPosting;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.8D executor slice E3 (executor plan section 4 E3, sections 6 and 6.1, section 8 rollback matrix): <see cref="CompensationPlanExecutor"/> against real PostgreSQL through the real per-company runtime role with the
/// TEST-ONLY INSERT grant on the execution tables (production still holds SELECT only; the executor is unregistered and has no caller). Plans are created and approved by the REAL services, the grant is signed over the
/// database's own message builders with the registered test key, and the epoch digest is computed as the export tool computes it (E1, E1b). Covers: a full cost-only execution (moving average and FIFO) committed
/// through every deferred check of 0036 and 0043; idempotent re-run (N21); the X8 structural pins; the refusals before any write; stale on drift, marked only after the rollback (and a failing stale transaction);
/// the rollback matrix at every step with recovery by a clean re-run; grant failures at insert and at commit; two concurrent executors (N8); an ordinary posting racing the executor; and the deadlock tests of the lock
/// protocol (adversaries that hold a row the executor needs and then wait for the audit stream lock).
/// </summary>
public class CompensationPlanExecutorTests : CompensationPlanTestBase
{
    private sealed class Injected(string step) : Exception("injected at " + step);

    private sealed record Arranged(ItemView Item, StoredCompensationPlan Plan, CompensationPlanInput Input, UserRecord Creator, UserRecord Executor, ReplayExecutionGrantInput Grant, string Digest);

    private CompensationPlanExecutor Executor_(Func<string, CompanyAuditedWork, Task>? probe = null) =>
        new(RealResolver(), Rbac, RuntimeTx, new CostFlowSnapshotService(RealResolver(), Rbac, null), Cost, Posting, Clock) { StepProbe = probe };

    private Task<UserRecord> ExecutorUser() => PlanMember(PlannerPermissions, [PermissionCatalog.Codes.CompensationPlansExecute]);

    private async Task<string> DigestOf(ItemView item, CompensationPlanInput input, Guid plan, Guid executor)
    {
        var load = await new CostFlowSnapshotService(Resolver, Rbac).LoadAsync(Admin.Id, Company.Id, item.Id, [input.WarehouseId]);
        Assert.True(load.IsOk, load.Code);
        var snapshot = load.Value!;
        var schedule = EpochSchedule.Derive(snapshot, CostFlowComparison.Calculate(snapshot, input.Proposal));
        var content = EpochContent.Derive(snapshot, schedule);
        return EpochText.Build(EpochText.FromEpoch(snapshot, schedule, content, plan, executor)).Digest;
    }

    private async Task<ReplayExecutionGrantInput> Grant(Guid plan, Guid executor, string digest, int? notAfterIn = null)
    {
        var g = await SignGrantAsync(plan, executor, digest, notAfterIn);
        return new ReplayExecutionGrantInput(g.Id, g.KeyId, plan, executor, g.Signer, g.NotBefore, g.NotAfter, g.Epoch, g.Attestation, g.Signature);
    }

    /// <summary>
    /// A cost-only replay (no compensation line, so the refusing journal writer lets it through): the item's receipt into W1 on 10 March (journal posted) and a transfer to W2 on 12 March (no journal: one inventory account).
    /// The approved back-dated receipt into W1 changes the cost of the transfer only. Moving average: receipt 10 for 100.00, transfer 5 (50.00); the event, 10 for 200.00 on 11 March, makes the transfer 75.00.
    /// FIFO: receipt 10 for 100.00, transfer 5 (50.00); the event, 5 for 25.00 on 9 March (before everything), makes the transfer take the event's layer first: 25.00.
    /// </summary>
    private async Task<Arranged> Arrange(CostMethod method = CostMethod.MovingAverage)
    {
        await PrepareRuntime(executorGrant: true);
        var item = method == CostMethod.Fifo ? Fifo : Avg;
        await PostJournal(await ReceiveDoc(item, 10m, 100m, "2026-03-10"));
        Ok(await Post(await Approved(Transfer(W1, W2, "2026-03-12", L(item, Pcs, 5m)))));
        var (date, qty, amount) = method == CostMethod.Fifo ? ("2026-03-09", 5m, 25m) : ("2026-03-11", 10m, 200m);
        var doc = await Approved(Receipt(W1, date, L(item, Pcs, qty)));
        var input = new CompensationPlanInput(item.Id, W1.Id, doc.Id, new ProposedFlowOperation(Guid.NewGuid(), DateOnly.Parse(date), CostOperationKind.Receipt, [new ProposedFlowLine(W1.Id, qty, amount)]));
        var creator = await PlanUser();
        var created = await Service().CreateAsync(creator.Id, Company.Id, input);
        Assert.True(created.IsOk, created.Code);
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {CL.Table} WHERE {CL.PlanId} = '{created.Value!.Id}'"));      // cost-only: no compensation line
        var approved = await Approval().ApproveAsync((await ApproverUser()).Id, Company.Id, created.Value.Id, created.Value.Revision);
        Assert.True(approved.IsOk, approved.Code);
        var executor = await ExecutorUser();
        var digest = await DigestOf(item, input, approved.Value!.Id, executor.Id);
        return new Arranged(item, approved.Value, input, creator, executor, await Grant(approved.Value.Id, executor.Id, digest), digest);
    }

    /// <summary>Every table an execution writes, byte for byte, and the audit count: "unchanged" means the same digest.</summary>
    private async Task<string> Footprint_() => string.Join("|",
        await Digest(EN.Table), await Digest(OP.Table), await Digest(LY.Table), await Digest(CC.Table), await Digest(PO.Table), await Digest(SP.Table), await Digest(JE.Table),
        await Digest(CP.Table), await Digest(CX.Table), await Digest(EM.Table), await Digest(EL.Table), await Digest(RGR.Table), await Digest(RGU.Table), await Rows(AU.Table));

    private static PlanExecutionView Executed(ConfigResult<PlanExecutionView> r) { Assert.True(r.IsOk, $"{r.Status} {r.Code}"); return r.Value!; }

    // ------------------------------------------------------------------------------------------------------------ the full execution
    [PostgresRoleFact] public Task Executes_a_cost_only_moving_average_epoch_and_commits_through_every_database_check() => FullExecution(CostMethod.MovingAverage);
    [PostgresRoleFact] public Task Executes_a_cost_only_fifo_epoch_and_commits_through_every_database_check() => FullExecution(CostMethod.Fifo);

    private async Task FullExecution(CostMethod method)
    {
        var a = await Arrange(method);
        var lastEntry = await Sql<long>($"SELECT max({EN.Id}) FROM {EN.Table}");
        var history = await Digest(EN.Table, $"x.{EN.Id} <= {lastEntry}");
        var otherPositions = await Digest(PO.Table, $"x.{PO.ItemId} <> '{a.Item.Id}'");
        var view = Executed(await Executor_().ExecuteAsync(a.Executor.Id, Company.Id, a.Plan.Id, a.Grant));
        Assert.False(view.Replayed);
        Assert.Equal((CompensationPlanStore.Executed, a.Executor.Id), (await PlanStatus(a.Plan.Id), await Sql<Guid>($"SELECT {CX.ExecutedBy} FROM {CX.Table} WHERE {CX.PlanId} = '{a.Plan.Id}'")));
        Assert.Equal(1L, await AuditCount(CostingAuditEvents.PlanExecuted, a.Plan.Id));
        Assert.Equal(1L, await Rows(RGU.Table));
        // the epoch the database rebuilt is the signed one (0043 compared it at commit; read it again)
        Assert.Equal(a.Digest, await Sql<string>($"SELECT encode(sha256(convert_to(public.{CompanySchema.ReplayEpoch.FnRowsText}('{view.ExecutionId}'), 'UTF8')), 'hex')"));
        // history is never rewritten: every earlier entry byte-identical, positions of other items untouched, the ledger reconciles
        Assert.Equal(history, await Digest(EN.Table, $"x.{EN.Id} <= {lastEntry}"));
        Assert.Equal(otherPositions, await Digest(PO.Table, $"x.{PO.ItemId} <> '{a.Item.Id}'"));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        // X8 structural pins (section 9): the document has exactly one stock posting, the execution's; storno and rebook operations carry no document and no posting of their own
        Assert.Equal((1L, view.PostingId), (await Sql<long>($"SELECT count(*) FROM {SP.Table} WHERE {SP.DocumentId} = '{a.Plan.DocumentId}'"), await Sql<Guid>($"SELECT {SP.Id} FROM {SP.Table} WHERE {SP.DocumentId} = '{a.Plan.DocumentId}'")));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {EM.Table} m JOIN {OP.Table} o ON o.{OP.Id} = m.{EM.OperationId} WHERE m.{EM.Role} IN (1, 3) AND (o.{OP.SourceId} IS NOT NULL OR EXISTS (SELECT 1 FROM {SP.Table} s WHERE s.{SP.CostOperationId} = o.{OP.Id}))"));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {SP.Table} s JOIN {EM.Table} m ON m.{EM.OperationId} = s.{SP.CostOperationId}"));      // the only posting of an epoch operation is the event's
        // the event operation carries the identity the signed epoch names (the scope-only override)
        Assert.Equal(("stock-posting", view.PostingId, $"epoch:{a.Plan.Id:D}:2"),
            (await Sql<string>($"SELECT o.{OP.SourceType} FROM {OP.Table} o JOIN {EM.Table} m ON m.{EM.OperationId} = o.{OP.Id} WHERE m.{EM.Role} = 2"), await Sql<Guid>($"SELECT o.{OP.SourceId} FROM {OP.Table} o JOIN {EM.Table} m ON m.{EM.OperationId} = o.{OP.Id} WHERE m.{EM.Role} = 2"),
             await Sql<string>($"SELECT o.{OP.Key} FROM {OP.Table} o JOIN {EM.Table} m ON m.{EM.OperationId} = o.{OP.Id} WHERE m.{EM.Role} = 2")));
        // the stated figures: the transfer's new cost at W2
        Assert.Equal(method == CostMethod.Fifo ? (5m, 25m) : (5m, 75m), (await Sql<decimal>($"SELECT {PO.Quantity} FROM {PO.Table} WHERE {PO.ItemId} = '{a.Item.Id}' AND {PO.WarehouseId} = '{W2.Id}'"), await Sql<decimal>($"SELECT {PO.Value} FROM {PO.Table} WHERE {PO.ItemId} = '{a.Item.Id}' AND {PO.WarehouseId} = '{W2.Id}'")));

        // N21: a second execution returns the existing one and writes nothing, even with a new valid-looking grant
        var footprint = await Footprint_();
        var again = Executed(await Executor_().ExecuteAsync(a.Executor.Id, Company.Id, a.Plan.Id, a.Grant with { Id = Guid.NewGuid() }));
        Assert.True(again.Replayed);
        Assert.Equal((view.ExecutionId, view.PostingId), (again.ExecutionId, again.PostingId));
        Assert.Equal(footprint, await Footprint_());
    }

    // ------------------------------------------------------------------------------------------------------------ refusals before anything is written
    [PostgresRoleFact]
    public async Task Refusals_before_any_write_missing_grant_foreign_grant_creator_as_executor_no_permission_and_a_plan_with_compensation_lines()
    {
        var a = await Arrange();
        var before = await Footprint_();
        var ex = Executor_();
        Refused(await ex.ExecuteAsync(a.Executor.Id, Company.Id, a.Plan.Id, null), ConfigStatus.Conflict, "grant_required");
        Refused(await ex.ExecuteAsync(a.Executor.Id, Company.Id, a.Plan.Id, a.Grant with { ExecutorUserId = Guid.NewGuid() }), ConfigStatus.Conflict, "grant_does_not_match_the_execution");
        Refused(await ex.ExecuteAsync(a.Executor.Id, Company.Id, a.Plan.Id, a.Grant with { PlanId = Guid.NewGuid() }), ConfigStatus.Conflict, "grant_does_not_match_the_execution");
        // the creator may hold the execute permission and still never executes (X3; 0036 repeats it)
        Refused(await ex.ExecuteAsync(a.Plan.CreatedBy, Company.Id, a.Plan.Id, a.Grant), ConfigStatus.Forbidden, "forbidden");     // the creator of this plan has no execute permission
        Refused(await ex.ExecuteAsync((await PlanUser()).Id, Company.Id, a.Plan.Id, a.Grant), ConfigStatus.Forbidden, "forbidden");  // the plan permissions without execute
        Refused(await ex.ExecuteAsync(a.Executor.Id, Company.Id, Guid.NewGuid(), a.Grant), ConfigStatus.NotFound, "plan_not_found");
        // an epoch other than the signed one is refused by the executor before it writes (the database would refuse it at commit)
        Refused(await ex.ExecuteAsync(a.Executor.Id, Company.Id, a.Plan.Id, a.Grant with { EpochDigest = new string('0', 64) }), ConfigStatus.Conflict, "epoch_differs_from_the_signed_epoch");
        Assert.Equal(before, await Footprint_());
        Assert.Equal(CompensationPlanStore.Approved, await PlanStatus(a.Plan.Id));
    }

    [PostgresRoleFact]
    public async Task The_creator_with_the_execute_permission_is_refused_as_not_independent()
    {
        await PrepareRuntime(executorGrant: true);
        await PostJournal(await ReceiveDoc(Avg, 10m, 100m, "2026-03-10"));
        Ok(await Post(await Approved(Transfer(W1, W2, "2026-03-12", L(Avg, Pcs, 5m)))));
        var doc = await Approved(Receipt(W1, "2026-03-11", L(Avg, Pcs, 10m)));
        var input = new CompensationPlanInput(Avg.Id, W1.Id, doc.Id, new ProposedFlowOperation(Guid.NewGuid(), new DateOnly(2026, 3, 11), CostOperationKind.Receipt, [new ProposedFlowLine(W1.Id, 10m, 200m)]));
        var creator = await PlanMember(PlannerPermissions, [PermissionCatalog.Codes.CompensationPlansCreate, PermissionCatalog.Codes.CompensationPlansExecute]);
        var plan = Ok(await Service().CreateAsync(creator.Id, Company.Id, input));
        plan = Ok(await Approval().ApproveAsync((await ApproverUser()).Id, Company.Id, plan.Id, plan.Revision));
        var before = await Footprint_();
        Refused(await Executor_().ExecuteAsync(creator.Id, Company.Id, plan.Id, null), ConfigStatus.Conflict, "executor_not_independent");
        Assert.Equal(before, await Footprint_());
    }

    [PostgresRoleFact]
    public async Task A_plan_with_compensation_lines_is_refused_by_the_refusing_default_journal_writer_before_any_lock()
    {
        await PrepareRuntime(executorGrant: true);                                                              // receipt and issue with POSTED journals: the issue's cost changes, so the plan has compensation lines
        await PostJournal(await ReceiveDoc(Avg, 10m, 100m, "2026-03-10"));
        await PostJournal(await IssueDoc(Avg, 4m, "2026-03-12"));
        var (_, _, plan) = await Proposed(await PlanUser());
        Assert.True(await Sql<long>($"SELECT count(*) FROM {CL.Table} WHERE {CL.PlanId} = '{plan.Id}'") > 0);
        plan = Ok(await Approval().ApproveAsync((await ApproverUser()).Id, Company.Id, plan.Id, plan.Revision));
        var before = await Footprint_();
        Refused(await Executor_().ExecuteAsync((await ExecutorUser()).Id, Company.Id, plan.Id, null), ConfigStatus.Conflict, "compensation_not_integrated");
        Assert.Equal(before, await Footprint_());
        Assert.False(RefusingCompensationJournalWriter.Instance.CanWrite(1));
        Assert.True(RefusingCompensationJournalWriter.Instance.CanWrite(0));
        await Assert.ThrowsAsync<CostingException>(() => RefusingCompensationJournalWriter.Instance.WriteAsync(null!, plan.Id, Guid.NewGuid(), 1, default));
    }

    // ------------------------------------------------------------------------------------------------------------ re-plan on drift: stale only after the rollback
    [PostgresRoleFact]
    public async Task A_drift_after_approval_rolls_the_execution_back_then_marks_the_plan_stale_in_its_own_transaction()
    {
        var a = await Arrange();
        Ok(await Post(await Approved(Transfer(W1, W2, "2026-03-13", L(a.Item, Pcs, 1m)))));                  // an ordinary movement on a closure position after the approval
        var before = (await Digest(EN.Table), await Digest(EM.Table), await Digest(CX.Table), await Digest(RGR.Table), await Digest(SP.Table));
        Refused(await Executor_().ExecuteAsync(a.Executor.Id, Company.Id, a.Plan.Id, a.Grant), ConfigStatus.Conflict, "plan_stale");
        Assert.Equal(before, (await Digest(EN.Table), await Digest(EM.Table), await Digest(CX.Table), await Digest(RGR.Table), await Digest(SP.Table)));   // nothing of the epoch, no grant consumed
        Assert.Equal(CompensationPlanStore.Stale, await PlanStatus(a.Plan.Id));
        Assert.Equal((1L, 1L), (await EventCount(a.Plan.Id, CompensationPlanStore.EventStaled), await AuditCount(CostingAuditEvents.PlanStaled, a.Plan.Id)));
        // a stale plan is never executed
        Refused(await Executor_().ExecuteAsync(a.Executor.Id, Company.Id, a.Plan.Id, a.Grant), ConfigStatus.Conflict, "plan_stale");
    }

    [PostgresRoleFact]
    public async Task A_failure_of_the_stale_transaction_leaves_the_plan_as_it_was_and_still_answers_plan_stale()
    {
        var a = await Arrange();
        Ok(await Post(await Approved(Transfer(W1, W2, "2026-03-13", L(a.Item, Pcs, 1m)))));
        var plans = await Digest(CP.Table);
        Refused(await Executor_((step, _) => step == "stale" ? throw new Injected(step) : Task.CompletedTask).ExecuteAsync(a.Executor.Id, Company.Id, a.Plan.Id, a.Grant), ConfigStatus.Conflict, "plan_stale");
        Assert.Equal(plans, await Digest(CP.Table));
        Assert.Equal(CompensationPlanStore.Approved, await PlanStatus(a.Plan.Id));
    }

    // ------------------------------------------------------------------------------------------------------------ the rollback matrix, then recovery by a clean re-run
    [PostgresRoleFact]
    public async Task A_failure_at_every_step_leaves_every_table_byte_identical_and_a_clean_rerun_then_executes_once()
    {
        var a = await Arrange();
        var before = await Footprint_();
        var steps = new List<string>();
        // the steps the executor passes, recorded by a run that fails at the last one
        await Assert.ThrowsAsync<Injected>(() => Executor_((step, _) => { steps.Add(step); return step == "executed" ? throw new Injected(step) : Task.CompletedTask; }).ExecuteAsync(a.Executor.Id, Company.Id, a.Plan.Id, a.Grant));
        Assert.Equal(before, await Footprint_());
        Assert.Contains("locked", steps); Assert.Contains("replanned", steps); Assert.Contains("audited", steps); Assert.Contains("event", steps); Assert.Contains("lineage", steps); Assert.Contains("verified", steps);
        Assert.Contains(steps, s => s.StartsWith("storno:", StringComparison.Ordinal)); Assert.Contains(steps, s => s.StartsWith("rebook:", StringComparison.Ordinal));
        foreach (var at in steps)
        {
            await Assert.ThrowsAsync<Injected>(() => Executor_((step, _) => step == at ? throw new Injected(step) : Task.CompletedTask).ExecuteAsync(a.Executor.Id, Company.Id, a.Plan.Id, a.Grant));
            Assert.True(before == await Footprint_(), "a failure at " + at + " left a partial effect");
            Assert.Equal(CompensationPlanStore.Approved, await PlanStatus(a.Plan.Id));
        }
        // cancellation of the request in the middle of the epoch (after the event): nothing persists
        using (var cts = new CancellationTokenSource())
        {
            var cancelled = await Record.ExceptionAsync(() => Executor_((step, _) => { if (step == "event") cts.Cancel(); return Task.CompletedTask; }).ExecuteAsync(a.Executor.Id, Company.Id, a.Plan.Id, a.Grant, cts.Token));
            Assert.NotNull(cancelled);
            Assert.True(cancelled is OperationCanceledException || cancelled.InnerException is OperationCanceledException || Describe(cancelled).Contains("57014", StringComparison.Ordinal), Describe(cancelled));
            Assert.Equal(before, await Footprint_());
        }
        // a failure INSIDE the database at commit (the grant expired by then) rolls everything back as well
        var shortGrant = await Grant(a.Plan.Id, a.Executor.Id, a.Digest, notAfterIn: 3);
        Refused(await Executor_(async (step, _) => { if (step == "executed") await Task.Delay(TimeSpan.FromSeconds(5)); }).ExecuteAsync(a.Executor.Id, Company.Id, a.Plan.Id, shortGrant), ConfigStatus.Conflict, "grant_expired_at_commit");
        Assert.Equal(before, await Footprint_());
        // a grant whose signature does not verify is refused at insert
        var forged = a.Grant with { Id = Guid.NewGuid(), Signature = [.. a.Grant.Signature.Select((b, i) => i == 10 ? (byte)(b ^ 1) : b)] };
        Refused(await Executor_().ExecuteAsync(a.Executor.Id, Company.Id, a.Plan.Id, forged), ConfigStatus.Conflict, "grant_signature_invalid");
        Assert.Equal(before, await Footprint_());
        // recovery: the same (unconsumed) grant executes once
        Assert.False(Executed(await Executor_().ExecuteAsync(a.Executor.Id, Company.Id, a.Plan.Id, a.Grant)).Replayed);
        Assert.Equal(1L, await Rows(CX.Table));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    // ------------------------------------------------------------------------------------------------------------ concurrency
    [PostgresRoleFact]
    public async Task N08_two_concurrent_executors_of_one_plan_execute_it_once_and_the_second_returns_the_first()
    {
        var a = await Arrange();
        var paused = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var deadlocks = await Deadlocks();
        var first = Task.Run(() => Executor_(async (step, _) => { if (step == "audited") { paused.TrySetResult(); await release.Task; } }).ExecuteAsync(a.Executor.Id, Company.Id, a.Plan.Id, a.Grant));
        await paused.Task.WaitAsync(TimeSpan.FromSeconds(60));
        var second = Task.Run(() => Executor_().ExecuteAsync(a.Executor.Id, Company.Id, a.Plan.Id, a.Grant));
        await WaitForLockWaiters(1);                                                                            // the second waits at the company posting lock
        release.SetResult();
        var r1 = Executed(await first); var r2 = Executed(await second);
        Assert.False(r1.Replayed); Assert.True(r2.Replayed);
        Assert.Equal(r1.ExecutionId, r2.ExecutionId);
        Assert.Equal(1L, await Rows(CX.Table));
        Assert.Equal(deadlocks, await Deadlocks());
    }

    [PostgresRoleFact]
    public async Task An_ordinary_posting_on_a_closure_position_waits_for_the_execution_and_sees_its_complete_result()
    {
        var a = await Arrange();
        var paused = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var issue = await Approved(Issue(W2, "2026-03-14", L(a.Item, Pcs, 1m)));                                // created before: a document mutation takes the posting lock too
        var deadlocks = await Deadlocks();
        var run = Task.Run(() => Executor_(async (step, _) => { if (step == "event") { paused.TrySetResult(); await release.Task; } }).ExecuteAsync(a.Executor.Id, Company.Id, a.Plan.Id, a.Grant));
        await paused.Task.WaitAsync(TimeSpan.FromSeconds(60));
        var ordinary = Task.Run(() => Post(issue));
        await WaitForLockWaiters(1);
        Assert.False(ordinary.IsCompleted);                                                                     // it cannot see half an epoch: it waits
        release.SetResult();
        Executed(await run);
        var posted = Ok(await ordinary);
        Assert.Equal(15m, posted.TotalValue);
        Assert.Equal(deadlocks, await Deadlocks());                                                                   // the post-epoch average at W2 (75.00 / 5), never the pre-epoch 10.00
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    // ------------------------------------------------------------------------------------------------------------ the deadlock tests of the lock protocol (section 6.1)
    /// <summary>An adversary in the shape of the hazard: a company transaction that does NOT take the posting lock, locks one row (<paramref name="lockSql"/>) and then appends its audit event (the stream lock, last).</summary>
    private Task<string?> Adversary(string lockSql) => Task.Run(async () =>
    {
        try
        {
            await new CompanyAuditedTransactions(Resolver, Audit, Clock).ExecuteAsync(Company.Id, async work =>
            {
                await using (var q = new NpgsqlCommand(lockSql, work.Connection, work.Transaction)) await q.ExecuteNonQueryAsync();
                await work.AppendAuditAsync(new AuditEventData(CostingAuditEvents.PlanCancelled, Admin.Id, null, Guid.NewGuid(), "adversary"));
                return 0;
            });
            return (string?)null;
        }
        catch (Exception e) { return Describe(e); }
    });

    /// <summary>The database's deadlock counter (pg_stat_database). A deadlock whose victim RETRIES (the stock posting service retries 40P01) is invisible in the outcomes; the counter is not. Idle pooled sessions are closed first so
    /// every backend flushes its statistics.</summary>
    private async Task<long> Deadlocks()
    {
        NpgsqlConnection.ClearAllPools();
        await Task.Delay(TimeSpan.FromMilliseconds(1500));
        return await Sql<long>("SELECT deadlocks FROM pg_stat_database WHERE datname = current_database()");
    }

    private async Task WaitForLockWaiters(int atLeast)
    {
        for (var i = 0; i < 300; i++)
        {
            // pg_locks is visible whatever role holds or waits (pg_stat_activity hides the wait state of another role's sessions); the isolated test cluster runs one test at a time
            var n = await Sql<long>("SELECT count(DISTINCT pid) FROM pg_locks WHERE NOT granted");
            if (n >= atLeast) return;
            await Task.Delay(50);
        }
        Assert.Fail($"fewer than {atLeast} transactions waited for a lock");
    }

    [PostgresRoleFact] public Task No_deadlock_with_row_holders_that_wait_for_the_audit_stream_while_the_executor_holds_it_after_step_4() => NoDeadlock("audited");
    [PostgresRoleFact] public Task No_deadlock_with_row_holders_that_wait_for_the_audit_stream_while_the_executor_holds_it_after_step_6() => NoDeadlock("event");
    [PostgresRoleFact] public Task No_deadlock_with_row_holders_started_after_step_2() => NoDeadlock("locked");

    private async Task NoDeadlock(string pauseAt)
    {
        var a = await Arrange();
        var group = await Sql<Guid>($"SELECT {I.GroupId} FROM {I.Table} WHERE {I.Id} = '{a.Item.Id}'");
        var branch = await Sql<Guid>($"SELECT {CompanySchema.Warehouse.BranchId} FROM {CompanySchema.Warehouse.Table} WHERE {CompanySchema.Warehouse.Id} = '{W1.Id}'");
        var issue = await Approved(Issue(W2, "2026-03-14", L(a.Item, Pcs, 1m)));                                // created before: a document mutation takes the posting lock too
        var deadlocks = await Deadlocks();
        var paused = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var run = Task.Run(() => Executor_(async (step, _) => { if (step == pauseAt) { paused.TrySetResult(); await release.Task; } }).ExecuteAsync(a.Executor.Id, Company.Id, a.Plan.Id, a.Grant));
        await paused.Task.WaitAsync(TimeSpan.FromSeconds(60));
        string[] rows =
        [
            $"SELECT 1 FROM {FP.Table} WHERE {FP.StartDate} <= DATE '2026-03-12' AND {FP.EndDate} >= DATE '2026-03-12' FOR UPDATE",                  // L5: a period close updates the row, then appends
            $"SELECT 1 FROM {I.Table} WHERE {I.Id} = '{a.Item.Id}' FOR UPDATE",                                                                        // L4: an item master change
            $"SELECT 1 FROM {CompanySchema.ItemGroup.Table} WHERE {CompanySchema.ItemGroup.Id} = '{group}' FOR UPDATE",                                 // L4: a group policy change
            $"SELECT 1 FROM {CompanySchema.InventorySettings.Table} FOR UPDATE",                                                                      // L4: an inventory settings change
            $"SELECT 1 FROM {CompanySchema.Account.Table} WHERE {CompanySchema.Account.Id} = '{StockAcc.Id}' FOR UPDATE",                             // L6: an account change (inventory account)
            $"SELECT 1 FROM {CompanySchema.Account.Table} WHERE {CompanySchema.Account.Id} = '{GoodsAcc.Id}' FOR UPDATE",                             // L6: an account change (receipt counter)
            $"SELECT 1 FROM {B.Table} WHERE {B.Id} = '{branch}' FOR UPDATE",                                                                           // L3: a branch change
            $"SELECT 1 FROM {CompanySchema.Warehouse.Table} WHERE {CompanySchema.Warehouse.Id} = '{W2.Id}' FOR UPDATE",                               // L3: a warehouse change
            $"SELECT 1 FROM {CP.Table} WHERE {CP.Id} = '{a.Plan.Id}' FOR UPDATE",                                                                      // L8: a plan cancellation
        ];
        var adversaries = rows.Select(Adversary).ToList();
        // an ordinary journal draft (the real journal service: it locks nothing the executor needs and appends last) and an ordinary stock posting on a closure position (waits at the posting lock)
        var journal = Task.Run(async () => { try { Ok(await Journal.CreateAutomaticAsync(Admin.Id, Company.Id, new AutomaticJournalInput("test:e3-adversary", new JournalInput(new DateOnly(2026, 3, 12), "adversary", branch,
            [new JournalLineInput(StockAcc.Id, null, null, 5m, null, null, null, null, null), new JournalLineInput(CogsAcc.Id, null, null, null, 5m, null, null, null, null)], null)), false)); return (string?)null; } catch (Exception e) { return Describe(e); } });
        // an ordinary stock posting on a closure position (it takes the posting lock first, then its document, items, periods, accounts and positions, and appends last)
        var ordinary = Task.Run(async () => { try { Ok(await Post(issue)); return (string?)null; } catch (Exception e) { return Describe(e); } });
        await WaitForLockWaiters(rows.Length + 1);
        release.SetResult();
        var result = await run;
        var outcomes = await Task.WhenAll(adversaries.Append(journal).Append(ordinary));
        Assert.True(result.IsOk, $"the executor ended with {result.Status} {result.Code} (a deadlock answers execution_retry)");
        Assert.All(outcomes, o => Assert.True(o is null, "an adversary failed: " + o));
        Assert.Equal(CompensationPlanStore.Executed, await PlanStatus(a.Plan.Id));
        Assert.Equal(deadlocks, await Deadlocks());                                                             // not even a deadlock whose victim retried
    }

    [PostgresRoleFact]
    public async Task Right_after_step_2_every_row_of_the_lock_inventory_is_held()
    {
        var a = await Arrange();
        var group = await Sql<Guid>($"SELECT {I.GroupId} FROM {I.Table} WHERE {I.Id} = '{a.Item.Id}'");
        var held = new List<string>();
        var run = await Executor_(async (step, _) =>
        {
            if (step != "locked") return;
            await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
            await conn.OpenAsync();
            async Task Probe(string name, string sql)
            {
                await using var tx = await conn.BeginTransactionAsync();
                try { await using var q = new NpgsqlCommand(sql + " NOWAIT", conn, tx); await q.ExecuteNonQueryAsync(); }
                catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.LockNotAvailable) { held.Add(name); }
                finally { await tx.RollbackAsync(); }
            }
            await Probe("document", $"SELECT 1 FROM {CompanySchema.StockDocument.Table} WHERE {CompanySchema.StockDocument.Id} = '{a.Plan.DocumentId}' FOR SHARE");
            await Probe("warehouse", $"SELECT 1 FROM {CompanySchema.Warehouse.Table} WHERE {CompanySchema.Warehouse.Id} = '{W2.Id}' FOR UPDATE");
            await Probe("item", $"SELECT 1 FROM {I.Table} WHERE {I.Id} = '{a.Item.Id}' FOR UPDATE");
            await Probe("group", $"SELECT 1 FROM {CompanySchema.ItemGroup.Table} WHERE {CompanySchema.ItemGroup.Id} = '{group}' FOR UPDATE");
            await Probe("settings", $"SELECT 1 FROM {CompanySchema.InventorySettings.Table} FOR UPDATE");
            await Probe("period-event", $"SELECT 1 FROM {FP.Table} WHERE {FP.StartDate} <= DATE '2026-03-11' AND {FP.EndDate} >= DATE '2026-03-11' FOR UPDATE");
            await Probe("account", $"SELECT 1 FROM {CompanySchema.Account.Table} WHERE {CompanySchema.Account.Id} = '{StockAcc.Id}' FOR UPDATE");
            await Probe("position-W1", $"SELECT 1 FROM {PO.Table} WHERE {PO.ItemId} = '{a.Item.Id}' AND {PO.WarehouseId} = '{W1.Id}' FOR SHARE");
            await Probe("position-W2", $"SELECT 1 FROM {PO.Table} WHERE {PO.ItemId} = '{a.Item.Id}' AND {PO.WarehouseId} = '{W2.Id}' FOR SHARE");
            await Probe("plan", $"SELECT 1 FROM {CP.Table} WHERE {CP.Id} = '{a.Plan.Id}' FOR SHARE");
        }).ExecuteAsync(a.Executor.Id, Company.Id, a.Plan.Id, a.Grant);
        Executed(run);
        Assert.Equal(["document", "warehouse", "item", "group", "settings", "period-event", "account", "position-W1", "position-W2", "plan"], held);
    }

    // ------------------------------------------------------------------------------------------------------------ company isolation
    [PostgresRoleFact]
    public async Task A_plan_is_found_and_executed_only_in_its_own_company()
    {
        var a = await Arrange();
        var other = await ReadyCompany();
        var before = await Footprint_();
        var refused = await Record.ExceptionAsync(async () =>
        {
            var r = await Executor_().ExecuteAsync(a.Executor.Id, other.Id, a.Plan.Id, a.Grant);
            Assert.False(r.IsOk);
        });
        Assert.True(refused is null || refused is not Xunit.Sdk.XunitException, refused?.ToString());           // another company: not found, forbidden or no access to its database; never an execution
        Assert.Equal(before, await Footprint_());
        Assert.Equal(CompensationPlanStore.Approved, await PlanStatus(a.Plan.Id));
    }
}
