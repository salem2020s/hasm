using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Recurring;
using Hasm.Infrastructure.Recurring.Cycle;
using Hasm.Infrastructure.Recurring.Policy;
using Hasm.Infrastructure.Recurring.Template;
using Hasm.Infrastructure.Sales;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// M2-QA-04 LOCAL EVIDENCE (real PostgreSQL, the real sales skeleton): failure and cancellation injected THROUGH TEST WRAPPERS at the boundaries the new adapters really write through (IMaster2SalesDraftService and IRecurringCommercialDraftService, which delegate to the real
/// CommercialDocumentService.CreateAsync). A wrapper that fails or a token that is already cancelled leaves NO document, NO line and NO business-audit row; a cancellation that races a real create leaves either the complete draft with its single audit row or nothing at all (never a partial document
/// or an audit row without its document). No fault code exists in any product file: the wrappers are declared here. Rollback of the designer import and the recurring template store are asserted in their own classes (Master2ReportDesignerPackagePgTests, Master2RecurringRestartIsolationPgTests).
/// </summary>
public class Master2RollbackCancellationInvariantTests : SalesSkeletonBase
{
    private sealed class FailingSales(Exception failure) : IMaster2SalesDraftService
    {
        public Task<ConfigResult<CommercialDocumentView>> CreateAsync(Guid actor, Guid companyId, CommercialDocumentInput input, CancellationToken ct) => Task.FromException<ConfigResult<CommercialDocumentView>>(failure);
    }

    private sealed class FailingRecurring : IRecurringCommercialDraftService
    {
        public Task<ConfigResult<CommercialDocumentView>> CreateAsync(Guid actor, Guid companyId, CommercialDocumentInput input, CancellationToken ct) => throw new InvalidOperationException("injected failure with secret-token-123");
    }

    private sealed class Payloads(Func<CommercialDocumentInput> input) : IRecurringDraftPayloadSource
    {
        public Task<RecurringSeamResult<CommercialDocumentInput>> ResolveAsync(Guid companyId, string documentType, string payloadRef, CancellationToken ct) => Task.FromResult(RecurringSeamResult<CommercialDocumentInput>.Ok(input()));
    }

    private sealed class Actor(Guid actor) : IRecurringDraftActorSource
    {
        public Task<RecurringSeamResult<Guid>> ResolveAsync(Guid companyId, CancellationToken ct) => Task.FromResult(RecurringSeamResult<Guid>.Ok(actor));
    }

    private async Task<(long Docs, long Audits, long Lines)> Counts() => (await DocCount(), await Sql<long>($"SELECT count(*) FROM {Audit_.Table}"),
        await Sql<long>($"SELECT count(*) FROM {CD.Table} d JOIN {Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentLine.Table} l ON l.{Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentLine.DocumentId} = d.{CD.Id}"));

    private CommercialDocumentInput Order(string key, decimal q = 2m) => new(SalesDocumentTypes.SalesOrder, Branch, Customer, "jod", Day, 1, null, key, [new(Item, Unit, q, null)]);


    /// <summary>The real type registry, except that the link check (reached by the real CreateAsync AFTER the document row and its lines are INSERTed and BEFORE the audit event) throws while armed: a fault INSIDE the real transaction (M-02).</summary>
    private sealed class ArmedLinkRegistry(ICommercialDocumentTypeRegistry inner) : ICommercialDocumentTypeRegistry
    {
        public bool Armed;
        public bool IsRegistered(string docType) => inner.IsRegistered(docType);
        public IReadOnlyCollection<string> Types => inner.Types;
        public bool IsLinkAllowed(string fromType, string toType, CommercialLinkKind kind) => Armed ? throw new InvalidOperationException("injected after the document INSERT secret-token-123") : inner.IsLinkAllowed(fromType, toType, kind);
        public IReadOnlyList<LinkPairView> LinkPairs => inner.LinkPairs;
        public bool IsShortCloseAllowed(string docType) => inner.IsShortCloseAllowed(docType);
        public IReadOnlyList<string> ShortCloseTypes => inner.ShortCloseTypes;
        public PhysicalRole RoleOf(string docType) => inner.RoleOf(docType);
        public IReadOnlyList<(string DocType, PhysicalRole Role)> Roles => inner.Roles;
        public bool IsModeAllowed(string docType, CommercialMode mode) => inner.IsModeAllowed(docType, mode);
    }

    private sealed class RealRecurring(CommercialDocumentService service) : IRecurringCommercialDraftService
    {
        public Task<ConfigResult<CommercialDocumentView>> CreateAsync(Guid actor, Guid companyId, CommercialDocumentInput input, CancellationToken ct) => service.CreateAsync(actor, companyId, input, ct);
    }

    private CommercialDocumentInput Delivery(Guid orderId, string? key) => new(SalesDocumentTypes.DeliveryNote, Branch, Customer, "jod", Day, 1, null, key, [new(Item, Unit, 1m, null, [Src(orderId, 1, CommercialLinkKind.Fulfils, 1m)])]);

    [PostgresFact]
    public async Task R01_a_fault_inside_the_real_create_transaction_after_the_document_insert_rolls_back_document_line_source_and_audit()
    {
        await PrepareSkeleton();
        var order = await Approved(SalesDocumentTypes.SalesOrder, [5m]);
        var armed = new ArmedLinkRegistry(Skeleton);
        var real = new CommercialDocumentService(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Clock, armed, Pricing, Tax);
        var adapter = new Master2SalesDraftAdapter(new Master2CommercialDocumentDraftService(real));
        var before = await Counts();
        armed.Armed = true;
        await Assert.ThrowsAnyAsync<Exception>(() => adapter.CreateDraftAsync(Admin.Id, Company.Id, Delivery(order.Id, "qa4-inside-1")));
        Assert.Equal(before, await Counts());   // the INSERT of the document and its lines ran in the real transaction and left nothing behind, and no audit row
        armed.Armed = false;
        var ok = await adapter.CreateDraftAsync(Admin.Id, Company.Id, Delivery(order.Id, "qa4-inside-1"));
        Assert.True(ok.IsOk, ok.Code);
        Assert.Equal((before.Docs + 1, before.Audits + 1, before.Lines + 1), await Counts());   // nothing poisoned: the same key creates exactly one draft
    }

    [PostgresFact]
    public async Task R02_a_fault_inside_the_real_create_transaction_reached_through_the_recurring_adapter_is_a_stable_failure_and_leaves_nothing()
    {
        await PrepareSkeleton();
        var order = await Approved(SalesDocumentTypes.SalesOrder, [5m]);
        var armed = new ArmedLinkRegistry(Skeleton);
        var real = new CommercialDocumentService(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Clock, armed, Pricing, Tax);
        var adapter = new Master2RecurringDraftAdapter(new RealRecurring(real), new Payloads(() => Delivery(order.Id, null)), new Actor(Admin.Id), [SalesDocumentTypes.DeliveryNote]);
        var t = new RecurringTemplate(Guid.NewGuid(), SalesDocumentTypes.DeliveryNote, "payload-1", RecurrenceUnit.Month, 1, new DateOnly(2026, 1, 1), null, "UTC", false, null, null, 1, Admin.Id, DateTimeOffset.UtcNow, Admin.Id, DateTimeOffset.UtcNow);
        var request = new RecurringDraftCommand(new RecurringDocumentRequest(Company.Id, t.Id, 1, new DateOnly(2026, 4, 1), 1, "qa4-rec-inside:1"), RecurringCycleSnapshot.Create(t, 1), RecurringGateMode.DraftOnly);
        var before = await Counts();
        armed.Armed = true;
        var outcome = await adapter.CreateDraftAsync(request, default);
        Assert.False(outcome.Succeeded);
        Assert.Equal(RecurringDraftAdapterCodes.ServiceFailed, outcome.FailureReason);
        Assert.DoesNotContain("secret-token", outcome.FailureReason);
        Assert.Equal(before, await Counts());
        armed.Armed = false;
        Assert.True((await adapter.CreateDraftAsync(request, default)).Succeeded);   // the same cycle key then creates exactly one draft
        Assert.Equal((before.Docs + 1, before.Audits + 1, before.Lines + 1), await Counts());
    }

    [PostgresFact]
    public async Task R01a_boundary_failure_propagation_a_failing_sales_wrapper_propagates_and_nothing_was_attempted()
    {
        await PrepareSkeleton();
        var before = await Counts();
        var adapter = new Master2SalesDraftAdapter(new FailingSales(new InvalidOperationException("injected")));
        await Assert.ThrowsAsync<InvalidOperationException>(() => adapter.CreateDraftAsync(Admin.Id, Company.Id, Order("qa4-fail-1")));
        Assert.Equal(before, await Counts());
        // the real boundary still works afterwards: no poisoned state
        var ok = await new Master2SalesDraftAdapter(new Master2CommercialDocumentDraftService(SDocs)).CreateDraftAsync(Admin.Id, Company.Id, Order("qa4-fail-1"));
        Assert.True(ok.IsOk, ok.Code);
        Assert.Equal((before.Docs + 1, before.Audits + 1, before.Lines + 1), await Counts());
    }

    [PostgresFact]
    public async Task R02a_boundary_failure_propagation_a_failing_recurring_wrapper_is_a_stable_failure_without_exception_text()
    {
        await PrepareSkeleton();
        var branch = await NewBranchId("QR1"); var party = await NewCustomerId("QRC1"); var (item, unit) = await NewItemAndUnit("qa4r");
        var before = await Counts();
        var adapter = new Master2RecurringDraftAdapter(new FailingRecurring(), new Payloads(() => Doc(branch, party, item, unit, "unused") with { IdempotencyKey = null }), new Actor(Admin.Id), [CommercialTestType.Name]);
        var t = new RecurringTemplate(Guid.NewGuid(), CommercialTestType.Name, "payload-1", RecurrenceUnit.Month, 1, new DateOnly(2026, 1, 1), null, "UTC", false, null, null, 1, Admin.Id, DateTimeOffset.UtcNow, Admin.Id, DateTimeOffset.UtcNow);
        var outcome = await adapter.CreateDraftAsync(new(new RecurringDocumentRequest(Company.Id, t.Id, 1, new DateOnly(2026, 4, 1), 1, "qa4-rec:1"), RecurringCycleSnapshot.Create(t, 1), RecurringGateMode.DraftOnly), default);
        Assert.False(outcome.Succeeded);
        Assert.Equal(RecurringDraftAdapterCodes.ServiceFailed, outcome.FailureReason);
        Assert.DoesNotContain("secret-token", outcome.FailureReason);
        Assert.Equal(before, await Counts());
    }

    [PostgresFact]
    public async Task R03_an_already_cancelled_token_creates_no_document_line_or_audit_row()
    {
        await PrepareSkeleton();
        var before = await Counts();
        using var cts = new CancellationTokenSource(); cts.Cancel();
        var adapter = new Master2SalesDraftAdapter(new Master2CommercialDocumentDraftService(SDocs));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => adapter.CreateDraftAsync(Admin.Id, Company.Id, Order("qa4-cancel-1"), cts.Token));
        Assert.Equal(before, await Counts());
    }

    [PostgresFact]
    public async Task R04_a_cancellation_racing_real_creates_never_leaves_a_partial_document_or_an_orphan_audit_row()
    {
        await PrepareSkeleton();
        var before = await Counts();
        var adapter = new Master2SalesDraftAdapter(new Master2CommercialDocumentDraftService(SDocs));
        foreach (var delayMs in new[] { 0, 3, 8, 15, 30 })
        {
            using var cts = new CancellationTokenSource();
            var work = Task.Run(async () => { try { await adapter.CreateDraftAsync(Admin.Id, Company.Id, Order("qa4-race-" + delayMs), cts.Token); } catch (OperationCanceledException) { } catch (Exception) when (cts.IsCancellationRequested) { } });
            cts.CancelAfter(delayMs);
            await work;
        }
        var after = await Counts();
        var created = after.Docs - before.Docs;
        Assert.InRange(created, 0, 5);
        Assert.Equal(created, after.Lines - before.Lines);                       // every stored document has its line (atomic)
        Assert.Equal(created, after.Audits - before.Audits);                     // exactly one audit row per stored document, none for a rolled-back one
        // every key that did NOT commit can be created cleanly afterwards (nothing half-written blocks it)
        foreach (var delayMs in new[] { 0, 3, 8, 15, 30 })
        {
            var r = await adapter.CreateDraftAsync(Admin.Id, Company.Id, Order("qa4-race-" + delayMs));
            Assert.True(r.IsOk, r.Code);
        }
        Assert.Equal(before.Docs + 5, (await Counts()).Docs);                    // one draft per key in total: replays returned the committed ones
    }
}
