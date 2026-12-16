using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Recurring;
using Hasm.Infrastructure.Recurring.Cycle;
using Hasm.Infrastructure.Recurring.Policy;
using Hasm.Infrastructure.Recurring.Scheduler;
using Hasm.Infrastructure.Recurring.Template;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using Rr = Hasm.Infrastructure.CompanyDatabase.CompanySchema.RecurringRun;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// M2-REC-06 LOCAL EVIDENCE (real PostgreSQL): restart and cross-company isolation of the recurring draft composition on REAL stores (real commercial service, SqlRecurringTemplateStore, run ledger). A "restart" is a brand-new set of service
/// instances over the same database. The durable snapshot registry (N-2) is ABSENT: the tests assert the FAIL-CLOSED refusal of a replay whose snapshot cannot be proven, not a durable guarantee. Payload and actor seams are test doubles.
/// </summary>
public class Master2RecurringRestartIsolationPgTests : CommercialTestBase
{
    private sealed class PinnedClock(DateTimeOffset now) : TimeProvider { public override DateTimeOffset GetUtcNow() => now; }

    private sealed class TestPayloads : IRecurringDraftPayloadSource
    {
        public Func<CommercialDocumentInput>? Input; public string? Refuse;
        public Task<RecurringSeamResult<CommercialDocumentInput>> ResolveAsync(Guid companyId, string documentType, string payloadRef, CancellationToken ct) =>
            Task.FromResult(Refuse is not null ? RecurringSeamResult<CommercialDocumentInput>.Refuse(Refuse) : RecurringSeamResult<CommercialDocumentInput>.Ok(Input!()));
    }

    private sealed class TestActor(Guid actor) : IRecurringDraftActorSource
    {
        public Task<RecurringSeamResult<Guid>> ResolveAsync(Guid companyId, CancellationToken ct) => Task.FromResult(RecurringSeamResult<Guid>.Ok(actor));
    }

    /// <summary>One complete set of recurring service instances (what a process start builds).</summary>
    private sealed record Stack(SqlRecurringTemplateStore Store, RecurringRunLedgerService Ledger, RecurringTemplateService Svc, Master2RecurringDraftAdapter Adapter, RecurringScheduler Scheduler);

    private static readonly DateTimeOffset T0 = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
    private static readonly string[] Types = [CommercialTestType.Name];
    private PinnedClock _clock = null!;
    private TestPayloads _payloads = null!;
    private Guid _branch, _party, _item, _unit;

    private async Task Prep()
    {
        await Prepare();
        _branch = await NewBranchId("RB2"); _party = await NewCustomerId("RC2"); (_item, _unit) = await NewItemAndUnit("rec2");
        _clock = new PinnedClock(T0);
        _payloads = new TestPayloads { Input = () => Doc(_branch, _party, _item, _unit, "unused") with { IdempotencyKey = null } };
    }

    /// <summary>A fresh instance of everything; <paramref name="registry"/> null = no durable snapshot registry (the fail-closed state of the base).</summary>
    private Stack Fresh(IRecurringSnapshotRegistry? registry)
    {
        var atx = new CompanyAuditedTransactions(Resolver, Audit, Clock);
        var store = new SqlRecurringTemplateStore(Resolver, Company.Id, _clock);
        var ledger = new RecurringRunLedgerService(Resolver, atx, _clock);
        var docs = new CommercialDocumentService(Resolver, atx, Clock, TestRegistry(), new Hasm.Infrastructure.Pricing.PricingConfigService(Resolver, atx, Clock), new Hasm.Infrastructure.Taxes.TaxConfigService(Resolver, atx, Clock));
        var adapter = new Master2RecurringDraftAdapter(new CommercialDocumentServiceDraftBoundary(docs), _payloads, new TestActor(Admin.Id), Types);
        var policy = new RecurringDraftPolicy(Types, ["payment_voucher"]);
        var svc = new RecurringTemplateService(store, new RecurringRunLedgerStore(ledger), new RecurringTemplateGate(true), _clock, policy);
        var factory = new EligibleRecurringDocumentFactory(store, policy, adapter, registry);
        var engine = new RecurringRunEngine(svc.GuardedRunStore, factory, _clock, new RecurringRunPolicy(CatchUpWindowDays: 40, MaxAttempts: 3));
        return new Stack(store, ledger, svc, adapter, new RecurringScheduler(engine, new InMemoryRecurringLeaseStore(_clock), "worker-" + Guid.NewGuid().ToString("N")));
    }

    private static RecurringTemplateRequest Req(DateOnly start) => new(CommercialTestType.Name, "payload-1", RecurrenceUnit.Month, 1, start, null, "UTC");
    private Task<long> RunRows() => Sql<long>($"SELECT count(*) FROM {Rr.Table}");

    [PostgresFact]
    public async Task S01_after_a_restart_the_same_draft_is_resolved_through_the_idempotency_key_and_no_second_draft_appears()
    {
        await Prep();
        var before = Fresh(new InMemoryRecurringSnapshotRegistry());
        var t = Ok(await before.Svc.CreateAsync(Admin.Id, Req(new DateOnly(2026, 12, 1))));
        await before.Scheduler.TickAsync(Admin.Id, Company.Id, before.Store);
        var run = Assert.Single(await before.Ledger.ListAsync(Company.Id, t.Id));
        Assert.Equal(RecurringRunStatus.Produced, run.Status);
        Assert.Equal(1L, await DocCount());

        var after = Fresh(new InMemoryRecurringSnapshotRegistry());   // restart: nothing in memory survives
        await after.Scheduler.TickAsync(Admin.Id, Company.Id, after.Store);
        Assert.Equal(1L, await DocCount());
        Assert.Equal(1L, await RunRows());
        Assert.Equal(run.DocumentId, Assert.Single(await after.Ledger.ListAsync(Company.Id, t.Id)).DocumentId);

        // the draft is also resolved by the idempotency key alone: a fresh adapter with the same cycle identity returns the existing draft id
        var tpl = (await after.Store.GetAsync(t.Id, default))!;
        var request = new RecurringDocumentRequest(Company.Id, t.Id, 0, new DateOnly(2026, 12, 1), 1, "cycle-identity-restart");
        var command = new RecurringDraftCommand(request, RecurringCycleSnapshot.Create(tpl, 0), RecurringGateMode.DraftOnly);
        var first = await before.Adapter.CreateDraftAsync(command, default);
        var again = await Fresh(null).Adapter.CreateDraftAsync(command, default);
        Assert.True(first.Succeeded && again.Succeeded, again.FailureReason);
        Assert.Equal(first.DocumentId, again.DocumentId);
        Assert.Equal(2L, await DocCount());   // the scheduled cycle draft and this explicit identity: one draft per identity
    }

    [PostgresFact]
    public async Task S02_a_replay_whose_snapshot_cannot_be_proven_is_refused_and_never_silently_rebuilt()
    {
        await Prep();
        var s = Fresh(new InMemoryRecurringSnapshotRegistry());
        var t = Ok(await s.Svc.CreateAsync(Admin.Id, Req(new DateOnly(2026, 12, 1))));
        _payloads.Refuse = "payload_temporarily_unavailable";
        await s.Scheduler.TickAsync(Admin.Id, Company.Id, s.Store);
        Assert.Equal(RecurringRunStatus.Failed, Assert.Single(await s.Ledger.ListAsync(Company.Id, t.Id)).Status);
        _payloads.Refuse = null;

        // (a) restart WITHOUT a durable registry (the base): the attempt-2 replay is refused, nothing is created
        var restarted = Fresh(null);
        await restarted.Scheduler.TickAsync(Admin.Id, Company.Id, restarted.Store);
        var refused = Assert.Single(await restarted.Ledger.ListAsync(Company.Id, t.Id));
        Assert.Equal(RecurringRunStatus.Failed, refused.Status);
        Assert.Equal(0L, await DocCount());

        // (b) the template changes between attempts (pause + resume bump the revision the snapshot hashes): the replay is refused as changed
        Ok(await s.Svc.PauseAsync(Admin.Id, t.Id, 1));
        Ok(await s.Svc.ResumeAsync(Admin.Id, t.Id, 2));
        await s.Scheduler.TickAsync(Admin.Id, Company.Id, s.Store);
        Assert.Equal(0L, await DocCount());
        Assert.NotEqual(RecurringRunStatus.Produced, Assert.Single(await s.Ledger.ListAsync(Company.Id, t.Id)).Status);
    }

    [PostgresFact]
    public async Task S03_a_refused_draft_rolls_back_with_no_partial_document()
    {
        await Prep();
        var s = Fresh(new InMemoryRecurringSnapshotRegistry());
        var t = Ok(await s.Svc.CreateAsync(Admin.Id, Req(new DateOnly(2026, 12, 1))));
        _payloads.Input = () => Doc(_branch, _party, Guid.NewGuid(), _unit, "unused") with { IdempotencyKey = null };   // an item that does not exist: the service refuses
        await s.Scheduler.TickAsync(Admin.Id, Company.Id, s.Store);
        var run = Assert.Single(await s.Ledger.ListAsync(Company.Id, t.Id));
        Assert.Equal(RecurringRunStatus.Failed, run.Status);
        Assert.Null(run.DocumentId);
        Assert.Equal(0L, await DocCount());
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {CompanySchema.CommercialDocumentLine.Table}"));
    }

    [PostgresFact]
    public async Task S04_company_a_never_observes_company_b_templates_runs_or_drafts()
    {
        await Prep();
        var a = Fresh(new InMemoryRecurringSnapshotRegistry());
        var ta = Ok(await a.Svc.CreateAsync(Admin.Id, Req(new DateOnly(2026, 12, 1))));
        await a.Scheduler.TickAsync(Admin.Id, Company.Id, a.Store);
        var draftA = Assert.Single(await a.Ledger.ListAsync(Company.Id, ta.Id)).DocumentId!.Value;

        var b = await ReadyCompany();
        var resolverB = SinglePrincipalResolver(b);
        var txB = new CompanyAuditedTransactions(resolverB, Audit, Clock);
        var storeB = new SqlRecurringTemplateStore(resolverB, b.Id, _clock);
        var ledgerB = new RecurringRunLedgerService(resolverB, txB, _clock);
        var docsB = new CommercialDocumentService(resolverB, txB, Clock, TestRegistry(), new Hasm.Infrastructure.Pricing.PricingConfigService(resolverB, txB, Clock), new Hasm.Infrastructure.Taxes.TaxConfigService(resolverB, txB, Clock));
        Assert.Empty(await storeB.ListAsync(default));
        Assert.Null(await storeB.GetAsync(ta.Id, default));
        Assert.Empty(await ledgerB.ListAsync(b.Id, ta.Id));
        Assert.Null(await docsB.GetAsync(b.Id, draftA));
        Assert.Equal(0L, await Count(b, CompanySchema.CommercialDocument.Table));
        // and company A still owns exactly its own rows
        Assert.Single(await a.Store.ListAsync(default));
        Assert.Equal(1L, await DocCount());
    }
}
