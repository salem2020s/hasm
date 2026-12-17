using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Purchasing;
using Npgsql;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using JL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalLine;
using SIC = Hasm.Infrastructure.CompanyDatabase.CompanySchema.SupplierInvoiceClearing;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// S-2 LOCAL EVIDENCE (real PostgreSQL, company migrations through 0076 installed by the loader; the fixture of the existing 0076 class): the PRODUCTION <see cref="SqlGrniReadSession"/> and <see cref="SqlGrniReadSessionFactory"/> under
/// the real per-company runtime role: the receipt keys it discovers, the composed read through <see cref="Master2GrniReadAdapter"/> (no key list is supplied by the test), snapshot consistency (a posting committed after the first read is
/// invisible inside the session and visible to a new one), read-only and REPEATABLE READ at the database, company equality, and disposal (rollback, no commit). The pending-entry count stays the labelled N-22 test delegate. Nothing is registered or wired.
/// </summary>
public class SqlGrniReadSessionPgTests : MasterSupplierClearingFixtureBase
{
    private static readonly GrniPendingEntriesRead TestPending = (_, _) => Task.FromResult<int?>(0);   // LABELLED TEST DELEGATE (N-22)
    private static readonly DateOnly Epoch = new(1900, 1, 1);

    private SqlGrniReadSessionFactory Factory() => new(Resolver, new LedgerReportService(Resolver));

    private Master2GrniReadAdapter Adapter(Guid? account)
    {
        var report = new LedgerReportService(Resolver);
        return new Master2GrniReadAdapter(Factory(), new Master2GrniLedgerFactsReader((_, _) => Task.FromResult(account), (c, scope, zero, ct) => report.TrialBalanceAsync(c, scope, zero, ct), TestPending));
    }

    private static decimal Closing(TrialBalanceView v, Guid account) => v.Rows.Single(r => r.AccountId == account).ClosingBalance;
    private static ReportScope Scope() => new(Epoch, new DateOnly(2100, 1, 1), null, null, null);

    [PostgresRoleFact]
    public async Task S01_the_session_lists_exactly_the_lines_of_approved_goods_receipts_in_order_and_no_invoice_line()
    {
        await Setup(); var f = await Std();
        var other = await Receipt((6m, 60m), (4m, 40m));
        await using var session = (SqlGrniReadSession)await Factory().BeginAsync(Company.Id, default);
        var keys = await session.ReceiptLineKeysAsync(default);
        var expected = new List<(Guid, int)> { (f.R.Doc, 1), (other.Doc, 1), (other.Doc, 2) };
        Assert.Equal(expected.OrderBy(k => k.Item1).ThenBy(k => k.Item2).ToList(), keys.ToList());   // the invoice lines (another document type) are not listed
    }

    [PostgresRoleFact]
    public async Task S02_the_composed_read_over_the_real_session_equals_the_stored_register_and_ledger_facts_with_no_key_list_supplied()
    {
        await Setup(); var f = await Std();
        Assert.True((await AppendTx(f, [Row(f)], [Snap(f)])).Appended);
        var untouched = await Receipt((6m, 60m));
        var (facts, code) = await Adapter(Grni).TryReadAsync(Company.Id);
        Assert.True(facts is not null, code);
        var byDoc = facts!.Lines.ToDictionary(l => l.ReceiptDocumentId);
        Assert.Equal(2, byDoc.Count);
        Assert.Equal((10m, 100m, 10m, 100m), (byDoc[f.R.Doc].QuantityReceived, byDoc[f.R.Doc].RetainedValuation, byDoc[f.R.Doc].QuantityCleared, byDoc[f.R.Doc].AmountCleared));
        Assert.Equal((6m, 60m, 0m, 0m), (byDoc[untouched.Doc].QuantityReceived, byDoc[untouched.Doc].RetainedValuation, byDoc[untouched.Doc].QuantityCleared, byDoc[untouched.Doc].AmountCleared));
        Assert.Equal(await Sql<decimal>($"SELECT coalesce(sum(l.{JL.BaseCredit} - l.{JL.BaseDebit}), 0) FROM {JL.Table} l JOIN {JE.Table} e ON e.{JE.Id} = l.{JL.Entry} WHERE l.{JL.Account} = '{Grni}' AND e.{JE.Status} IN (4, 5)"), facts.LedgerBalanceCreditPositive);
        Assert.Equal(-100m, facts.LedgerBalanceCreditPositive);   // the fixture journal debited GRNI 100
        Assert.Equal(1L, await Rows());   // read only: the register is unchanged
    }

    [PostgresRoleFact]
    public async Task S03_a_posting_committed_after_the_first_read_is_invisible_inside_the_session_and_visible_to_a_new_one()
    {
        await Setup(); await Std();
        var r2 = await Receipt((4m, 40m));
        var second = await Invoice(2, (4m, 10m, [(r2.Doc, 1, 4m)]));   // a second, unposted invoice: its journal is posted AFTER the first read
        await using var session = await Factory().BeginAsync(Company.Id, default);
        var ledgerSession = (IGrniLedgerReadSession)session;
        await ledgerSession.ReceiptLineKeysAsync(default);   // the first query takes the snapshot
        var before = Closing(await ledgerSession.TrialBalanceAsync(Company.Id, Scope(), true, default), Grni);
        await Je(second, 40m);   // a new posted journal entry, committed on another connection
        Assert.Equal(before, Closing(await ledgerSession.TrialBalanceAsync(Company.Id, Scope(), true, default), Grni));
        await using var fresh = (IGrniLedgerReadSession)await Factory().BeginAsync(Company.Id, default);
        Assert.Equal(before + 40m, Closing(await fresh.TrialBalanceAsync(Company.Id, Scope(), true, default), Grni));   // debit 40 on a debit-nature GRNI line moves the closing balance by 40
    }

    [PostgresRoleFact]
    public async Task S04_the_session_runs_repeatable_read_and_read_only_and_the_database_refuses_any_write_through_it()
    {
        await Setup(); var f = await Std();
        var before = (await Rows(), await Sql<long>($"SELECT count(*) FROM {JE.Table}"));
        await using (var session = (SqlGrniReadSession)await Factory().BeginAsync(Company.Id, default))
        {
            await session.ReceiptLineKeysAsync(default);
            async Task<string> Show(string setting) { await using var c = new NpgsqlCommand("SHOW " + setting, session.Connection); return (string)(await c.ExecuteScalarAsync())!; }
            Assert.Equal(("repeatable read", "on"), (await Show("transaction_isolation"), await Show("transaction_read_only")));
        }
        foreach (var write in new[] { $"DELETE FROM {SIC.Table} WHERE false", $"UPDATE {JE.Table} SET {JE.Status} = {JE.Status} WHERE false" })
        {
            await using var session = (SqlGrniReadSession)await Factory().BeginAsync(Company.Id, default);   // a failed statement aborts the transaction: one statement per session
            await using var c = new NpgsqlCommand(write, session.Connection);
            var ex = await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteNonQueryAsync());
            Assert.True(ex.SqlState is "25006" or "42501", $"{write}: {ex.SqlState}");   // read_only_sql_transaction, or insufficient_privilege for the runtime role
        }
        Assert.Equal(before, (await Rows(), await Sql<long>($"SELECT count(*) FROM {JE.Table}")));
        Assert.True(f.Inv != Guid.Empty);
    }

    [PostgresRoleFact]
    public async Task S05_another_company_is_refused_and_a_disposed_session_is_closed_rolled_back_and_unusable()
    {
        await Setup(); await Std();
        var session = (SqlGrniReadSession)await Factory().BeginAsync(Company.Id, default);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => session.TrialBalanceAsync(Guid.NewGuid(), Scope(), true, default));
        Assert.Equal(SqlGrniReadSession.CompanyMismatch, ex.Message);
        await Assert.ThrowsAsync<ArgumentException>(() => Factory().BeginAsync(Guid.Empty, default));
        var connection = session.Connection;
        await session.DisposeAsync();
        await session.DisposeAsync();   // idempotent
        Assert.Equal(System.Data.ConnectionState.Closed, connection.State);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => session.ReceiptLineKeysAsync(default));
        await Assert.ThrowsAsync<ObjectDisposedException>(() => session.TrialBalanceAsync(Company.Id, Scope(), true, default));
    }
}
