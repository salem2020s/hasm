using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Purchasing;

namespace Hasm.Infrastructure.Tests.Purchasing;

public class Master2GrniReadAdapterTests
{
    private static readonly Guid Company = Guid.NewGuid();
    private static readonly Guid Grni = Guid.NewGuid();
    private static readonly Guid Supplier = Guid.NewGuid();
    private static readonly Guid R1 = Guid.NewGuid();
    private static readonly Guid R2 = Guid.NewGuid();

    private sealed class Reader(Func<IReadOnlyCollection<(Guid, int)>, IReadOnlyList<ReceiptLineFacts>?> read) : IClearingFactsReader
    {
        public int Calls;
        public IReadOnlyList<ReceiptLineFacts> ReadReceiptFacts(IReadOnlyCollection<(Guid ReceiptDocumentId, int LineNo)> keys) { Calls++; return read(keys)!; }
        public IReadOnlyList<ReceiptRecognitionFact> ReadReceiptRecognition(IReadOnlyCollection<Guid> ids) => throw new InvalidOperationException("not used");
    }

    private sealed class Session(IReadOnlyList<(Guid, int)> keys, IClearingFactsReader reader, Action onDispose) : IGrniReadSession
    {
        public IClearingFactsReader ClearingReader => reader;
        public Task<IReadOnlyList<(Guid ReceiptDocumentId, int LineNo)>> ReceiptLineKeysAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<(Guid, int)>>(keys);
        public ValueTask DisposeAsync() { onDispose(); return ValueTask.CompletedTask; }
    }

    private sealed class Factory(Func<Guid, IGrniReadSession> make) : IGrniReadSessionFactory
    {
        public int Begins; public Guid? Company;
        public Task<IGrniReadSession> BeginAsync(Guid companyId, CancellationToken ct) { Begins++; Company = companyId; return Task.FromResult(make(companyId)); }
    }

    private static ReceiptLineFacts Fact(Guid doc, int line, decimal qty = 10m, decimal value = 100m, decimal clearedQ = 0m, decimal clearedA = 0m, decimal retQ = 0m, decimal retA = 0m) =>
        new(doc, line, Supplier, "USD", null, qty, value, 0m, null, clearedQ, clearedA, 0m, retQ, retA, 0m);

    private static Master2GrniLedgerFactsReader Ledger(decimal closing = -100m, int? pending = 0, bool pendingRegistered = true) =>
        new((_, _) => Task.FromResult<Guid?>(Grni),
            (_, s, _, _) => Task.FromResult(new TrialBalanceView(s.From, s.To, "USD", [new TrialBalanceRow(Grni, "2110", null, "GRNI", null, 1, false, 2, 2, 0m, 0m, 0m, closing)], 0m, 0m, 0m, 0m, true)),
            pendingRegistered ? (_, _) => Task.FromResult(pending) : null);

    private static (Master2GrniReadAdapter Adapter, Factory Factory, Reader Reader, int[] Disposed) Make(IReadOnlyList<(Guid, int)> keys, Func<IReadOnlyCollection<(Guid, int)>, IReadOnlyList<ReceiptLineFacts>?> read, Master2GrniLedgerFactsReader? ledger = null)
    {
        var reader = new Reader(read); var disposed = new int[1];
        var factory = new Factory(_ => new Session(keys, reader, () => disposed[0]++));
        return (new Master2GrniReadAdapter(factory, ledger ?? Ledger()), factory, reader, disposed);
    }

    [Fact]
    public async Task One_company_read_composes_register_receipt_facts_and_ledger_facts_with_amounts_and_quantities_unchanged()
    {
        var (adapter, factory, reader, disposed) = Make([(R1, 1), (R2, 1)], k => [Fact(R1, 1, 10m, 100m, 4m, 40m, 1m, 10m), Fact(R2, 1, 5m, 50m)], Ledger(-60m, pending: 2));
        var facts = await adapter.ReadAsync(Company);
        Assert.Equal((60m, 2), (facts.LedgerBalanceCreditPositive, facts.PendingPurchaseAccountingEntries));
        Assert.Equal(2, facts.Lines.Count);
        Assert.Equal(new GrniReceiptLine(R1, 1, Supplier, "USD", 10m, 100m, 4m, 40m, 1m, 10m), facts.Lines[0]);
        Assert.Equal((1, 1, 1, Company), (factory.Begins, reader.Calls, disposed[0], factory.Company!.Value));   // ONE session, ONE register read, disposed
    }

    [Fact]
    public async Task A_receipt_key_with_no_register_fact_refuses_the_whole_read_and_is_never_omitted_or_zeroed()
    {
        var (adapter, _, _, disposed) = Make([(R1, 1), (R2, 1)], k => [Fact(R1, 1)]);
        var ex = await Assert.ThrowsAsync<Master2GrniReadRefusedException>(() => adapter.ReadAsync(Company));
        Assert.Equal("grni_receipt_fact_missing", ex.Code);
        Assert.Equal(1, disposed[0]);
    }

    [Fact]
    public async Task A_fact_for_an_unrequested_line_or_a_duplicate_fact_refuses()
    {
        var (foreign, _, _, _) = Make([(R1, 1)], k => [Fact(R1, 1), Fact(R2, 1)]);
        Assert.Equal(("grni_receipt_fact_unexpected", null), ((await foreign.TryReadAsync(Company)).RefusalCode, (await foreign.TryReadAsync(Company)).Facts));
        var (dup, _, _, _) = Make([(R1, 1)], k => [Fact(R1, 1), Fact(R1, 1)]);
        Assert.Equal("grni_receipt_fact_duplicate", (await dup.TryReadAsync(Company)).RefusalCode);
    }

    [Fact]
    public async Task An_unreadable_session_or_register_refuses_without_exception_text()
    {
        var throwingFactory = new Factory(_ => throw new InvalidOperationException("Password=secret"));
        var a = await new Master2GrniReadAdapter(throwingFactory, Ledger()).TryReadAsync(Company);
        Assert.Equal("grni_read_source_unreadable", a.RefusalCode);
        var (b, _, _, disposed) = Make([(R1, 1)], k => throw new InvalidOperationException("secret"));
        var r = await b.TryReadAsync(Company);
        Assert.Equal("grni_read_source_unreadable", r.RefusalCode);
        Assert.DoesNotContain("secret", r.RefusalCode);
        Assert.Equal(1, disposed[0]);
        var (c, _, _, _) = Make([(R1, 1)], k => null);
        Assert.Equal("grni_read_source_unreadable", (await c.TryReadAsync(Company)).RefusalCode);
    }

    [Fact]
    public async Task A_ledger_fact_that_cannot_be_read_refuses_the_read_never_a_zero_balance()
    {
        var (noPending, _, _, _) = Make([(R1, 1)], k => [Fact(R1, 1)], Ledger(pendingRegistered: false));
        var r = await noPending.TryReadAsync(Company);
        Assert.Equal(("grni_pending_entries_unknown", null), (r.RefusalCode, r.Facts));
        var ex = await Assert.ThrowsAsync<Master2GrniReadRefusedException>(() => noPending.ReadAsync(Company));
        Assert.Equal("grni_pending_entries_unknown", ex.Code);
    }

    [Fact]
    public async Task An_empty_company_is_refused_before_any_session_and_an_empty_receipt_set_is_a_real_empty_register()
    {
        var (adapter, factory, _, _) = Make([], k => []);
        Assert.Equal("grni_read_request_invalid", (await adapter.TryReadAsync(Guid.Empty)).RefusalCode);
        Assert.Equal(0, factory.Begins);
        var facts = await adapter.ReadAsync(Company);
        Assert.Empty(facts.Lines);
    }

    [Fact]
    public async Task The_adapter_feeds_the_read_service_so_the_register_identity_uses_the_composed_facts()
    {
        // receipt valuation 100, cleared 40 => open 60, ledger credit 60 => identity holds, no pending entries
        var (adapter, _, _, _) = Make([(R1, 1)], k => [Fact(R1, 1, 10m, 100m, 4m, 40m)], Ledger(-60m, 0));
        var service = new MasterGrniReadService(adapter, "USD");
        var report = await service.OpenItemsAsync(Company, GrniReadScope.Only([Supplier]), null, 0, 10);
        Assert.True(report.IsOk);
        Assert.Equal(60m, Assert.Single(report.Value!.Page.Items).OpenValue);
    }
}
