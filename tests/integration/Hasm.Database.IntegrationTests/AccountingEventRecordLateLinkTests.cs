using System.Data;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.Companies;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.SystemDatabase;
using Npgsql;
using AER = Hasm.Infrastructure.CompanyDatabase.CompanySchema.AccountingEventRecord;
using AERL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.AccountingEventRecordLine;
using A = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using DL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentLink;
using IR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.IssueLineRecord;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using JL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalLine;
using LL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.LateLinkGuard;
using PE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentPhysicalEvent;
using PEL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentPhysicalEventLine;
using SD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockDocument;
using SP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockPosting;
using SPL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockPostingLine;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// The late-link guard (company migration 0052, the ONLY new trigger on a legacy table): the ACCEPT TABLE (every legacy link of kinds 1 to 4 and every invoice of invoice-based, direct or separate mode that has no live record and no live revenue journal is accepted)
/// and the refusals (clause 1: a live accounting event record, clause 2: a live revenue journal on a separate-mode invoice), each in THREE trigger firing orders (the default one, this trigger renamed to fire first and renamed to fire last: the result never depends on the order),
/// and the concurrency with the record write (the document row lock serialises them). Disposable cluster only.
/// </summary>
public class LateLinkGuardTests : AccountingEventBase
{
    private const string First = "r_00000000", Last = "r_ffffffff";

    /// <summary>The link in its own transaction, optionally after renaming the guard trigger (a rename is transactional DDL), ALWAYS rolled back: the result is the verdict only.</summary>
    private async Task<(string? State, string Message)> Probe(string linkSql, string? renameTo)
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        try
        {
            if (renameTo is not null) { await using var rn = new NpgsqlCommand($"ALTER TRIGGER {LL.TrGuard} ON {DL.Table} RENAME TO {renameTo}", conn, tx); await rn.ExecuteNonQueryAsync(); }
            await using var ins = new NpgsqlCommand(linkSql, conn, tx);
            await ins.ExecuteNonQueryAsync();
            return (null, "");
        }
        catch (PostgresException ex) { return (ex.SqlState, ex.MessageText); }
        finally { await tx.RollbackAsync(); }
    }

    private async Task Accepted(string what, string linkSql)
    {
        foreach (var order in new string?[] { null, First, Last }) Assert.True((await Probe(linkSql, order)) == (null, ""), $"{what} must be accepted (trigger order {order ?? "default"}): {(await Probe(linkSql, order)).Message}");
    }

    private async Task Refused(string what, string linkSql, string message)
    {
        foreach (var order in new string?[] { null, First, Last })
        {
            var r = await Probe(linkSql, order);
            Assert.True(r.State == Guard && r.Message.Contains(message), $"{what} must be refused with '{message}' (trigger order {order ?? "default"}): {r.State} {r.Message}");
        }
    }

    private string Ln(CommercialDocumentView from, int fromLine, CommercialDocumentView to, int toLine, int kind, string qty, Guid fromLineId, Guid toLineId) => LinkSql(from.Id, fromLineId, to.Id, toLineId, kind, qty);

    /// <summary>Plants a journal under the revenue key of a document (Dr receivable / Cr revenue by 5): the effect S4d-4 writes in the test compositions only.</summary>
    private async Task<Guid> RevenueJournal(Guid document)
    {
        var receivable = await Make("asset");
        var revenue = await Make("revenue");
        return Ok(await Journal.CreateAutomaticAsync(Admin.Id, Company.Id, new AutomaticJournalInput($"commdoc:{document:D}:accounting:revenue", new JournalInput(Day, "planted", Branch,
            [new JournalLineInput(receivable, null, "jod", 5m, null, Branch, null, null, null), new JournalLineInput(revenue, null, "jod", null, 5m, Branch, null, null, null)], null)), false)).Header.Id;
    }

    /// <summary>A two-line separate-mode invoice covered by a delivery that issued (a shape-2 pair with the link of line 1 only); the candidate is the link of line 2.</summary>
    private async Task<(Shape2 Pair, CommercialDocumentView Invoice, string Candidate)> TwoLine()
    {
        var doc = await Approved(2, 2, (Item, Unit, 2m), (Item2, Unit2, 1m));
        var stock = await PostedIssue((Item, Unit, 2m), (Item2, Unit2, 1m));
        var delivery = new Fixture(doc, await LineId(doc.Id, 1), await LineId(doc.Id, 2), stock);
        var ev = await Issued(delivery);
        var invoice = await Approved(2, 1, (Item, Unit, 2m), (Item2, Unit2, 1m));
        var link = Guid.NewGuid();
        Assert.Equal((null, ""), await Rc(LinkSqlWithId(link, doc.Id, delivery.Line1, invoice.Id, await LineId(invoice.Id, 1), 2, "2")));
        var candidate = LinkSql(doc.Id, delivery.Line2, invoice.Id, await LineId(invoice.Id, 2), 2, "1");
        return (new Shape2(delivery, ev, invoice, link), invoice, candidate);
    }

    [PostgresFact]
    public async Task The_accept_table_every_legacy_link_kind_and_every_invoice_without_a_live_record_or_revenue_journal_is_accepted_in_every_trigger_order()
    {
        await PrepareEvent();
        // role 0 (legacy) documents: kinds 1, 2 and 4 between an order and its follow-ups
        var order = await Approved(1, 0, (Item, Unit, 10m));
        var order2 = await Approved(1, 0, (Item, Unit, 10m));
        var legacyInvoice = await Approved(1, 0, (Item, Unit, 10m));
        async Task<Guid> L1(CommercialDocumentView d) => await LineId(d.Id, 1);
        await Accepted("kind 1, order to order (legacy)", LinkSql(order.Id, await L1(order), order2.Id, await L1(order2), 1, "1"));
        await Accepted("kind 2, order to a role 0 invoice (invoice-based legacy)", LinkSql(order.Id, await L1(order), legacyInvoice.Id, await L1(legacyInvoice), 2, "1"));
        await Accepted("kind 4, amendment between role 0 documents", LinkSql(order.Id, await L1(order), order2.Id, await L1(order2), 4, "1"));
        // an executing delivery: kind 1 from an order, kind 2 into a separate-mode invoice (executed quantity from its event), kind 3 into a return document
        var delivery = await Approved(2, 2, (Item, Unit, 10m));
        var direct = await Approved(1, 1, (Item, Unit, 10m));
        var separate = await Approved(2, 1, (Item, Unit, 10m));
        var returnDoc = await Approved(1, 3, (Item, Unit, 10m));
        await Execute(delivery);
        await Accepted("kind 1, order to a delivery", LinkSql(order.Id, await L1(order), delivery.Id, await L1(delivery), 1, "1"));
        await Accepted("kind 2, order to a direct-mode invoice", LinkSql(order.Id, await L1(order), direct.Id, await L1(direct), 2, "1"));
        await Accepted("kind 2, delivery to a separate-mode invoice with no revenue journal", LinkSql(delivery.Id, await L1(delivery), separate.Id, await L1(separate), 2, "1"));
        await Accepted("kind 3, delivery to a return document", LinkSql(delivery.Id, await L1(delivery), returnDoc.Id, await L1(returnDoc), 3, "1"));
        // a CANCELLED revenue journal frees the key: the separate-mode invoice accepts links again; a LIVE revenue journal on a DIRECT-mode invoice is not clause 2 (it judges the separate mode only)
        var cancelled = await RevenueJournal(separate.Id);
        await CancelJournal(cancelled);
        await Accepted("kind 2 into a separate-mode invoice whose revenue journal is cancelled", LinkSql(delivery.Id, await L1(delivery), separate.Id, await L1(separate), 2, "1"));
        await RevenueJournal(direct.Id);
        await Accepted("kind 2 into a direct-mode invoice with a live revenue journal", LinkSql(order.Id, await L1(order), direct.Id, await L1(direct), 2, "1"));
        // a record whose journal is CANCELLED is not live: clause 1 does not apply (the cancelled attempt is history)
        var (pair, invoice, candidate) = await TwoLine();
        var j = await NewJournal(pair.Invoice.Id, 20m);
        Assert.Equal((null, ""), await Rc(Head(pair.Invoice.Id, 1, j), Line(pair.Invoice.Id, 1, 1, pair.DeliveryEvent, 1, pair.Link, 2m, 20m)));
        await CancelJournal(j);
        await Accepted("kind 2 into an invoice whose only record is cancelled", candidate);
        // a kind-2 link from a delivery of a second pair into an invoice that has NO record at all (and no revenue journal) is accepted, as before the migration
        var (pair2, _, candidate2) = await TwoLine();
        await Accepted("kind 2 into a separate-mode invoice with links but no record", candidate2);
        Assert.NotEqual(pair.Invoice.Id, pair2.Invoice.Id);
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {DL.Table} WHERE {DL.Quantity} = 1 AND {DL.Kind} = 4"));   // every probe was rolled back
    }

    [PostgresFact]
    public async Task Clause_1_a_live_record_and_clause_2_a_live_revenue_journal_on_a_separate_mode_invoice_refuse_every_invoice_link_in_every_trigger_order()
    {
        await PrepareEvent();
        // clause 1: the record's journal Draft, Posted and Reversed are all live (not cancelled); only a cancelled journal frees the invoice
        var (pair, _, candidate) = await TwoLine();
        var j = await NewJournal(pair.Invoice.Id, 20m);
        Assert.Equal((null, ""), await Rc(Head(pair.Invoice.Id, 1, j), Line(pair.Invoice.Id, 1, 1, pair.DeliveryEvent, 1, pair.Link, 2m, 20m)));
        await Accepted("kind 1 and 3 and 4 links never judged: kind 1 into the same invoice", LinkSql(pair.Delivery.Doc.Id, pair.Delivery.Line1, pair.Invoice.Id, await LineId(pair.Invoice.Id, 1), 1, "1"));
        await Refused("a link into an invoice with a live Draft record", candidate, "after the cost of goods sold reclassification");
        await PostJournal(j);
        await Refused("a link into an invoice with a live Posted record", candidate, "after the cost of goods sold reclassification");
        var (pair3, _, candidate3) = await TwoLine();
        var j3 = await NewJournal(pair3.Invoice.Id, 20m);
        Assert.Equal((null, ""), await Rc(Head(pair3.Invoice.Id, 1, j3), Line(pair3.Invoice.Id, 1, 1, pair3.DeliveryEvent, 1, pair3.Link, 2m, 20m)));
        await ReverseJournal(j3);
        await Refused("a link into an invoice with a Reversed record", candidate3, "after the cost of goods sold reclassification");
        // clause 2: a separate-mode invoice with a non-cancelled revenue journal (Draft, Posted, Reversed)
        var (p4, _, c4) = await TwoLine();
        var r4 = await RevenueJournal(p4.Invoice.Id);
        await Refused("a link into a separate-mode invoice with a Draft revenue journal", c4, "revenue is already posted");
        await PostJournal(r4);
        await Refused("a link into a separate-mode invoice with a Posted revenue journal", c4, "revenue is already posted");
        var (p5, _, c5) = await TwoLine();
        var r5 = await RevenueJournal(p5.Invoice.Id);
        await ReverseJournal(r5);
        await Refused("a link into a separate-mode invoice with a Reversed revenue journal", c5, "revenue is already posted");
        // the real insert (not a probe) is refused and leaves nothing: one link only
        Assert.Equal(Guard, (await Rc(candidate)).State);
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {DL.Table} WHERE {DL.ToDocumentId} = '{pair.Invoice.Id}' AND {DL.Kind} = 2"));
    }

    [PostgresFact]
    public async Task A_link_inserted_concurrently_with_the_record_waits_on_the_document_row_lock_and_is_refused_when_the_record_wins_and_never_both_unattributed()
    {
        await PrepareEvent();
        var (pair, _, candidate) = await TwoLine();
        var j = await NewJournal(pair.Invoice.Id, 20m);
        // the RECORD first (its guard holds the invoice row FOR UPDATE until commit): the link waits, then is refused
        await using (var t1 = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName)))
        {
            await t1.OpenAsync();
            await using var tx1 = await t1.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            foreach (var sql in new[] { Head(pair.Invoice.Id, 1, j), Line(pair.Invoice.Id, 1, 1, pair.DeliveryEvent, 1, pair.Link, 2m, 20m) }) { await using var c = new NpgsqlCommand(sql, t1, tx1); await c.ExecuteNonQueryAsync(); }
            var link = Task.Run(() => Rc(candidate));
            await Task.Delay(700);
            Assert.False(link.IsCompleted);                                                                                                    // the link waits for the document row lock
            await tx1.CommitAsync();
            var refused = await link.WaitAsync(TimeSpan.FromSeconds(30));
            Assert.Equal(Guard, refused.State);
            Assert.Contains("after the cost of goods sold reclassification", refused.Message);
        }
        Assert.Equal((1L, 1L), (await Headers(), await Sql<long>($"SELECT count(*) FROM {DL.Table} WHERE {DL.ToDocumentId} = '{pair.Invoice.Id}' AND {DL.Kind} = 2")));
        // the LINK first (it holds the document rows FOR SHARE until commit): the record's guard waits for it; when the link has committed the record is written AFTER it, so a writer that reads the links after its own lock sees it (slice 5h: the invoice approval holds the document row from its first update)
        var (p2, _, c2) = await TwoLine();
        var j2 = await NewJournal(p2.Invoice.Id, 20m);
        await using (var t2 = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName)))
        {
            await t2.OpenAsync();
            await using var tx2 = await t2.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            await using (var c = new NpgsqlCommand(c2, t2, tx2)) await c.ExecuteNonQueryAsync();
            var record = Task.Run(() => Rc(Head(p2.Invoice.Id, 1, j2), Line(p2.Invoice.Id, 1, 1, p2.DeliveryEvent, 1, p2.Link, 2m, 20m)));
            await Task.Delay(700);
            Assert.False(record.IsCompleted);                                                                                                  // the record's attempt guard waits for the document row lock
            await tx2.CommitAsync();
            Assert.Equal((null, ""), await record.WaitAsync(TimeSpan.FromSeconds(30)));
        }
        Assert.Equal(2L, await Sql<long>($"SELECT count(*) FROM {DL.Table} WHERE {DL.ToDocumentId} = '{p2.Invoice.Id}' AND {DL.Kind} = 2"));
        // and a second late link after that record is refused
        Assert.Equal(Guard, (await Rc(LinkSql(p2.Delivery.Doc.Id, p2.Delivery.Line1, p2.Invoice.Id, await LineId(p2.Invoice.Id, 2), 2, "1"))).State);
    }
}

/// <summary>
/// The pre-merge DRILL of fact 8 (plan S4d3-5): a POPULATED database at migration 0051 (issue lines with their records, links, reclassification-key journals, no event record) upgrades to 0052 with every old row unchanged and nothing backfilled, a rerun is a
/// no-op with identical checksums, the PREVIOUS build is refused as designed, and the current build then writes a record for a legacy issue and accepts the legacy links as before.
/// </summary>
public class AccountingEventRecordMigrationDrillTests : AccountingEventBase
{
    private List<MigrationScript>? scripts;
    protected override IReadOnlyList<MigrationScript>? CompanyScripts => scripts ??= [.. MigrationScript.LoadEmbeddedCompany().Where(s => s.Version <= 51)];   // lazy (read during base construction); widened after the migration
    private static IReadOnlyList<MigrationScript> UpTo52 => [.. MigrationScript.LoadEmbeddedCompany().Where(s => s.Version <= 52)];   // the build of THIS slice: later migrations (0053) are applied by their own drill
    private static IReadOnlyList<MigrationScript> UpTo51 => [.. MigrationScript.LoadEmbeddedCompany().Where(s => s.Version <= 51)];

    /// <summary>The runtime-access check of this build requires the tables of the migration under test, so they exist as EMPTY placeholders while the old data is written and are dropped again just before the migration (nothing writes to them).</summary>
    protected override async Task OnCompanyProvisioned(CompanyRecord company)
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(company.PhysicalDatabaseName));
        await conn.OpenAsync();
        foreach (var table in new[] { AER.Table, AERL.Table, CompanySchema.RevenueRecognitionRecord.Table, CompanySchema.RevenueRecognitionRecordLine.Table, CompanySchema.ItemLot.Table, CompanySchema.ItemSerial.Table, CompanySchema.TrackingGate.Table, CompanySchema.ItemTrackingLine.Table, CompanySchema.ItemTrackingEntry.Table, CompanySchema.ItemTrackingBalance.Table, CompanySchema.ItemExpiryCorrection.Table, CompanySchema.TrackingSettings.Table, CompanySchema.TrackingReassignment.Table, CompanySchema.TrackingReassignmentLine.Table, CompanySchema.StocktakeTrackingCount.Table, CompanySchema.CashPostingReview.Table, CompanySchema.CashVoucherApproval.Table, CompanySchema.CashVoucherVoid.Table, CompanySchema.CashTransferApproval.Table, CompanySchema.CashTransferVoid.Table, CompanySchema.PurchaseAccountingDraft.Table, CompanySchema.PurchaseAccountingDraftTax.Table, CompanySchema.PurchaseAccountingVersion.Table, CompanySchema.PurchaseAccountingVersionTax.Table, CompanySchema.ReceiptValuation.Table, CompanySchema.SalesDocumentHeader.Table, CompanySchema.AllocationRecord.Table, CompanySchema.Cheque.Table, CompanySchema.ChequeTransition.Table, CompanySchema.ChequePolicyVersion.Table }.Concat(CommercialAccountingTestTables.Since0072))   // the tables of 0053, 0054, 0056 and 0059 stay as placeholders: this drill migrates to 0052 only
        {
            await using var create = new NpgsqlCommand($"CREATE TABLE {table} ({TrackingGateTestSupport.PlaceholderColumns(table)})", conn);
            await create.ExecuteNonQueryAsync();
        }
    }

    private async Task<string> Digest() => string.Join("|", await Task.WhenAll(new[] { PE.Table, PEL.Table, SP.Table, SPL.Table, JE.Table, JL.Table, SD.Table, CD.Table, A.Table, IR.Table, DL.Table }
        .Select(t => Sql<string>($"SELECT COALESCE(md5(string_agg(r::text, ',' ORDER BY r::text)), '-') FROM {t} r"))));

    [PostgresFact]
    public async Task A_populated_0051_database_upgrades_with_every_old_row_unchanged_the_rerun_is_a_noop_and_the_previous_build_is_refused()
    {
        await PrepareEvent();
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM information_schema.columns WHERE table_name = '{AER.Table}' AND column_name = 'placeholder'"));   // really the pre-0052 schema
        Assert.Equal(51L, await Sql<long>($"SELECT count(*) FROM {SystemSchema.MigrationJournalTable}"));
        // legacy data written by the 0051 build: issued documents with records, a delivery/invoice pair with its Invoices link, reclassification-key journals, one of them cancelled
        var f = await Fix();
        var ev = await Issued(f);
        var j = await NewJournal(f.Doc.Id);
        var g = await Fix();
        await Issued(g);
        var jg = await NewJournal(g.Doc.Id);
        await CancelJournal(jg);
        var pair = await MakeShape2();
        var before = await Digest();
        var journalsBefore = await Sql<long>($"SELECT count(*) FROM {JE.Table}");
        var linksBefore = await Sql<long>($"SELECT count(*) FROM {DL.Table}");
        Assert.Equal((null, ""), await Tx($"DROP TABLE {AER.Table}", $"DROP TABLE {AERL.Table}"));

        var outcome = Assert.Single(await new CompanyMigrator(Options, Registry, UpTo52).MigrateAsync(), o => o.CompanyId == Company.Id);
        Assert.Equal(CompanyMigrationStatus.Migrated, outcome.Status);
        Assert.Equal([52], outcome.Applied);
        scripts!.AddRange(MigrationScript.LoadEmbeddedCompany().Where(s => s.Version == 52));                                                  // the SAME list the resolver holds

        Assert.Equal(before, await Digest());                                                                                                   // every old row is identical
        Assert.Equal((journalsBefore, linksBefore), (await Sql<long>($"SELECT count(*) FROM {JE.Table}"), await Sql<long>($"SELECT count(*) FROM {DL.Table}")));
        Assert.Equal((0L, 0L), (await Headers(), await Lines()));                                                                               // nothing is backfilled
        Assert.Equal(52L, await Sql<long>($"SELECT count(*) FROM {SystemSchema.MigrationJournalTable}"));
        var checksums = await Sql<string>($"SELECT string_agg(checksum, ',' ORDER BY version) FROM {SystemSchema.MigrationJournalTable}");

        // the new build on the old data: the Invoices link of the pair is the legacy shape and was accepted before; a record for a legacy issue is writable and a legacy link is still accepted
        Assert.Equal((null, ""), await Rc(Std(f, ev, j)));
        Assert.Equal((null, ""), await Rc(LinkSql(pair.Delivery.Doc.Id, pair.Delivery.Line1, pair.Invoice.Id, await LineId(pair.Invoice.Id, 1), 1, "1")));   // an old-style kind-1 link is still accepted

        // the rerun is a no-op with the same checksums
        var second = Assert.Single(await new CompanyMigrator(Options, Registry, UpTo52).MigrateAsync(), o => o.CompanyId == Company.Id);
        Assert.Equal(CompanyMigrationStatus.UpToDate, second.Status);
        Assert.Empty(second.Applied);
        Assert.Equal(checksums, await Sql<string>($"SELECT string_agg(checksum, ',' ORDER BY version) FROM {SystemSchema.MigrationJournalTable}"));

        // the previous build (it does not know 0052) is refused: the migrator fails closed and changes nothing, the runtime gate answers schema_incompatible
        var older = Assert.Single(await new CompanyMigrator(Options, Registry, UpTo51).MigrateAsync(), o => o.CompanyId == Company.Id);
        Assert.Equal(CompanyMigrationStatus.Failed, older.Status);
        Assert.Equal("migration", older.ErrorCode);
        Assert.Equal(52L, await Sql<long>($"SELECT count(*) FROM {SystemSchema.MigrationJournalTable}"));
        Assert.Equal(ProvisioningState.Ready, (await Registry.GetAsync(Company.Id))!.State);
        var ex = await Assert.ThrowsAsync<CompanyDatabaseException>(() => SinglePrincipalResolver(Company, scripts: UpTo51).OpenAsync(Company.Id));
        Assert.Equal(CompanyDatabaseException.SchemaIncompatible, ex.Code);
    }
}
