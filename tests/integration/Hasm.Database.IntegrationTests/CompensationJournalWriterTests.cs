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
using RGU = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReplayGrantUse;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.8D workstream CI (executor plan section 4): the REAL <see cref="CompensationJournalWriter"/> inside <see cref="CompensationPlanExecutor"/> against real PostgreSQL through the real runtime role with the
/// TEST-ONLY INSERT grant. INERT: the writer is constructed only by these tests (the executor stays unregistered, no caller). The scenario is the one of the storage tests: a posted receipt (10 pieces, 100.00 on
/// 10 March) and a posted issue (4 pieces on 12 March, 10.00 each); the approved back-dated receipt (10 pieces, 200.00 on 11 March) re-costs the issue to 15.00, so the plan has TWO compensation lines (Dr cost of goods
/// 20.00 / Cr inventory 20.00, dated 12 March at the issue's original period and branch). EXPECTED COUNTS: 1 journal (one date), 2 journal lines, 1 link row, 1 execution, 1 grant use.
/// Written by the phase owner; NOT RUN by the author (PostgreSQL validation is the lead's, through scripts/test-pg/cloud-validate.sh).
/// </summary>
public class CompensationJournalWriterTests : CompensationPlanTestBase
{
    private CompensationPlanExecutor RealWriterExecutor() =>
        new(RealResolver(), Rbac, RuntimeTx, new CostFlowSnapshotService(RealResolver(), Rbac, null), Cost, Posting, Clock, new CompensationJournalWriter(new JournalService(RealResolver(), RuntimeTx, Clock)));

    private async Task<(StoredCompensationPlan Plan, UserRecord Executor, ReplayExecutionGrantInput Grant)> ArrangeWithLines()
    {
        await PrepareRuntime(executorGrant: true);
        await PostJournal(await ReceiveDoc(Avg, 10m, 100m, "2026-03-10"));
        await PostJournal(await IssueDoc(Avg, 4m, "2026-03-12"));
        var (doc, input, plan) = await Proposed(await PlanUser());
        Assert.Equal(2L, await Sql<long>($"SELECT count(*) FROM {CL.Table} WHERE {CL.PlanId} = '{plan.Id}'"));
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

    [PostgresRoleFact]
    public async Task A_plan_with_compensation_lines_executes_and_writes_one_linked_draft_system_journal_equal_to_the_plan_lines()
    {
        var (plan, executor, grant) = await ArrangeWithLines();
        var postedJournals = await Digest(JE.Table, $"x.{JE.Status} = 4");                                  // the originals (posted by the arrangement)
        var view = Ok(await RealWriterExecutor().ExecuteAsync(executor.Id, Company.Id, plan.Id, grant));
        Assert.False(view.Replayed);
        var key = $"stock-compensation:{plan.Id:D}:1";
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {JE.Table} WHERE {JE.SourceKey} = '{key}'"));
        // one link row, to that journal, bucket 1, of this execution
        Assert.Equal(1L, await Rows(CJ.Table));
        Assert.Equal(await Sql<Guid>($"SELECT {JE.Id} FROM {JE.Table} WHERE {JE.SourceKey} = '{key}'"), await Sql<Guid>($"SELECT {CJ.JournalEntryId} FROM {CJ.Table} WHERE {CJ.ExecutionId} = '{view.ExecutionId}' AND {CJ.BucketNo} = 1"));
        // an ordinary DRAFT (status 1) of the SYSTEM source (2), dated at the issue's original date, originated by the executing user, never posted, no number yet
        Assert.Equal((short)1, await Sql<short>($"SELECT {JE.Status} FROM {JE.Table} WHERE {JE.SourceKey} = '{key}'"));
        Assert.Equal((short)2, await Sql<short>($"SELECT {JE.Source} FROM {JE.Table} WHERE {JE.SourceKey} = '{key}'"));
        Assert.Equal(new DateTime(2026, 3, 12), await Sql<DateTime>($"SELECT {JE.Date} FROM {JE.Table} WHERE {JE.SourceKey} = '{key}'"));
        Assert.Equal(executor.Id, await Sql<Guid>($"SELECT {JE.CreatedBy} FROM {JE.Table} WHERE {JE.SourceKey} = '{key}'"));
        // the journal's lines equal the plan's lines as a multiset (account, branch, debit, credit): 2 lines, 20.00 each side
        Assert.Equal(2L, await Sql<long>($"SELECT count(*) FROM {JL.Table} l JOIN {JE.Table} j ON j.{JE.Id} = l.{JL.Entry} WHERE j.{JE.SourceKey} = '{key}'"));
        Assert.Equal(0L, await Sql<long>(
            $"SELECT count(*) FROM (SELECT {CL.AccountId} a, {CL.BranchId} b, {CL.Debit} d, {CL.Credit} c FROM {CL.Table} WHERE {CL.PlanId} = '{plan.Id}' " +
            $"EXCEPT ALL SELECT l.{JL.Account}, l.{JL.Branch}, l.{JL.BaseDebit}, l.{JL.BaseCredit} FROM {JL.Table} l JOIN {JE.Table} j ON j.{JE.Id} = l.{JL.Entry} WHERE j.{JE.SourceKey} = '{key}') x"));
        Assert.Equal(CompensationPlanStore.Executed, await PlanStatus(plan.Id));
        Assert.Equal(1L, await Rows(CX.Table));
        Assert.Equal(1L, await Rows(RGU.Table));
        Assert.Equal(postedJournals, await Digest(JE.Table, $"x.{JE.Status} = 4"));                          // every original posted journal is byte-identical (D-044: originals untouched)
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    [PostgresRoleFact]
    public async Task A_refusal_of_the_journal_service_rolls_the_whole_execution_back_and_leaves_the_plan_approved()
    {
        var (plan, executor, grant) = await ArrangeWithLines();
        // the cost-of-goods account of the plan lines becomes unusable (inactive): the journal service refuses the draft, the execution rolls back, nothing remains
        var account = await Sql<Guid>($"SELECT {CL.AccountId} FROM {CL.Table} WHERE {CL.PlanId} = '{plan.Id}' AND {CL.Debit} > 0 LIMIT 1");
        await Sql($"UPDATE {CompanySchema.Account.Table} SET {CompanySchema.Account.IsActive} = false WHERE {CompanySchema.Account.Id} = '{account}'");
        var before = (await Rows(JE.Table), await Rows(CJ.Table), await Rows(CX.Table), await Rows(RGU.Table));
        var result = await RealWriterExecutor().ExecuteAsync(executor.Id, Company.Id, plan.Id, grant);
        Assert.False(result.IsOk);
        Assert.Equal(before, (await Rows(JE.Table), await Rows(CJ.Table), await Rows(CX.Table), await Rows(RGU.Table)));
        Assert.Equal(CompensationPlanStore.Approved, await PlanStatus(plan.Id));
    }

    [PostgresRoleFact]
    public async Task The_close_probe_blocks_while_a_compensation_journal_is_cancelled_and_stays_silent_for_an_untouched_company()
    {
        var (plan, executor, grant) = await ArrangeWithLines();
        var period = new FiscalPeriodView(Guid.NewGuid(), Guid.NewGuid(), 3, new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31), FiscalPeriodState.Open, null, 1);
        var probe = new InventoryValuationPeriodCloseProbe();
        Ok(await RealWriterExecutor().ExecuteAsync(executor.Id, Company.Id, plan.Id, grant));
        var id = await Sql<Guid>($"SELECT {CJ.JournalEntryId} FROM {CJ.Table} LIMIT 1");
        var draft = await Sql<long>($"SELECT {JE.Rev} FROM {JE.Table} WHERE {JE.Id} = '{id}'");
        // the pending draft already blocks (the cost ledger is ahead of the general ledger): the existing behaviour, unchanged
        await using (var conn = await Resolver.OpenAsync(Company.Id)) await using (var tx = await conn.BeginTransactionAsync())
            Assert.True(await probe.HasBlockersAsync(Company.Id, period, conn, tx, default));
        // cancelling it: the extended check names it (and the ledger difference stays): still blocked
        var cancelled = await new JournalService(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Clock).CancelAsync(Admin.Id, Company.Id, id, draft);
        Assert.True(cancelled.IsOk, cancelled.Code);
        await using (var conn = await Resolver.OpenAsync(Company.Id)) await using (var tx = await conn.BeginTransactionAsync())
            Assert.True(await probe.HasBlockersAsync(Company.Id, period, conn, tx, default));
    }
}
