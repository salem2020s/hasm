using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Recurring;
using Hasm.Infrastructure.Recurring.Cycle;
using Hasm.Infrastructure.Recurring.Policy;
using Hasm.Infrastructure.Recurring.Template;
using Hasm.Infrastructure.Sales;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// M2-QA-03 LOCAL EVIDENCE (real PostgreSQL, the real unique key (document type, creator, idempotency key) and payload hash of CommercialDocumentService.CreateAsync): TWO independent service instances over the same company database, driven CONCURRENTLY through (a) the M2-REC-01b/02 recurring draft adapter
/// and (b) the M2-SAL-01 sales draft adapter. A replay with the same payload returns the existing draft (the same id); a replay with another payload is refused and never creates a second draft; exactly one draft exists per identity; no journal, stock, posting, physical-event or counter row appears.
/// The recurring payload and actor sources are TEST seams declared here (R-M2-01 stays a Cloud decision).
/// </summary>
public class Master2IdempotentDraftInvariantTests : SalesSkeletonBase
{
    private sealed class Payloads(Func<CommercialDocumentInput> input) : IRecurringDraftPayloadSource
    {
        public Task<RecurringSeamResult<CommercialDocumentInput>> ResolveAsync(Guid companyId, string documentType, string payloadRef, CancellationToken ct) =>
            Task.FromResult(RecurringSeamResult<CommercialDocumentInput>.Ok(input()));
    }

    private sealed class Actor(Guid actor) : IRecurringDraftActorSource
    {
        public Task<RecurringSeamResult<Guid>> ResolveAsync(Guid companyId, CancellationToken ct) => Task.FromResult(RecurringSeamResult<Guid>.Ok(actor));
    }

    private CommercialDocumentService SecondInstance() =>
        new(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Clock, TestRegistry(), Pricing, Tax);

    private CommercialDocumentService SecondSalesInstance() =>
        new(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Clock, Skeleton, Pricing, Tax);

    private static RecurringDraftCommand Command(Guid company, string key, Guid? template = null)
    {
        var t = new RecurringTemplate(template ?? Guid.NewGuid(), CommercialTestType.Name, "payload-1", RecurrenceUnit.Month, 1, new DateOnly(2026, 1, 1), null, "UTC", false, null, null, 1, Guid.NewGuid(), DateTimeOffset.UtcNow, Guid.NewGuid(), DateTimeOffset.UtcNow);
        return new(new RecurringDocumentRequest(company, t.Id, 3, new DateOnly(2026, 4, 1), 1, key), RecurringCycleSnapshot.Create(t, 3), RecurringGateMode.DraftOnly);
    }

    private Master2RecurringDraftAdapter RecurringAdapter(CommercialDocumentService docs, Func<CommercialDocumentInput> input) =>
        new(new CommercialDocumentServiceDraftBoundary(docs), new Payloads(input), new Actor(Admin.Id), [CommercialTestType.Name]);

    [PostgresFact]
    public async Task D01_concurrent_recurring_cycles_with_one_identity_across_two_service_instances_create_exactly_one_draft_and_every_caller_gets_it()
    {
        await PrepareSkeleton();
        var branch = await NewBranchId("QB1"); var party = await NewCustomerId("QC1"); var (item, unit) = await NewItemAndUnit("qa3a");
        CommercialDocumentInput Input() => Doc(branch, party, item, unit, "unused") with { IdempotencyKey = null };
        var adapters = new[] { RecurringAdapter(Docs, Input), RecurringAdapter(SecondInstance(), Input) };
        var effects = await Effects(); var before = await DocCount();
        var command = Command(Company.Id, "tpl-qa3:3");
        var outcomes = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => Task.Run(() => adapters[i % 2].CreateDraftAsync(command, default))));
        Assert.All(outcomes, o => Assert.True(o.Succeeded, o.FailureReason));
        var id = Assert.Single(outcomes.Select(o => o.DocumentId).Distinct());
        Assert.Equal(before + 1, await DocCount());                                       // exactly one draft per identity
        var doc = (await Docs.GetAsync(Company.Id, id!.Value))!;
        Assert.Equal((CommercialTestType.Name, CommercialStatus.Draft), (doc.DocType, doc.Status));
        Assert.Equal(effects, await Effects());
    }

    [PostgresFact]
    public async Task D02_a_replay_with_another_payload_is_a_conflict_that_never_creates_a_second_draft_and_a_new_identity_creates_its_own()
    {
        await PrepareSkeleton();
        var branch = await NewBranchId("QB2"); var party = await NewCustomerId("QC2"); var (item, unit) = await NewItemAndUnit("qa3b");
        var quantity = 2m;
        CommercialDocumentInput Input() => Doc(branch, party, item, unit, "unused", quantity) with { IdempotencyKey = null };
        var one = RecurringAdapter(Docs, Input); var two = RecurringAdapter(SecondInstance(), Input);
        var command = Command(Company.Id, "tpl-qa3b:3");
        var created = await one.CreateDraftAsync(command, default);
        Assert.True(created.Succeeded, created.FailureReason);
        quantity = 5m;                                                                    // the payload behind the same identity changed
        var changed = await two.CreateDraftAsync(command, default);
        Assert.False(changed.Succeeded);
        Assert.Equal(RecurringDraftAdapterCodes.IdempotencyConflict, changed.FailureReason);
        Assert.Equal(1L, await DocCount());
        var next = await two.CreateDraftAsync(Command(Company.Id, "tpl-qa3b:4"), default);   // another cycle identity: its own draft
        Assert.True(next.Succeeded, next.FailureReason);
        Assert.NotEqual(created.DocumentId, next.DocumentId);
        Assert.Equal(2L, await DocCount());
    }

    [PostgresFact]
    public async Task D03_concurrent_sales_drafts_with_one_key_across_two_service_instances_create_exactly_one_order_draft_and_a_changed_payload_is_refused()
    {
        await PrepareSkeleton();
        var adapters = new[] { new Master2SalesDraftAdapter(new Master2CommercialDocumentDraftService(SDocs)), new Master2SalesDraftAdapter(new Master2CommercialDocumentDraftService(SecondSalesInstance())) };
        CommercialDocumentInput Input(decimal q) => new(SalesDocumentTypes.SalesOrder, Branch, Customer, "jod", Day, 1, null, "qa3-sales-key-1", [new(Item, Unit, q, null)]);
        var effects = await Effects(); var before = await DocCount();
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => Task.Run(() => adapters[i % 2].CreateDraftAsync(Admin.Id, Company.Id, Input(3m)))));
        Assert.All(results, r => Assert.True(r.IsOk, r.Code));
        var id = Assert.Single(results.Select(r => r.Value!.Id).Distinct());
        Assert.Equal(before + 1, await DocCount());
        Assert.Contains(results, r => !r.Value!.Replayed);                                // the creator
        var changed = await adapters[1].CreateDraftAsync(Admin.Id, Company.Id, Input(4m));
        Assert.False(changed.IsOk);                                                       // the same key with another payload
        Assert.Equal(before + 1, await DocCount());
        Assert.Equal(3m, Assert.Single((await SDocs.GetAsync(Company.Id, id))!.Lines).Quantity);   // the stored draft is unchanged
        Assert.Equal(effects, await Effects());
    }
}
