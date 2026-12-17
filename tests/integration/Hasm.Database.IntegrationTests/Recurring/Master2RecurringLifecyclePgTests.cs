using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Recurring;
using Hasm.Infrastructure.Recurring.Cycle;
using Hasm.Infrastructure.Recurring.Policy;
using Hasm.Infrastructure.Recurring.Scheduler;
using Hasm.Infrastructure.Recurring.Template;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using CE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostEntry;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using JL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalLine;
using CL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostLayer;
using NC = Hasm.Infrastructure.CompanyDatabase.CompanySchema.NumberCounter;
using NI = Hasm.Infrastructure.CompanyDatabase.CompanySchema.NumberIssue;
using SP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockPosting;
using SR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockReservation;
using Rr = Hasm.Infrastructure.CompanyDatabase.CompanySchema.RecurringRun;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// M2-REC-05 LOCAL EVIDENCE (real PostgreSQL, installed 0028/0073/0079 schema): the REAL scheduler, run engine, run ledger (0073, audit in the same transaction), SqlRecurringTemplateStore and the M2-REC-01a/01b/02 draft adapter over the REAL
/// CommercialDocumentService. Only one commercial TEST type is registered (CommercialTestType), and the payload source and the actor source are TEST seams declared in this file (R-M2-01 stays a Cloud decision: the product defaults refuse).
/// Drafts only: no submit, approval, posting, ledger, stock or counter row. The snapshot registry is the in-memory one (the durable registry needs N-2).
/// </summary>
public class Master2RecurringLifecyclePgTests : CommercialTestBase
{
    private sealed class PinnedClock(DateTimeOffset now) : TimeProvider { public override DateTimeOffset GetUtcNow() => now; }

    /// <summary>TEST payload source: the opaque payload ref is only a key into a test dictionary; nothing is parsed.</summary>
    private sealed class TestPayloads : IRecurringDraftPayloadSource
    {
        public Func<CommercialDocumentInput>? Input;
        public string? Refuse;
        public int Calls;
        public Task<RecurringSeamResult<CommercialDocumentInput>> ResolveAsync(Guid companyId, string documentType, string payloadRef, CancellationToken ct)
        {
            Interlocked.Increment(ref Calls);
            return Task.FromResult(Refuse is not null ? RecurringSeamResult<CommercialDocumentInput>.Refuse(Refuse) : RecurringSeamResult<CommercialDocumentInput>.Ok(Input!()));
        }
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
    private TestPayloads _payloads = null!;
    private RecurringRunEngine _engine = null!;
    private RecurringScheduler _scheduler = null!;
    private Master2RecurringDraftAdapter _adapter = null!;
    private Guid _branch, _party, _item, _unit;

    private async Task Prep(int maxAttempts = 2)
    {
        await Prepare();
        _branch = await NewBranchId("RB1"); _party = await NewCustomerId("RC1"); (_item, _unit) = await NewItemAndUnit("rec1");
        _clock = new PinnedClock(T0);
        var atx = new CompanyAuditedTransactions(Resolver, Audit, Clock);
        _store = new SqlRecurringTemplateStore(Resolver, Company.Id, _clock);
        _ledger = new RecurringRunLedgerService(Resolver, atx, _clock);
        _payloads = new TestPayloads { Input = () => Doc(_branch, _party, _item, _unit, "unused") with { IdempotencyKey = null } };
        _adapter = new Master2RecurringDraftAdapter(new CommercialDocumentServiceDraftBoundary(Docs), _payloads, new TestActor(Admin.Id), Types);
        var policy = new RecurringDraftPolicy(Types, ["payment_voucher"]);
        _svc = new RecurringTemplateService(_store, new RecurringRunLedgerStore(_ledger), new RecurringTemplateGate(true), _clock, policy);
        var factory = new EligibleRecurringDocumentFactory(_store, policy, _adapter, new InMemoryRecurringSnapshotRegistry());
        _engine = new RecurringRunEngine(_svc.GuardedRunStore, factory, _clock, new RecurringRunPolicy(CatchUpWindowDays: 40, MaxAttempts: maxAttempts));
        _scheduler = new RecurringScheduler(_engine, new InMemoryRecurringLeaseStore(_clock), "worker-1");
    }

    private static RecurringTemplateRequest Req(DateOnly start) => new(CommercialTestType.Name, "payload-1", RecurrenceUnit.Month, 1, start, null, "UTC");
    private async Task<RecurringTemplate> Make(DateOnly start) => Ok(await _svc.CreateAsync(Admin.Id, Req(start)));
    private Task<IReadOnlyList<RecurringRunView>> Runs(Guid template) => _ledger.ListAsync(Company.Id, template);
    private Task<long> RunRows() => Sql<long>($"SELECT count(*) FROM {Rr.Table}");
    // L-08 (full review): the probe now also covers the stock and counter tables the REC-05 evidence names (stock postings, cost layers, reservations, number counters and number issues), not only ledger, cost entries and non-draft documents.
    private Task<long> NonDraftEffects() => Sql<long>($"SELECT (SELECT count(*) FROM {JE.Table}) + (SELECT count(*) FROM {JL.Table}) + (SELECT count(*) FROM {CE.Table}) + (SELECT count(*) FROM {CD.Table} WHERE {CD.Status} <> 1)"
        + $" + (SELECT count(*) FROM {SP.Table}) + (SELECT count(*) FROM {CL.Table}) + (SELECT count(*) FROM {SR.Table}) + (SELECT count(*) FROM {NC.Table}) + (SELECT count(*) FROM {NI.Table})");

    [PostgresFact]
    public async Task L01_a_tick_creates_one_real_draft_per_cycle_and_a_second_tick_adds_nothing_and_no_effect_rows()
    {
        await Prep();
        var t = await Make(new DateOnly(2026, 11, 6));   // 11-06 and 12-06 are inside the 40-day window
        await _scheduler.TickAsync(Admin.Id, Company.Id, _store);
        var runs = await Runs(t.Id);
        Assert.Equal(2, runs.Count(r => r.Status == RecurringRunStatus.Produced));
        Assert.Equal(2L, await DocCount());
        foreach (var r in runs)
        {
            var doc = (await Docs.GetAsync(Company.Id, r.DocumentId!.Value))!;
            Assert.Equal((CommercialTestType.Name, CommercialStatus.Draft, (string?)null), (doc.DocType, doc.Status, doc.OfficialNumber));
        }
        await _scheduler.TickAsync(Admin.Id, Company.Id, _store);
        Assert.Equal(2L, await DocCount());
        Assert.Equal(2L, await RunRows());
        Assert.Equal(0L, await NonDraftEffects());
    }

    [PostgresFact]
    public async Task L02_pause_stops_production_and_resume_back_fills_only_within_the_window_with_real_drafts()
    {
        await Prep();
        var t = await Make(new DateOnly(2026, 8, 1));
        Ok(await _svc.PauseAsync(Admin.Id, t.Id, 1));
        var tick = await _scheduler.TickAsync(Admin.Id, Company.Id, _store);
        Assert.Equal(1, tick.PausedSkipped);
        Assert.Equal((0L, 0L), (await DocCount(), await RunRows()));
        Ok(await _svc.ResumeAsync(Admin.Id, t.Id, 2));
        await _scheduler.TickAsync(Admin.Id, Company.Id, _store);
        Assert.Equal(new[] { 4 }, (await Runs(t.Id)).Select(r => r.CycleIndex).ToArray());
        Assert.Equal(1L, await DocCount());
    }

    [PostgresFact]
    public async Task L03_a_skipped_cycle_creates_no_draft_and_a_cycle_with_a_run_cannot_be_skipped()
    {
        await Prep();
        var t = await Make(new DateOnly(2026, 11, 20));   // 11-20 (past, skipped) and 12-20 (not due)
        Ok(await _svc.SkipAsync(Admin.Id, Company.Id, t.Id, 0, "closed"));
        await _scheduler.TickAsync(Admin.Id, Company.Id, _store);
        Assert.Equal((0L, 0L), (await DocCount(), await RunRows()));
        var u = await Make(new DateOnly(2026, 12, 1));
        await _scheduler.TickAsync(Admin.Id, Company.Id, _store);
        Assert.Equal(1L, await DocCount());
        Fails(await _svc.SkipAsync(Admin.Id, Company.Id, u.Id, 0, "late"), ConfigStatus.Conflict, RecurringTemplateCodes.CycleHasRun);
    }

    [PostgresFact]
    public async Task L04_a_failed_cycle_then_a_retry_leaves_exactly_one_draft_for_that_cycle()
    {
        await Prep();
        var t = await Make(new DateOnly(2026, 12, 1));
        _payloads.Refuse = "payload_temporarily_unavailable";
        await _scheduler.TickAsync(Admin.Id, Company.Id, _store);
        var failed = Assert.Single(await Runs(t.Id));
        Assert.Equal(RecurringRunStatus.Failed, failed.Status);
        Assert.Equal(0L, await DocCount());   // a refused cycle leaves no partial draft
        _payloads.Refuse = null;
        await _scheduler.TickAsync(Admin.Id, Company.Id, _store);
        var run = Assert.Single(await Runs(t.Id));
        Assert.Equal((RecurringRunStatus.Produced, 2), (run.Status, run.Attempt));
        Assert.Equal(1L, await DocCount());
        Assert.NotNull(run.DocumentId);
        await _scheduler.TickAsync(Admin.Id, Company.Id, _store);
        Assert.Equal(1L, await DocCount());
        Assert.Equal(0L, await NonDraftEffects());
    }

    [PostgresFact]
    public async Task L05_a_replay_of_the_same_cycle_identity_returns_the_same_draft_and_a_changed_payload_is_a_conflict_never_a_second_draft()
    {
        await Prep();
        var t = await Make(new DateOnly(2026, 12, 1));
        var snapshot = RecurringCycleSnapshot.Create(t, 0);
        var request = new RecurringDocumentRequest(Company.Id, t.Id, 0, new DateOnly(2026, 12, 1), 1, "cycle-identity-0001");
        var command = new RecurringDraftCommand(request, snapshot, RecurringGateMode.DraftOnly);
        var first = await _adapter.CreateDraftAsync(command, default);
        Assert.True(first.Succeeded, first.FailureReason);
        var replay = await _adapter.CreateDraftAsync(command with { Request = request with { Attempt = 2 } }, default);
        Assert.True(replay.Succeeded, replay.FailureReason);
        Assert.Equal(first.DocumentId, replay.DocumentId);
        Assert.Equal(1L, await DocCount());
        _payloads.Input = () => Doc(_branch, _party, _item, _unit, "unused", qty: 9m) with { IdempotencyKey = null };
        var changed = await _adapter.CreateDraftAsync(command with { Request = request with { Attempt = 3 } }, default);
        Assert.False(changed.Succeeded);
        Assert.Equal(RecurringDraftAdapterCodes.IdempotencyConflict, changed.FailureReason);
        Assert.Equal(1L, await DocCount());
        Assert.Equal(0L, await NonDraftEffects());
    }

    [PostgresFact]
    public async Task L06_an_unregistered_type_and_an_unregistered_seam_create_nothing()
    {
        await Prep();
        var t = await Make(new DateOnly(2026, 12, 1));
        var snapshot = RecurringCycleSnapshot.Create(t, 0);
        var request = new RecurringDocumentRequest(Company.Id, t.Id, 0, new DateOnly(2026, 12, 1), 1, "cycle-identity-0002");
        var command = new RecurringDraftCommand(request, snapshot, RecurringGateMode.DraftOnly);
        var noType = new Master2RecurringDraftAdapter(new CommercialDocumentServiceDraftBoundary(Docs), _payloads, new TestActor(Admin.Id), []);
        Assert.Equal(RecurringDraftAdapterCodes.TypeNotRegistered, (await noType.CreateDraftAsync(command, default)).FailureReason);
        var noSeams = new Master2RecurringDraftAdapter(new CommercialDocumentServiceDraftBoundary(Docs), new UnregisteredRecurringDraftPayloadSource(), new UnregisteredRecurringDraftActorSource(), Types);
        Assert.Equal(RecurringDraftSeamCodes.PayloadSourceNotRegistered, (await noSeams.CreateDraftAsync(command, default)).FailureReason);
        Assert.Equal(0L, await DocCount());
    }
}
