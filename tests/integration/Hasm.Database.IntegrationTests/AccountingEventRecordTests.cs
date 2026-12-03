using System.Data;
using System.Globalization;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Companies;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.SystemDatabase;
using Npgsql;
using NpgsqlTypes;
using AER = Hasm.Infrastructure.CompanyDatabase.CompanySchema.AccountingEventRecord;
using AERL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.AccountingEventRecordLine;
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
using A = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Fixtures of the DATABASE side of Phase 3.13 S4d3-5g (company migration 0052: the accounting event record with its attempts, and the late-link guard): every statement is DIRECT SQL as the database owner (nobody can bypass the guards), on real posted
/// stock documents, real issue line records (migration 0051) and real reclassification journals (automatic journals under the event key, written through the journal service) of a freshly provisioned company. NOTHING in the application writes the record yet.
/// The issued lines are the two of the 0051 fixture: 2 of the first item at cost 10 and 1 of the second at cost 10, so the reclassification journal moves 30 (20 and 10). Disposable cluster only.
/// </summary>
public abstract class AccountingEventBase : IssueLineRecordSchemaBase
{
    protected Guid C, Mapping;
    private int posters;

    protected async Task PrepareEvent()
    {
        await PrepareSchema();
        C = await Make("expense");
        Mapping = await MappingVersion();
    }

    protected static string KeyOf(Guid doc) => $"commdoc:{doc:D}:accounting:cogs";

    /// <summary>A Draft automatic journal under the cost of goods sold key of the document: Dr C / Cr K by <paramref name="amount"/>.</summary>
    protected async Task<Guid> NewJournal(Guid doc, decimal amount = 30m, string? key = null)
    {
        JournalLineInput L(Guid account, bool debit) => new(account, null, "jod", debit ? amount : null, debit ? null : amount, Branch, null, null, null);
        return Ok(await Journal.CreateAutomaticAsync(Admin.Id, Company.Id, new AutomaticJournalInput(key ?? KeyOf(doc), new JournalInput(Day, "reclass", Branch, [L(C, true), L(K, false)], null)), false)).Header.Id;
    }

    protected async Task CancelJournal(Guid id)
    {
        var d = (await Journal.GetAsync(Company.Id, id))!;
        Ok(await Journal.CancelAsync(Admin.Id, Company.Id, id, d.Header.Revision));
    }

    protected async Task PostJournal(Guid id)
    {
        var poster = (await Member([PermissionCatalog.Codes.JournalView, PermissionCatalog.Codes.JournalPost], ScopeKind.Company, null)).User;
        _ = Interlocked.Increment(ref posters);
        var d = (await Journal.GetAsync(Company.Id, id))!;
        var submitted = Ok(await Journal.SubmitAsync(Admin.Id, Company.Id, id, d.Header.Revision));
        Assert.Equal(JournalStatus.Posted, Ok(await Journal.PostAsync(poster.Id, Company.Id, id, submitted.Header.Revision, false)).Header.Status);
    }

    protected async Task ReverseJournal(Guid id)
    {
        await PostJournal(id);
        var posted = (await Journal.GetAsync(Company.Id, id))!;
        var rev = Ok(await Journal.ReverseAsync(Admin.Id, Company.Id, id, posted.Header.Revision, new ReversalInput(Day, "reverse")));
        await PostJournal(rev.Header.Id);
        Assert.Equal(JournalStatus.Reversed, (await Journal.GetAsync(Company.Id, id))!.Header.Status);
    }

    protected string Head(Guid doc, int attempt, Guid journal, Guid? mapping = null, Guid? holder = null, Guid? clearing = null, string? key = null, int kind = 1, string txid = "txid_current()") =>
        $"INSERT INTO {AER.Table} ({AER.DocumentId}, {AER.EventKind}, {AER.Attempt}, {AER.EventKey}, {AER.MappingVersionId}, {AER.HolderAccountId}, {AER.ClearingAccountId}, {AER.JournalEntryId}, {AER.RecordedAtUtc}, {AER.TxId}) " +
        $"VALUES ('{doc}', {kind}, {attempt}, '{key ?? KeyOf(doc)}', '{mapping ?? Mapping}', '{holder ?? K}', '{clearing ?? C}', '{journal}', now(), {txid})";

    protected string Line(Guid doc, int attempt, int no, Guid ev, int evNo, Guid? link, decimal qty, decimal k, decimal other = 0m, bool final = false, int kind = 1, string txid = "txid_current()") =>
        $"INSERT INTO {AERL.Table} ({AERL.DocumentId}, {AERL.EventKind}, {AERL.Attempt}, {AERL.LineNo}, {AERL.EventId}, {AERL.EventLineNo}, {AERL.LinkId}, {AERL.Quantity}, {AERL.KAmount}, {AERL.OtherAmount}, {AERL.IsFinal}, {AERL.TxId}) " +
        $"VALUES ('{doc}', {kind}, {attempt}, {no}, '{ev}', {evNo}, {N(link)}, {D(qty)}, {D(k)}, {D(other)}, {(final ? "true" : "false")}, {txid})";

    /// <summary>The outbound event of a fixture with its two issue line records, committed (a real issue of the document).</summary>
    protected async Task<Guid> Issued(Fixture f)
    {
        var ev = Guid.NewGuid();
        var mode = (int)f.Doc.Mode;
        Assert.Equal((null, ""), await TxAt(IsolationLevel.ReadCommitted, EventSql(ev, f.Doc.Id, mode, 1, f.Stock.DocumentId, 2), EventLineSql(ev, 1, f.Line1, "2"), EventLineSql(ev, 2, f.Line2, "1"), Rec(ev, 1, f), Rec(ev, 2, f)));
        return ev;
    }

    /// <summary>A header with its two attribution lines (20 and 10): consistent with the journal of 30.</summary>
    protected string[] Std(Fixture f, Guid ev, Guid journal, int attempt = 1) =>
        [Head(f.Doc.Id, attempt, journal), Line(f.Doc.Id, attempt, 1, ev, 1, null, 2m, 20m), Line(f.Doc.Id, attempt, 2, ev, 2, null, 1m, 10m)];

    protected Task<(string? State, string Message)> Rc(params string[] sqls) => TxAt(IsolationLevel.ReadCommitted, sqls);

    protected async Task<string> Snapshot() => string.Join("|", await Task.WhenAll(new[] { AER.Table, AERL.Table }.Select(t => Sql<string>($"SELECT COALESCE(md5(string_agg(r::text, ',' ORDER BY r::text)), '-') FROM {t} r"))));
    protected async Task<long> Headers() => await Sql<long>($"SELECT count(*) FROM {AER.Table}");
    protected async Task<long> Lines() => await Sql<long>($"SELECT count(*) FROM {AERL.Table}");
    protected async Task<long> LiveRecords(Guid doc) => await Sql<long>($"SELECT count(*) FROM {AER.Table} r JOIN {JE.Table} j ON j.{JE.Id} = r.{AER.JournalEntryId} WHERE r.{AER.DocumentId} = '{doc}' AND j.{JE.Status} <> 6");

    /// <summary>A separate-mode shape: a delivery (role 2) that issued, an invoice (separate mode, role 1) and the Invoices link (kind 2) from delivery line 1 into invoice line 1.</summary>
    protected sealed record Shape2(Fixture Delivery, Guid DeliveryEvent, Infrastructure.Commercial.CommercialDocumentView Invoice, Guid Link);

    protected async Task<Shape2> MakeShape2(bool link = true)
    {
        var doc = await Approved(2, 2, (Item, Unit, 2m), (Item2, Unit2, 1m));
        var stock = await PostedIssue((Item, Unit, 2m), (Item2, Unit2, 1m));
        var delivery = new Fixture(doc, await LineId(doc.Id, 1), await LineId(doc.Id, 2), stock);
        var ev = await Issued(delivery);
        var invoice = await Approved(2, 1, (Item, Unit, 2m));
        var id = Guid.NewGuid();
        if (link) Assert.Equal((null, ""), await Rc(LinkSqlWithId(id, delivery.Doc.Id, delivery.Line1, invoice.Id, await LineId(invoice.Id, 1), 2, "2")));
        return new Shape2(delivery, ev, invoice, id);
    }

    protected string LinkSqlWithId(Guid id, Guid fromDoc, Guid fromLine, Guid toDoc, Guid toLine, int kind, string qty) =>
        LinkSql(fromDoc, fromLine, toDoc, toLine, kind, qty).Replace("VALUES (gen_random_uuid(),", $"VALUES ('{id}',");
}

/// <summary>The structural guards of migration 0052, one refusal at a time (a refused transaction rolls back, so ONE fixture serves every case), the accepted record, the commit-time check, the append-only rule and the bypass attempts of the class found in the reviews of PR 417 and 426.</summary>
public class AccountingEventRecordGuardTests : AccountingEventBase
{
    [PostgresFact]
    public async Task Every_structural_violation_of_the_header_is_refused_the_consistent_record_is_accepted_and_the_commit_time_check_judges_the_attribution()
    {
        await PrepareEvent();
        var f = await Fix();
        var ev = await Issued(f);
        var other = await Fix();
        var cancelled = await NewJournal(f.Doc.Id);
        await CancelJournal(cancelled);
        var j = await NewJournal(f.Doc.Id);                                                                                                   // the live journal of the key (the cancelled one freed it)
        var jOther = await NewJournal(other.Doc.Id);

        // the guard (BEFORE INSERT, P0001)
        Assert.Equal(Guard, (await Rc(Head(f.Doc.Id, 2, j))).State);                                                                          // attempts start at 1
        Assert.Equal(Guard, (await Rc(Head(f.Doc.Id, 0, j))).State);
        Assert.Equal(Guard, (await Rc(Head(f.Doc.Id, 1, j, txid: "txid_current() + 1"))).State);                                              // a transaction id that is not this transaction
        Assert.Equal(Guard, (await Rc(Head(f.Doc.Id, 1, j, key: KeyOf(other.Doc.Id)))).State);                                                // the event key is not the key of the journal
        Assert.Equal(Guard, (await Rc(Head(f.Doc.Id, 1, jOther))).State);                                                                     // the journal of another document (another key)
        Assert.Equal(Guard, (await Rc(Head(f.Doc.Id, 1, Guid.NewGuid()))).State);                                                             // no such journal: a record cannot be written without its journal
        Assert.Equal(Guard, (await Rc(Head(Guid.NewGuid(), 1, j))).State);                                                                    // no such document
        var cancelledRefusal = await Rc(Head(f.Doc.Id, 1, cancelled));                                                                         // a cancelled journal cannot back a new record
        Assert.Equal(Guard, cancelledRefusal.State);
        Assert.Contains("neither cancelled nor reversed", cancelledRefusal.Message);
        var isolation = await TxAt(IsolationLevel.RepeatableRead, Std(f, ev, j));                                                              // a snapshot older than the lock could miss a concurrent attempt
        Assert.Equal(Guard, isolation.State);
        Assert.Contains("READ COMMITTED", isolation.Message);
        // the table CHECK and the keys (the guard passes first)
        Assert.Equal(Check, (await Rc(Head(f.Doc.Id, 1, j, holder: C))).State);                                                               // K equals C: an equal account posts nothing
        Assert.Equal(Check, (await Rc(Head(f.Doc.Id, 1, j, kind: 2))).State);                                                                 // only the cost of goods sold event kind
        Assert.Equal(Fk, (await Rc(Head(f.Doc.Id, 1, j, mapping: Guid.NewGuid()))).State);
        Assert.Equal(Fk, (await Rc(Head(f.Doc.Id, 1, j, holder: Guid.NewGuid()))).State);
        Assert.Equal(Fk, (await Rc(Head(f.Doc.Id, 1, j, clearing: Guid.NewGuid()))).State);
        // the commit-time check: lines, amounts, key, balance
        var none = await Rc(Head(f.Doc.Id, 1, j));
        Assert.Equal(Guard, none.State);
        Assert.Contains("has attribution lines", none.Message);
        var mismatch = await Rc(Head(f.Doc.Id, 1, j), Line(f.Doc.Id, 1, 1, ev, 1, null, 2m, 20m), Line(f.Doc.Id, 1, 2, ev, 2, null, 1m, 9m));
        Assert.Equal(Guard, mismatch.State);
        Assert.Contains("debit total of its journal", mismatch.Message);
        var split = await Rc(Head(f.Doc.Id, 1, j), Line(f.Doc.Id, 1, 1, ev, 1, null, 2m, 20m, 5m), Line(f.Doc.Id, 1, 2, ev, 2, null, 1m, 5m));   // the K amount plus the other amount counts: 25 + 5 = 30
        Assert.Equal((null, ""), split);
        Assert.Equal((1L, 2L), (await Headers(), await Lines()));
    }

    [PostgresFact]
    public async Task The_consistent_record_commits_and_set_constraints_all_immediate_can_only_move_the_check_never_skip_it()
    {
        await PrepareEvent();
        var f = await Fix();
        var ev = await Issued(f);
        var j = await NewJournal(f.Doc.Id);
        // IMMEDIATE before the lines: the header is judged with no lines and refused; IMMEDIATE after the first line only: refused (20 of 30); IMMEDIATE after the last: accepted
        Assert.Equal(Guard, (await Rc(Head(f.Doc.Id, 1, j), Immediate)).State);
        Assert.Equal(Guard, (await Rc(Head(f.Doc.Id, 1, j), Line(f.Doc.Id, 1, 1, ev, 1, null, 2m, 20m), Immediate)).State);
        Assert.Equal(Guard, (await Rc(Immediate, Head(f.Doc.Id, 1, j), Line(f.Doc.Id, 1, 1, ev, 1, null, 2m, 20m), Line(f.Doc.Id, 1, 2, ev, 2, null, 1m, 10m))).State);   // IMMEDIATE first, then the inserts: judged at once
        Assert.Equal(0L, await Headers());
        // the unbalanced journal is refused by this check (the check of the ledger runs at its own moment): the lines of the draft are changed in the same transaction
        var unbalanced = await Rc($"UPDATE {JL.Table} SET {JL.BaseCredit} = {JL.BaseCredit} + 1, {JL.Credit} = {JL.Credit} + 1 WHERE {JL.Entry} = '{j}' AND {JL.BaseCredit} > 0",
            Head(f.Doc.Id, 1, j), Line(f.Doc.Id, 1, 1, ev, 1, null, 2m, 20m), Line(f.Doc.Id, 1, 2, ev, 2, null, 1m, 10m), $"SET CONSTRAINTS {AER.TrCheck}, {AERL.TrCheck} IMMEDIATE");
        Assert.Equal(Guard, unbalanced.State);
        Assert.Contains("is balanced", unbalanced.Message);
        Assert.Equal((null, ""), await Rc([.. Std(f, ev, j), Immediate]));
        Assert.Equal((1L, 2L, 1L), (await Headers(), await Lines(), await LiveRecords(f.Doc.Id)));
    }

    [PostgresFact]
    public async Task M6_a_record_for_a_document_whose_issued_line_has_no_issue_line_record_cannot_exist_and_a_document_that_issued_nothing_is_not_judged()
    {
        await PrepareEvent();
        var f = await Fix();
        var j = await NewJournal(f.Doc.Id);
        // lines "issued before migration 0051" (the completeness check switched off for one transaction, as the old build behaved): NO issue line record for line 1 and 2, or for line 2 only
        var e1 = Guid.NewGuid();
        Assert.Equal((null, ""), await Rc([$"ALTER TABLE {PEL.Table} DISABLE TRIGGER {IR.TrComplete}", .. EventSqls(e1, f), Immediate, $"ALTER TABLE {PEL.Table} ENABLE TRIGGER {IR.TrComplete}"]));
        var none = await Rc(Head(f.Doc.Id, 1, j), Line(f.Doc.Id, 1, 1, e1, 1, null, 2m, 20m), Line(f.Doc.Id, 1, 2, e1, 2, null, 1m, 10m));
        Assert.Equal(Guard, none.State);
        Assert.Contains("issue line record", none.Message);
        var g = await Fix();
        var jg = await NewJournal(g.Doc.Id);
        var e2 = Guid.NewGuid();
        Assert.Equal((null, ""), await Rc([$"ALTER TABLE {PEL.Table} DISABLE TRIGGER {IR.TrComplete}", .. EventSqls(e2, g), Rec(e2, 1, g), Immediate, $"ALTER TABLE {PEL.Table} ENABLE TRIGGER {IR.TrComplete}"]));
        Assert.Equal(Guard, (await Rc(Head(g.Doc.Id, 1, jg), Line(g.Doc.Id, 1, 1, e2, 1, null, 2m, 20m), Line(g.Doc.Id, 1, 2, e2, 2, null, 1m, 10m))).State);   // line 1 has its record, line 2 not
        Assert.Equal(0L, await Headers());
        // a document that issued NOTHING (the shape-2 invoice: its goods left with the deliveries) is not judged, and a document with complete rows is accepted
        var s = await MakeShape2();
        var js = await NewJournal(s.Invoice.Id);
        Assert.Equal((null, ""), await Rc(Head(s.Invoice.Id, 1, js), Line(s.Invoice.Id, 1, 1, s.DeliveryEvent, 1, s.Link, 2m, 20m, 10m)));
        var h = await Fix();
        var eh = await Issued(h);
        Assert.Equal((null, ""), await Rc(Std(h, eh, await NewJournal(h.Doc.Id))));
        Assert.Equal(2L, await Headers());
    }

    [PostgresFact]
    public async Task Every_structural_violation_of_an_attribution_line_is_refused()
    {
        await PrepareEvent();
        var s = await MakeShape2();
        var f = await Fix();
        var ef = await Issued(f);                                                                                                              // a direct document that issued (shape 1)
        var j = await NewJournal(s.Invoice.Id);
        var jf = await NewJournal(f.Doc.Id);
        var head = Head(s.Invoice.Id, 1, j);
        string Ln(Guid? link = null, int ev = 1, Guid? evId = null, string txid = "txid_current()") => Line(s.Invoice.Id, 1, 1, evId ?? s.DeliveryEvent, ev, link ?? s.Link, 2m, 30m, txid: txid);

        // the guard of the line (P0001): a transaction id that is not this one; the event line of ANOTHER document without a link; a link into another document; a link of another kind; a link that leaves another document line
        Assert.Equal(Guard, (await Rc(head, Ln(txid: "txid_current() + 1"))).State);
        var noLink = await Rc(head, Line(s.Invoice.Id, 1, 1, s.DeliveryEvent, 1, null, 2m, 30m));                                              // the delivery's event is not the invoice's own issue
        Assert.Equal(Guard, noLink.State);
        Assert.Contains("without a link belongs to the document", noLink.Message);
        var second = await MakeShape2();                                                                                                       // another delivery and invoice with its own link
        Assert.Equal(Guard, (await Rc(head, Ln(link: second.Link))).State);                                                                    // that link goes into ANOTHER invoice
        Assert.Equal(Guard, (await Rc(head, Ln(evId: second.DeliveryEvent))).State);                                                           // the event line does not leave the document line of the link
        var kind1 = Guid.NewGuid();
        Assert.Equal((null, ""), await Rc(LinkSqlWithId(kind1, s.Delivery.Doc.Id, s.Delivery.Line1, s.Invoice.Id, await LineId(s.Invoice.Id, 1), 1, "1")));   // an Orders-kind link of the same pair of lines
        var wrongKind = await Rc(head, Ln(link: kind1));
        Assert.Equal(Guard, wrongKind.State);
        Assert.Contains("joins the issued line to the document", wrongKind.Message);
        // an event line that is not an outbound line: the INBOUND event of another document of the fixture
        var plain = await Approved(1, 1, (Item, Unit, 1m));
        var inbound = Guid.NewGuid();
        Assert.Equal((null, ""), await Rc(EventSql(inbound, plain.Id, 1, 2, await StockDoc(), 1), EventLineSql(inbound, 1, await LineId(plain.Id, 1), "1")));
        var jp = await NewJournal(plain.Id);
        var inboundRefusal = await Rc(Head(plain.Id, 1, jp), Line(plain.Id, 1, 1, inbound, 1, null, 1m, 30m));
        Assert.Equal(Guard, inboundRefusal.State);
        Assert.Contains("issued (outbound) event line", inboundRefusal.Message);
        // the table CHECK and the keys (the guard passes first): a quantity of 0, a negative amount, a line number out of range, an unknown event line, an unknown link, a duplicate source
        Assert.Equal(Check, (await Rc(head, Line(s.Invoice.Id, 1, 1, s.DeliveryEvent, 1, s.Link, 0m, 30m))).State);
        Assert.Equal(Check, (await Rc(head, Line(s.Invoice.Id, 1, 1, s.DeliveryEvent, 1, s.Link, 2m, -1m, 31m))).State);
        Assert.Equal(Check, (await Rc(head, Line(s.Invoice.Id, 1, 0, s.DeliveryEvent, 1, s.Link, 2m, 30m))).State);
        Assert.Equal(Check, (await Rc(head, Line(s.Invoice.Id, 1, 10001, s.DeliveryEvent, 1, s.Link, 2m, 30m))).State);
        Assert.Equal(Guard, (await Rc(head, Line(s.Invoice.Id, 1, 1, s.DeliveryEvent, 10001, s.Link, 2m, 30m))).State);                        // no such event line: the link does not leave it
        Assert.Equal(Guard, (await Rc(head, Line(s.Invoice.Id, 1, 1, Guid.NewGuid(), 1, s.Link, 2m, 30m))).State);                              // no such event: not an outbound event line
        Assert.Equal(Guard, (await Rc(head, Line(s.Invoice.Id, 1, 1, s.DeliveryEvent, 1, Guid.NewGuid(), 2m, 30m))).State);                      // no such link: it does not join the issued line to the document
        Assert.Equal(Unique, (await Rc(head, Line(s.Invoice.Id, 1, 1, s.DeliveryEvent, 1, s.Link, 2m, 15m), Line(s.Invoice.Id, 1, 2, s.DeliveryEvent, 1, s.Link, 2m, 15m))).State);
        Assert.Equal(Unique, (await Rc(head, Line(s.Invoice.Id, 1, 1, s.DeliveryEvent, 1, s.Link, 2m, 15m), Line(s.Invoice.Id, 1, 1, s.DeliveryEvent, 1, s.Link, 2m, 15m))).State);   // the same line number twice
        // an UNLINKED line of a shape-1 record twice (the null link counts as one source)
        Assert.Equal(Unique, (await Rc(Head(f.Doc.Id, 1, jf), Line(f.Doc.Id, 1, 1, ef, 1, null, 2m, 10m), Line(f.Doc.Id, 1, 2, ef, 1, null, 2m, 10m), Line(f.Doc.Id, 1, 3, ef, 2, null, 1m, 10m))).State);
        Assert.Equal(0L, await Headers());
        // the accepted lines: shape 2 with its link, shape 1 without
        Assert.Equal((null, ""), await Rc(head, Ln()));
        Assert.Equal((null, ""), await Rc(Std(f, ef, jf)));
        Assert.Equal((2L, 3L), (await Headers(), await Lines()));
    }

    [PostgresFact]
    public async Task Records_are_append_only_and_every_bypass_attempt_is_refused()
    {
        await PrepareEvent();
        var f = await Fix();
        var ev = await Issued(f);
        var j = await NewJournal(f.Doc.Id);
        Assert.Equal((null, ""), await Rc(Std(f, ev, j)));
        var snapshot = await Snapshot();
        // UPDATE, DELETE and TRUNCATE by anybody, on the header and on the lines
        Assert.Equal(Guard, (await Tx($"UPDATE {AER.Table} SET {AER.Attempt} = 7")).State);
        Assert.Equal(Guard, (await Tx($"UPDATE {AER.Table} SET {AER.JournalEntryId} = '{await NewJournal(f.Doc.Id, key: "other:key")}'")).State);
        Assert.Equal(Guard, (await Tx($"UPDATE {AERL.Table} SET {AERL.KAmount} = 0")).State);
        Assert.Equal(Guard, (await Tx($"DELETE FROM {AER.Table}")).State);
        Assert.Equal(Guard, (await Tx($"DELETE FROM {AERL.Table}")).State);
        Assert.Equal(Guard, (await Tx($"TRUNCATE {AER.Table}, {AERL.Table}")).State);
        Assert.NotNull((await Tx($"TRUNCATE {AERL.Table}")).State);
        Assert.NotNull((await Tx($"TRUNCATE {AER.Table}")).State);
        // an UPDATE and a DELETE INSIDE the inserting transaction (the TG_OP clause of both guards: the same-transaction rules alone would let them pass)
        var g = await Fix();
        var eg = await Issued(g);
        var jg = await NewJournal(g.Doc.Id);
        Assert.Equal(Guard, (await Rc([.. Std(g, eg, jg), $"UPDATE {AER.Table} SET {AER.RecordedAtUtc} = now() WHERE {AER.DocumentId} = '{g.Doc.Id}'"])).State);
        Assert.Equal(Guard, (await Rc([.. Std(g, eg, jg), $"UPDATE {AERL.Table} SET {AERL.IsFinal} = true WHERE {AERL.DocumentId} = '{g.Doc.Id}'"])).State);   // a change no commit-time check would notice: only the append-only clause refuses it
        Assert.Equal(Guard, (await Rc([.. Std(g, eg, jg), $"DELETE FROM {AERL.Table} WHERE {AERL.DocumentId} = '{g.Doc.Id}'"])).State);
        Assert.Equal(Guard, (await Rc([.. Std(g, eg, jg), $"DELETE FROM {AER.Table} WHERE {AER.DocumentId} = '{g.Doc.Id}'"])).State);
        // a line in a LATER transaction than its header, even for a free line number, and the header's own key again
        var later = await Rc(Line(f.Doc.Id, 1, 3, ev, 2, null, 1m, 0m));
        Assert.Equal(Guard, later.State);
        Assert.Contains("transaction that wrote its record", later.Message);
        // ON CONFLICT: DO NOTHING and DO UPDATE are both refused (the guard fires before the conflict is looked at)
        Assert.Equal(Guard, (await Tx(Head(f.Doc.Id, 1, j) + " ON CONFLICT DO NOTHING")).State);
        Assert.Equal(Guard, (await Tx(Head(f.Doc.Id, 1, j) + $" ON CONFLICT ({AER.DocumentId}, {AER.EventKind}, {AER.Attempt}) DO UPDATE SET {AER.Attempt} = 9")).State);
        Assert.Equal(Guard, (await Tx(Line(f.Doc.Id, 1, 1, ev, 1, null, 2m, 20m) + " ON CONFLICT DO NOTHING")).State);
        Assert.Equal(Guard, (await Tx(Line(f.Doc.Id, 1, 1, ev, 1, null, 2m, 20m) + $" ON CONFLICT ({AERL.DocumentId}, {AERL.EventKind}, {AERL.Attempt}, {AERL.LineNo}) DO UPDATE SET {AERL.KAmount} = 0")).State);
        // COPY (binary import) of a header (attempt 2 while attempt 1 is live) and of a line in a later transaction
        await using (var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName)))
        {
            await conn.OpenAsync();
            var header = await Assert.ThrowsAsync<PostgresException>(async () =>
            {
                await using var importer = await conn.BeginBinaryImportAsync($"COPY {AER.Table} ({AER.DocumentId}, {AER.EventKind}, {AER.Attempt}, {AER.EventKey}, {AER.MappingVersionId}, {AER.HolderAccountId}, {AER.ClearingAccountId}, {AER.JournalEntryId}, {AER.RecordedAtUtc}) FROM STDIN (FORMAT BINARY)");
                await importer.StartRowAsync();
                await importer.WriteAsync(f.Doc.Id, NpgsqlDbType.Uuid); await importer.WriteAsync((short)1, NpgsqlDbType.Smallint); await importer.WriteAsync(2, NpgsqlDbType.Integer); await importer.WriteAsync(KeyOf(f.Doc.Id), NpgsqlDbType.Varchar);
                await importer.WriteAsync(Mapping, NpgsqlDbType.Uuid); await importer.WriteAsync(K, NpgsqlDbType.Uuid); await importer.WriteAsync(C, NpgsqlDbType.Uuid); await importer.WriteAsync(j, NpgsqlDbType.Uuid); await importer.WriteAsync(DateTime.UtcNow, NpgsqlDbType.TimestampTz);
                await importer.CompleteAsync();
            });
            Assert.Equal(Guard, header.SqlState);
            var line = await Assert.ThrowsAsync<PostgresException>(async () =>
            {
                await using var importer = await conn.BeginBinaryImportAsync($"COPY {AERL.Table} ({AERL.DocumentId}, {AERL.EventKind}, {AERL.Attempt}, {AERL.LineNo}, {AERL.EventId}, {AERL.EventLineNo}, {AERL.Quantity}, {AERL.KAmount}, {AERL.OtherAmount}, {AERL.IsFinal}) FROM STDIN (FORMAT BINARY)");
                await importer.StartRowAsync();
                await importer.WriteAsync(f.Doc.Id, NpgsqlDbType.Uuid); await importer.WriteAsync((short)1, NpgsqlDbType.Smallint); await importer.WriteAsync(1, NpgsqlDbType.Integer); await importer.WriteAsync(3, NpgsqlDbType.Integer);
                await importer.WriteAsync(ev, NpgsqlDbType.Uuid); await importer.WriteAsync(2, NpgsqlDbType.Integer); await importer.WriteAsync(1m, NpgsqlDbType.Numeric); await importer.WriteAsync(0m, NpgsqlDbType.Numeric); await importer.WriteAsync(0m, NpgsqlDbType.Numeric); await importer.WriteAsync(false, NpgsqlDbType.Boolean);
                await importer.CompleteAsync();
            });
            Assert.Equal(Guard, line.SqlState);
        }
        // session_replication_role cannot be changed by the (non-superuser) test account
        Assert.Equal("42501", (await Tx("SET session_replication_role = replica")).State);
        Assert.Equal(snapshot, await Snapshot());
        Assert.Equal((1L, 2L), (await Headers(), await Lines()));   // only the original record: every refused attempt left nothing
    }

    [PostgresFact]
    public async Task Every_recorded_fact_is_company_scoped_a_second_company_has_its_own_empty_tables_and_no_reference_crosses()
    {
        await PrepareEvent();
        var f = await Fix();
        var ev = await Issued(f);
        var j = await NewJournal(f.Doc.Id);
        Assert.Equal((null, ""), await Rc(Std(f, ev, j)));
        var other = await ReadyCompany();
        Assert.NotEqual(Company.PhysicalDatabaseName, other.PhysicalDatabaseName);
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(other.PhysicalDatabaseName));
        await conn.OpenAsync();
        foreach (var table in new[] { AER.Table, AERL.Table })
            await using (var q = new NpgsqlCommand($"SELECT count(*) FROM {table}", conn)) Assert.Equal(0L, (long)(await q.ExecuteScalarAsync())!);
        foreach (var sql in new[] { Head(f.Doc.Id, 1, j), Line(f.Doc.Id, 1, 1, ev, 1, null, 2m, 20m) })
        {
            await using var tx = await conn.BeginTransactionAsync();
            var refused = await Assert.ThrowsAsync<PostgresException>(async () =>
            {
                await using var ins = new NpgsqlCommand(sql, conn, tx);                                                                       // the other company holds neither the document, the journal nor the event
                await ins.ExecuteNonQueryAsync();
            });
            Assert.Contains(refused.SqlState, new[] { Guard, Fk });
            await tx.RollbackAsync();
        }
        Assert.Equal((1L, 2L), (await Headers(), await Lines()));
    }
}
