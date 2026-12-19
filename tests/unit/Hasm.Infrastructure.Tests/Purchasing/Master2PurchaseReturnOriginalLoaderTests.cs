using Hasm.Infrastructure.Purchasing;

namespace Hasm.Infrastructure.Tests.Purchasing;

public class Master2PurchaseReturnOriginalLoaderTests
{
    private static readonly Guid Company = Guid.NewGuid();
    private static readonly Guid Doc = Guid.NewGuid();
    private static readonly Guid Supplier = Guid.NewGuid();
    private static readonly Guid Inventory = Guid.NewGuid();

    private sealed class Reader(IReadOnlyList<ReceiptLineFacts> facts) : IClearingFactsReader
    {
        public int Calls;
        public IReadOnlyList<ReceiptLineFacts> ReadReceiptFacts(IReadOnlyCollection<(Guid ReceiptDocumentId, int LineNo)> keys) { Calls++; return facts; }
        public IReadOnlyList<ReceiptRecognitionFact> ReadReceiptRecognition(IReadOnlyCollection<Guid> ids) => throw new InvalidOperationException();
    }

    private sealed class Session(IReadOnlyList<ReceiptLineFacts> receipts, DirectInvoiceLineFacts? direct, int[] disposed) : IPurchaseReturnOriginalSession
    {
        public IClearingFactsReader ClearingReader { get; } = new Reader(receipts);
        public Task<DirectInvoiceLineFacts?> ReadDirectInvoiceLineAsync(Guid documentId, int lineNo, CancellationToken ct) => Task.FromResult(direct);
        public ValueTask DisposeAsync() { disposed[0]++; return ValueTask.CompletedTask; }
    }

    private sealed class Factory(Func<IPurchaseReturnOriginalSession> make) : IPurchaseReturnOriginalSessionFactory
    {
        public Guid? Company; public int Begins;
        public Task<IPurchaseReturnOriginalSession> BeginAsync(Guid companyId, CancellationToken ct) { Begins++; Company = companyId; return Task.FromResult(make()); }
    }

    private sealed class Tax(decimal? answer) : IReturnReceiptExpectedTax
    {
        public Task<decimal?> ResolveAsync(Guid companyId, Guid receiptDocumentId, int lineNo, CancellationToken ct) => Task.FromResult(answer);
    }

    private sealed class Cost(ReturnCostEntryFacts? answer) : IPurchaseReturnCostEntryFacts
    {
        public Task<ReturnCostEntryFacts?> ReadAsync(Guid companyId, Guid documentId, int lineNo, CancellationToken ct) => Task.FromResult(answer);
    }

    private static ReceiptLineFacts Receipt(decimal clearedQ = 4m, decimal clearedA = 40m) =>
        new(Doc, 1, Supplier, "USD", null, 10m, 100m, 0m, null, clearedQ, clearedA, 2m, 0m, 0m, 0m);

    private static DirectInvoiceLineFacts Direct() => new(Doc, 1, Supplier, "USD", null, 5m, 50m, 3m, Guid.NewGuid());

    private static (Master2PurchaseReturnOriginalLoader Loader, Factory Factory, int[] Disposed) Make(IReadOnlyList<ReceiptLineFacts>? receipts = null, DirectInvoiceLineFacts? direct = null, IReturnReceiptExpectedTax? tax = null, IPurchaseReturnCostEntryFacts? cost = null)
    {
        var disposed = new int[1];
        var f = new Factory(() => new Session(receipts ?? [], direct, disposed));
        return (new Master2PurchaseReturnOriginalLoader(f, tax, cost), f, disposed);
    }

    [Fact]
    public async Task A_receipt_line_maps_the_recorded_facts_and_the_authoritative_expected_tax_and_cost_entry()
    {
        var (loader, factory, disposed) = Make([Receipt()], tax: new Tax(2m), cost: new Cost(new(true, false, Inventory)));
        var r = await loader.LoadAsync(Company, Doc, 1, default);
        var o = r.Original!;
        Assert.Null(r.RefusalCode);
        Assert.Equal((ReturnOriginalSourceKind.Receipt, Supplier, "USD", 10m, 100m, 2m), (o.Source, o.SupplierId, o.CurrencyCode, o.Quantity, o.RetainedValuation, o.ExpectedTax));
        Assert.Equal((4m, 40m, 2m, true, false, Inventory), (o.QuantityInvoiced, o.AmountInvoiced, o.TaxInvoiced, o.CostEntryReadable, o.CostEntryReversed, o.InventoryAccountId));
        Assert.Equal((Company, 1, 1), (factory.Company!.Value, factory.Begins, disposed[0]));
    }

    [Fact]
    public async Task A_direct_invoice_line_is_fully_invoiced_with_its_recorded_net_and_tax()
    {
        var (loader, _, _) = Make(direct: Direct(), cost: new Cost(new(true, false, Inventory)));
        var o = (await loader.LoadAsync(Company, Doc, 1, default)).Original!;
        Assert.Equal((ReturnOriginalSourceKind.DirectInvoice, 5m, 50m, 5m, 50m, 3m, 3m), (o.Source, o.Quantity, o.RetainedValuation, o.QuantityInvoiced, o.AmountInvoiced, o.TaxInvoiced, o.ExpectedTax));
    }

    [Fact]
    public async Task Without_a_cost_entry_source_the_cost_entry_reads_as_not_readable_and_never_as_readable()
    {
        var (loader, _, _) = Make(direct: Direct());
        var o = (await loader.LoadAsync(Company, Doc, 1, default)).Original!;
        Assert.Equal((false, false, Guid.Empty), (o.CostEntryReadable, o.CostEntryReversed, o.InventoryAccountId));
        var (answersNull, _, _) = Make(direct: Direct(), cost: new Cost(null));
        Assert.False((await answersNull.LoadAsync(Company, Doc, 1, default)).Original!.CostEntryReadable);
        var (readableNoAccount, _, _) = Make(direct: Direct(), cost: new Cost(new(true, false, Guid.Empty)));
        Assert.Equal("return_original_fact_invalid", (await readableNoAccount.LoadAsync(Company, Doc, 1, default)).RefusalCode);
    }

    [Fact]
    public async Task An_unknown_or_other_company_line_is_null_with_no_refusal_one_indistinguishable_answer()
    {
        var (loader, _, _) = Make();
        var r = await loader.LoadAsync(Company, Doc, 1, default);
        Assert.Equal((null, null), (r.Original, r.RefusalCode));
    }

    [Fact]
    public async Task A_line_found_in_both_sources_is_ambiguous_and_an_unknown_receipt_tax_refuses_never_zero()
    {
        var (both, _, _) = Make([Receipt()], Direct(), tax: new Tax(0m));
        Assert.Equal("return_original_source_ambiguous", (await both.LoadAsync(Company, Doc, 1, default)).RefusalCode);
        var (noSource, _, _) = Make([Receipt()]);
        Assert.Equal("return_original_expected_tax_unknown", (await noSource.LoadAsync(Company, Doc, 1, default)).RefusalCode);
        var (unknown, _, _) = Make([Receipt()], tax: new Tax(null));
        Assert.Equal("return_original_expected_tax_unknown", (await unknown.LoadAsync(Company, Doc, 1, default)).RefusalCode);
        var (negative, _, _) = Make([Receipt()], tax: new Tax(-1m));
        Assert.Equal("return_original_expected_tax_unknown", (await negative.LoadAsync(Company, Doc, 1, default)).RefusalCode);
        var (zero, _, _) = Make([Receipt()], tax: new Tax(0m), cost: new Cost(new(true, false, Inventory)));
        Assert.Equal(0m, (await zero.LoadAsync(Company, Doc, 1, default)).Original!.ExpectedTax);   // an AUTHORITATIVE zero is accepted
    }

    [Fact]
    public async Task A_foreign_fact_a_failing_session_and_an_invalid_request_refuse_with_stable_codes()
    {
        var other = Receipt() with { LineNo = 2 };
        var (foreign, _, _) = Make([other], tax: new Tax(1m));
        Assert.Equal("return_original_fact_invalid", (await foreign.LoadAsync(Company, Doc, 1, default)).RefusalCode);
        var throwing = new Master2PurchaseReturnOriginalLoader(new Factory(() => throw new InvalidOperationException("Password=secret")));
        var r = await throwing.LoadAsync(Company, Doc, 1, default);
        Assert.Equal("return_original_source_unreadable", r.RefusalCode);
        Assert.DoesNotContain("secret", r.RefusalCode);
        var (ok, f, _) = Make();
        Assert.Equal("return_original_request_invalid", (await ok.LoadAsync(Guid.Empty, Doc, 1, default)).RefusalCode);
        Assert.Equal("return_original_request_invalid", (await ok.LoadAsync(Company, Guid.Empty, 1, default)).RefusalCode);
        Assert.Equal("return_original_request_invalid", (await ok.LoadAsync(Company, Doc, 0, default)).RefusalCode);
        Assert.Equal(0, f.Begins);
    }
}
