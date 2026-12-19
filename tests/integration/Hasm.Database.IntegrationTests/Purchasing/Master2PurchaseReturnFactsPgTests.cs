using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Purchasing;
using Npgsql;
using CE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostEntry;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using JL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalLine;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// M2-PUR-08 LOCAL EVIDENCE (real PostgreSQL, company migrations through 0076, the fixture of the 0076 class): the immutable Master2PurchaseReturnFactsSnapshot built over the REAL SqlSupplierInvoiceClearingReader (stored goods receipts with valuation records) and the REAL
/// FiscalCalendarService period read, consumed by the real MasterPurchaseReturnApplication. LABELLED TEST SOURCES (never claimed as real): the earlier-return lineage rows (no authoritative lineage read exists, N-23), the receipt expected tax (N-23), a direct-invoice line fact
/// and the open or closed fiscal periods (the fixture has no fiscal calendar). The engine issue cost is null by design (M2-PUR-05 BLOCKED): every accepted-looking path refuses <c>purchase_return_cost_not_provable</c>, asserted and never bypassed. Read only: no journal, cost-entry or register row changes.
/// </summary>
public class Master2PurchaseReturnFactsPgTests : MasterSupplierClearingFixtureBase
{
    private static readonly DateOnly Day = new(2026, 6, 15);

    private sealed class Session(NpgsqlConnection connection, NpgsqlTransaction transaction, Func<DirectInvoiceLineFacts?> direct) : IPurchaseReturnOriginalSession
    {
        public IClearingFactsReader ClearingReader { get; } = new SqlSupplierInvoiceClearingReader(connection, transaction);
        public Task<DirectInvoiceLineFacts?> ReadDirectInvoiceLineAsync(Guid documentId, int lineNo, CancellationToken ct) => Task.FromResult(direct());
        public async ValueTask DisposeAsync() { await transaction.RollbackAsync(); await transaction.DisposeAsync(); await connection.DisposeAsync(); }
    }

    private sealed class Sessions(CompanyDatabaseResolver resolver, Func<DirectInvoiceLineFacts?> direct) : IPurchaseReturnOriginalSessionFactory
    {
        public async Task<IPurchaseReturnOriginalSession> BeginAsync(Guid companyId, CancellationToken ct)
        {
            var conn = await resolver.OpenAsync(companyId, ct);
            return new Session(conn, await conn.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct), direct);
        }
    }

    /// <summary>LABELLED TEST SOURCE (N-23): no authoritative receipt expected-tax read exists; 0 is a test value.</summary>
    private sealed class TestTax : IReturnReceiptExpectedTax
    {
        public Task<decimal?> ResolveAsync(Guid companyId, Guid receiptDocumentId, int lineNo, CancellationToken ct) => Task.FromResult<decimal?>(0m);
    }

    /// <summary>LABELLED TEST SOURCE (N-23): earlier-return rows are stored nowhere on the base.</summary>
    private sealed class TestLineage(Func<ReturnLineageFacts?> answer) : IReturnLineageRows
    {
        public Task<ReturnLineageFacts?> ReadAsync(Guid companyId, Guid originalDocumentId, int originalLineNo, CancellationToken ct) => Task.FromResult(answer());
    }

    private static readonly Func<ReturnLineageFacts?> EmptyAuthoritative = () => new ReturnLineageFacts(true, []);

    private Master2PurchaseReturnOriginalLoader OriginalLoader(Func<DirectInvoiceLineFacts?>? direct = null) => new(new Sessions(Resolver, direct ?? (() => null)), new TestTax());

    private Master2PurchaseReturnPeriodReader RealPeriod() =>
        new((c, d, ct) => new FiscalCalendarService(Resolver, Atx, new PeriodCloseGuard(), new FinancialHistoryGuard(), Clock).FindPeriodAsync(c, d, ct));

    private Task<Master2PurchaseReturnSnapshotResult> Build(Guid doc, Func<ReturnLineageFacts?> lineage, Master2PurchaseReturnPeriodReader? period = null, Func<DirectInvoiceLineFacts?>? direct = null) =>
        Master2PurchaseReturnFactsSnapshot.BuildAsync(Company.Id, doc, 1, Day, OriginalLoader(direct), new Master2PurchaseReturnLineageLoader(new TestLineage(lineage)), period ?? RealPeriod(), CancellationToken.None);

    private PurchaseReturnApplicationRequest Request(Guid doc, Guid supplier, decimal qty = 1m) =>
        new(doc, 1, supplier, "JOD", null, "JOD", 3, Day, qty, false, null, null, new Dictionary<Guid, TaxDeclaration>(), null, null);

    private async Task<(long Journals, long Lines, long Costs, long Register)> Counts() => (await Sql<long>($"SELECT count(*) FROM {JE.Table}"), await Sql<long>($"SELECT count(*) FROM {JL.Table}"),
        await Sql<long>($"SELECT count(*) FROM {CE.Table}"), await Rows());

    private static Master2PurchaseReturnPeriodReader Fixed(FiscalPeriodState? state) =>
        new((_, _, _) => Task.FromResult<FiscalPeriodView?>(state is null ? null : new FiscalPeriodView(Guid.NewGuid(), Guid.NewGuid(), 6, new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 30), state.Value, null, 1)));

    [PostgresRoleFact]
    public async Task R01_the_receipt_original_equals_the_stored_facts_and_the_engine_cost_refusal_is_asserted_not_bypassed()
    {
        await Setup();
        var r = await Receipt((10m, 100m));
        var built = await Build(r.Doc, EmptyAuthoritative, Fixed(FiscalPeriodState.Open));
        Assert.False(built.Refused, built.RefusalCode);
        var snap = built.Snapshot!;
        var o = snap.ReadOriginal(r.Doc, 1);
        Assert.NotNull(o);
        Assert.Equal((r.Doc, 1, 10m, 100m), (o!.DocumentId, o.LineNo, o.Quantity, o.RetainedValuation));
        Assert.Equal((0m, 0m, 0m, 0m), (o.ReturnedUninvoicedQuantity, o.ReturnedUninvoicedAmount, o.ReturnedInvoicedQuantity, o.ReturnedInvoicedAmount));
        Assert.False(o.CostEntryReadable);                                    // no cost-entry source (N-23): not readable, never assumed
        Assert.Null(snap.ReadEngineIssueCost(r.Doc, 1, 1m));
        var plan = new MasterPurchaseReturnApplication(snap).Plan(Request(r.Doc, o.SupplierId));
        Assert.False(plan.Accepted);
        Assert.Equal(PurchaseReturnRefusal.CostUnprovable, plan.RefusalCode);
    }

    [PostgresRoleFact]
    public async Task R02_an_unknown_document_and_an_unprefetched_key_read_as_absent_and_the_application_refuses_original_required()
    {
        await Setup();
        var r = await Receipt((10m, 100m));
        var unknown = Guid.NewGuid();
        var built = await Build(unknown, EmptyAuthoritative, Fixed(FiscalPeriodState.Open));
        Assert.False(built.Refused, built.RefusalCode);
        Assert.Null(built.Snapshot!.ReadOriginal(unknown, 1));
        Assert.Equal(PurchaseReturnRefusal.OriginalRequired, new MasterPurchaseReturnApplication(built.Snapshot).Plan(Request(unknown, Guid.NewGuid())).RefusalCode);
        var real = (await Build(r.Doc, EmptyAuthoritative, Fixed(FiscalPeriodState.Open))).Snapshot!;
        Assert.Null(real.ReadOriginal(r.Doc, 2));                             // another line of the same document was not prefetched
        Assert.Null(real.ReadOriginal(unknown, 1));                           // another document was not prefetched
        Assert.True(real.IsPeriodOpen(Day));
        Assert.False(real.IsPeriodOpen(Day.AddDays(1)));                      // any other date reads NOT open
    }

    [PostgresRoleFact]
    public async Task R03_stale_absent_or_invalid_lineage_refuses_the_whole_snapshot_and_partial_then_final_figures_are_reproduced_from_the_rows()
    {
        await Setup();
        var r = await Receipt((10m, 100m));
        Assert.Equal(Master2PurchaseReturnLineageLoader.StaleOrAbsent, (await Build(r.Doc, () => new ReturnLineageFacts(false, []))).RefusalCode);
        Assert.Equal(Master2PurchaseReturnLineageLoader.StaleOrAbsent, (await Build(r.Doc, () => null)).RefusalCode);
        var foreign = new EarlierReturnRow(Guid.NewGuid(), Guid.NewGuid(), 1, ReturnTarget.Uninvoiced, 1m, 10m, 0m);
        Assert.Equal(Master2PurchaseReturnLineageLoader.RowInvalid, (await Build(r.Doc, () => new ReturnLineageFacts(true, [foreign]))).RefusalCode);

        var first = new EarlierReturnRow(Guid.NewGuid(), r.Doc, 1, ReturnTarget.Uninvoiced, 3m, 30m, 0m);
        var afterPartial = (await Build(r.Doc, () => new ReturnLineageFacts(true, [first]), Fixed(FiscalPeriodState.Open))).Snapshot!.ReadOriginal(r.Doc, 1)!;
        Assert.Equal((3m, 30m), (afterPartial.ReturnedUninvoicedQuantity, afterPartial.ReturnedUninvoicedAmount));
        var final = new EarlierReturnRow(Guid.NewGuid(), r.Doc, 1, ReturnTarget.Uninvoiced, 7m, 70m, 0m);
        var afterFinal = (await Build(r.Doc, () => new ReturnLineageFacts(true, [first, final]), Fixed(FiscalPeriodState.Open))).Snapshot!.ReadOriginal(r.Doc, 1)!;
        Assert.Equal((10m, 100m), (afterFinal.ReturnedUninvoicedQuantity, afterFinal.ReturnedUninvoicedAmount));   // the series is reproducible from the rows; the stored receipt is unchanged
        Assert.Equal((10m, 100m), (afterFinal.Quantity, afterFinal.RetainedValuation));
    }

    [PostgresRoleFact]
    public async Task R04_the_period_fact_reads_a_missing_or_closed_period_as_not_open_and_a_failing_lookup_refuses()
    {
        await Setup();
        var r = await Receipt((10m, 100m));
        var real = (await Build(r.Doc, EmptyAuthoritative)).Snapshot!;          // the REAL calendar read: the fixture company has an Open period containing the date
        Assert.True(real.IsPeriodOpen(Day));
        var outside = await RealPeriod().ReadAsync(Company.Id, new DateOnly(1999, 1, 15), CancellationToken.None);   // a date in no period (real read)
        Assert.True(outside.Readable);
        Assert.False(outside.IsOpen);
        foreach (var closed in new[] { FiscalPeriodState.SoftClosed, FiscalPeriodState.FinalClosed })
            Assert.False((await Build(r.Doc, EmptyAuthoritative, Fixed(closed))).Snapshot!.IsPeriodOpen(Day));
        Assert.False((await Build(r.Doc, EmptyAuthoritative, Fixed(null))).Snapshot!.IsPeriodOpen(Day));
        Assert.True((await Build(r.Doc, EmptyAuthoritative, Fixed(FiscalPeriodState.Open))).Snapshot!.IsPeriodOpen(Day));
        var failing = new Master2PurchaseReturnPeriodReader((_, _, _) => throw new InvalidOperationException("calendar down"));
        Assert.Equal(Master2PurchaseReturnPeriodReader.LookupFailed, (await Build(r.Doc, EmptyAuthoritative, failing)).RefusalCode);
    }

    [PostgresRoleFact]
    public async Task R05_a_direct_invoice_source_is_read_apart_from_the_receipt_and_a_line_found_in_both_sources_refuses()
    {
        await Setup();
        var r = await Receipt((10m, 100m));
        var directId = Guid.NewGuid();
        DirectInvoiceLineFacts Direct(Guid id) => new(id, 1, Guid.NewGuid(), "JOD", null, 5m, 50m, 8m, null);   // LABELLED TEST FACT (no real direct-invoice read in this fixture)
        var viaDirect = await Build(directId, EmptyAuthoritative, Fixed(FiscalPeriodState.Open), () => Direct(directId));
        Assert.False(viaDirect.Refused, viaDirect.RefusalCode);
        var o = viaDirect.Snapshot!.ReadOriginal(directId, 1)!;
        Assert.Equal((5m, 50m, 8m, 5m), (o.Quantity, o.RetainedValuation, o.ExpectedTax, o.QuantityInvoiced));   // a direct invoice has receipt and invoice together
        var both = await Build(r.Doc, EmptyAuthoritative, Fixed(FiscalPeriodState.Open), () => Direct(r.Doc));
        Assert.Equal(Master2PurchaseReturnOriginalLoader.Ambiguous, both.RefusalCode);
        Assert.Null(both.Snapshot);
    }

    [PostgresRoleFact]
    public async Task R06_building_the_snapshot_and_planning_changes_no_journal_cost_entry_or_register_row()
    {
        await Setup();
        var r = await Receipt((10m, 100m));
        var before = await Counts();
        var snap = (await Build(r.Doc, EmptyAuthoritative, Fixed(FiscalPeriodState.Open))).Snapshot!;
        _ = new MasterPurchaseReturnApplication(snap).Plan(Request(r.Doc, snap.ReadOriginal(r.Doc, 1)!.SupplierId));
        _ = await Build(Guid.NewGuid(), () => null);
        Assert.Equal(before, await Counts());
    }
}
