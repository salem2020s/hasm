using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Purchasing;
using Npgsql;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using JL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalLine;
using SIC = Hasm.Infrastructure.CompanyDatabase.CompanySchema.SupplierInvoiceClearing;
using RV = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReceiptValuation;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// S-2 LOCAL EVIDENCE (real PostgreSQL, company migrations through 0076 installed by the loader; the fixture of the existing 0076 class): the PRODUCTION <see cref="SqlGrniReadSession"/> and <see cref="SqlGrniReadSessionFactory"/> (through the company ADMIN connection of the fixture resolver, S01-S05; the REAL per-company runtime role is exercised by S06 only): the receipt keys it discovers, the composed read through <see cref="Master2GrniReadAdapter"/> (no key list is supplied by the test), snapshot consistency (a posting committed after the first read is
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

    /// <summary>
    /// Q-C15 (review M-1): the production factory and session through the REAL per-company runtime role (RealResolver, the role granted by the provisioner, as the other runtime-role tests do): the session's connection IS that role, the keys and the
    /// composed read work with the role's grants alone, the transaction is READ ONLY at the database and a write attempt through it is refused. Which SQLSTATE a write inside a READ ONLY transaction yields (25006 or 42501) is not asserted
    /// (S04 accepts either); the insufficient_privilege path of the role itself is proven on a plain runtime connection. NOT EXECUTED by the author on the Cloud VM (PostgreSQL policy): LOCAL/Cloud validation required.
    /// </summary>
    [PostgresRoleFact]
    public async Task S06_the_session_through_the_real_runtime_role_reads_with_its_grants_and_refuses_any_write()
    {
        await Setup(); var f = await Std();
        Assert.True((await AppendTx(f, [Row(f)], [Snap(f)])).Appended);
        await new CompanyRuntimeProvisioner(Configured(useRoleAdmin: true), Registry).GrantAsync(Company.Id);
        var role = CompanyRuntimeRole.NameFor(Company.PhysicalDatabaseName);
        var resolver = RealResolver();
        var factory = new SqlGrniReadSessionFactory(resolver, new LedgerReportService(resolver));

        await using (var session = (SqlGrniReadSession)await factory.BeginAsync(Company.Id, default))
        {
            await using (var who = new NpgsqlCommand("SELECT current_user::text", session.Connection)) Assert.Equal(role, (string)(await who.ExecuteScalarAsync())!);
            var keys = await session.ReceiptLineKeysAsync(default);
            Assert.Contains((f.R.Doc, 1), keys);
            var tb = await ((IGrniLedgerReadSession)session).TrialBalanceAsync(Company.Id, Scope(), true, default);
            Assert.Contains(tb.Rows, r => r.AccountId == Grni);
        }

        var report = new LedgerReportService(resolver);
        var adapter = new Master2GrniReadAdapter(factory, new Master2GrniLedgerFactsReader((_, _) => Task.FromResult<Guid?>(Grni), (c, scope, zero, ct) => report.TrialBalanceAsync(c, scope, zero, ct), TestPending));
        var (facts, code) = await adapter.TryReadAsync(Company.Id);
        Assert.True(facts is not null, code);
        Assert.Equal(-100m, facts!.LedgerBalanceCreditPositive);

        await using (var session = (SqlGrniReadSession)await factory.BeginAsync(Company.Id, default))
        {
            await using var w = new NpgsqlCommand($"DELETE FROM {SIC.Table} WHERE false", session.Connection);
            var ex = await Assert.ThrowsAsync<PostgresException>(() => w.ExecuteNonQueryAsync());
            Assert.True(ex.SqlState is "25006" or "42501", ex.SqlState);
        }
        await using var plain = await resolver.OpenAsync(Company.Id);   // not READ ONLY: the role itself has no DELETE on the register
        await using var d = new NpgsqlCommand($"DELETE FROM {SIC.Table} WHERE false", plain);
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, (await Assert.ThrowsAsync<PostgresException>(() => d.ExecuteNonQueryAsync())).SqlState);
        Assert.Equal(1L, await Rows());
    }
    /// <summary>Q-C17 (review record grni-receipt-line-breadth-review-2026-12-17): an APPROVED goods receipt of the given document mode with NO stock posting, NO physical event and NO valuation row (the fixture disarms the 0067 completeness triggers, as for Receipt()).</summary>
    private async Task<Guid> ReceiptWithoutValuation(int mode, params decimal[] quantities)
    {
        var input = new CommercialDocumentInput(PurchaseDocumentTypes.GoodsReceipt, Branch, Supplier, "jod", Day, mode, null, "gr-" + Guid.NewGuid().ToString("N")[..12], [.. quantities.Select(q => new CommercialLineInput(Item, Unit, q, null, null))]);
        var doc = Ok(await PDocs.CreateAsync(Admin.Id, Company.Id, input));
        var header = Ok(await Purchases.SaveHeaderAsync(Admin.Id, Company.Id, doc.Id, 0, new PurchaseHeaderInput(null, null, "sk")));
        Ok(await Purchases.SetPricesAsync(Admin.Id, Company.Id, doc.Id, header.Header!.Revision, Prices([.. quantities.Select((_, i) => (i + 1, 10m, 0m))])));
        var s = Ok(await PDocs.SubmitAsync(Admin.Id, Company.Id, doc.Id, await Rev(doc.Id)));
        return Ok(await PDocs.ApproveAsync(Approver, Company.Id, s.Id, s.Revision)).Id;
    }

    [PostgresRoleFact]
    public async Task S07_an_approved_direct_mode_receipt_without_stock_effect_is_not_listed_and_does_not_refuse_the_read()
    {
        await Setup(); var f = await Std();
        Assert.True((await AppendTx(f, [Row(f)], [Snap(f)])).Appended);
        var skeleton = await ReceiptWithoutValuation(1, 3m, 4m);   // mode 1, no physical event, no valuation row: valid by the approved design (0067 line 173)
        await using (var session = (SqlGrniReadSession)await Factory().BeginAsync(Company.Id, default))
            Assert.DoesNotContain(await session.ReceiptLineKeysAsync(default), k => k.Item1 == skeleton);
        var (facts, code) = await Adapter(Grni).TryReadAsync(Company.Id);
        Assert.True(facts is not null, code);
        Assert.DoesNotContain(facts!.Lines, l => l.ReceiptDocumentId == skeleton);
        Assert.Contains(facts.Lines, l => l.ReceiptDocumentId == f.R.Doc);
    }

    [PostgresRoleFact]
    public async Task S08_an_approved_separate_mode_receipt_with_a_missing_valuation_row_is_listed_and_still_refuses_the_whole_read()
    {
        await Setup(); await Std();
        var missing = await ReceiptWithoutValuation(2, 5m);   // separate mode (2) always needs valuation rows: the predicate keeps it, the adapter refuses
        await using (var session = (SqlGrniReadSession)await Factory().BeginAsync(Company.Id, default))
            Assert.Contains((missing, 1), await session.ReceiptLineKeysAsync(default));
        var (facts, code) = await Adapter(Grni).TryReadAsync(Company.Id);
        Assert.Null(facts);
        Assert.Equal("grni_receipt_fact_missing", code);
    }
    [PostgresRoleFact]
    public async Task S09_an_approved_direct_mode_receipt_that_already_has_valuation_rows_is_listed_by_the_valuation_branch_of_the_predicate()
    {
        await Setup(); await Std();
        var doc = await ReceiptWithoutValuation(1, 3m, 4m);   // mode 1, no physical event: listed ONLY if the valuation-rows branch of the 0067 predicate holds (a mutation down to mode = 2 would drop it and understate GRNI)
        var posting = await StockPosted([3m, 4m], [30m, 40m]);
        for (var i = 0; i < 2; i++)
            await Sql($"INSERT INTO {RV.Table} ({RV.DocumentId}, {RV.LineNo}, {RV.Amount}, {RV.Basis}, {RV.MinorUnits}, {RV.EvidenceCount}, {RV.Evidence}, {RV.StockPostingId}, {RV.PostingLineNo}, {RV.ValuationApprover}, {RV.ApprovedAtUtc}, {RV.TxId}, {RV.ContentHash}) " +
                      $"VALUES ('{doc}', {i + 1}, {F(i == 0 ? 30m : 40m)}, 2, {Minor}, 1, 'Q-C17 S09 evidence', '{posting}', {i + 1}, '{Approver}', now(), txid_current(), repeat('0', 64))");
        await using var session = (SqlGrniReadSession)await Factory().BeginAsync(Company.Id, default);
        var keys = await session.ReceiptLineKeysAsync(default);
        Assert.Contains((doc, 1), keys);
        Assert.Contains((doc, 2), keys);
    }
}
