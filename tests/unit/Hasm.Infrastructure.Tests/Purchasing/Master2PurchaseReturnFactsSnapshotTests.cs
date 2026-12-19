using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Purchasing;

namespace Hasm.Infrastructure.Tests.Purchasing;

public class Master2PurchaseReturnFactsSnapshotTests
{
    private static readonly Guid Company = Guid.NewGuid();
    private static readonly Guid Doc = Guid.NewGuid();
    private static readonly Guid Supplier = Guid.NewGuid();
    private static readonly Guid Inventory = Guid.NewGuid();
    private static readonly DateOnly Day = new(2026, 6, 15);

    private sealed class Reader(IReadOnlyList<ReceiptLineFacts> facts) : IClearingFactsReader
    {
        public IReadOnlyList<ReceiptLineFacts> ReadReceiptFacts(IReadOnlyCollection<(Guid ReceiptDocumentId, int LineNo)> keys) => facts;
        public IReadOnlyList<ReceiptRecognitionFact> ReadReceiptRecognition(IReadOnlyCollection<Guid> ids) => throw new InvalidOperationException();
    }
    private sealed class Session(IReadOnlyList<ReceiptLineFacts> receipts) : IPurchaseReturnOriginalSession
    {
        public IClearingFactsReader ClearingReader { get; } = new Reader(receipts);
        public Task<DirectInvoiceLineFacts?> ReadDirectInvoiceLineAsync(Guid documentId, int lineNo, CancellationToken ct) => Task.FromResult<DirectInvoiceLineFacts?>(null);
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
    private sealed class Factory(IReadOnlyList<ReceiptLineFacts> receipts) : IPurchaseReturnOriginalSessionFactory
    {
        public Task<IPurchaseReturnOriginalSession> BeginAsync(Guid companyId, CancellationToken ct) => Task.FromResult<IPurchaseReturnOriginalSession>(new Session(receipts));
    }
    private sealed class Tax(decimal? v) : IReturnReceiptExpectedTax { public Task<decimal?> ResolveAsync(Guid c, Guid d, int l, CancellationToken ct) => Task.FromResult(v); }
    private sealed class Rows(ReturnLineageFacts? facts) : IReturnLineageRows { public Task<ReturnLineageFacts?> ReadAsync(Guid c, Guid d, int l, CancellationToken ct) => Task.FromResult(facts); }

    private static ReceiptLineFacts Receipt(decimal clearedQ = 0m, decimal clearedA = 0m) => new(Doc, 1, Supplier, "USD", null, 10m, 100m, 0m, null, clearedQ, clearedA, 0m, 0m, 0m, 0m);

    private static Task<Master2PurchaseReturnSnapshotResult> Build(IReadOnlyList<ReceiptLineFacts> receipts, ReturnLineageFacts? lineage, FiscalPeriodState? period = FiscalPeriodState.Open, DateOnly? date = null, decimal? tax = 0m, Guid? doc = null) =>
        Master2PurchaseReturnFactsSnapshot.BuildAsync(Company, doc ?? Doc, 1, date ?? Day,
            new Master2PurchaseReturnOriginalLoader(new Factory(receipts), new Tax(tax)),
            new Master2PurchaseReturnLineageLoader(new Rows(lineage)),
            new Master2PurchaseReturnPeriodReader((_, d, _) => Task.FromResult(period is { } s ? new FiscalPeriodView(Guid.NewGuid(), Guid.NewGuid(), 6, new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 30), s, null, 1) : null)),
            default);

    private static PurchaseReturnApplicationRequest Request(decimal qty = 3m, DateOnly? date = null) =>
        new(Doc, 1, Supplier, "USD", null, "USD", 2, date ?? Day, qty, true, null, null, new Dictionary<Guid, TaxDeclaration>(), Guid.NewGuid(), null);

    [Fact]
    public async Task The_snapshot_composes_the_three_loaders_into_the_original_with_earlier_return_figures()
    {
        var earlier = new EarlierReturnRow(Guid.NewGuid(), Doc, 1, ReturnTarget.Uninvoiced, 2m, 20m, 0m);
        var r = await Build([Receipt(4m, 40m)], new(true, [earlier]));
        Assert.False(r.Refused);
        var o = r.Snapshot!.ReadOriginal(Doc, 1)!;
        Assert.Equal((10m, 100m, 4m, 40m, 2m, 20m), (o.Quantity, o.RetainedValuation, o.QuantityInvoiced, o.AmountInvoiced, o.ReturnedUninvoicedQuantity, o.ReturnedUninvoicedAmount));
        Assert.True(r.Snapshot.IsPeriodOpen(Day));
    }

    [Fact]
    public async Task Only_the_prefetched_key_and_date_are_answered_any_other_reads_null_or_not_open()
    {
        var s = (await Build([Receipt()], new(true, []))).Snapshot!;
        Assert.Null(s.ReadOriginal(Guid.NewGuid(), 1));
        Assert.Null(s.ReadOriginal(Doc, 2));
        Assert.False(s.IsPeriodOpen(Day.AddDays(1)));
        Assert.Null(s.ReadEngineIssueCost(Doc, 1, 3m));
    }

    [Fact]
    public async Task Any_loader_refusal_refuses_the_whole_snapshot()
    {
        Assert.Equal("return_lineage_stale_or_absent", (await Build([Receipt()], null)).RefusalCode);
        Assert.Equal("return_original_expected_tax_unknown", (await Build([Receipt()], new(true, []), tax: null)).RefusalCode);
        var noPeriodRead = await Master2PurchaseReturnFactsSnapshot.BuildAsync(Company, Doc, 1, Day,
            new Master2PurchaseReturnOriginalLoader(new Factory([Receipt()]), new Tax(0m)), new Master2PurchaseReturnLineageLoader(new Rows(new(true, []))),
            new Master2PurchaseReturnPeriodReader((_, _, _) => throw new InvalidOperationException("x")), default);
        Assert.Equal(("return_period_lookup_failed", null), (noPeriodRead.RefusalCode, noPeriodRead.Snapshot));
        Assert.Equal("return_snapshot_request_invalid", (await Build([Receipt()], new(true, []), date: default(DateOnly))).RefusalCode);
    }

    [Fact]
    public async Task An_unknown_original_builds_a_snapshot_whose_application_refuses_original_required()
    {
        var r = await Build([], new(true, []));
        Assert.False(r.Refused);
        var plan = new MasterPurchaseReturnApplication(r.Snapshot!).Plan(Request());
        Assert.Equal(PurchaseReturnRefusal.OriginalRequired, plan.RefusalCode);
    }

    [Fact]
    public async Task End_to_end_the_application_refuses_cost_unprovable_because_no_engine_issue_cost_can_be_read()
    {
        var r = await Build([Receipt()], new(true, []));
        var plan = new MasterPurchaseReturnApplication(r.Snapshot!).Plan(Request());
        Assert.False(plan.Accepted);
        Assert.Equal(PurchaseReturnRefusal.CostUnprovable, plan.RefusalCode);
    }

    [Fact]
    public async Task A_closed_period_is_carried_as_not_open_and_the_engine_cost_refusal_still_comes_first_in_the_application()
    {
        var r = await Build([Receipt()], new(true, []), FiscalPeriodState.SoftClosed);
        Assert.NotNull(r.Snapshot!.ReadOriginal(Doc, 1));
        Assert.False(r.Snapshot.IsPeriodOpen(Day));
        // MasterPurchaseReturnApplication reads the engine cost before the period: with no cost capability the first refusal is cost_unprovable (asserted, not bypassed)
        Assert.Equal(PurchaseReturnRefusal.CostUnprovable, new MasterPurchaseReturnApplication(r.Snapshot).Plan(Request()).RefusalCode);
    }

    [Fact]
    public async Task The_snapshot_never_blocks_on_a_task_its_sync_members_return_prefetched_values()
    {
        var s = (await Build([Receipt()], new(true, []))).Snapshot!;
        var t = Task.Run(() => (s.ReadOriginal(Doc, 1), s.IsPeriodOpen(Day), s.ReadEngineIssueCost(Doc, 1, 1m)));
        Assert.True(t.Wait(TimeSpan.FromSeconds(5)));
    }
}
