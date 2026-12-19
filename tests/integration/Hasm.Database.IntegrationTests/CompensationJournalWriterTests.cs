using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Costing;
using Hasm.Infrastructure.Identity;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.Ledger;
using CJ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompensationPlanExecutionJournal;
using CL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompensationPlanLine;
using CP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompensationPlan;
using CX = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompensationPlanExecution;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using JL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalLine;
using SP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockPosting;
using RGU = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReplayGrantUse;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.8D workstream CI (executor plan section 4): the REAL <see cref="CompensationJournalWriter"/> inside <see cref="CompensationPlanExecutor"/> against real PostgreSQL through the real runtime role with the
/// TEST-ONLY INSERT grant. INERT: the writer is constructed only by these tests (the executor stays unregistered, no caller). Scenario: a posted receipt (10 pieces, 100.00 on 10 March) and posted issues of the item
/// (10.00 each); the approved back-dated receipt (10 pieces, 200.00 on 11 March) re-costs every later issue to 15.00. One issue of 4 pieces on 12 March: TWO plan lines (Dr cost of goods 20.00 / Cr inventory 20.00, dated
/// 12 March). Two issues of 2 pieces (12 and 13 March): FOUR plan lines (two pairs of 10.00). Ruling CI-Q2: ONE journal per affected original posting.
/// EXPECTED COUNTS per fact are in the comments; written by the phase owner; NOT RUN by the author (PostgreSQL validation is the lead's, through scripts/test-pg/cloud-validate.sh).
/// Facts: (1) single-issue execution: 1 journal, 2 lines, 1 link row, X8 pin, ledgers reconcile, posting the drafts leaves the close probe silent, a repeat creates nothing; (2) two issues on two dates: 2 journals, 4 lines,
/// 2 link rows (buckets 1 and 2); (3) the application guard on linked drafts; (4) refusal inside the writer (code asserted) rolls everything back and the same execution then succeeds; (5) the close probe: the NEW
/// clause is the only blocker (ledgers aligned by a balancing manual entry), deleting the clause fails the fact.
/// </summary>
public class CompensationJournalWriterTests : CompensationPlanTestBase
{
    private const string KeyLike = "stock-compensation:%";

    private CompensationPlanExecutor RealWriterExecutor() =>
        new(RealResolver(), Rbac, RuntimeTx, new CostFlowSnapshotService(RealResolver(), Rbac, null), Cost, Posting, Clock, new CompensationJournalWriter(new JournalService(RealResolver(), RuntimeTx, Clock)));

    private async Task<(StoredCompensationPlan Plan, UserRecord Executor, ReplayExecutionGrantInput Grant)> Arrange(params (decimal Quantity, string Date)[] issues)
    {
        await PrepareRuntime(executorGrant: true);
        await PostJournal(await ReceiveDoc(Avg, 10m, 100m, "2026-03-10"));
        foreach (var (quantity, date) in issues) await PostJournal(await IssueDoc(Avg, quantity, date));
        var (_, input, plan) = await Proposed(await PlanUser());
        Assert.Equal(issues.Length * 2L, await Sql<long>($"SELECT count(*) FROM {CL.Table} WHERE {CL.PlanId} = '{plan.Id}'"));
        plan = Ok(await Approval().ApproveAsync((await ApproverUser()).Id, Company.Id, plan.Id, plan.Revision));
        var executor = await PlanMember(PlannerPermissions, [PermissionCatalog.Codes.CompensationPlansExecute]);
        var load = await new CostFlowSnapshotService(Resolver, Rbac).LoadAsync(Admin.Id, Company.Id, Avg.Id, [input.WarehouseId]);
        Assert.True(load.IsOk, load.Code);
        var snapshot = load.Value!;
        var schedule = EpochSchedule.Derive(snapshot, CostFlowComparison.Calculate(snapshot, input.Proposal));
        var digest = EpochText.Build(EpochText.FromEpoch(snapshot, schedule, EpochContent.Derive(snapshot, schedule), plan.Id, executor.Id)).Digest;
        var g = await SignGrantAsync(plan.Id, executor.Id, digest);
        return (plan, executor, new ReplayExecutionGrantInput(g.Id, g.KeyId, plan.Id, executor.Id, g.Signer, g.NotBefore, g.NotAfter, g.Epoch, g.Attestation, g.Signature));
    }

    private static readonly FiscalPeriodView March = new(Guid.NewGuid(), Guid.NewGuid(), 3, new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31), FiscalPeriodState.Open, null, 1);

    private async Task<bool> ProbeBlocks()
    {
        await using var conn = await Resolver.OpenAsync(Company.Id); await using var tx = await conn.BeginTransactionAsync();
        return await new InventoryValuationPeriodCloseProbe().HasBlockersAsync(Company.Id, March, conn, tx, default);
    }

    private Task<Guid> LinkedJournal(int bucket) => Sql<Guid>($"SELECT {CJ.JournalEntryId} FROM {CJ.Table} WHERE {CJ.BucketNo} = {bucket}");

    [PostgresRoleFact]
    public async Task A_plan_with_compensation_lines_executes_and_writes_one_linked_draft_system_journal_equal_to_the_plan_lines()
    {
        var (plan, executor, grant) = await Arrange((4m, "2026-03-12"));
        var postedJournals = await Digest(JE.Table, $"x.{JE.Status} = 4");                                  // the originals (posted by the arrangement)
        Assert.False(await ProbeBlocks());                                                                   // untouched company: nothing linked, the extended probe is silent
        var view = Ok(await RealWriterExecutor().ExecuteAsync(executor.Id, Company.Id, plan.Id, grant));
        Assert.False(view.Replayed);
        var key = $"stock-compensation:{plan.Id:D}:1";
        // EXPECTED: 1 journal under the key, 1 link row to it (bucket 1, this execution), 2 journal lines, 1 execution, 1 grant use
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {JE.Table} WHERE {JE.SourceKey} LIKE '{KeyLike}'"));
        Assert.Equal(1L, await Rows(CJ.Table));
        var id = await Sql<Guid>($"SELECT {JE.Id} FROM {JE.Table} WHERE {JE.SourceKey} = '{key}'");
        Assert.Equal(id, await Sql<Guid>($"SELECT {CJ.JournalEntryId} FROM {CJ.Table} WHERE {CJ.ExecutionId} = '{view.ExecutionId}' AND {CJ.BucketNo} = 1"));
        // an ordinary DRAFT (1) of the SYSTEM source (2) dated at the issue's original date, originated by the executing user, never posted, no number yet
        Assert.Equal(((short)1, (short)2, new DateOnly(2026, 3, 12), executor.Id), (await Sql<short>($"SELECT {JE.Status} FROM {JE.Table} WHERE {JE.Id} = '{id}'"), await Sql<short>($"SELECT {JE.Source} FROM {JE.Table} WHERE {JE.Id} = '{id}'"),
            await Sql<DateOnly>($"SELECT {JE.Date} FROM {JE.Table} WHERE {JE.Id} = '{id}'"), await Sql<Guid>($"SELECT {JE.CreatedBy} FROM {JE.Table} WHERE {JE.Id} = '{id}'")));
        // X8 structural pin (executor plan section 9, amended): every journal carrying the compensation key prefix is of the system source and linked to an execution; and no linked journal lacks the prefix
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {JE.Table} WHERE {JE.SourceKey} LIKE '{KeyLike}' AND ({JE.Source} <> 2 OR {JE.Id} NOT IN (SELECT {CJ.JournalEntryId} FROM {CJ.Table}))"));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {CJ.Table} c JOIN {JE.Table} j ON j.{JE.Id} = c.{CJ.JournalEntryId} WHERE j.{JE.SourceKey} NOT LIKE '{KeyLike}' OR j.{JE.Source} <> 2"));
        // the journal's lines equal the plan's lines as a multiset (account, branch, debit, credit), in BOTH directions: 2 lines, 20.00 each side
        Assert.Equal(2L, await Sql<long>($"SELECT count(*) FROM {JL.Table} WHERE {JL.Entry} = '{id}'"));
        var fromPlan = $"SELECT {CL.AccountId} a, {CL.BranchId} b, {CL.Debit} d, {CL.Credit} c FROM {CL.Table} WHERE {CL.PlanId} = '{plan.Id}'";
        var fromJournal = $"SELECT {JL.Account} a, {JL.Branch} b, {JL.BaseDebit} d, {JL.BaseCredit} c FROM {JL.Table} WHERE {JL.Entry} = '{id}'";
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM (({fromPlan}) EXCEPT ALL ({fromJournal})) x"));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM (({fromJournal}) EXCEPT ALL ({fromPlan})) x"));
        Assert.Equal((CompensationPlanStore.Executed, 1L, 1L), (await PlanStatus(plan.Id), await Rows(CX.Table), await Rows(RGU.Table)));
        Assert.Equal(postedJournals, await Digest(JE.Table, $"x.{JE.Status} = 4"));                          // every original posted journal is byte-identical (D-044)
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        // LEDGER TOTALS AFTER POSTING: the executor's event posting journal and the compensation journal are posted; the cost ledger and the general ledger then agree and the extended close probe is silent
        await PostJournalEntry(await Sql<Guid>($"SELECT {SP.JournalEntryId} FROM {SP.Table} WHERE {SP.Id} = '{view.PostingId}'"));
        await PostJournalEntry(id);
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        Assert.False(await ProbeBlocks());
        // IDEMPOTENT: executing again returns the execution and writes nothing (journals, links, executions: unchanged counts 1, 1, 1)
        var again = Ok(await RealWriterExecutor().ExecuteAsync(executor.Id, Company.Id, plan.Id, grant));
        Assert.True(again.Replayed);
        Assert.Equal((1L, 1L, 1L), (await Sql<long>($"SELECT count(*) FROM {JE.Table} WHERE {JE.SourceKey} LIKE '{KeyLike}'"), await Rows(CJ.Table), await Rows(CX.Table)));
    }

    [PostgresRoleFact]
    public async Task Two_issues_on_two_dates_give_two_journals_one_per_original_posting_dated_at_their_own_operation()
    {
        var (plan, executor, grant) = await Arrange((2m, "2026-03-12"), (2m, "2026-03-13"));
        var view = Ok(await RealWriterExecutor().ExecuteAsync(executor.Id, Company.Id, plan.Id, grant));
        // EXPECTED: 2 journals (keys :1 and :2, dates 12 and 13 March), 4 journal lines (2 each), 2 link rows (buckets 1, 2) of this execution
        Assert.Equal(2L, await Sql<long>($"SELECT count(*) FROM {JE.Table} WHERE {JE.SourceKey} LIKE '{KeyLike}'"));
        Assert.Equal(2L, await Sql<long>($"SELECT count(*) FROM {CJ.Table} WHERE {CJ.ExecutionId} = '{view.ExecutionId}'"));
        Assert.Equal((new DateOnly(2026, 3, 12), new DateOnly(2026, 3, 13)), (await Sql<DateOnly>($"SELECT {JE.Date} FROM {JE.Table} WHERE {JE.SourceKey} = 'stock-compensation:{plan.Id:D}:1'"), await Sql<DateOnly>($"SELECT {JE.Date} FROM {JE.Table} WHERE {JE.SourceKey} = 'stock-compensation:{plan.Id:D}:2'")));
        Assert.Equal(4L, await Sql<long>($"SELECT count(*) FROM {JL.Table} l JOIN {JE.Table} j ON j.{JE.Id} = l.{JL.Entry} WHERE j.{JE.SourceKey} LIKE '{KeyLike}'"));
        Assert.Equal(new[] { 2L, 2L }, new[] { await Sql<long>($"SELECT count(*) FROM {JL.Table} WHERE {JL.Entry} = '{await LinkedJournal(1)}'"), await Sql<long>($"SELECT count(*) FROM {JL.Table} WHERE {JL.Entry} = '{await LinkedJournal(2)}'") });
        // each journal is filed in the branch of the ORIGINAL posting's journal header
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {CJ.Table} c JOIN {JE.Table} j ON j.{JE.Id} = c.{CJ.JournalEntryId} WHERE j.{JE.Branch} NOT IN (SELECT o.{JE.Branch} FROM {SP.Table} p JOIN {JE.Table} o ON o.{JE.Id} = p.{SP.JournalEntryId} WHERE p.{SP.DocType} = 2)"));
    }

    [PostgresRoleFact]
    public async Task A_linked_compensation_draft_cannot_be_edited_or_returned_to_draft_but_can_be_cancelled()
    {
        var (plan, executor, grant) = await Arrange((4m, "2026-03-12"));
        Ok(await RealWriterExecutor().ExecuteAsync(executor.Id, Company.Id, plan.Id, grant));
        var id = await LinkedJournal(1);
        var journals = new JournalService(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Clock);
        var view = (await journals.GetAsync(Company.Id, id))!;
        var edit = await journals.UpdateDraftAsync(Admin.Id, Company.Id, id, view.Header.Revision, new JournalInput(view.Header.EntryDate, "edited", view.Header.BranchId,
            [.. view.Lines.Select(l => new JournalLineInput(l.AccountId, null, null, l.BaseDebit > 0m ? l.BaseDebit + 1m : null, l.BaseCredit > 0m ? l.BaseCredit + 1m : null, l.BranchId, null, null, null))], null), false);
        Assert.Equal((ConfigStatus.Conflict, "compensation_journal_protected"), (edit.Status, edit.Code));
        var submitted = Ok(await journals.SubmitAsync(Admin.Id, Company.Id, id, view.Header.Revision));
        var withdraw = await journals.WithdrawAsync(Admin.Id, Company.Id, id, submitted.Header.Revision);
        Assert.Equal((ConfigStatus.Conflict, "compensation_journal_protected"), (withdraw.Status, withdraw.Code));
        var unchanged = (await journals.GetAsync(Company.Id, id))!;
        Assert.Equal(view.Lines.Select(l => (l.AccountId, l.BaseDebit, l.BaseCredit)), unchanged.Lines.Select(l => (l.AccountId, l.BaseDebit, l.BaseCredit)));
        Assert.True(unchanged.Header.Status is JournalStatus.Approved or JournalStatus.PendingApproval);
    }

    [PostgresRoleFact]
    public async Task A_refusal_of_the_journal_service_in_the_writer_rolls_the_whole_execution_back_and_the_same_execution_then_succeeds()
    {
        var (plan, executor, grant) = await Arrange((4m, "2026-03-12"));
        // The trigger is a live (non-cancelled) journal already holding the writer's source key "stock-compensation:<plan>:1". It is NOT the inactive-account trigger used before:
        // ClassificationEvidence refuses an inactive account earlier, as "open_decision" (ClassificationEvidence.cs:385), so the writer was never reached. Evidence loads journals only through the
        // plan's postings, so this stray automatic draft is invisible to it; the writer's JournalService.CreateInWorkAsync (JournalService.cs:232) inserts the header AFTER the epoch was written in the
        // same transaction and hits the unique index on the source key of non-cancelled entries (0008_company_general_ledger.sql:437), which JournalService.cs:261 maps to Abort(Conflict, "duplicate_source");
        // the executor returns it through the JournalService.Abort catch (CompensationPlanExecutor.cs:141) and the whole transaction rolls back.
        var key = $"stock-compensation:{plan.Id:D}:1";
        var debitLine = $"SELECT {CL.AccountId} FROM {CL.Table} WHERE {CL.PlanId} = '{plan.Id}' AND {CL.Debit} > 0 LIMIT 1";
        var creditLine = $"SELECT {CL.AccountId} FROM {CL.Table} WHERE {CL.PlanId} = '{plan.Id}' AND {CL.Credit} > 0 LIMIT 1";
        var branch = await Sql<Guid>($"SELECT {CL.BranchId} FROM {CL.Table} WHERE {CL.PlanId} = '{plan.Id}' LIMIT 1");
        var amount = await Sql<decimal>($"SELECT {CL.Debit} FROM {CL.Table} WHERE {CL.PlanId} = '{plan.Id}' AND {CL.Debit} > 0 LIMIT 1");
        var blocker = Ok(await Journal.CreateAutomaticAsync(Admin.Id, Company.Id, new AutomaticJournalInput(key, new JournalInput(new DateOnly(2026, 3, 12), "occupies the compensation key", branch,
            [new JournalLineInput(await Sql<Guid>(debitLine), null, null, amount, null, branch, null, null, null), new JournalLineInput(await Sql<Guid>(creditLine), null, null, null, amount, branch, null, null, null)], null)), false));
        var before = (await Digest(JE.Table), await Rows(CJ.Table), await Rows(CX.Table), await Rows(RGU.Table), await Digest(CompanySchema.CostEntry.Table), await Digest(SP.Table));
        var result = await RealWriterExecutor().ExecuteAsync(executor.Id, Company.Id, plan.Id, grant);
        // the refusal is the journal service's own (duplicate source key), reached AFTER the epoch was written inside the transaction and rolled back with it
        Assert.Equal((ConfigStatus.Conflict, "duplicate_source"), (result.Status, result.Code));
        Assert.Equal(before, (await Digest(JE.Table), await Rows(CJ.Table), await Rows(CX.Table), await Rows(RGU.Table), await Digest(CompanySchema.CostEntry.Table), await Digest(SP.Table)));
        Assert.Equal(CompensationPlanStore.Approved, await PlanStatus(plan.Id));
        // nothing else changed: cancelling the blocker (status 6 frees the key in the unique index) makes the SAME grant and plan execute, so the refusal came from the writer's journal creation and nothing else
        var cancelled = await Journal.CancelAsync(Admin.Id, Company.Id, blocker.Header.Id, blocker.Header.Revision);
        Assert.True(cancelled.IsOk, cancelled.Code);
        Ok(await RealWriterExecutor().ExecuteAsync(executor.Id, Company.Id, plan.Id, grant));
        Assert.Equal(1L, await Rows(CJ.Table));
    }

    [PostgresRoleFact]
    public async Task The_new_probe_clause_alone_blocks_the_close_when_a_linked_compensation_journal_is_cancelled_and_the_ledgers_agree()
    {
        var (plan, executor, grant) = await Arrange((4m, "2026-03-12"));
        Assert.False(await ProbeBlocks());                                                                   // untouched: silent
        var view = Ok(await RealWriterExecutor().ExecuteAsync(executor.Id, Company.Id, plan.Id, grant));
        var id = await LinkedJournal(1);
        // align the general ledger with the cost ledger WITHOUT the compensation journal: post the event's journal and a balancing manual entry equal to the compensation (Dr cost of goods / Cr inventory 20.00)
        await PostJournalEntry(await Sql<Guid>($"SELECT {SP.JournalEntryId} FROM {SP.Table} WHERE {SP.Id} = '{view.PostingId}'"));
        var compensation = (await Journal.GetAsync(Company.Id, id))!;
        var manual = Ok(await Journal.CreateDraftAsync(Admin.Id, Company.Id, new JournalInput(compensation.Header.EntryDate, "manual balancing", compensation.Header.BranchId,
            [.. compensation.Lines.Select(l => new JournalLineInput(l.AccountId, null, null, l.BaseDebit > 0m ? l.BaseDebit : null, l.BaseCredit > 0m ? l.BaseCredit : null, l.BranchId, null, null, null))], null), false));
        await PostJournalEntry(manual.Header.Id);
        Assert.False(await ProbeBlocks());                                                                   // ledgers agree, the compensation draft is merely pending: not a blocker of THIS probe
        var cancelled = await Journal.CancelAsync(Admin.Id, Company.Id, id, compensation.Header.Revision);
        Assert.True(cancelled.IsOk, cancelled.Code);
        Assert.True(await ProbeBlocks());                                                                    // ONLY the new clause can answer true here: deleting it fails this fact
    }
}
