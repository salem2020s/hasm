using System.Data;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Purchasing;
using Npgsql;
using CE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostEntry;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using JL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalLine;
using SIC = Hasm.Infrastructure.CompanyDatabase.CompanySchema.SupplierInvoiceClearing;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// M2-QA-06 LOCAL EVIDENCE (real PostgreSQL, the 0076 clearing fixture: real goods receipts with valuation records, real approved supplier invoices, real posted journal entries and the real clearing register). PURCHASE SIDE: the composed GRNI read (Master2GrniReadAdapter over the real register reader and the real
/// trial balance) equals the STORED facts three independent ways: the receipt quantities and retained valuations, the register quantities and GRNI debits (summed by SQL), and the GRNI ledger balance (summed from the posted journal lines by SQL). The accounting identity of this fixture (every cleared amount was debited
/// to GRNI by exactly one posted journal) holds, the open-item report equals received minus cleared, and no synthetic journal, journal line, cost entry or register row exists beyond what the fixture itself wrote. The pending-entry count is a labelled test value (N-22) and is not part of any equality.
/// SALES SIDE: fulfilment quantities equal the stored links (Master2SalesWorkflowPgTests W03) and the first-return plan equals the sealed snapshot with the refusal of every repeated return (Master2SalesReturnSealedPgTests S01/S02); that composition needs the sales fixture base and is not repeated here.
/// </summary>
public class Master2PersistedFactConsistencyInvariantTests : MasterSupplierClearingFixtureBase
{
    private sealed class RealSession(NpgsqlConnection connection, NpgsqlTransaction transaction, IReadOnlyList<(Guid, int)> keys) : IGrniReadSession
    {
        public IClearingFactsReader ClearingReader { get; } = new SqlSupplierInvoiceClearingReader(connection, transaction);
        public Task<IReadOnlyList<(Guid ReceiptDocumentId, int LineNo)>> ReceiptLineKeysAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<(Guid ReceiptDocumentId, int LineNo)>>(keys);
        public async ValueTask DisposeAsync() { await transaction.RollbackAsync(); await transaction.DisposeAsync(); await connection.DisposeAsync(); }
    }

    private sealed class RealSessions(CompanyDatabaseResolver resolver, IReadOnlyList<(Guid, int)> keys) : IGrniReadSessionFactory
    {
        public async Task<IGrniReadSession> BeginAsync(Guid companyId, CancellationToken ct)
        {
            var conn = await resolver.OpenAsync(companyId, ct);
            return new RealSession(conn, await conn.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct), keys);
        }
    }

    /// <summary>LABELLED TEST DELEGATE (N-22): no authoritative pending-entry read exists; the value is never asserted as a stored fact.</summary>
    private static readonly GrniPendingEntriesRead TestPending = (_, _) => Task.FromResult<int?>(0);

    private Master2GrniReadAdapter Adapter(IReadOnlyList<(Guid, int)> keys)
    {
        var report = new LedgerReportService(Resolver);
        var ledger = new Master2GrniLedgerFactsReader((_, _) => Task.FromResult<Guid?>(Grni), (c, scope, zero, ct) => report.TrialBalanceAsync(c, scope, zero, ct), TestPending);
        return new Master2GrniReadAdapter(new RealSessions(Resolver, keys), ledger);
    }

    private Task<decimal> StoredGrniCreditPositive() =>
        Sql<decimal>($"SELECT coalesce(sum(l.{JL.BaseCredit} - l.{JL.BaseDebit}), 0) FROM {JL.Table} l JOIN {JE.Table} e ON e.{JE.Id} = l.{JL.Entry} WHERE l.{JL.Account} = '{Grni}' AND e.{JE.Status} IN ({(short)JournalStatus.Posted}, {(short)JournalStatus.Reversed})");

    private async Task<(long Journals, long Lines, long Costs, long Register)> Counts() => (await Sql<long>($"SELECT count(*) FROM {JE.Table}"), await Sql<long>($"SELECT count(*) FROM {JL.Table}"),
        await Sql<long>($"SELECT count(*) FROM {CE.Table}"), await Rows());

    [PostgresRoleFact]
    public async Task F01_two_cleared_receipts_equal_register_sums_ledger_balance_and_open_items_with_no_synthetic_entry()
    {
        await Setup();
        var a = await Std(); var b = await Std();
        var journalsWritten = await Sql<long>($"SELECT count(*) FROM {JE.Table}");           // what the FIXTURE itself wrote (one journal per supplier invoice)
        var costsWritten = await Sql<long>($"SELECT count(*) FROM {CE.Table}");              // and its receipt cost entries
        Assert.True((await AppendTx(a, [Row(a)], [Snap(a)])).Appended);
        Assert.True((await AppendTx(b, [Row(b)], [Snap(b)])).Appended);
        var (facts, code) = await Adapter([(a.R.Doc, 1), (b.R.Doc, 1)]).TryReadAsync(Company.Id);
        Assert.True(facts is not null, code);

        var storedQty = await Sql<decimal>($"SELECT coalesce(sum({SIC.Quantity}), 0) FROM {SIC.Table} WHERE {SIC.Kind} = 1");
        var storedAmount = await Sql<decimal>($"SELECT coalesce(sum({SIC.GrniDebit}), 0) FROM {SIC.Table} WHERE {SIC.Kind} = 1");
        Assert.Equal((20m, 200m), (facts!.Lines.Sum(l => l.QuantityReceived), facts.Lines.Sum(l => l.RetainedValuation)));   // two receipts of 10 for 100
        Assert.Equal((storedQty, storedAmount), (facts.Lines.Sum(l => l.QuantityCleared), facts.Lines.Sum(l => l.AmountCleared)));
        Assert.Equal(await StoredGrniCreditPositive(), facts.LedgerBalanceCreditPositive);
        Assert.Equal(-storedAmount, facts.LedgerBalanceCreditPositive);                                                     // every cleared amount was debited to GRNI exactly once
        var service = new MasterGrniReadService(Adapter([(a.R.Doc, 1), (b.R.Doc, 1)]), "JOD");
        var open = await service.OpenItemsAsync(Company.Id, GrniReadScope.Only(facts.Lines.Select(_ => Guid.Empty).Concat(await Suppliers(a, b)).Distinct()), null, 0, 50);
        Assert.True(open.IsOk, open.Code);
        Assert.Empty(open.Value!.Page.Items);                                                                              // received minus cleared is zero for both
        Assert.Equal((journalsWritten, 2L), (await Sql<long>($"SELECT count(*) FROM {JE.Table}"), await Rows()));          // no synthetic journal, one register row per clearing
        Assert.Equal(costsWritten, await Sql<long>($"SELECT count(*) FROM {CE.Table}"));
    }

    private async Task<IEnumerable<Guid>> Suppliers(params Fl[] fixtures)
    {
        var (facts, _) = await Adapter([.. fixtures.Select(f => (f.R.Doc, 1))]).TryReadAsync(Company.Id);
        return facts!.Lines.Select(l => l.SupplierId);
    }

    [PostgresRoleFact]
    public async Task F02_a_cleared_and_an_uncleared_receipt_keep_register_ledger_and_open_value_consistent_and_a_failed_clearing_changes_nothing()
    {
        await Setup();
        var cleared = await Std(); var open = await Receipt((6m, 60m));
        Assert.True((await AppendTx(cleared, [Row(cleared)], [Snap(cleared)])).Appended);
        var before = await Counts();
        var refused = await AppendTx(cleared, [Row(cleared, grni: 99.999m)], [Snap(cleared)]);                              // a failed (inconsistent) clearing
        Assert.False(refused.Appended);
        Assert.Equal(before, await Counts());
        var keys = new List<(Guid, int)> { (cleared.R.Doc, 1), (open.Doc, 1) };
        var (facts, code) = await Adapter(keys).TryReadAsync(Company.Id);
        Assert.True(facts is not null, code);
        var byDoc = facts!.Lines.ToDictionary(l => l.ReceiptDocumentId);
        Assert.Equal((10m, 100m, 10m, 100m), (byDoc[cleared.R.Doc].QuantityReceived, byDoc[cleared.R.Doc].RetainedValuation, byDoc[cleared.R.Doc].QuantityCleared, byDoc[cleared.R.Doc].AmountCleared));
        Assert.Equal((6m, 60m, 0m, 0m), (byDoc[open.Doc].QuantityReceived, byDoc[open.Doc].RetainedValuation, byDoc[open.Doc].QuantityCleared, byDoc[open.Doc].AmountCleared));
        var openValue = facts.Lines.Sum(l => l.RetainedValuation - l.AmountCleared);
        Assert.Equal(60m, openValue);                                                                                       // equals the untouched receipt's stored valuation
        Assert.Equal(await StoredGrniCreditPositive(), facts.LedgerBalanceCreditPositive);
        Assert.Equal(-100m, facts.LedgerBalanceCreditPositive);                                                             // only the cleared amount was ever debited to GRNI
        Assert.Equal(before, await Counts());                                                                               // reading changed nothing
    }
}
