using System.Globalization;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CommercialAccounting;
using Hasm.Infrastructure.Companies;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.SystemDatabase;
using Npgsql;
using NpgsqlTypes;
using A = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using IR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.IssueLineRecord;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using JL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalLine;
using PE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentPhysicalEvent;
using PEL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentPhysicalEventLine;
using SD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockDocument;
using SP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockPosting;
using SPL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockPostingLine;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Fixtures of the DATABASE side of Phase 3.13 S4d3-5e (company migration 0051): every statement is DIRECT SQL as the database owner (nobody can bypass the guards), on real posted stock documents and approved commercial documents of a freshly provisioned company.
/// Two outbound lines (2 of the first item at cost 10, 1 of the second at cost 10), so the posting lines have the amounts 20 and 10. Disposable cluster only.
/// </summary>
public abstract class IssueLineRecordSchemaBase : ExecutionTestBase
{
    protected const string Immediate = "SET CONSTRAINTS ALL IMMEDIATE", Fk = "23503";
    protected Guid K, Item2, Unit2, KcAccount;
    protected ChartOfAccountsService Chart = null!;
    private int accounts, stocks;

    protected sealed record Fixture(CommercialDocumentView Doc, Guid Line1, Guid Line2, StockPostingView Stock);

    protected async Task PrepareSchema()
    {
        await PrepareDirect(accounting: true, flag: false, stocked: 100m);
        (Item2, Unit2) = await NewItemAndUnit("DIR2");
        await Stock(Item2, W1, 100m, 1000m);
        Chart = new ChartOfAccountsService(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), new AccountUsageGuard(), new FinancialHistoryGuard(), Clock);
        K = (await Acc.GetAsync(Company.Id)).IssueCounterAccountId!.Value;
    }

    protected async Task<Guid> Make(string type)
    {
        var code = "9" + Interlocked.Increment(ref accounts).ToString("000");
        return Ok(await Chart.CreateAsync(Admin.Id, Company.Id, new AccountInput(code, null, "حساب", "Account " + code, type, null, false, null, null))).Id;
    }

    /// <summary>A new inventory accounting version that sets KC (the flag-on service of the test composition); postings made afterwards use it.</summary>
    protected async Task<Guid> SaveVersionWithKc()
    {
        var on = new InventoryAccountingService(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Clock, new CommercialClearingOptions(true));
        var cfg = await Acc.GetAsync(Company.Id);
        KcAccount = await Make("asset");
        Ok(await on.SaveAsync(Admin.Id, Company.Id, cfg.Version!.VersionNo, new InventoryAccountingInput(cfg.DefaultInventoryAccountId, cfg.ReceiptCounterAccountId, cfg.IssueCounterAccountId, [], "kc", null, null, null, KcAccount)));
        return KcAccount;
    }

    protected async Task<Guid> MappingVersion()
    {
        var svc = new CommercialAccountingService(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), TestRegistry(), Clock);
        var line = new MappingLineInput(CommercialTestType.Name, 1, 0, 2, await Make("revenue"), await Make("asset"), null, null, null, null);
        var d = Ok(await svc.CreateDraftAsync(Admin.Id, Company.Id, new MappingDraftInput("record test", [line])));
        var s = Ok(await svc.SubmitAsync(Admin.Id, Company.Id, d.Id, d.Revision));
        return Ok(await svc.ApproveAsync(Approver.Id, Company.Id, s.Id, s.Revision)).Id;
    }

    protected async Task<StockPostingView> PostedIssue(params (Guid Item, Guid Unit, decimal Qty)[] lines)
    {
        var created = Ok(await StockDocs.CreateAsync(Submitter.Id, Company.Id, new StockDocumentInput((int)StockDocType.Issue, W1, null, Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), $"rec-{Interlocked.Increment(ref stocks)}", null, [.. lines.Select(l => new StockLineInput(l.Item, l.Unit, l.Qty, null))])));
        var submitted = Ok(await StockDocs.SubmitAsync(Submitter.Id, Company.Id, created.Id, created.Revision));
        var approved = Ok(await StockDocs.ApproveAsync(Approver.Id, Company.Id, created.Id, submitted.Revision));
        return Ok(await Posting.PostAsync(Approver.Id, Company.Id, created.Id, approved.Revision, null));
    }

    /// <summary>An approved two-line commercial document (role 1, direct mode, no event) and a posted two-line stock Issue document for it.</summary>
    protected async Task<Fixture> Fix()
    {
        var doc = await Approved(1, 1, (Item, Unit, 2m), (Item2, Unit2, 1m));
        var stock = await PostedIssue((Item, Unit, 2m), (Item2, Unit2, 1m));
        return new Fixture(doc, await LineId(doc.Id, 1), await LineId(doc.Id, 2), stock);
    }

    protected static string N(Guid? g) => g is { } v ? $"'{v}'" : "NULL";
    protected static string D(decimal v) => v.ToString(CultureInfo.InvariantCulture);

    /// <summary>One record row; every argument overrides one default (the consistent K row of the posting line).</summary>
    protected string Rec(Guid ev, int no, Fixture f, int? postingLine = null, Guid? stockDoc = null, bool noJournal = false, bool noHolder = false, Guid? holder = null, bool reclass = false, Guid? mapping = null, decimal? cost = null, decimal? qty = null, string txid = "txid_current()") =>
        $"INSERT INTO {IR.Table} ({IR.EventId}, {IR.EventLineNo}, {IR.StockDocumentId}, {IR.PostingLineNo}, {IR.JournalEntryId}, {IR.HolderAccountId}, {IR.ReclassRequired}, {IR.MappingVersionId}, {IR.IssuedCost}, {IR.ExecutedQuantity}, {IR.RecordedAtUtc}, {IR.TxId}) " +
        $"VALUES ('{ev}', {no}, {N(stockDoc ?? f.Stock.DocumentId)}, {postingLine ?? no}, {(noJournal ? "NULL" : N(f.Stock.JournalEntryId))}, {(noHolder ? "NULL" : N(holder ?? K))}, {(reclass ? "true" : "false")}, {N(mapping)}, {D(cost ?? f.Stock.Lines.OrderBy(l => l.LineNo).ElementAt(no - 1).Amount)}, {D(qty ?? (no == 1 ? 2m : 1m))}, now(), {txid})";

    protected string[] EventSqls(Guid ev, Fixture f) => [EventSql(ev, f.Doc.Id, 1, 1, f.Stock.DocumentId, 2), EventLineSql(ev, 1, f.Line1, "2"), EventLineSql(ev, 2, f.Line2, "1")];

    /// <summary>The event with its two lines in the SAME transaction, then the given statements; the outcome of the whole transaction (rolled back on any refusal).</summary>
    protected Task<(string? State, string Message)> Try(Fixture f, Func<Guid, string[]> records) { var ev = Guid.NewGuid(); return TxAt(System.Data.IsolationLevel.ReadCommitted, [.. EventSqls(ev, f), .. records(ev)]); }

    protected async Task<long> Records() => await Sql<long>($"SELECT count(*) FROM {IR.Table}");
}

/// <summary>The structural guards of migration 0051, one refusal at a time (a refused transaction rolls back, so ONE fixture serves every case), the accepted rows, the append-only rule and the bypass attempts of the class found in the review of PR 417.</summary>
public class IssueLineRecordGuardTests : IssueLineRecordSchemaBase
{
    [PostgresFact]
    public async Task Every_structural_violation_is_refused_and_the_consistent_rows_are_accepted()
    {
        await PrepareSchema();
        var f = await Fix();
        var other = await PostedIssue((Item, Unit, 1m));
        var stranger = await Make("asset");
        var mapping = await MappingVersion();

        // the guard (BEFORE INSERT, P0001): the cost holder, the posting line, the journal, the quantity, the transaction id, the stock document
        Assert.Equal(Guard, (await Try(f, e => [Rec(e, 1, f, holder: stranger), Rec(e, 2, f)])).State);                                       // reclass false, but H is not K
        Assert.Equal(Guard, (await Try(f, e => [Rec(e, 1, f, holder: stranger, reclass: true, mapping: mapping), Rec(e, 2, f)])).State);      // reclass true, H neither K nor KC
        Assert.Equal(Guard, (await Try(f, e => [Rec(e, 1, f, qty: 3m), Rec(e, 2, f)])).State);                                                // not the quantity of the event line
        Assert.Equal(Guard, (await Try(f, e => [Rec(e, 1, f, postingLine: 9), Rec(e, 2, f)])).State);                                         // no such posting line
        Assert.Equal(Guard, (await Try(f, e => [Rec(e, 1, f, noJournal: true, noHolder: true, cost: 0m), Rec(e, 2, f)])).State);             // the posting has a journal, the row says none
        Assert.Equal(Guard, (await Try(f, e => [Rec(e, 1, f, txid: "txid_current() + 1"), Rec(e, 2, f)])).State);                             // a transaction id that is not this transaction
        Assert.Equal(Guard, (await Try(f, e => [Rec(e, 1, f, stockDoc: other.DocumentId), Rec(e, 2, f)])).State);                             // another stock document than the one of the event
        // the table CHECK and the keys (the guard passes first): holder with no journal, reclass without a mapping version, a mapping version without reclass, a negative cost, an unknown mapping version, a duplicate posting line
        Assert.Equal(Check, (await Try(f, e => [Rec(e, 1, f, noHolder: true), Rec(e, 2, f)])).State);
        Assert.Equal(Check, (await Try(f, e => [Rec(e, 1, f, reclass: true), Rec(e, 2, f)])).State);
        Assert.Equal(Check, (await Try(f, e => [Rec(e, 1, f, mapping: mapping), Rec(e, 2, f)])).State);
        Assert.Equal(Check, (await Try(f, e => [Rec(e, 1, f, cost: -1m), Rec(e, 2, f)])).State);
        Assert.Equal(Fk, (await Try(f, e => [Rec(e, 1, f, reclass: true, mapping: Guid.NewGuid()), Rec(e, 2, f)])).State);
        Assert.Equal(Unique, (await Try(f, e => [Rec(e, 1, f), Rec(e, 2, f, postingLine: 1)])).State);
        Assert.Equal(0L, await Records());
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {PE.Table}"));                                                                // every refusal rolled the event back with it

        // the consistent rows (H = K, reclass false, no mapping, cost = the posting line amounts) are accepted
        Assert.Equal((null, ""), await Try(f, e => [Rec(e, 1, f), Rec(e, 2, f)]));
        Assert.Equal(2L, await Records());
        Assert.Equal([20m, 10m], await SqlList<decimal>($"SELECT {IR.IssuedCost} FROM {IR.Table} ORDER BY {IR.PostingLineNo}"));
    }

    /// <summary>The follow-up of the PR 426 review (L-1): the guard clauses that no test pinned (the append-only clause inside the inserting transaction, and the outbound-kind clause).</summary>
    [PostgresFact]
    public async Task A_row_cannot_be_changed_inside_its_own_transaction_and_a_row_on_a_non_outbound_event_is_refused()
    {
        await PrepareSchema();
        var f = await Fix();
        // the append-only clause (TG_OP): an UPDATE and a DELETE INSIDE the inserting transaction (the same-transaction rules alone would let them pass)
        Assert.Equal(Guard, (await Try(f, e => [Rec(e, 1, f), Rec(e, 2, f), $"UPDATE {IR.Table} SET {IR.RecordedAtUtc} = now() WHERE {IR.EventId} = '{e}'"])).State);
        Assert.Equal(Guard, (await Try(f, e => [Rec(e, 1, f), Rec(e, 2, f), $"DELETE FROM {IR.Table} WHERE {IR.EventId} = '{e}'"])).State);
        // the outbound-kind clause: a row on an INBOUND (kind 2) event of the stock document, written in the same transaction as the event
        var ev = Guid.NewGuid();
        var inbound = await TxAt(System.Data.IsolationLevel.ReadCommitted, EventSql(ev, f.Doc.Id, 1, 2, f.Stock.DocumentId, 2), EventLineSql(ev, 1, f.Line1, "2"), EventLineSql(ev, 2, f.Line2, "1"), Rec(ev, 1, f), Rec(ev, 2, f));
        Assert.Equal(Guard, inbound.State);
        Assert.Contains("outbound event", inbound.Message);
        Assert.Equal(0L, await Records());
    }

    [PostgresFact]
    public async Task Recorded_rows_are_append_only_and_every_bypass_attempt_is_refused()
    {
        await PrepareSchema();
        var f = await Fix();
        Guid ev = Guid.NewGuid();
        Assert.Equal((null, ""), await TxAt(System.Data.IsolationLevel.ReadCommitted, [.. EventSqls(ev, f), Rec(ev, 1, f), Rec(ev, 2, f)]));
        var snapshot = await Sql<string>($"SELECT md5(string_agg(r::text, ',' ORDER BY r.{IR.PostingLineNo})) FROM {IR.Table} r");
        // UPDATE, DELETE and TRUNCATE by anybody
        Assert.Equal(Guard, (await Tx($"UPDATE {IR.Table} SET {IR.IssuedCost} = 0")).State);
        Assert.Equal(Guard, (await Tx($"UPDATE {IR.Table} SET {IR.HolderAccountId} = '{await Make("asset")}'")).State);
        Assert.Equal(Guard, (await Tx($"DELETE FROM {IR.Table}")).State);
        Assert.Equal(Guard, (await Tx($"TRUNCATE {IR.Table}")).State);
        // an insert in a LATER transaction (the event was written in an earlier one), even for a free key
        Assert.Equal(Guard, (await Tx(Rec(ev, 1, f))).State);
        // ON CONFLICT: DO NOTHING and DO UPDATE are both refused (the guard fires before the conflict is looked at)
        Assert.Equal(Guard, (await Tx(Rec(ev, 1, f) + " ON CONFLICT DO NOTHING")).State);
        Assert.Equal(Guard, (await Tx(Rec(ev, 1, f) + $" ON CONFLICT ({IR.EventId}, {IR.EventLineNo}) DO UPDATE SET {IR.IssuedCost} = 0")).State);
        // COPY (binary import) of a row in a later transaction
        await using (var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName)))
        {
            await conn.OpenAsync();
            var ex = await Assert.ThrowsAsync<PostgresException>(async () =>
            {
                await using var importer = await conn.BeginBinaryImportAsync($"COPY {IR.Table} ({IR.EventId}, {IR.EventLineNo}, {IR.StockDocumentId}, {IR.PostingLineNo}, {IR.JournalEntryId}, {IR.HolderAccountId}, {IR.ReclassRequired}, {IR.MappingVersionId}, {IR.IssuedCost}, {IR.ExecutedQuantity}, {IR.RecordedAtUtc}) FROM STDIN (FORMAT BINARY)");
                await importer.StartRowAsync();
                await importer.WriteAsync(ev, NpgsqlDbType.Uuid); await importer.WriteAsync(2, NpgsqlDbType.Integer); await importer.WriteAsync(f.Stock.DocumentId, NpgsqlDbType.Uuid); await importer.WriteAsync(2, NpgsqlDbType.Integer);
                await importer.WriteAsync(f.Stock.JournalEntryId!.Value, NpgsqlDbType.Uuid); await importer.WriteAsync(K, NpgsqlDbType.Uuid); await importer.WriteAsync(false, NpgsqlDbType.Boolean); await importer.WriteNullAsync();
                await importer.WriteAsync(10m, NpgsqlDbType.Numeric); await importer.WriteAsync(1m, NpgsqlDbType.Numeric); await importer.WriteAsync(DateTime.UtcNow, NpgsqlDbType.TimestampTz);
                await importer.CompleteAsync();
            });
            Assert.Equal(Guard, ex.SqlState);
        }
        // switching the triggers off is not available to a non-superuser session setting, and session_replication_role cannot be changed by the (non-superuser) test account either
        Assert.Equal("42501", (await Tx("SET session_replication_role = replica")).State);
        Assert.Equal(snapshot, await Sql<string>($"SELECT md5(string_agg(r::text, ',' ORDER BY r.{IR.PostingLineNo})) FROM {IR.Table} r"));
        Assert.Equal(2L, await Records());
    }

    [PostgresFact]
    public async Task The_commit_time_completeness_refuses_an_outbound_line_without_its_record_and_a_later_transaction_cannot_repair_it()
    {
        await PrepareSchema();
        var f = await Fix();
        // an outbound event line of a document that HAS a stock posting needs its record: refused at COMMIT, nothing persists
        var refused = await Try(f, _ => []);
        Assert.Equal(Guard, refused.State);
        Assert.Contains("issue line record", refused.Message);
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {PE.Table}"));
        // SET CONSTRAINTS ALL IMMEDIATE does not escape it, before or after the inserts
        Assert.Equal(Guard, (await Try(f, _ => [Immediate])).State);
        var ev = Guid.NewGuid();
        Assert.Equal(Guard, (await TxAt(System.Data.IsolationLevel.ReadCommitted, [Immediate, .. EventSqls(ev, f)])).State);
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {PE.Table}"));
        // the completeness check judges outbound events whose document has a posting; a stock document with NO posting (the fixtures of the older suites) is not judged
        var plain = await Approved(1, 1, (Item, Unit, 1m));
        var e2 = Guid.NewGuid();
        Assert.Equal((null, ""), await TxAt(System.Data.IsolationLevel.ReadCommitted, EventSql(e2, plain.Id, 1, 1, await StockDoc(), 1), EventLineSql(e2, 1, await LineId(plain.Id, 1), "1")));
        // a line "issued before the migration" (the check switched off for one transaction, as the old build behaved): a LATER transaction cannot give it a record
        var e3 = Guid.NewGuid();
        Assert.Equal((null, ""), await TxAt(System.Data.IsolationLevel.ReadCommitted, [$"ALTER TABLE {PEL.Table} DISABLE TRIGGER {IR.TrComplete}", .. EventSqls(e3, f), Immediate, $"ALTER TABLE {PEL.Table} ENABLE TRIGGER {IR.TrComplete}"]));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {PE.Table} WHERE {PE.StockDocumentId} = '{f.Stock.DocumentId}'"));
        var later = await Tx(Rec(e3, 1, f));
        Assert.Equal(Guard, later.State);
        Assert.Contains("transaction that wrote its physical event", later.Message);
        Assert.Equal(0L, await Records());
        // and the reader reads those lines as issued on the company counter K, with no refusal
        var lines = await ReadingOf(f.Doc.Id);
        Assert.Equal(2, lines.Count);
        Assert.All(lines, l => Assert.Equal((IssueLineSource.IssuedBeforeRecord, true), (l.Reading.Source, l.Reading.IssueOnCompanyK)));
    }

    private async Task<IReadOnlyList<IssueLineRecordReader.Line>> ReadingOf(Guid documentId)
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        return await IssueLineRecordReader.ReadDocumentAsync(conn, null, documentId);
    }

    [PostgresFact]
    public async Task The_consistency_check_judges_only_reclass_required_rows_at_commit()
    {
        await PrepareSchema();
        await SaveVersionWithKc();                                                                                                            // the postings below use the version that names KC
        var mapping = await MappingVersion();
        var f = await Fix();
        // a reclass-required row: its cost is the posting line amount ...
        var wrongCost = await Try(f, e => [Rec(e, 1, f, reclass: true, mapping: mapping, cost: 19m), Rec(e, 2, f, reclass: true, mapping: mapping)]);
        Assert.Equal(Guard, wrongCost.State);
        Assert.Contains("amount of its stock posting line", wrongCost.Message);
        // ... and the cost recorded for the document equals the journal debit on H with no debit elsewhere: H = KC while the journal debits K is refused at COMMIT
        var wrongHolder = await Try(f, e => [Rec(e, 1, f, reclass: true, mapping: mapping, holder: KcAccount), Rec(e, 2, f, reclass: true, mapping: mapping, holder: KcAccount)]);
        Assert.Equal(Guard, wrongHolder.State);
        Assert.Contains("debit of its journal on the cost holder", wrongHolder.Message);
        Assert.Equal(0L, await Records());
        // the consistent pass-through (H = K, journal debits K by the recorded total) is accepted
        Assert.Equal((null, ""), await Try(f, e => [Rec(e, 1, f, reclass: true, mapping: mapping), Rec(e, 2, f, reclass: true, mapping: mapping)]));
        // a row that is NOT reclass-required is never aborted by the consistency check: a different cost (reported by the derived check, not refused)
        var g = await Fix();
        Assert.Equal((null, ""), await Try(g, e => [Rec(e, 1, g, cost: 19m), Rec(e, 2, g, cost: 1m)]));
        Assert.Equal(4L, await Records());
    }

    [PostgresFact]
    public async Task Every_recorded_fact_is_company_scoped_a_second_company_has_its_own_empty_table_and_no_reference_crosses()
    {
        await PrepareSchema();
        var f = await Fix();
        var ev = Guid.NewGuid();
        Assert.Equal((null, ""), await TxAt(System.Data.IsolationLevel.ReadCommitted, [.. EventSqls(ev, f), Rec(ev, 1, f), Rec(ev, 2, f)]));
        var other = await ReadyCompany();
        Assert.NotEqual(Company.PhysicalDatabaseName, other.PhysicalDatabaseName);
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(other.PhysicalDatabaseName));
        await conn.OpenAsync();
        await using (var q = new NpgsqlCommand($"SELECT count(*) FROM {IR.Table}", conn)) Assert.Equal(0L, (long)(await q.ExecuteScalarAsync())!);
        await using var tx = await conn.BeginTransactionAsync();
        var refused = await Assert.ThrowsAsync<PostgresException>(async () =>
        {
            await using var ins = new NpgsqlCommand(Rec(ev, 1, f), conn, tx);                                                                 // the other company holds neither the event nor the stock document
            await ins.ExecuteNonQueryAsync();
        });
        Assert.Contains(refused.SqlState, new[] { Guard, Fk });
        await tx.RollbackAsync();
        Assert.Equal(2L, await Records());
    }
}

/// <summary>
/// The pre-merge DRILL of fact 8 (plan S4d3-5): a POPULATED database at migration 0050 (legacy issue lines with postings and journals, no records) upgrades to 0051 with every old row unchanged and nothing backfilled, a rerun is a no-op with identical checksums, the PREVIOUS
/// build is refused as designed, and the current build then records new lines while the legacy lines stay readable as issued on the company counter K.
/// </summary>
public class IssueLineRecordMigrationDrillTests : IssueLineRecordSchemaBase
{
    private List<MigrationScript>? scripts;
    protected override IReadOnlyList<MigrationScript>? CompanyScripts => scripts ??= [.. MigrationScript.LoadEmbeddedCompany().Where(s => s.Version <= 50)];   // lazy (read during base construction); widened after the migration
    private static IReadOnlyList<MigrationScript> UpTo50 => [.. MigrationScript.LoadEmbeddedCompany().Where(s => s.Version <= 50)];
    private static IReadOnlyList<MigrationScript> UpTo51 => [.. MigrationScript.LoadEmbeddedCompany().Where(s => s.Version <= 51)];   // the build of THIS slice: later migrations (0052) are applied by their own drill

    /// <summary>The runtime-access check of this build requires the table of the migration under test, so it exists as an EMPTY placeholder while the old data is written and is dropped again just before the migration (nothing writes to it).</summary>
    protected override async Task OnCompanyProvisioned(CompanyRecord company)
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(company.PhysicalDatabaseName));
        await conn.OpenAsync();
        foreach (var table in new[] { IR.Table, CompanySchema.AccountingEventRecord.Table, CompanySchema.AccountingEventRecordLine.Table, CompanySchema.RevenueRecognitionRecord.Table, CompanySchema.RevenueRecognitionRecordLine.Table, CompanySchema.ItemLot.Table, CompanySchema.ItemSerial.Table, CompanySchema.TrackingGate.Table, CompanySchema.ItemTrackingLine.Table, CompanySchema.ItemTrackingEntry.Table, CompanySchema.ItemTrackingBalance.Table, CompanySchema.ItemExpiryCorrection.Table, CompanySchema.TrackingSettings.Table, CompanySchema.TrackingReassignment.Table, CompanySchema.TrackingReassignmentLine.Table, CompanySchema.StocktakeTrackingCount.Table, CompanySchema.CashPostingReview.Table, CompanySchema.CashVoucherApproval.Table, CompanySchema.CashVoucherVoid.Table, CompanySchema.CashTransferApproval.Table, CompanySchema.CashTransferVoid.Table, CompanySchema.PurchaseAccountingDraft.Table, CompanySchema.PurchaseAccountingDraftTax.Table, CompanySchema.PurchaseAccountingVersion.Table, CompanySchema.PurchaseAccountingVersionTax.Table, CompanySchema.ReceiptValuation.Table, CompanySchema.SalesDocumentHeader.Table, CompanySchema.AllocationRecord.Table, CompanySchema.Cheque.Table, CompanySchema.ChequeTransition.Table, CompanySchema.ChequePolicyVersion.Table }.Concat(CommercialAccountingTestTables.Since0072))   // the tables of 0052, 0053, 0054, 0056 and 0059 stay as empty placeholders (this drill migrates to 0051 only); only the 0051 table is dropped before the migration
        {
            await using var create = new NpgsqlCommand($"CREATE TABLE {table} ({TrackingGateTestSupport.PlaceholderColumns(table)})", conn);
            await create.ExecuteNonQueryAsync();
        }
    }

    private async Task<string> Digest() => string.Join("|", await Task.WhenAll(new[] { PE.Table, PEL.Table, SP.Table, SPL.Table, JE.Table, JL.Table, SD.Table, CD.Table, A.Table }
        .Select(t => Sql<string>($"SELECT COALESCE(md5(string_agg(r::text, ',' ORDER BY r::text)), '-') FROM {t} r"))));

    [PostgresFact]
    public async Task A_populated_0050_database_upgrades_with_every_old_row_unchanged_the_rerun_is_a_noop_and_the_previous_build_is_refused()
    {
        await PrepareSchema();
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM information_schema.columns WHERE table_name = '{IR.Table}' AND column_name = 'placeholder'"));   // really the pre-0051 schema
        Assert.Equal(50L, await Sql<long>($"SELECT count(*) FROM {SystemSchema.MigrationJournalTable}"));
        // legacy issue lines: an approved document, its posted stock document with journal, and the event with its lines, written by the 0050 build (no records exist)
        var legacy = new List<Fixture>();
        for (var i = 0; i < 2; i++)
        {
            var f = await Fix();
            var ev = Guid.NewGuid();
            Assert.Equal((null, ""), await TxAt(System.Data.IsolationLevel.ReadCommitted, EventSqls(ev, f)));
            legacy.Add(f);
        }
        var before = await Digest();
        var journalsBefore = await Sql<long>($"SELECT count(*) FROM {JE.Table}");
        Assert.Equal((null, ""), await Tx($"DROP TABLE {IR.Table}"));

        var outcome = Assert.Single(await new CompanyMigrator(Options, Registry, UpTo51).MigrateAsync(), o => o.CompanyId == Company.Id);
        Assert.Equal(CompanyMigrationStatus.Migrated, outcome.Status);
        Assert.Equal([51], outcome.Applied);
        scripts!.AddRange(MigrationScript.LoadEmbeddedCompany().Where(s => s.Version == 51));                                                  // the SAME list the resolver holds

        Assert.Equal(before, await Digest());                                                                                                   // every old row is identical
        Assert.Equal(journalsBefore, await Sql<long>($"SELECT count(*) FROM {JE.Table}"));
        Assert.Equal(0L, await Records());                                                                                                      // nothing is backfilled
        Assert.Equal(51L, await Sql<long>($"SELECT count(*) FROM {SystemSchema.MigrationJournalTable}"));
        var checksums = await Sql<string>($"SELECT string_agg(checksum, ',' ORDER BY version) FROM {SystemSchema.MigrationJournalTable}");
        // the legacy lines read as issued on the company counter K
        await using (var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName)))
        {
            await conn.OpenAsync();
            foreach (var f in legacy)
            {
                var lines = await IssueLineRecordReader.ReadDocumentAsync(conn, null, f.Doc.Id);
                Assert.Equal(2, lines.Count);
                Assert.All(lines, l => Assert.Equal((IssueLineSource.IssuedBeforeRecord, true, (Guid?)null), (l.Reading.Source, l.Reading.IssueOnCompanyK, l.Reading.HolderAccountId)));
            }
        }
        // the current build now records a NEW approval, in the same company, while the legacy lines stay without rows
        ComposeDirect([Effect]);
        var inv = await Submitted(lines: [(Item, Unit, 2m, W1)]);
        Ok(await Approve(inv));
        Assert.Equal(1L, await Records());

        // the rerun is a no-op with the same checksums
        var second = Assert.Single(await new CompanyMigrator(Options, Registry, UpTo51).MigrateAsync(), o => o.CompanyId == Company.Id);
        Assert.Equal(CompanyMigrationStatus.UpToDate, second.Status);
        Assert.Empty(second.Applied);
        Assert.Equal(checksums, await Sql<string>($"SELECT string_agg(checksum, ',' ORDER BY version) FROM {SystemSchema.MigrationJournalTable}"));

        // the previous build (it does not know 0051) is refused: the migrator fails closed and changes nothing, the runtime gate answers schema_incompatible
        var older = Assert.Single(await new CompanyMigrator(Options, Registry, UpTo50).MigrateAsync(), o => o.CompanyId == Company.Id);
        Assert.Equal(CompanyMigrationStatus.Failed, older.Status);
        Assert.Equal("migration", older.ErrorCode);
        Assert.Equal(51L, await Sql<long>($"SELECT count(*) FROM {SystemSchema.MigrationJournalTable}"));
        Assert.Equal(ProvisioningState.Ready, (await Registry.GetAsync(Company.Id))!.State);
        var ex = await Assert.ThrowsAsync<CompanyDatabaseException>(() => SinglePrincipalResolver(Company, scripts: UpTo50).OpenAsync(Company.Id));
        Assert.Equal(CompanyDatabaseException.SchemaIncompatible, ex.Code);
    }
}

/// <summary>
/// The pre-lock phase (D-363: slice 5e adds the override account): it runs only for a document that carries a physical role, so these tests use ROLE-1 documents (the test types of the other classes are role 0 and skip it). A role-1 direct invoice records its rows through the
/// full production lock order; the commercial counter KC joins the pre-lock set only with the clearing flag on, and the wait for it happens BEFORE anything is written.
/// </summary>
public class IssueLineRecordPreLockTests : IssueLineRecordSchemaBase
{
    [PostgresFact]
    public async Task A_role_1_direct_invoice_records_its_rows_through_the_full_lock_order_including_the_pre_lock_phase()
    {
        await PrepareSchema();
        ComposeDirect([Effect]);
        var inv = await SubmittedWithRole(1, 1, (Item, Unit, 2m), (Item2, Unit2, 1m));
        Ok(await Approve(inv));
        var rows = await SqlList<decimal>($"SELECT {IR.IssuedCost} FROM {IR.Table} ORDER BY {IR.PostingLineNo}");
        Assert.Equal([20m, 10m], rows);
        Assert.Equal(2L, await Sql<long>($"SELECT count(*) FROM {IR.Table} WHERE {IR.HolderAccountId} = '{K}' AND NOT {IR.ReclassRequired} AND {IR.MappingVersionId} IS NULL"));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    private async Task HoldKcAndApprove(Guid kc, CommercialDocumentView doc, bool expectWait)
    {
        await using var holder = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await holder.OpenAsync();
        await using var htx = await holder.BeginTransactionAsync();
        await using (var lk = new NpgsqlCommand($"SELECT 1 FROM {A.Table} WHERE {A.Id} = @id FOR NO KEY UPDATE", holder, htx)) { lk.Parameters.AddWithValue("id", kc); await lk.ExecuteScalarAsync(); }
        var approval = Task.Run(() => Approve(doc));
        if (!expectWait)
        {
            Ok(await approval.WaitAsync(TimeSpan.FromSeconds(60)));                                                                           // KC is not in the pre-lock set: nothing waits for the hold
            await htx.RollbackAsync();
            return;
        }
        long waiting = 0;
        for (var i = 0; i < 200 && waiting == 0; i++)
        {
            await Task.Delay(50);
            waiting = await Sql<long>("SELECT count(*) FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock' AND pid <> pg_backend_pid()");
        }
        Assert.Equal(1L, waiting);
        Assert.False(approval.IsCompleted);
        // the waiting transaction has not written to the stock document table yet: it waits in the PRE-LOCK, before anything is written
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM pg_locks l JOIN pg_stat_activity a ON a.pid = l.pid WHERE a.wait_event_type = 'Lock' AND l.granted AND l.relation = '{SD.Table}'::regclass AND l.mode = 'RowExclusiveLock'"));
        await htx.RollbackAsync();
        Ok(await approval.WaitAsync(TimeSpan.FromSeconds(60)));
    }

    [PostgresFact]
    public async Task The_commercial_counter_KC_is_locked_by_the_pre_lock_with_the_flag_on_before_anything_is_written_and_never_with_the_flag_off()
    {
        await PrepareSchema();
        var kc = await SaveVersionWithKc();
        var facts = new FixedClearingFacts(new IssueClearingFacts(ClearingShape.Shape1, await Make("expense"), await MappingVersion()));
        var on = new CommercialDirectOutboundEffect(CommercialTestType.Name, new CommercialStockAuthorityCheck(Rbac), StockDocs, Posting, Counter, Clock, new CommercialClearingOptions(true), facts);
        ComposeDirect([on]);
        await HoldKcAndApprove(kc, await SubmittedWithRole(1, 1, (Item, Unit, 1m)), expectWait: true);
        var row = Assert.Single(await SqlList<Guid>($"SELECT {IR.HolderAccountId} FROM {IR.Table}"));
        Assert.Equal(kc, row);                                                                                                                // the issue went to KC (the override)
        // with the flag OFF the same hold on KC delays nothing: KC joins the pre-lock set only with the flag on
        ComposeDirect([Effect]);
        await HoldKcAndApprove(kc, await SubmittedWithRole(1, 1, (Item, Unit, 1m)), expectWait: false);
        Assert.Equal(2L, await Sql<long>($"SELECT count(*) FROM {IR.Table}"));
    }
}
