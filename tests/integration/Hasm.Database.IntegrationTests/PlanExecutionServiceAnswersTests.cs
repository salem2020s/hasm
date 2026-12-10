using System.Collections.Immutable;
using System.Runtime.ExceptionServices;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Costing;
using Hasm.Infrastructure.Inventory;
using Npgsql;
using CP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompensationPlan;
using CX = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompensationPlanExecution;
using EL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.EpochEntryLineage;
using EM = Hasm.Infrastructure.CompanyDatabase.CompanySchema.EpochMember;
using EN = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostEntry;
using OP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostOperation;
using SP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockPosting;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.8D executor slice E2c (executor plan section 4, existing-path changes 4 to 6): the service answers and the reader refusals, each given BEFORE the database rule of company migration 0036. A service answer is
/// recognised by its form: a stable code in a result (or a <see cref="CostingException"/> of the engine), where the database backstop would raise a PostgreSQL error (P0001) instead. Tests N13, N14 and N27 (service part),
/// the reader refusals, the both-sides test of the plan-scoped event posting (note L-2) and the inertness test (empty plan and epoch tables: identical results and rows). N15 (the planner refusal) is covered by
/// <c>CompensationPlanStorageTests</c> (<c>plan_on_epoch_position</c>); this slice changes no planner code. Role-capable disposable cluster only.
/// </summary>
public class PlanExecutionServiceAnswersTests : PlanExecutionTestBase
{
    private sealed class Probe : Exception;

    private static void Rethrow(Exception? error) { if (error is not null) ExceptionDispatchInfo.Capture(error).Throw(); }

    private static async Task<long> Count(CompanyAuditedWork work, string table)
    {
        await using var q = new NpgsqlCommand($"SELECT count(*) FROM {table}", work.Connection, work.Transaction);
        return (long)(await q.ExecuteScalarAsync())!;
    }

    private static async Task<(long Postings, long Entries, long Operations, long Members)> Written(CompanyAuditedWork work) =>
        (await Count(work, SP.Table), await Count(work, EN.Table), await Count(work, OP.Table), await Count(work, EM.Table));

    /// <summary>Runs <paramref name="body"/> inside the executing transaction of the plan (audit event, execution row), then rolls everything back. Returns what the body threw, if anything.</summary>
    private async Task<Exception?> Inside(Plan p, Func<CompanyAuditedWork, Task> body)
    {
        Exception? error = null;
        var script = new Script { AuditSubject = p.Id, AuditTarget = p.Execution, GrantPlan = p.Id, GrantExecution = p.Execution };
        script.Add(("audit", []));
        script.Add(("execution", [ExecutionInsert(p)]));
        script.Add(("work", []));
        script.WorkHooks["work"] = async work =>
        {
            try { await body(work); } catch (Exception ex) when (ex is not Probe) { error = ex; }
            throw new Probe();
        };
        Assert.Contains(nameof(Probe), await Run(script) ?? "");
        return error;
    }

    private static async Task<string> Outcome<T>(Func<Task<ConfigResult<T>>> action)
    {
        try { var r = await action(); return r.IsOk ? "ok" : $"{r.Status} {r.Code}"; }
        catch (Exception ex) { return "THROWN " + Describe(ex); }
    }

    private async Task<(long Postings, long Entries, long Operations)> Tables() => (await Rows(SP.Table), await Rows(EN.Table), await Rows(OP.Table));

    // ------------------------------------------------------------------------------------------------------------ change 4 (N13)

    [PostgresRoleFact]
    public async Task N13_the_posting_service_answers_document_bound_to_plan_as_a_result_before_the_database_and_releases_the_document_when_the_plan_is_cancelled()
    {
        await PrepareRuntime(executorGrant: true);
        await ReceiveDoc(Avg, 10m, 100m, "2026-03-10");
        var p = await ProposedPlan(Avg, "2026-03-12");
        var before = await Tables();
        // a stable Conflict RESULT (the service), not a thrown PostgreSQL error (the database backstop answers P0001 with the same words)
        Assert.Equal("Conflict document_bound_to_plan", await Outcome(() => Post(p.Doc, Amounts(50m))));
        Assert.Null(await Rt(ApprovalInsert(p), Approve(p)));
        Assert.Equal("Conflict document_bound_to_plan", await Outcome(() => Post(p.Doc, Amounts(50m))));
        Assert.Equal(before, await Tables());                                                                       // nothing written
        Assert.Null(await Rt(SetStatus(p, 5)));                                                                     // cancelled: released
        Ok(await Post(p.Doc, Amounts(50m)));
        Assert.Equal(before.Postings + 1, await Rows(SP.Table));
    }

    [PostgresRoleFact]
    public async Task The_plan_scoped_event_posting_is_accepted_only_with_the_scope_of_the_execution_of_that_plan_in_this_transaction()
    {
        await PrepareRuntime(executorGrant: true);
        await ReceiveDoc(Avg, 10m, 100m, "2026-03-10");
        var p = await ApprovedPlan(Avg, "2026-03-13");
        var other = await ApprovedPlan(Avg2, "2026-03-13");
        EpochWriteScope? stale = null;
        var error = await Inside(p, async work =>
        {
            stale = EpochWriteScope.EpochWriteScopeFactory.Create(work, p.Execution);
            var before = await Written(work);
            // no scope: refused
            var none = await Assert.ThrowsAsync<CostingException>(() => Posting.PostInWorkAsync(work, Executor, p.Doc.Id, p.Doc.Revision, Amounts(20m)));
            Assert.Equal("document_bound_to_plan", none.Code);
            // the scope of an execution that does not exist
            var unknown = await Assert.ThrowsAsync<CostingException>(() => Posting.PostInWorkAsync(work, Executor, p.Doc.Id, p.Doc.Revision, Amounts(20m), default, null, EpochWriteScope.EpochWriteScopeFactory.Create(work, Guid.NewGuid())));
            Assert.Equal("document_bound_to_plan", unknown.Code);
            // the scope of ANOTHER plan's execution (its execution row exists in this very transaction)
            await using (var ins = new NpgsqlCommand(ExecutionInsert(other, audit: "gen_random_uuid()"), work.Connection, work.Transaction)) await ins.ExecuteNonQueryAsync();
            var foreign = await Assert.ThrowsAsync<CostingException>(() => Posting.PostInWorkAsync(work, Executor, p.Doc.Id, p.Doc.Revision, Amounts(20m), default, null, EpochWriteScope.EpochWriteScopeFactory.Create(work, other.Execution)));
            Assert.Equal("document_bound_to_plan", foreign.Code);
            Assert.Equal(before, await Written(work));                          // every refusal wrote nothing
            // the scope of THIS plan's execution: accepted
            var posted = await Posting.PostInWorkAsync(work, Executor, p.Doc.Id, p.Doc.Revision, Amounts(20m), default, null, EpochWriteScope.EpochWriteScopeFactory.Create(work, p.Execution));
            Assert.False(posted.Replayed);
        });
        Rethrow(error);
        // a scope of another (ended) transaction does not lift the refusal either
        error = await Inside(p, async work =>
        {
            var wrong = await Assert.ThrowsAsync<CostingException>(() => Posting.PostInWorkAsync(work, Executor, p.Doc.Id, p.Doc.Revision, Amounts(20m), default, null, stale));
            Assert.Equal("epoch_scope_wrong_transaction", wrong.Code);
        });
        Rethrow(error);
    }

    [PostgresRoleFact]
    public async Task A_scope_of_an_execution_written_in_an_earlier_transaction_does_not_lift_the_refusal_the_transaction_binding_is_part_of_the_condition()
    {
        await PrepareRuntime(executorGrant: true);
        var earlier = await ReceiveDoc(Avg, 10m, 100m, "2026-03-10");
        var p = await ApprovedPlan(Avg, "2026-03-13");
        // fixture as the owner: an execution row of the plan committed EARLIER (triggers off while it is written; the plan stays approved, so its document stays bound)
        await Sql($"ALTER TABLE {CX.Table} DISABLE TRIGGER USER");
        try { await Sql($"INSERT INTO {CX.Table} ({CX.Id}, {CX.PlanId}, {CX.PostingId}, {CX.AuditEventId}, {CX.ExecutedBy}, {CX.ExecutedAtUtc}, {CX.CreatedXact}) VALUES ('{p.Execution}', '{p.Id}', '{earlier.Id}', gen_random_uuid(), '{Executor}', now(), pg_current_xact_id())"); }
        finally { await Sql($"ALTER TABLE {CX.Table} ENABLE TRIGGER USER"); }
        var script = new Script { AuditSubject = p.Id, AuditTarget = p.Execution, GrantPlan = p.Id, GrantExecution = p.Execution, AutoGrant = false };
        script.Add(("audit", []));
        script.Add(("work", []));
        Exception? error = null;
        script.WorkHooks["work"] = async work =>
        {
            try
            {
                var before = await Written(work);
                var refused = await Assert.ThrowsAsync<CostingException>(() => Posting.PostInWorkAsync(work, Executor, p.Doc.Id, p.Doc.Revision, Amounts(20m), default, null, EpochWriteScope.EpochWriteScopeFactory.Create(work, p.Execution)));
                Assert.Equal("document_bound_to_plan", refused.Code);                                                // the service answered; without the created_xact condition the database trigger would answer instead
                Assert.Equal(before, await Written(work));
            }
            catch (Exception ex) when (ex is not Probe) { error = ex; }
            throw new Probe();
        };
        Assert.Contains(nameof(Probe), await Run(script) ?? "");
        Rethrow(error);
    }

    // ------------------------------------------------------------------------------------------------------------ change 5 (N14, N27)

    [PostgresRoleFact]
    public async Task N14_N27_the_reversal_service_answers_operation_rewritten_by_epoch_as_a_result_before_the_database_and_an_untouched_operation_is_not_caught()
    {
        await PrepareRuntime(executorGrant: true);
        var s = await SimpleEpoch();
        Assert.Null(await Run(s.Script));
        var before = await Tables();
        var issueDocument = (await Docs.GetAsync(Company.Id, s.Issue.DocumentId))!;
        Assert.Equal("Conflict operation_rewritten_by_epoch", await Outcome(() => Reverse(issueDocument)));       // the original of a storno: a result, not a P0001
        Assert.Equal(before, await Tables());
        // the event document of the plan is itself an epoch member (its operation is the event member): its reversal is refused with the same answer (the storno and rebook members have no stock posting, so no service reaches them;
        // the engine-level and database refusal of their reversal is N27 of PlanExecutionEpochWriterTests, unchanged)
        Assert.Equal("Conflict operation_rewritten_by_epoch", await Outcome(() => Reverse(s.Plan.Doc)));
        Assert.Equal(before, await Tables());
        // an operation the epoch did not touch (the receipt before the event) is not caught by the new answer
        var receiptDocument = (await Docs.GetAsync(Company.Id, s.Receipt.DocumentId))!;
        Assert.DoesNotContain("operation_rewritten_by_epoch", await Outcome(() => Reverse(receiptDocument)));
    }

    // ------------------------------------------------------------------------------------------------------------ change 6 (the readers)

    [PostgresRoleFact]
    public async Task The_snapshot_and_evidence_readers_refuse_a_history_that_contains_an_epoch_member_with_a_stable_code()
    {
        await PrepareRuntime(executorGrant: true);
        var s = await SimpleEpoch();
        Assert.Null(await Run(s.Script));
        var history = await new CostHistorySnapshotService(Resolver, Rbac).LoadAsync(Admin.Id, Company.Id, Avg.Id, W1.Id);
        Assert.Equal((ConfigStatus.Conflict, "plan_on_epoch_position"), (history.Status, history.Code));
        var flow = await new CostFlowSnapshotService(Resolver, Rbac).LoadAsync(Admin.Id, Company.Id, Avg.Id, W1.Id);
        Assert.Equal((ConfigStatus.Conflict, "plan_on_epoch_position"), (flow.Status, flow.Code));
        var evidence = await new ClassificationEvidenceService(Resolver, Rbac).LoadAsync(Admin.Id, Company.Id, ImmutableArray.Create(s.Plan.Posting));
        Assert.Equal((ConfigStatus.Conflict, "plan_on_epoch_position"), (evidence.Status, evidence.Code));
    }

    // ------------------------------------------------------------------------------------------------------------ inertness (all three changes)

    [PostgresRoleFact]
    public async Task Inertness_with_empty_plan_and_epoch_tables_the_ordinary_posting_reversal_and_readers_behave_as_before()
    {
        await PrepareRuntime(executorGrant: true);
        var receipt = await ReceiveDoc(Avg, 10m, 100m, "2026-03-10");
        var issue = await IssueDoc(Avg, 4m, "2026-03-12");
        Assert.Equal((0L, 0L, 0L, 0L), (await Rows(CP.Table), await Rows(CX.Table), await Rows(EM.Table), await Rows(EL.Table)));
        var history = await new CostHistorySnapshotService(Resolver, Rbac).LoadAsync(Admin.Id, Company.Id, Avg.Id, W1.Id);
        Assert.True(history.IsOk, history.Code);
        Assert.Equal(2, history.Value!.Entries.Length);
        var flow = await new CostFlowSnapshotService(Resolver, Rbac).LoadAsync(Admin.Id, Company.Id, Avg.Id, W1.Id);
        Assert.True(flow.IsOk, flow.Code);
        // the ordinary reversal of the last operation works exactly as before and an unknown document stays what it was
        var issueDocument = (await Docs.GetAsync(Company.Id, issue.DocumentId))!;
        var receiptDocument = (await Docs.GetAsync(Company.Id, receipt.DocumentId))!;
        Assert.Equal("ok", await Outcome(() => Reverse(issueDocument)));
        Assert.Equal("ok", await Outcome(() => Reverse(receiptDocument, "2026-03-21")));
        Assert.Equal((0L, 0L, 0L, 0L), (await Rows(CP.Table), await Rows(CX.Table), await Rows(EM.Table), await Rows(EL.Table)));
    }
}
