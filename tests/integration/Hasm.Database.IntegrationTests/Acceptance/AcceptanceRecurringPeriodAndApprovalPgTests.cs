using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Recurring;
using Hasm.Infrastructure.Recurring.Cycle;
using Hasm.Infrastructure.Recurring.Policy;
using Hasm.Infrastructure.Recurring.Scheduler;
using Hasm.Infrastructure.Recurring.Template;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using CE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostEntry;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using JL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalLine;
using Rr = Hasm.Infrastructure.CompanyDatabase.CompanySchema.RecurringRun;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Q-L1 / T-QA-003 gap G-2, scenario 21.7 and invariant 19.5 (automatic tasks and the period and approval gates). LOCAL EVIDENCE. The REAL scheduler, run engine, ledger, template store and the draft adapter over the real
/// <see cref="CommercialDocumentService"/> (test type only; payload and actor seams are TEST seams). Each test pins the behaviour the code has TODAY and the documents describe: a scheduled run only ever creates a DRAFT (no period
/// check at creation, no submit, no approval, no posting); the period gate and the independent-approver rule act when a person approves the draft. Where SRS 21.7 ("a scheduled run into a closed period fails and keeps the reason")
/// reads differently from this, the assertion states the real behaviour and the finding is listed in docs/evidence/queue/Q-L1-STATUS.md for Cloud.
/// </summary>
public class AcceptanceRecurringPeriodAndApprovalPgTests : CommercialTestBase
{
    private sealed class PinnedClock(DateTimeOffset now) : TimeProvider { public override DateTimeOffset GetUtcNow() => now; }

    private sealed class TestPayloads : IRecurringDraftPayloadSource
    {
        public Func<CommercialDocumentInput>? Input;
        public Task<RecurringSeamResult<CommercialDocumentInput>> ResolveAsync(Guid companyId, string documentType, string payloadRef, CancellationToken ct) =>
            Task.FromResult(RecurringSeamResult<CommercialDocumentInput>.Ok(Input!()));
    }

    private sealed class TestActor(Guid actor) : IRecurringDraftActorSource
    {
        public Task<RecurringSeamResult<Guid>> ResolveAsync(Guid companyId, CancellationToken ct) => Task.FromResult(RecurringSeamResult<Guid>.Ok(actor));
    }

    private static readonly DateTimeOffset T0 = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
    private static readonly string[] Types = [CommercialTestType.Name];

    private PinnedClock _clock = null!;
    private SqlRecurringTemplateStore _store = null!;
    private RecurringRunLedgerService _ledger = null!;
    private RecurringTemplateService _svc = null!;
    private Master2RecurringDraftAdapter _adapter = null!;
    private RecurringScheduler _scheduler = null!;
    private FiscalCalendarService _calendar = null!;
    private Guid _branch, _party, _item, _unit;

    private async Task Prep()
    {
        await Prepare();
        _branch = await NewBranchId("RB1"); _party = await NewCustomerId("RC1"); (_item, _unit) = await NewItemAndUnit("rec1");
        _clock = new PinnedClock(T0);
        var atx = new CompanyAuditedTransactions(Resolver, Audit, Clock);
        _calendar = new FiscalCalendarService(Resolver, atx, new PeriodCloseGuard(), new FinancialHistoryGuard(), Clock);
        _store = new SqlRecurringTemplateStore(Resolver, Company.Id, _clock);
        _ledger = new RecurringRunLedgerService(Resolver, atx, _clock);
        var payloads = new TestPayloads { Input = () => Doc(_branch, _party, _item, _unit, "unused") with { IdempotencyKey = null, DocumentDate = new DateOnly(2026, 12, 1) } };
        _adapter = new Master2RecurringDraftAdapter(new CommercialDocumentServiceDraftBoundary(Docs), payloads, new TestActor(Admin.Id), Types);
        var policy = new RecurringDraftPolicy(Types, ["payment_voucher"]);
        _svc = new RecurringTemplateService(_store, new RecurringRunLedgerStore(_ledger), new RecurringTemplateGate(true), _clock, policy);
        var factory = new EligibleRecurringDocumentFactory(_store, policy, _adapter, new InMemoryRecurringSnapshotRegistry());
        var engine = new RecurringRunEngine(_svc.GuardedRunStore, factory, _clock, new RecurringRunPolicy(CatchUpWindowDays: 40, MaxAttempts: 2));
        _scheduler = new RecurringScheduler(engine, new InMemoryRecurringLeaseStore(_clock), "worker-1");
    }

    private async Task<RecurringTemplate> Make(DateOnly start) => Ok(await _svc.CreateAsync(Admin.Id, new RecurringTemplateRequest(CommercialTestType.Name, "payload-1", RecurrenceUnit.Month, 1, start, null, "UTC")));
    private Task<long> NonDraftEffects() => Sql<long>($"SELECT (SELECT count(*) FROM {JE.Table}) + (SELECT count(*) FROM {JL.Table}) + (SELECT count(*) FROM {CE.Table}) + (SELECT count(*) FROM {CD.Table} WHERE {CD.Status} <> 1)");

    private async Task FinalCloseDecember2026()
    {
        var year = (await _calendar.ListAsync(Company.Id)).Single();
        var dec = (await _calendar.GetAsync(Company.Id, year.Id))!.Periods.Single(p => p.StartDate == new DateOnly(2026, 12, 1));
        Ok(await _calendar.SoftCloseAsync(Admin.Id, Company.Id, dec.Id, dec.Revision));
        var soft = (await _calendar.GetAsync(Company.Id, year.Id))!.Periods.Single(p => p.Id == dec.Id);
        Ok(await _calendar.FinalCloseAsync(Admin.Id, Company.Id, soft.Id, soft.Revision));
        Assert.Equal(FiscalPeriodState.FinalClosed, (await _calendar.GetAsync(Company.Id, year.Id))!.Periods.Single(p => p.Id == dec.Id).State);
    }

    [PostgresFact]
    public async Task A_scheduled_run_for_a_cycle_in_a_Final_Closed_period_creates_only_a_draft_with_no_effect_and_the_approval_of_that_draft_is_refused_by_the_period_gate()
    {
        await Prep();
        await FinalCloseDecember2026();
        var t = await Make(new DateOnly(2026, 12, 1));
        await _scheduler.TickAsync(Admin.Id, Company.Id, _store);
        // REAL behaviour (finding F-1): draft creation does not consult the period; the run is Produced and holds a Draft
        var run = Assert.Single(await _ledger.ListAsync(Company.Id, t.Id));
        Assert.Equal(RecurringRunStatus.Produced, run.Status);
        var doc = (await Docs.GetAsync(Company.Id, run.DocumentId!.Value))!;
        Assert.Equal((CommercialStatus.Draft, (string?)null, new DateOnly(2026, 12, 1)), (doc.Status, doc.OfficialNumber, doc.DocumentDate));
        Assert.Equal(0L, await NonDraftEffects());                                                          // no journal entry, no cost entry, nothing approved
        // a person submitting and an independent approver approving it meets the period gate (documented: approval needs an OPEN period)
        var submitted = Ok(await Docs.SubmitAsync(Admin.Id, Company.Id, doc.Id, doc.Revision));
        var approver = await NewApprover();
        var refused = await Docs.ApproveAsync(approver, Company.Id, submitted.Id, submitted.Revision);
        Assert.False(refused.IsOk);
        Assert.Equal(ConfigStatus.Conflict, refused.Status);
        Assert.Contains("period", refused.Code!, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(CommercialStatus.Submitted, (await Docs.GetAsync(Company.Id, doc.Id))!.Status);
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {CD.Table} WHERE {CD.Status} = 3"));
    }

    [PostgresFact]
    public async Task A_scheduled_draft_is_never_submitted_or_approved_by_the_task_and_its_creator_and_submitter_cannot_approve_it()
    {
        await Prep();
        var t = await Make(new DateOnly(2026, 12, 1));
        await _scheduler.TickAsync(Admin.Id, Company.Id, _store);
        var run = Assert.Single(await _ledger.ListAsync(Company.Id, t.Id));
        var doc = (await Docs.GetAsync(Company.Id, run.DocumentId!.Value))!;
        Assert.Equal((CommercialStatus.Draft, 1L), (doc.Status, doc.Revision));
        Assert.Single(doc.Events);                                                                        // only "created": the task never submits, approves or posts
        // later ticks never advance it either
        await _scheduler.TickAsync(Admin.Id, Company.Id, _store);
        var again = (await Docs.GetAsync(Company.Id, doc.Id))!;
        Assert.Equal((CommercialStatus.Draft, 1L, 1), (again.Status, again.Revision, again.Events.Count));
        // segregation: the actor of the scheduled draft (creator) submits it and then cannot approve it; an independent approver can
        var sub = Ok(await Docs.SubmitAsync(Admin.Id, Company.Id, doc.Id, doc.Revision));
        var self = await Docs.ApproveAsync(Admin.Id, Company.Id, sub.Id, sub.Revision);
        Assert.Equal((ConfigStatus.Conflict, "approver_not_independent"), (self.Status, self.Code));
        var approver = await NewApprover();
        var ok = Ok(await Docs.ApproveAsync(approver, Company.Id, sub.Id, sub.Revision));
        Assert.Equal(CommercialStatus.Approved, ok.Status);
        Assert.NotNull(ok.OfficialNumber);
        Assert.Equal(0L, await Sql<long>($"SELECT (SELECT count(*) FROM {JE.Table}) + (SELECT count(*) FROM {CE.Table})"));   // the test type has no accounting or stock effect even approved
    }

    [PostgresFact]
    public async Task The_submit_into_approval_mode_and_the_auto_approve_and_auto_post_requests_are_refused_by_the_draft_boundary_and_create_nothing()
    {
        await Prep();
        var t = await Make(new DateOnly(2026, 12, 1));
        var request = new RecurringDocumentRequest(Company.Id, t.Id, 0, new DateOnly(2026, 12, 1), 1, "q-l1-mode-0001");
        var snapshot = RecurringCycleSnapshot.Create(t, 0);
        var submit = await _adapter.CreateDraftAsync(new RecurringDraftCommand(request, snapshot, RecurringGateMode.SubmitIntoApproval), default);
        Assert.False(submit.Succeeded);
        Assert.Equal(RecurringDraftAdapterCodes.ModeNotSupported, submit.FailureReason);
        Assert.Equal(0L, await DocCount());
        // the eligibility decision refuses automatic approval and posting for the very type that is registered, in either mode
        var registered = new HashSet<string>(Types); var deny = new HashSet<string>(["payment_voucher"]);
        foreach (var mode in new[] { RecurringGateMode.DraftOnly, RecurringGateMode.SubmitIntoApproval })
        {
            Assert.Equal(RecurringDocumentEligibility.AutoApproveNotDecided, RecurringDocumentEligibility.Evaluate(new(CommercialTestType.Name, mode, AutoApprove: true), registered, deny).Code);
            Assert.Equal(RecurringDocumentEligibility.AutoPostNotDecided, RecurringDocumentEligibility.Evaluate(new(CommercialTestType.Name, mode, AutoPost: true), registered, deny).Code);
        }
        Assert.Equal(0L, await DocCount());
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Rr.Table}"));
    }
}
