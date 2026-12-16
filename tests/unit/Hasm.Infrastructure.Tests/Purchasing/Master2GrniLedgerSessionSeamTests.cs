using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Purchasing;

namespace Hasm.Infrastructure.Tests.Purchasing;

/// <summary>M-04: the ledger facts are read on the caller session's connection and transaction (the session seam), before the session is disposed.</summary>
public class Master2GrniLedgerSessionSeamTests
{
    private static readonly Guid Company = Guid.NewGuid(), Grni = Guid.NewGuid(), Supplier = Guid.NewGuid(), R1 = Guid.NewGuid();

    private sealed class Reader : IClearingFactsReader
    {
        public IReadOnlyList<ReceiptLineFacts> ReadReceiptFacts(IReadOnlyCollection<(Guid ReceiptDocumentId, int LineNo)> keys) => [new(R1, 1, Supplier, "USD", null, 10m, 100m, 0m, null, 0m, 0m, 0m, 0m, 0m, 0m)];
        public IReadOnlyList<ReceiptRecognitionFact> ReadReceiptRecognition(IReadOnlyCollection<Guid> ids) => throw new InvalidOperationException("not used");
    }

    private static TrialBalanceView View(decimal closing) => new(DateOnly.MinValue, DateOnly.MaxValue, "USD", [new TrialBalanceRow(Grni, "2110", null, "GRNI", null, 1, false, 2, 2, 0m, 0m, 0m, closing)], 0m, 0m, 0m, 0m, true);

    private sealed class LedgerSession(Func<TrialBalanceView> tb) : IGrniLedgerReadSession
    {
        public DateOnly? ScopeTo; public bool Disposed; public int SessionReads; public bool DisposedAtRead; public Guid? AskedCompany;
        public IClearingFactsReader ClearingReader { get; } = new Reader();
        public Task<IReadOnlyList<(Guid ReceiptDocumentId, int LineNo)>> ReceiptLineKeysAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<(Guid, int)>>([(R1, 1)]);
        public Task<TrialBalanceView> TrialBalanceAsync(Guid companyId, ReportScope scope, bool includeZero, CancellationToken ct) { ScopeTo = scope.To; SessionReads++; DisposedAtRead = Disposed; AskedCompany = companyId; return Task.FromResult(tb()); }
        public ValueTask DisposeAsync() { Disposed = true; return ValueTask.CompletedTask; }
    }

    private sealed class Factory(IGrniReadSession s) : IGrniReadSessionFactory { public Task<IGrniReadSession> BeginAsync(Guid c, CancellationToken ct) => Task.FromResult(s); }

    private static Master2GrniLedgerFactsReader Ledger(Action onOwnRead) => new((_, _) => Task.FromResult<Guid?>(Grni), (_, _, _, _) => { onOwnRead(); return Task.FromResult(View(-1m)); }, (_, _) => Task.FromResult<int?>(0));

    [Fact]
    public async Task A_ledger_session_reads_the_trial_balance_on_its_own_transaction_and_never_on_the_independent_read()
    {
        var session = new LedgerSession(() => View(-60m)); var own = 0;
        var facts = await new Master2GrniReadAdapter(new Factory(session), Ledger(() => own++)).ReadAsync(Company);
        Assert.Equal(60m, facts.LedgerBalanceCreditPositive);   // the session figure (-60 debit-minus-credit -> 60 credit), not the independent read (-1 -> 1)
        Assert.Equal((1, 0, false, Company), (session.SessionReads, own, session.DisposedAtRead, session.AskedCompany!.Value));   // read once, before the session was disposed
        Assert.True(session.Disposed);
    }

    [Fact]
    public async Task A_ledger_session_that_throws_refuses_with_the_ledger_code_and_still_disposes()
    {
        var session = new LedgerSession(() => throw new InvalidOperationException("boom"));
        var (facts, code) = await new Master2GrniReadAdapter(new Factory(session), Ledger(() => { })).TryReadAsync(Company);
        Assert.Null(facts); Assert.Equal(Master2GrniLedgerFactsReader.LedgerReadRefused, code); Assert.True(session.Disposed);
    }

    [Fact]
    public async Task The_ledger_overload_uses_the_supplied_read_and_keeps_every_refusal()
    {
        var reader = Ledger(() => throw new InvalidOperationException("injected read must not be used"));
        var ok = await reader.ReadAsync(Company, new DateOnly(2026, 1, 1), (_, _, _, _) => Task.FromResult(View(-7m)), CancellationToken.None);
        Assert.Equal(7m, ok.Facts!.LedgerBalanceCreditPositive);
        var absent = await reader.ReadAsync(Company, new DateOnly(2026, 1, 1), (_, _, _, _) => Task.FromResult(new TrialBalanceView(DateOnly.MinValue, DateOnly.MaxValue, "USD", [], 0m, 0m, 0m, 0m, true)), CancellationToken.None);
        Assert.Equal(Master2GrniLedgerFactsReader.AccountNotInLedger, absent.RefusalCode);
        await Assert.ThrowsAsync<ArgumentNullException>(() => reader.ReadAsync(Company, new DateOnly(2026, 1, 1), null!, CancellationToken.None));
    }

    [Fact]
    public async Task The_company_business_date_is_the_as_of_date_when_supplied_and_the_utc_date_otherwise()
    {
        var withDate = new LedgerSession(() => View(-1m));
        await new Master2GrniReadAdapter(new Factory(withDate), Ledger(() => { }), null, _ => new DateOnly(2026, 5, 6)).ReadAsync(Company);
        Assert.Equal(new DateOnly(2026, 5, 6), withDate.ScopeTo);
        var unknown = new LedgerSession(() => View(-1m));
        await new Master2GrniReadAdapter(new Factory(unknown), Ledger(() => { }), new FixedClock(new DateTimeOffset(2026, 7, 8, 23, 30, 0, TimeSpan.Zero)), _ => null).ReadAsync(Company);
        Assert.Equal(new DateOnly(2026, 7, 8), unknown.ScopeTo);   // not known: the UTC date, as before
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider { public override DateTimeOffset GetUtcNow() => now; }
}
