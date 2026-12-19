using System.Data;
using Hasm.Infrastructure.CompanyConfiguration;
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
/// M2-PUR-07 LOCAL EVIDENCE (real PostgreSQL, company migrations through 0076 installed by the loader; the fixture of the existing 0076 class: real goods receipts with valuation records, real approved supplier invoices, a real posted journal entry): the
/// Master2GrniReadAdapter over the REAL SqlSupplierInvoiceClearingReader on one repeatable-read connection and transaction, the REAL SqlSupplierInvoiceClearingWriter register and the REAL LedgerReportService trial balance, read through the real MasterGrniReadService.
/// The GRNI account identity is the fixture's account (the approved purchase accounting mapping is Cloud wiring). The PENDING-ENTRY count has no authoritative read (N-22): the product refusal is asserted, and a LABELLED TEST DELEGATE answers it only to let the
/// other facts be read; its value is never claimed as a real count. Read only: no stock, ledger or register row changes, no posting.
/// </summary>
public class Master2GrniClearingCompositionPgTests : MasterSupplierClearingFixtureBase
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

    private Master2GrniReadAdapter Adapter(CompanyDatabaseResolver resolver, Guid company, IReadOnlyList<(Guid, int)> keys, Guid? grniAccount, GrniPendingEntriesRead? pending)
    {
        var report = new LedgerReportService(resolver);
        var ledger = new Master2GrniLedgerFactsReader((_, _) => Task.FromResult(grniAccount), (c, scope, zero, ct) => report.TrialBalanceAsync(c, scope, zero, ct), pending);
        return new Master2GrniReadAdapter(new RealSessions(resolver, keys), ledger);
    }

    /// <summary>LABELLED TEST DELEGATE (N-22): there is no authoritative pending-entry read; 0 here is a test value, not a stored fact.</summary>
    private static readonly GrniPendingEntriesRead TestPending = (_, _) => Task.FromResult<int?>(0);

    private async Task<(long Register, long Journals, long Lines, long Costs)> Counts() => (await Rows(),
        await Sql<long>($"SELECT count(*) FROM {JE.Table}"), await Sql<long>($"SELECT count(*) FROM {JL.Table}"), await Sql<long>($"SELECT count(*) FROM {CE.Table}"));

    /// <summary>The stored base GRNI balance, credit positive, from the POSTED journal lines of the Grni account (independent of the report service).</summary>
    private Task<decimal> StoredGrniCreditPositive() =>
        Sql<decimal>($"SELECT coalesce(sum(l.{JL.BaseCredit} - l.{JL.BaseDebit}), 0) FROM {JL.Table} l JOIN {JE.Table} e ON e.{JE.Id} = l.{JL.Entry} WHERE l.{JL.Account} = '{Grni}' AND e.{JE.Status} IN ({(short)JournalStatus.Posted}, {(short)JournalStatus.Reversed})");

    private async Task<Fl> Partial(decimal qty, decimal net)
    {
        var r = await Receipt((10m, 100m));
        var inv = await Invoice(2, (qty, 10m, [(r.Doc, 1, qty)]));
        return new Fl(r, inv, await Je(inv, net));
    }

    [PostgresRoleFact]
    public async Task G01_the_composed_read_equals_the_stored_register_and_ledger_facts_and_identifies_the_open_item()
    {
        await Setup(); var f = await Std();
        Assert.True((await AppendTx(f, [Row(f)], [Snap(f)])).Appended);
        var adapter = Adapter(Resolver, Company.Id, [(f.R.Doc, 1)], Grni, TestPending);
        var (facts, code) = await adapter.TryReadAsync(Company.Id);
        Assert.True(facts is not null, code);
        var line = Assert.Single(facts!.Lines);
        Assert.Equal((f.R.Doc, 1, 10m, 100m, 10m, 100m, 0m, 0m), (line.ReceiptDocumentId, line.LineNo, line.QuantityReceived, line.RetainedValuation, line.QuantityCleared, line.AmountCleared, line.QuantityReturned, line.AmountReturned));
        Assert.Equal(await Sql<decimal>($"SELECT coalesce(sum({SIC.Quantity}), 0) FROM {SIC.Table} WHERE {SIC.Kind} = 1"), line.QuantityCleared);   // the register total equals the stored rows
        Assert.Equal(await Sql<decimal>($"SELECT coalesce(sum({SIC.GrniDebit}), 0) FROM {SIC.Table} WHERE {SIC.Kind} = 1"), line.AmountCleared);
        Assert.Equal(await StoredGrniCreditPositive(), facts.LedgerBalanceCreditPositive);
        Assert.Equal(-100m, facts.LedgerBalanceCreditPositive);   // the fixture journal debited GRNI 100
        Assert.Equal(0, facts.PendingPurchaseAccountingEntries); // TEST DELEGATE value (N-22), not a stored fact
    }

    [PostgresRoleFact]
    public async Task G02_a_cleared_receipt_and_an_uncleared_receipt_are_read_apart_and_only_the_uncleared_one_is_open()
    {
        await Setup();
        var f = await Std();   // a quantity-partial row (4 of 10) is refused by the register guard in this fixture (clearing_register_guard_refused): not asserted as a success here, see n5/PROGRESS.md
        var appended = await AppendTx(f, [Row(f)], [Snap(f)]);
        Assert.True(appended.Appended, appended.RefusalCode);
        var untouched = await Receipt((6m, 60m));
        var keys = new List<(Guid, int)> { (f.R.Doc, 1), (untouched.Doc, 1) };
        var (facts, code) = await Adapter(Resolver, Company.Id, keys, Grni, TestPending).TryReadAsync(Company.Id);
        Assert.True(facts is not null, code);
        var byDoc = facts!.Lines.ToDictionary(l => l.ReceiptDocumentId);
        Assert.Equal((10m, 10m, 100m), (byDoc[f.R.Doc].QuantityReceived, byDoc[f.R.Doc].QuantityCleared, byDoc[f.R.Doc].AmountCleared));
        Assert.Equal((6m, 0m, 0m), (byDoc[untouched.Doc].QuantityReceived, byDoc[untouched.Doc].QuantityCleared, byDoc[untouched.Doc].AmountCleared));
        var report = await new MasterGrniReadService(Adapter(Resolver, Company.Id, keys, Grni, TestPending), "JOD").OpenItemsAsync(Company.Id, GrniReadScope.Only([byDoc[f.R.Doc].SupplierId]), null, 0, 50);
        Assert.True(report.IsOk, report.Code);
        Assert.Equal([(untouched.Doc, 6m, 60m)], report.Value!.Page.Items.Select(i => (i.ReceiptDocumentId, i.OpenQuantity, i.OpenValue)));   // only the uncleared receipt is an open item
    }

    [PostgresRoleFact]
    public async Task G03_a_failed_clearing_leaves_the_register_unchanged_and_the_read_shows_nothing_cleared()
    {
        await Setup(); var f = await Std();
        var refused = await AppendTx(f, [Row(f, grni: 99.999m)], [Snap(f)]);
        Assert.False(refused.Appended);
        Assert.Equal(0L, await Rows());
        var (facts, code) = await Adapter(Resolver, Company.Id, [(f.R.Doc, 1)], Grni, TestPending).TryReadAsync(Company.Id);
        Assert.True(facts is not null, code);
        Assert.Equal((0m, 0m), (facts!.Lines.Single().QuantityCleared, facts.Lines.Single().AmountCleared));
        Assert.Equal(1, (await Adapter(Resolver, Company.Id, [(f.R.Doc, 1)], Grni, TestPending).TryReadAsync(Company.Id)).Facts!.Lines.Count);   // a second read gives the same single line: no duplicate effect
    }

    [PostgresRoleFact]
    public async Task G04_the_pending_entry_count_and_the_account_identity_have_no_zero_fallback_a_unknown_receipt_refuses()
    {
        await Setup(); var f = await Std();
        Assert.Equal(Master2GrniLedgerFactsReader.PendingEntriesUnknown, (await Adapter(Resolver, Company.Id, [(f.R.Doc, 1)], Grni, null).TryReadAsync(Company.Id)).RefusalCode);   // N-22: the product has no pending source
        Assert.Equal(Master2GrniLedgerFactsReader.PendingEntriesUnknown, (await Adapter(Resolver, Company.Id, [(f.R.Doc, 1)], Grni, (_, _) => Task.FromResult<int?>(null)).TryReadAsync(Company.Id)).RefusalCode);
        Assert.Equal(Master2GrniLedgerFactsReader.AccountNotConfigured, (await Adapter(Resolver, Company.Id, [(f.R.Doc, 1)], null, TestPending).TryReadAsync(Company.Id)).RefusalCode);
        Assert.Equal(Master2GrniLedgerFactsReader.AccountNotInLedger, (await Adapter(Resolver, Company.Id, [(f.R.Doc, 1)], Guid.NewGuid(), TestPending).TryReadAsync(Company.Id)).RefusalCode);
        Assert.Equal(Master2GrniReadAdapter.ReceiptFactMissing, (await Adapter(Resolver, Company.Id, [(f.R.Doc, 1), (Guid.NewGuid(), 1)], Grni, TestPending).TryReadAsync(Company.Id)).RefusalCode);   // an unknown receipt line is never zeroed
    }

    [PostgresRoleFact]
    public async Task G05_company_and_supplier_isolation_no_other_company_fact_and_no_other_supplier_item()
    {
        await Setup(); var f = await Std();
        Assert.True((await AppendTx(f, [Row(f)], [Snap(f)])).Appended);
        var b = await ReadyCompany();
        var resolverB = SinglePrincipalResolver(b);
        // company B holds neither the receipt nor the register row: the same keys read as missing, never as company A's facts
        Assert.Equal(Master2GrniReadAdapter.ReceiptFactMissing, (await Adapter(resolverB, b.Id, [(f.R.Doc, 1)], Guid.NewGuid(), TestPending).TryReadAsync(b.Id)).RefusalCode);
        // supplier isolation: another supplier's scope sees no item and receives no company verdict
        var (facts, _) = await Adapter(Resolver, Company.Id, [(f.R.Doc, 1)], Grni, TestPending).TryReadAsync(Company.Id);
        var service = new MasterGrniReadService(Adapter(Resolver, Company.Id, [(f.R.Doc, 1)], Grni, TestPending), "JOD");
        var other = await service.OpenItemsAsync(Company.Id, GrniReadScope.Only([Guid.NewGuid()]), null, 0, 50);
        Assert.True(other.IsOk, other.Code);
        Assert.Empty(other.Value!.Page.Items);
        Assert.Null(other.Value.Close); Assert.False(other.Value.CloseDisclosed);
        Assert.Equal(ConfigStatus.Forbidden, (await service.OpenItemsAsync(Company.Id, GrniReadScope.None, null, 0, 50)).Status);
        Assert.NotNull(facts);
    }

    [PostgresRoleFact]
    public async Task G06_reading_mutates_no_register_ledger_or_stock_row_and_posts_nothing()
    {
        await Setup(); var f = await Std();
        Assert.True((await AppendTx(f, [Row(f)], [Snap(f)])).Appended);
        var before = await Counts();
        for (var i = 0; i < 3; i++) Assert.True((await Adapter(Resolver, Company.Id, [(f.R.Doc, 1)], Grni, TestPending).TryReadAsync(Company.Id)).Facts is not null);
        _ = await Adapter(Resolver, Company.Id, [(f.R.Doc, 1)], Grni, null).TryReadAsync(Company.Id);   // a refused read writes nothing either
        Assert.Equal(before, await Counts());
    }
}
