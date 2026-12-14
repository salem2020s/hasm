using System.Data;
using System.Globalization;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.Companies;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.SystemDatabase;
using Npgsql;
using NpgsqlTypes;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using CL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentLine;
using DL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentLink;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using PE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentPhysicalEvent;
using RR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.RevenueRecognitionRecord;
using RRL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.RevenueRecognitionRecordLine;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Fixtures of the DATABASE side of Phase 3.13 S4d-6c (company migration 0053: the revenue recognition / unbilled reconciliation record with its explicit outcome, the cancellation guard and the reconciliation late-link guard): every statement is DIRECT SQL as the
/// database owner (nobody can bypass the guards) on real approved commercial documents, real physical events with their issue line records (0051) and real journals under the event keys (automatic journals written through the journal service) of a freshly
/// provisioned company. NOTHING in the application writes the record yet. Amounts are hand-written; the cumulative-rounding sequences are the ones of the design (qty 5 / net 3 releases 1, 0, 1, 0, 1). Disposable cluster only.
/// </summary>
public abstract class RevenueRecordBase : AccountingEventBase
{
    protected Guid R, U, ServiceItem, ServiceUnit;

    protected async Task PrepareRevenue()
    {
        await PrepareEvent();
        R = await Make("asset");
        U = await Make("asset");
    }

    protected static string RevKey(Guid doc) => $"commdoc:{doc:D}:accounting:revenue";
    protected static string RecKey(Guid doc) => $"commdoc:{doc:D}:accounting:reconciliation";

    /// <summary>One header; every argument overrides one default (a consistent JOURNALED header: mapping, receivable R, unbilled U for the separate-mode kind 1 only, net presentation).</summary>
    protected string RHead(Guid doc, int kind, int attempt, int outcome, int mode, Guid? journal, int? zero = null, int pres = 2, string? key = null, string? unbilled = null, string txid = "txid_current()", Guid? mapping = null, Guid? receivable = null) =>
        $"INSERT INTO {RR.Table} ({RR.DocumentId}, {RR.EventKind}, {RR.Attempt}, {RR.EventKey}, {RR.Outcome}, {RR.ZeroReason}, {RR.Mode}, {RR.Presentation}, {RR.MappingVersionId}, {RR.ReceivableAccountId}, {RR.UnbilledAccountId}, {RR.JournalEntryId}, {RR.CreatedBy}, {RR.RecordedAtUtc}, {RR.TxId}) " +
        $"VALUES ('{doc}', {kind}, {attempt}, '{key ?? (kind == 1 ? RevKey(doc) : RecKey(doc))}', {outcome}, {(zero is { } z ? z.ToString(CultureInfo.InvariantCulture) : "NULL")}, {mode}, {pres}, '{mapping ?? Mapping}', '{receivable ?? R}', {unbilled ?? (kind == 1 && mode == 2 ? $"'{U}'" : "NULL")}, {N(journal)}, '{Admin.Id}', now(), {txid})";

    protected string RLine1(Guid doc, int attempt, int no, Guid docLine, Guid? ev, int? evNo, decimal qty, decimal gross, decimal discount, bool final = false, decimal? net = null, string txid = "txid_current()") =>
        $"INSERT INTO {RRL.Table} ({RRL.DocumentId}, {RRL.EventKind}, {RRL.Attempt}, {RRL.LineNo}, {RRL.DocumentLineId}, {RRL.EventId}, {RRL.EventLineNo}, {RRL.LinkId}, {RRL.RecDocumentId}, {RRL.RecEventKind}, {RRL.RecAttempt}, {RRL.RecLineNo}, {RRL.Quantity}, {RRL.Gross}, {RRL.Discount}, {RRL.Amount}, {RRL.IsFinal}, {RRL.TxId}) " +
        $"VALUES ('{doc}', 1, {attempt}, {no}, '{docLine}', {N(ev)}, {(evNo is { } e ? e.ToString(CultureInfo.InvariantCulture) : "NULL")}, NULL, NULL, NULL, NULL, NULL, {D(qty)}, {D(gross)}, {D(discount)}, {D(net ?? gross - discount)}, {(final ? "true" : "false")}, {txid})";

    protected string RLine2(Guid doc, int attempt, int no, Guid invoiceLine, Guid link, Guid recDoc, int recAttempt, int recLineNo, decimal qty, decimal amount, bool final, string txid = "txid_current()") =>
        $"INSERT INTO {RRL.Table} ({RRL.DocumentId}, {RRL.EventKind}, {RRL.Attempt}, {RRL.LineNo}, {RRL.DocumentLineId}, {RRL.EventId}, {RRL.EventLineNo}, {RRL.LinkId}, {RRL.RecDocumentId}, {RRL.RecEventKind}, {RRL.RecAttempt}, {RRL.RecLineNo}, {RRL.Quantity}, {RRL.Gross}, {RRL.Discount}, {RRL.Amount}, {RRL.IsFinal}, {RRL.TxId}) " +
        $"VALUES ('{doc}', 2, {attempt}, {no}, '{invoiceLine}', NULL, NULL, '{link}', '{recDoc}', 1, {recAttempt}, {recLineNo}, {D(qty)}, NULL, NULL, {D(amount)}, {(final ? "true" : "false")}, {txid})";

    protected async Task<long> RHeaders() => await Sql<long>($"SELECT count(*) FROM {RR.Table}");
    protected async Task<long> RLines() => await Sql<long>($"SELECT count(*) FROM {RRL.Table}");
    protected async Task<string> RSnapshot() => string.Join("|", await Task.WhenAll(new[] { RR.Table, RRL.Table }.Select(t => Sql<string>($"SELECT COALESCE(md5(string_agg(r::text, ',' ORDER BY r::text)), '-') FROM {t} r"))));

    /// <summary>A separate-mode DELIVERY (role 2) of one stock line that issued: the outbound event with its issue line record committed (a real issue).</summary>
    protected sealed record Deliv(CommercialDocumentView Doc, Guid Line, Guid Event, decimal Qty);

    protected async Task<Deliv> NewDelivery(decimal qty)
    {
        var doc = await Approved(2, 2, (Item, Unit, qty));
        var stock = await PostedIssue((Item, Unit, qty));
        var line = await LineId(doc.Id, 1);
        var ev = Guid.NewGuid();
        var f = new Fixture(doc, line, Guid.Empty, stock);
        Assert.Equal((null, ""), await TxAt(IsolationLevel.ReadCommitted, EventSql(ev, doc.Id, 2, 1, stock.DocumentId, 1), EventLineSql(ev, 1, line, D(qty)), Rec(ev, 1, f, qty: qty)));
        return new Deliv(doc, line, ev, qty);
    }

    /// <summary>A separate-mode INVOICE (role 1) of one line covered by <paramref name="d"/> for <paramref name="qty"/> through an Invoices link (kind 2); returns the invoice, its line and the link.</summary>
    protected async Task<(CommercialDocumentView Invoice, Guid Line, Guid Link)> NewInvoice(Deliv d, decimal qty)
    {
        var invoice = await Approved(2, 1, (Item, Unit, qty));
        var line = await LineId(invoice.Id, 1);
        var link = Guid.NewGuid();
        Assert.Equal((null, ""), await Rc(LinkSqlWithId(link, d.Doc.Id, d.Line, invoice.Id, line, 2, D(qty))));
        return (invoice, line, link);
    }

    /// <summary>The kind 1 record of a delivery: ONE line carrying the whole quantity, committed. Outcome 1 writes a journal of the net (gross under gross presentation) and POSTS it unless told otherwise; outcome 2 (zero net) writes none.</summary>
    protected async Task<Guid?> Recognize(Deliv d, decimal gross, decimal discount, int pres = 2, bool post = true, int zeroReason = 1)
    {
        var net = gross - discount;
        var doc = d.Doc.Id;
        if (net == 0m && (pres == 2 || gross == 0m))
        {
            Assert.Equal((null, ""), await Rc(RHead(doc, 1, 1, 2, 2, null, zeroReason, pres), RLine1(doc, 1, 1, d.Line, d.Event, 1, d.Qty, gross, discount)));
            return null;
        }
        var j = await NewJournal(doc, pres == 1 ? gross : net, RevKey(doc));
        Assert.Equal((null, ""), await Rc(RHead(doc, 1, 1, 1, 2, j, null, pres), RLine1(doc, 1, 1, d.Line, d.Event, 1, d.Qty, gross, discount)));
        if (post) await PostJournal(j);
        return j;
    }

    /// <summary>One reconciliation step: a NEW separate-mode invoice of <paramref name="qty"/> linked to the delivery line (committed) and, when the intended release is above 0, ITS journal under the reconciliation key (a journal cannot have a zero amount: a zero release is an outcome 2 header without one).</summary>
    protected sealed record Step(Guid Invoice, Guid Line, Guid Link, Guid? Journal, decimal Qty);

    protected async Task<Step> NewStep(Deliv d, decimal qty, decimal intendedAmount)
    {
        var (invoice, line, link) = await NewInvoice(d, qty);
        Guid? j = intendedAmount > 0m ? await NewJournal(invoice.Id, intendedAmount, RecKey(invoice.Id)) : null;
        return new Step(invoice.Id, line, link, j, qty);
    }

    /// <summary>The header and the ONE kind 2 line of a step (outcome 1 when the step has a journal, else the zero-release outcome 2), judged against line 1 of recognition attempt <paramref name="recAttempt"/> of the delivery.</summary>
    protected string[] Rec2(Step s, Deliv d, decimal amount, bool final, int recAttempt = 1, int attempt = 1, decimal? qty = null) =>
        [s.Journal is { } j ? RHead(s.Invoice, 2, attempt, 1, 2, j) : RHead(s.Invoice, 2, attempt, 2, 2, null, 2), RLine2(s.Invoice, attempt, 1, s.Line, s.Link, d.Doc.Id, recAttempt, 1, qty ?? s.Qty, amount, final)];

    protected async Task<CommercialDocumentView> ServiceDocument(int mode, int role, decimal qty)
    {
        if (ServiceItem == Guid.Empty)
        {
            var u = Ok(await CInv.CreateUnitAsync(Admin.Id, Company.Id, new UnitInput("PCS-SV", "وحدة", "Piece", 3)));
            var g = Ok(await CInv.CreateGroupAsync(Admin.Id, Company.Id, new ItemGroupInput("G-SV", "مجموعة", "Group", null, 1)));
            var item = Ok(await CInv.CreateItemAsync(Admin.Id, Company.Id, new ItemInput("SVC1", "خدمة", "Service", 2, g.Id, u.Id, null, null, false, false, false, null, [])));
            var list = Ok(await Pricing.CreatePriceListAsync(Admin.Id, Company.Id, new Hasm.Infrastructure.Pricing.PriceListInput("PL-SVC1", "قائمة", "List", 10, "JOD", new DateOnly(2026, 1, 1), null, true, null)));
            var entry = Ok(await Pricing.CreateEntryAsync(Admin.Id, Company.Id, list.Id, new Hasm.Infrastructure.Pricing.PriceEntryInput(item.Id, null, u.Id, 0m, 10m, null)));
            Prices[item.Id] = (list.Id, entry.Id);
            (ServiceItem, ServiceUnit) = (item.Id, u.Id);
        }
        return await Approved(mode, role, (ServiceItem, ServiceUnit, qty));
    }

    /// <summary>The statements in one READ COMMITTED transaction must end with exactly this SQLSTATE; a mismatch names the statements and the database message.</summary>
    protected async Task Expect(string state, params string[] sqls)
    {
        var r = await Rc(sqls);
        Assert.True(r.State == state, $"expected {state} but got {r.State ?? "success"} ({r.Message}) for: {string.Join(" ;; ", sqls.Select(q => q.Length > 400 ? q[..400] : q))}");
    }

    /// <summary>Posts a journal that is already submitted (Pending).</summary>
    protected async Task PostPending(Guid id)
    {
        var poster = (await Member([PermissionCatalog.Codes.JournalView, PermissionCatalog.Codes.JournalPost], ScopeKind.Company, null)).User;
        var d = (await Journal.GetAsync(Company.Id, id))!;
        Assert.Equal(JournalStatus.Posted, Ok(await Journal.PostAsync(poster.Id, Company.Id, id, d.Header.Revision, false)).Header.Status);
    }

    protected async Task<(string? State, string Message)> Isolated(IsolationLevel level, params string[] sqls) => await TxAt(level, sqls);

    /// <summary>Runs the statements on N connections at the same time (real concurrency, one transaction each, READ COMMITTED); the statements are produced per connection.</summary>
    protected async Task<(string? State, string Message)[]> Race(params string[][] perConnection)
    {
        var conns = new List<NpgsqlConnection>();
        try
        {
            foreach (var _ in perConnection)
            {
                var c = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
                await c.OpenAsync();
                conns.Add(c);
            }
            var gate = new TaskCompletionSource();
            var tasks = conns.Select(async (c, i) =>
            {
                await gate.Task;
                await using var tx = await c.BeginTransactionAsync(IsolationLevel.ReadCommitted);
                try
                {
                    foreach (var sql in perConnection[i]) { await using var cmd = new NpgsqlCommand(sql, c, tx) { CommandTimeout = 30 }; await cmd.ExecuteNonQueryAsync(); }
                    await tx.CommitAsync();
                    return ((string?)null, "");
                }
                catch (PostgresException ex) { await tx.RollbackAsync(); return (ex.SqlState, ex.MessageText); }
            }).ToArray();
            gate.SetResult();
            return await Task.WhenAll(tasks);
        }
        finally { foreach (var c in conns) await c.DisposeAsync(); }
    }
}

/// <summary>The structural guards of migration 0053 on the HEADER, one refusal at a time (a refused transaction rolls back, so ONE fixture serves every case): the explicit outcome and its CHECKs, the document rules, the attempts, the journal rules and the commit-time check.</summary>
public class RevenueRecognitionRecordGuardTests : RevenueRecordBase
{
    [PostgresFact]
    public async Task Every_structural_violation_of_a_header_is_refused_and_the_records_of_both_outcomes_and_both_kinds_are_accepted()
    {
        await PrepareRevenue();
        var d = await NewDelivery(4m);                                                                                                           // a delivery (role 2, separate mode) that issued
        var z = await NewDelivery(2m);                                                                                                           // a delivery with no journal: the zero-value cases
        var dd = await Fix();                                                                                                                    // a direct-mode invoice (role 1, mode 1)
        var evd = await Issued(dd);
        var inv = await NewInvoice(d, 1m);                                                                                                       // a separate-mode invoice covered by the delivery
        var draft = await NewDraft(Branch, Party, Item, Unit, "rr-draft-0001");
        var j = await NewJournal(d.Doc.Id, 10m, RevKey(d.Doc.Id));
        var other = await NewJournal(z.Doc.Id, 10m, "other:key");
        var cancelled = await NewJournal(d.Doc.Id, 10m, RevKey(d.Doc.Id) + "x");
        var line = RLine1(d.Doc.Id, 1, 1, d.Line, d.Event, 1, 4m, 10m, 0m);

        // the guard (BEFORE INSERT, P0001): attempts, transaction id, isolation, the document (existing, APPROVED, its stored mode, the role of the kind)
        await Expect(Guard, RHead(d.Doc.Id, 1, 2, 1, 2, j), line);                                                           // attempts start at 1
        await Expect(Guard, RHead(d.Doc.Id, 1, 0, 1, 2, j), line);
        await Expect(Guard, RHead(d.Doc.Id, 1, 1, 1, 2, j, txid: "txid_current() + 1"), line);                                // a transaction id that is not this transaction
        var isolation = await Isolated(IsolationLevel.RepeatableRead, RHead(d.Doc.Id, 1, 1, 1, 2, j), line);
        Assert.Equal(Guard, isolation.State);
        Assert.Contains("READ COMMITTED", isolation.Message);
        await Expect(Guard, RHead(Guid.NewGuid(), 1, 1, 1, 2, j));                                                            // no such document
        var notApproved = await Rc(RHead(draft.Id, 1, 1, 2, 2, null, 1));
        Assert.Equal(Guard, notApproved.State);
        Assert.Contains("approved document", notApproved.Message);
        var wrongMode = await Rc(RHead(d.Doc.Id, 1, 1, 1, 1, j, unbilled: "NULL"));                                                             // the stored mode is the separate one
        Assert.Equal(Guard, wrongMode.State);
        Assert.Contains("mode of its document", wrongMode.Message);
        await Expect(Guard, RHead(inv.Invoice.Id, 1, 1, 2, 2, null, 1));                                                      // kind 1 on a separate-mode invoice
        await Expect(Guard, RHead(d.Doc.Id, 2, 1, 2, 2, null, 2));                                                            // kind 2 on a delivery
        await Expect(Guard, RHead(dd.Doc.Id, 2, 1, 2, 1, null, 2, unbilled: "NULL"));                                         // kind 2 on a direct-mode invoice
        // the journal of an outcome 1 header: the event key, the status (neither cancelled nor reversed), existence
        await Expect(Guard, RHead(d.Doc.Id, 1, 1, 1, 2, other));                                                              // a journal under another key
        await Expect(Guard, RHead(d.Doc.Id, 1, 1, 1, 2, Guid.NewGuid()));                                                     // no such journal
        await CancelJournal(cancelled);
        await Expect(Guard, RHead(d.Doc.Id, 1, 1, 1, 2, cancelled, key: RevKey(d.Doc.Id) + "x"));                             // a cancelled journal cannot back a record (also not under another key)
        // the journal of an outcome 2 header: NONE may exist under its key (the delivery d has a live journal under its key)
        var live = await Rc(RHead(d.Doc.Id, 1, 1, 2, 2, null, 1));
        Assert.Equal(Guard, live.State);
        Assert.Contains("has no journal under its event key", live.Message);
        // the table CHECKs and keys (the guard passes first)
        await Expect(Check, RHead(d.Doc.Id, 1, 1, 1, 2, j, zero: 1));                                                         // outcome 1 carries no zero reason
        await Expect(Check, RHead(z.Doc.Id, 1, 1, 2, 2, other, zero: 1));                                                     // outcome 2 carries no journal
        await Expect(Check, RHead(z.Doc.Id, 1, 1, 2, 2, null));                                                               // outcome 2 needs a reason
        await Expect(Check, RHead(z.Doc.Id, 1, 1, 2, 2, null, zero: 4));                                                      // the reason domain is 1..3
        await Expect(Check, RHead(z.Doc.Id, 1, 1, 2, 2, null, zero: 0));
        await Expect(Check, RHead(z.Doc.Id, 1, 1, 2, 2, null, zero: 2));                                                      // reason 2 (zero release) is kind 2 only
        await Expect(Check, RHead(inv.Invoice.Id, 2, 1, 2, 2, null, zero: 1));                                                // kind 2 needs reason 2
        await Expect(Check, RHead(inv.Invoice.Id, 2, 1, 2, 2, null, zero: 3));
        await Expect(Check, RHead(z.Doc.Id, 1, 1, 3, 2, null, zero: 1));                                                      // outcome outside 1..2
        await Expect(Check, RHead(z.Doc.Id, 1, 1, 2, 2, null, zero: 1, pres: 3));                                             // presentation outside 1..2
        await Expect(Check, RHead(z.Doc.Id, 1, 1, 2, 2, null, zero: 1, key: RecKey(z.Doc.Id)));                               // kind 1 carries the revenue key
        await Expect(Check, RHead(inv.Invoice.Id, 2, 1, 2, 2, null, zero: 2, key: RevKey(inv.Invoice.Id)));                    // kind 2 carries the reconciliation key
        await Expect(Check, RHead(z.Doc.Id, 1, 1, 2, 2, null, zero: 1, unbilled: "NULL"));                                    // a delivery names the unbilled account
        await Expect(Check, RHead(dd.Doc.Id, 1, 1, 2, 1, null, zero: 1, unbilled: $"'{U}'"));                                 // a direct-mode invoice names none
        await Expect(Check, RHead(inv.Invoice.Id, 2, 1, 2, 2, null, zero: 2, unbilled: $"'{U}'"));                            // a reconciliation names none
        await Expect(Check, RHead(z.Doc.Id, 1, 1, 2, 2, null, zero: 1, unbilled: $"'{R}'"));                                  // unbilled equals receivable
        await Expect(Fk, RHead(z.Doc.Id, 1, 1, 2, 2, null, zero: 1, mapping: Guid.NewGuid()));
        await Expect(Fk, RHead(z.Doc.Id, 1, 1, 2, 2, null, zero: 1, receivable: Guid.NewGuid()));
        await Expect(Fk, RHead(z.Doc.Id, 1, 1, 2, 2, null, zero: 1, unbilled: $"'{Guid.NewGuid()}'"));
        // the commit-time check: lines, the amounts against the journal, outcome 2 amounts
        var none = await Rc(RHead(d.Doc.Id, 1, 1, 1, 2, j));
        Assert.Equal(Guard, none.State);
        Assert.Contains("has lines", none.Message);
        var mismatch = await Rc(RHead(d.Doc.Id, 1, 1, 1, 2, j), RLine1(d.Doc.Id, 1, 1, d.Line, d.Event, 1, 4m, 9m, 0m));
        Assert.Equal(Guard, mismatch.State);
        Assert.Contains("debit total of its journal", mismatch.Message);
        var nonZero = await Rc(RHead(z.Doc.Id, 1, 1, 2, 2, null, 1), RLine1(z.Doc.Id, 1, 1, z.Line, z.Event, 1, 2m, 5m, 0m));
        Assert.Equal(Guard, nonZero.State);
        Assert.Contains("has amount 0", nonZero.Message);
        // GROSS presentation: a fully discounted line (gross 5, discount 5, net 0) is a NON-zero event whose planner builds a journal: recording it as outcome 2 without a journal is refused (review PR 458 M-1); a gross-0 line is a genuine zero
        var gz = await Rc(RHead(z.Doc.Id, 1, 1, 2, 2, null, 1, pres: 1), RLine1(z.Doc.Id, 1, 1, z.Line, z.Event, 1, 2m, 5m, 5m));
        Assert.Equal(Guard, gz.State);
        Assert.Contains("every amount of a zero-value", gz.Message);
        Assert.Equal(0L, await RHeaders());                                                                                                     // every refusal left nothing

        // IMMEDIATE before the line judges the header with no lines; IMMEDIATE after the line accepts: the check can be moved, never skipped
        await Expect(Guard, RHead(d.Doc.Id, 1, 1, 1, 2, j), Immediate, line);
        await Expect(Guard, Immediate, RHead(d.Doc.Id, 1, 1, 1, 2, j), line);
        Assert.Equal(0L, await RHeaders());
        // the accepted records: outcome 1 delivery (journal 10 = net 10), outcome 2 zero-value delivery, direct-mode invoice outcome 1 (U NULL) and the kind 2 zero release of the separate invoice
        Assert.Equal((null, ""), await Rc(RHead(d.Doc.Id, 1, 1, 1, 2, j), line, Immediate));
        Assert.Equal((null, ""), await Rc(RHead(z.Doc.Id, 1, 1, 2, 2, null, 1), RLine1(z.Doc.Id, 1, 1, z.Line, z.Event, 1, 2m, 5m, 5m)));       // fully discounted: net 0, gross and discount stored
        var jd = await NewJournal(dd.Doc.Id, 30m, RevKey(dd.Doc.Id));
        Assert.Equal((null, ""), await Rc(RHead(dd.Doc.Id, 1, 1, 1, 1, jd), RLine1(dd.Doc.Id, 1, 1, dd.Line1, evd, 1, 2m, 20m, 0m), RLine1(dd.Doc.Id, 1, 2, dd.Line2, evd, 2, 1m, 10m, 0m)));
        var zg = await NewDelivery(2m);
        Assert.Equal((null, ""), await Rc(RHead(zg.Doc.Id, 1, 1, 2, 2, null, 1, pres: 1), RLine1(zg.Doc.Id, 1, 1, zg.Line, zg.Event, 1, 2m, 0m, 0m)));   // gross presentation, gross 0: a genuine zero event
        Assert.Equal((4L, 5L), (await RHeaders(), await RLines()));
        Assert.Equal((2L, 2L), (await Sql<long>($"SELECT count(*) FROM {RR.Table} WHERE {RR.Outcome} = 1"), await Sql<long>($"SELECT count(*) FROM {RR.Table} WHERE {RR.Outcome} = 2")));
    }

    /// <summary>A Draft journal under the key planted by DIRECT SQL (created under another key, then re-keyed with the user triggers of the journal table off): the journal service itself now refuses to create a journal beside an outcome 2 record (S4d-6d, addendum 6), so the 0053 database guard is what this test proves.</summary>
    private async Task<Guid> PlantKeyJournal(Guid doc, decimal amount, string key)
    {
        var id = await NewJournal(doc, amount, key + ":planted");
        await Sql($"ALTER TABLE {JE.Table} DISABLE TRIGGER USER; UPDATE {JE.Table} SET {JE.SourceKey} = '{key}' WHERE {JE.Id} = '{id}'; ALTER TABLE {JE.Table} ENABLE TRIGGER USER");
        return id;
    }

    [PostgresFact]
    public async Task The_attempts_follow_the_journal_a_cancelled_journal_frees_the_key_an_outcome_2_record_is_never_superseded_and_the_outcome_may_flip_between_attempts()
    {
        await PrepareRevenue();
        var d = await NewDelivery(2m);
        var j1 = await NewJournal(d.Doc.Id, 10m, RevKey(d.Doc.Id));
        Assert.Equal((null, ""), await Rc(RHead(d.Doc.Id, 1, 1, 1, 2, j1), RLine1(d.Doc.Id, 1, 1, d.Line, d.Event, 1, 2m, 10m, 0m)));
        // while attempt 1 is live (Draft): attempt 2 of any outcome is refused
        var line2 = RLine1(d.Doc.Id, 2, 1, d.Line, d.Event, 1, 2m, 10m, 0m);
        var live = await Rc(RHead(d.Doc.Id, 1, 2, 1, 2, j1), line2);
        Assert.Equal(Guard, live.State);
        Assert.Contains("previous attempt is a journaled record whose journal is cancelled", live.Message);
        await Expect(Guard, RHead(d.Doc.Id, 1, 2, 2, 2, null, 3), RLine1(d.Doc.Id, 2, 1, d.Line, d.Event, 1, 2m, 0m, 0m));
        await CancelJournal(j1);
        await Expect(Guard, RHead(d.Doc.Id, 1, 3, 1, 2, await NewJournal(d.Doc.Id, 10m, RevKey(d.Doc.Id))), RLine1(d.Doc.Id, 3, 1, d.Line, d.Event, 1, 2m, 10m, 0m));   // a gap
        // the cancelled journal cannot back attempt 2; a new journal can; the cancelled attempt stays as history and its lines are no longer live
        await Expect(Guard, RHead(d.Doc.Id, 1, 2, 1, 2, j1), line2);
        var j2 = await NewJournal(d.Doc.Id, 10m, RevKey(d.Doc.Id));
        Assert.Equal((null, ""), await Rc(RHead(d.Doc.Id, 1, 2, 1, 2, j2), line2));
        Assert.Equal((2L, 2L), (await RHeaders(), await RLines()));
        // a Reversed journal keeps its key and allows no new attempt
        await ReverseJournal(j2);
        await Expect(Guard, RHead(d.Doc.Id, 1, 3, 2, 2, null, 3), RLine1(d.Doc.Id, 3, 1, d.Line, d.Event, 1, 2m, 0m, 0m));

        // the flip: attempt 1 JOURNALED (gross presentation), cancelled; attempt 2 NO JOURNAL (net presentation: the mapping changed): allowed; an outcome 2 record is never superseded and never sits beside a live journaled one
        var f = await NewDelivery(2m);
        var jf = await NewJournal(f.Doc.Id, 5m, RevKey(f.Doc.Id));
        Assert.Equal((null, ""), await Rc(RHead(f.Doc.Id, 1, 1, 1, 2, jf, null, 1), RLine1(f.Doc.Id, 1, 1, f.Line, f.Event, 1, 2m, 5m, 5m)));   // gross presentation: debit total = gross 5
        await CancelJournal(jf);
        Assert.Equal((null, ""), await Rc(RHead(f.Doc.Id, 1, 2, 2, 2, null, 1, 2), RLine1(f.Doc.Id, 2, 1, f.Line, f.Event, 1, 2m, 5m, 5m)));
        var superseded = await Rc(RHead(f.Doc.Id, 1, 3, 1, 2, await PlantKeyJournal(f.Doc.Id, 5m, RevKey(f.Doc.Id))), RLine1(f.Doc.Id, 3, 1, f.Line, f.Event, 1, 2m, 5m, 0m));
        Assert.Equal(Guard, superseded.State);
        await Expect(Guard, RHead(f.Doc.Id, 1, 3, 2, 2, null, 1), RLine1(f.Doc.Id, 3, 1, f.Line, f.Event, 1, 2m, 5m, 5m));
        Assert.Equal(2L, await Sql<long>($"SELECT count(*) FROM {RR.Table} WHERE {RR.DocumentId} = '{f.Doc.Id}'"));
    }
}

/// <summary>
/// The kind 2 (unbilled reconciliation) line guard of migration 0053 against the recognition it reconciles: partial invoicing under CUMULATIVE rounding with zero-release links, the final flag and the final equality, zero-net and fully discounted deliveries,
/// the liveness of the recognition (posted, not reversed, no reversal in flight, no return link) and the attempts. The database enforces the BOUNDS and the final equality; the exactness of a non-final amount is judged by the service and the pure judge (S4d-6a).
/// </summary>
public class RevenueReconciliationTests : RevenueRecordBase
{

    [PostgresFact]
    public async Task Partial_invoicing_qty_5_net_3_releases_1_0_1_0_1_zero_links_are_recorded_and_the_final_flag_and_the_final_equality_are_enforced()
    {
        await PrepareRevenue();
        var d = await NewDelivery(5m);
        Assert.NotNull(await Recognize(d, 3m, 0m));                                                                                              // net 3, journal 3, POSTED
        var s1 = await NewStep(d, 1m, 1m);
        Assert.Equal((null, ""), await Rc(Rec2(s1, d, 1m, false)));                                                                              // cumulative 1 of 5: release round(3 x 1 / 5) = 1
        var s2 = await NewStep(d, 1m, 0m);
        var nonZero = await Rc(Rec2(s2, d, 1m, false));                                                                                          // an outcome 2 header has amount 0 only
        Assert.Equal(Guard, nonZero.State);
        Assert.Contains("has amount 0", nonZero.Message);
        Assert.Equal((null, ""), await Rc(Rec2(s2, d, 0m, false)));                                                                              // cumulative 2: round(1.2) = 1, release 0: the zero link IS recorded (quantity advances)
        var s3 = await NewStep(d, 1m, 1m);
        var early = await Rc(Rec2(s3, d, 1m, true));                                                                                             // final flag at cumulative quantity 3 of 5
        Assert.Equal(Guard, early.State);
        Assert.Contains("final exactly when", early.Message);
        var over = await Rc(Rec2(s3, d, 4m, false));                                                                                             // cumulative amount 1 + 0 + 4 above the recognised net 3
        Assert.Equal(Guard, over.State);
        Assert.Contains("never exceeds its recognised net", over.Message);
        Assert.Equal((null, ""), await Rc(Rec2(s3, d, 1m, false)));                                                                              // cumulative 3: round(1.8) = 2, release 1
        var s4 = await NewStep(d, 1m, 0m);
        Assert.Equal((null, ""), await Rc(Rec2(s4, d, 0m, false)));                                                                              // cumulative 4: round(2.4) = 2, release 0
        var s5 = await NewStep(d, 1m, 1m);
        await Expect(Guard, Rec2(s5, d, 1m, false));                                                                           // cumulative quantity reaches the recognised quantity: final is mandatory
        var strand = await Rc(Rec2(s5, d, 0m, true));                                                                                            // a final link that leaves 1 stranded in the unbilled account
        Assert.Equal(Guard, strand.State);
        await Expect(Guard, Rec2(s5, d, 0m, true));
        var overFinal = await Rc(Rec2(s5, d, 2m, true));                                                                                         // a final link that releases more than the residual
        Assert.Equal(Guard, overFinal.State);
        Assert.Contains("never exceeds its recognised net", overFinal.Message);
        Assert.Equal((null, ""), await Rc(Rec2(s5, d, 1m, true)));                                                                               // the residual lands on the final link: cumulative 3 = recognised net
        Assert.Equal((5L, 3m), (await Sql<long>($"SELECT sum({RRL.Quantity})::bigint FROM {RRL.Table} WHERE {RRL.EventKind} = 2"), await Sql<decimal>($"SELECT sum({RRL.Amount}) FROM {RRL.Table} WHERE {RRL.EventKind} = 2")));
        Assert.Equal((3L, 2L), (await Sql<long>($"SELECT count(*) FROM {RR.Table} WHERE {RR.EventKind} = 2 AND {RR.Outcome} = 1"), await Sql<long>($"SELECT count(*) FROM {RR.Table} WHERE {RR.EventKind} = 2 AND {RR.Outcome} = 2 AND {RR.ZeroReason} = 2")));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {RRL.Table} WHERE {RRL.EventKind} = 2 AND {RRL.IsFinal}"));
    }

    [PostgresFact]
    public async Task The_partial_invoicing_cases_qty_2_net_1_qty_3_net_2_qty_5_net_1_end_with_a_zero_final_link_and_the_database_leaves_the_non_final_amounts_to_the_judge()
    {
        await PrepareRevenue();
        // qty 2 / net 1: cumulative rounding half away from zero releases 1 then 0; the final link is a ZERO release (outcome 2, final true, cumulative equality holds)
        var a = await NewDelivery(2m);
        await Recognize(a, 1m, 0m);
        Assert.Equal((null, ""), await Rc(Rec2(await NewStep(a, 1m, 1m), a, 1m, false)));
        var a2 = await NewStep(a, 1m, 0m);
        await Expect(Guard, Rec2(a2, a, 0m, false));                                                                           // quantity 2 of 2 without the final flag
        Assert.Equal((null, ""), await Rc(Rec2(a2, a, 0m, true)));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {RR.Table} h JOIN {RRL.Table} l ON l.{RRL.DocumentId} = h.{RR.DocumentId} AND l.{RRL.EventKind} = h.{RR.EventKind} AND l.{RRL.Attempt} = h.{RR.Attempt} WHERE h.{RR.Outcome} = 2 AND h.{RR.EventKind} = 2 AND l.{RRL.IsFinal}"));
        // qty 3 / net 2: 1, 0, 1
        var b = await NewDelivery(3m);
        await Recognize(b, 2m, 0m);
        Assert.Equal((null, ""), await Rc(Rec2(await NewStep(b, 1m, 1m), b, 1m, false)));
        Assert.Equal((null, ""), await Rc(Rec2(await NewStep(b, 1m, 0m), b, 0m, false)));
        Assert.Equal((null, ""), await Rc(Rec2(await NewStep(b, 1m, 1m), b, 1m, true)));
        // qty 5 / net 1: 0, 0, 1, 0, 0 (the zero links before the first release, and the zero final link)
        var c = await NewDelivery(5m);
        await Recognize(c, 1m, 0m);
        Assert.Equal((null, ""), await Rc(Rec2(await NewStep(c, 1m, 0m), c, 0m, false)));
        Assert.Equal((null, ""), await Rc(Rec2(await NewStep(c, 1m, 0m), c, 0m, false)));
        Assert.Equal((null, ""), await Rc(Rec2(await NewStep(c, 1m, 1m), c, 1m, false)));
        Assert.Equal((null, ""), await Rc(Rec2(await NewStep(c, 1m, 0m), c, 0m, false)));
        var last = await NewStep(c, 1m, 0m);
        await Expect(Guard, Rec2(last, c, 0m, false));
        Assert.Equal((null, ""), await Rc(Rec2(last, c, 0m, true)));
        // the database bounds the SUM and the final equality; it does not re-derive the cumulative-rounding amount of a non-final link (the judge does): qty 2 / net 4 may release the whole net on the first link, then 0 on the final one
        var e = await NewDelivery(2m);
        await Recognize(e, 4m, 0m);
        Assert.Equal((null, ""), await Rc(Rec2(await NewStep(e, 1m, 4m), e, 4m, false)));
        Assert.Equal((null, ""), await Rc(Rec2(await NewStep(e, 1m, 0m), e, 0m, true)));
        // a FINAL zero link that would strand part of the net in the unbilled account is refused by the database itself (an outcome 2 final link: no journal total can stand in for the rule): cumulative amount 1 of 4
        var g = await NewDelivery(2m);
        await Recognize(g, 4m, 0m);
        Assert.Equal((null, ""), await Rc(Rec2(await NewStep(g, 1m, 1m), g, 1m, false)));
        var stranded = await Rc(Rec2(await NewStep(g, 1m, 0m), g, 0m, true));
        Assert.Equal(Guard, stranded.State);
        Assert.Contains("brings the reconciled amount", stranded.Message);
        // a release above the recognised net is refused whatever the flag
        var f = await NewDelivery(2m);
        await Recognize(f, 4m, 0m);
        await Expect(Guard, Rec2(await NewStep(f, 1m, 5m), f, 5m, false));
    }

    [PostgresFact]
    public async Task Zero_net_and_fully_discounted_deliveries_are_reconciled_with_a_zero_release_and_a_non_zero_release_against_them_is_refused()
    {
        await PrepareRevenue();
        // zero net (NET presentation, fully discounted: gross 5, discount 5): recognition outcome 2; the whole-quantity invoice releases 0 and is final
        var z = await NewDelivery(2m);
        Assert.Null(await Recognize(z, 5m, 5m));
        var s = await NewStep(z, 2m, 0m);
        Assert.Equal((null, ""), await Rc(Rec2(s, z, 0m, true)));
        // a non-zero release against an outcome 2 recognition (the recognised net is 0)
        var y = await NewDelivery(2m);
        Assert.Null(await Recognize(y, 0m, 0m, zeroReason: 1));
        var refused = await Rc(Rec2(await NewStep(y, 2m, 1m), y, 1m, true));
        Assert.Equal(Guard, refused.State);
        Assert.Contains("never exceeds its recognised net", refused.Message);
        // GROSS presentation, fully discounted: the recognition IS journaled (debit total = gross 5, net 0); its invoice releases 0
        var g = await NewDelivery(2m);
        var jg = await Recognize(g, 5m, 5m, pres: 1);
        Assert.NotNull(jg);
        Assert.Equal((null, ""), await Rc(Rec2(await NewStep(g, 2m, 0m), g, 0m, true)));
        // the same fully discounted event under NET presentation with that journal is refused: the debit total (5) differs from the recorded net (0)
        var h = await NewDelivery(2m);
        var jh = await NewJournal(h.Doc.Id, 5m, RevKey(h.Doc.Id));
        await Expect(Guard, RHead(h.Doc.Id, 1, 1, 1, 2, jh, null, 2), RLine1(h.Doc.Id, 1, 1, h.Line, h.Event, 1, 2m, 5m, 5m));
        // an unposted outcome 1 recognition is still refused for its invoice
        var u = await NewDelivery(2m);
        await Recognize(u, 4m, 0m, post: false);
        var unposted = await Rc(Rec2(await NewStep(u, 2m, 4m), u, 4m, true));
        Assert.Equal(Guard, unposted.State);
        Assert.Contains("posted journal", unposted.Message);
    }

    [PostgresFact]
    public async Task The_recognition_must_be_live_posted_not_reversed_no_reversal_in_flight_no_return_link_and_the_line_must_name_the_delivery_line_its_link_leaves()
    {
        await PrepareRevenue();
        // Draft, Pending, then Posted
        var d = await NewDelivery(2m);
        var jd = (await Recognize(d, 4m, 0m, post: false))!.Value;
        var s = await NewStep(d, 2m, 4m);
        await Expect(Guard, Rec2(s, d, 4m, true));                                                                             // Draft
        var draft = (await Journal.GetAsync(Company.Id, jd))!;
        Ok(await Journal.SubmitAsync(Admin.Id, Company.Id, jd, draft.Header.Revision));
        await Expect(Guard, Rec2(s, d, 4m, true));                                                                             // Pending
        // the line must name the delivery line its link leaves, the link of the invoice line with the recorded quantity
        var other = await NewDelivery(2m);
        await Recognize(other, 4m, 0m);
        await PostPending(jd);
        var wrongRec = await Rc(Rec2(s, d, 4m, true).Select((q, i) => i == 1 ? RLine2(s.Invoice, 1, 1, s.Line, s.Link, other.Doc.Id, 1, 1, 2m, 4m, true) : q).ToArray());
        Assert.Equal(Guard, wrongRec.State);
        Assert.Contains("delivery line its link leaves", wrongRec.Message);
        var wrongQty = await Rc(Rec2(s, d, 4m, true, qty: 1m));
        Assert.Equal(Guard, wrongQty.State);
        Assert.Contains("with the recorded quantity", wrongQty.Message);
        await Expect(Guard, Rec2(s, d, 4m, true).Select((q, i) => i == 1 ? RLine2(s.Invoice, 1, 1, s.Line, Guid.NewGuid(), d.Doc.Id, 1, 1, 2m, 4m, true) : q).ToArray());   // no such link
        Assert.Equal((null, ""), await Rc(Rec2(s, d, 4m, true)));                                                                                // Posted: accepted

        // Cancelled journal
        var c = await NewDelivery(2m);
        var jc = (await Recognize(c, 4m, 0m, post: false))!.Value;
        await CancelJournal(jc);
        await Expect(Guard, Rec2(await NewStep(c, 2m, 4m), c, 4m, true));
        // Reversed journal
        var r = await NewDelivery(2m);
        var jr = (await Recognize(r, 4m, 0m, post: false))!.Value;
        await ReverseJournal(jr);
        await Expect(Guard, Rec2(await NewStep(r, 2m, 4m), r, 4m, true));
        // a reversal IN FLIGHT (drafted, not posted): refused; cancelled reversal: accepted again
        var f = await NewDelivery(2m);
        var jf = (await Recognize(f, 4m, 0m))!.Value;
        var posted = (await Journal.GetAsync(Company.Id, jf))!;
        var rev = Ok(await Journal.ReverseAsync(Admin.Id, Company.Id, jf, posted.Header.Revision, new ReversalInput(Day, "reverse")));
        var sf = await NewStep(f, 2m, 4m);
        var inFlight = await Rc(Rec2(sf, f, 4m, true));
        Assert.Equal(Guard, inFlight.State);
        Assert.Contains("not being reversed", inFlight.Message);
        await CancelJournal(rev.Header.Id);
        Assert.Equal((null, ""), await Rc(Rec2(sf, f, 4m, true)));
        // a delivery line with a RETURN link is never reconciled
        var t = await NewDelivery(4m);
        await Recognize(t, 8m, 0m);
        var returnDoc = await Approved(1, 3, (Item, Unit, 4m));
        Assert.Equal((null, ""), await Rc(LinkSql(t.Doc.Id, t.Line, returnDoc.Id, await LineId(returnDoc.Id, 1), 3, "1")));
        var returned = await Rc(Rec2(await NewStep(t, 3m, 6m), t, 6m, false));
        Assert.Equal(Guard, returned.State);
        Assert.Contains("return link", returned.Message);
    }

    [PostgresFact]
    public async Task A_cancelled_attempt_is_not_counted_the_re_created_attempt_reconciles_the_same_link_and_a_second_live_attempt_is_refused()
    {
        await PrepareRevenue();
        var d = await NewDelivery(2m);
        await Recognize(d, 4m, 0m);
        var s = await NewStep(d, 2m, 4m);
        Assert.Equal((null, ""), await Rc(Rec2(s, d, 4m, true)));
        // attempt 2 while attempt 1 is live: refused by the header guard (and the cumulative bound would refuse it too)
        await Expect(Guard, RHead(s.Invoice, 2, 2, 1, 2, s.Journal), RLine2(s.Invoice, 2, 1, s.Line, s.Link, d.Doc.Id, 1, 1, 2m, 4m, true));
        // the journal is cancelled: its key is free and attempt 1 stops counting; attempt 2 reconciles the SAME link and is accepted (counted twice it would exceed the recognition)
        await CancelJournal(s.Journal!.Value);
        var j2 = await NewJournal(s.Invoice, 4m, RecKey(s.Invoice));
        Assert.Equal((null, ""), await Rc(RHead(s.Invoice, 2, 2, 1, 2, j2), RLine2(s.Invoice, 2, 1, s.Line, s.Link, d.Doc.Id, 1, 1, 2m, 4m, true)));
        Assert.Equal((2L, 2L), (await Sql<long>($"SELECT count(*) FROM {RR.Table} WHERE {RR.DocumentId} = '{s.Invoice}'"), await Sql<long>($"SELECT count(*) FROM {RRL.Table} WHERE {RRL.DocumentId} = '{s.Invoice}'")));
        // the live cumulative is 2 of 2 and 4 of 4: nothing more fits
        await Expect(Guard, RHead(s.Invoice, 2, 3, 2, 2, null, 2), RLine2(s.Invoice, 3, 1, s.Line, s.Link, d.Doc.Id, 1, 1, 2m, 0m, true));
    }
}

/// <summary>The kind 1 LINE guard of migration 0053: the whole quantity, the outbound event line of a STOCK-BEARING line and none for a non-stock line, the amounts of a line (net = gross minus discount), zero lines inside a journaled header, the live uniqueness across attempts; append-only and every bypass; company isolation.</summary>
public class RevenueRecognitionLineTests : RevenueRecordBase
{
    [PostgresFact]
    public async Task Every_structural_violation_of_a_kind_1_line_is_refused_a_non_stock_line_names_no_event_line_and_a_zero_line_lives_inside_a_journaled_header()
    {
        await PrepareRevenue();
        var d = await NewDelivery(4m);
        var e = await NewDelivery(2m);
        var j = await NewJournal(d.Doc.Id, 10m, RevKey(d.Doc.Id));
        var head = RHead(d.Doc.Id, 1, 1, 1, 2, j);

        // the guard of the line (P0001): the transaction id, the document line of another document, a quantity that is not the whole one, the event line rules
        await Expect(Guard, head, RLine1(d.Doc.Id, 1, 1, d.Line, d.Event, 1, 4m, 10m, 0m, txid: "txid_current() + 1"));
        await Expect(Guard, head, RLine1(d.Doc.Id, 1, 1, e.Line, e.Event, 1, 2m, 10m, 0m));                                                      // a line of ANOTHER document
        var partial = await Rc(head, RLine1(d.Doc.Id, 1, 1, d.Line, d.Event, 1, 3m, 10m, 0m));
        Assert.Equal(Guard, partial.State);
        Assert.Contains("whole quantity", partial.Message);
        var noEvent = await Rc(head, RLine1(d.Doc.Id, 1, 1, d.Line, null, null, 4m, 10m, 0m));                                                   // a goods line names its outbound event line
        Assert.Equal(Guard, noEvent.State);
        Assert.Contains("names its outbound event line", noEvent.Message);
        await Expect(Guard, head, RLine1(d.Doc.Id, 1, 1, d.Line, d.Event, 7, 4m, 10m, 0m));                                                      // no such event line
        await Expect(Guard, head, RLine1(d.Doc.Id, 1, 1, d.Line, e.Event, 1, 4m, 10m, 0m));                                                      // the event line of another document
        // the table CHECK and the keys (the guard passes first)
        await Expect(Check, head, RLine1(d.Doc.Id, 1, 1, d.Line, d.Event, 1, 4m, 5m, 6m, net: -1m));                                            // discount above gross
        await Expect(Check, head, RLine1(d.Doc.Id, 1, 1, d.Line, d.Event, 1, 4m, 10m, 0m, net: 9m));                                            // net is gross minus discount
        await Expect(Check, head, RLine1(d.Doc.Id, 1, 1, d.Line, d.Event, 1, 4m, -1m, 0m));                                                     // no negative gross
        await Expect(Check, head, RLine1(d.Doc.Id, 1, 0, d.Line, d.Event, 1, 4m, 10m, 0m));
        await Expect(Check, head, RLine1(d.Doc.Id, 1, 10001, d.Line, d.Event, 1, 4m, 10m, 0m));
        await Expect(Unique, head, RLine1(d.Doc.Id, 1, 1, d.Line, d.Event, 1, 4m, 5m, 0m), RLine1(d.Doc.Id, 1, 2, d.Line, d.Event, 1, 4m, 5m, 0m));   // one line per document line and attempt
        Assert.Equal(0L, await RHeaders());
        Assert.Equal((null, ""), await Rc(head, RLine1(d.Doc.Id, 1, 1, d.Line, d.Event, 1, 4m, 10m, 0m)));

        // a NON-STOCK (service) line has NO event line (the NULL-versus-goods rule reads the item in another table: a trigger guard); a line that names one is refused
        var sv = await ServiceDocument(2, 2, 1m);
        var svLine = await LineId(sv.Id, 1);
        var jsv = await NewJournal(sv.Id, 10m, RevKey(sv.Id));
        var evs = Guid.NewGuid();
        Assert.Equal((null, ""), await Rc(EventSql(evs, sv.Id, 2, 1, await StockDoc(), 1), EventLineSql(evs, 1, svLine, "1")));
        var named = await Rc(RHead(sv.Id, 1, 1, 1, 2, jsv), RLine1(sv.Id, 1, 1, svLine, evs, 1, 1m, 10m, 0m));
        Assert.Equal(Guard, named.State);
        Assert.Contains("names no event line", named.Message);
        Assert.Equal((null, ""), await Rc(RHead(sv.Id, 1, 1, 1, 2, jsv), RLine1(sv.Id, 1, 1, svLine, null, null, 1m, 10m, 0m)));

        // a MIXED document: the whole event is journaled; its zero line (fully discounted) is recorded inside the journaled header with amount 0 (no-journal is a property of a whole event, never of a line)
        var dd = await Fix();
        var evd = await Issued(dd);
        var jd = await NewJournal(dd.Doc.Id, 5m, RevKey(dd.Doc.Id));
        Assert.Equal((null, ""), await Rc(RHead(dd.Doc.Id, 1, 1, 1, 1, jd), RLine1(dd.Doc.Id, 1, 1, dd.Line1, evd, 1, 2m, 20m, 20m), RLine1(dd.Doc.Id, 1, 2, dd.Line2, evd, 2, 1m, 10m, 5m)));
        Assert.Equal([0m, 5m], await SqlList<decimal>($"SELECT {RRL.Amount} FROM {RRL.Table} WHERE {RRL.DocumentId} = '{dd.Doc.Id}' ORDER BY {RRL.LineNo}"));

        // the LIVE uniqueness across attempts is a defence in depth behind the header guard: a second LIVE zero-value header written with the header guard switched off for ONE transaction (transactional DDL, test only) is refused at its line
        var z = await NewDelivery(2m);
        Assert.Equal((null, ""), await Rc(RHead(z.Doc.Id, 1, 1, 2, 2, null, 3), RLine1(z.Doc.Id, 1, 1, z.Line, z.Event, 1, 2m, 1m, 1m)));
        var second = await Rc($"ALTER TABLE {RR.Table} DISABLE TRIGGER {RR.TrRow}", RHead(z.Doc.Id, 1, 2, 2, 2, null, 3), RLine1(z.Doc.Id, 2, 1, z.Line, z.Event, 1, 2m, 1m, 1m));
        Assert.Equal(Guard, second.State);
        Assert.Contains("at most one live revenue recognition line", second.Message);
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {RR.Table} WHERE {RR.DocumentId} = '{z.Doc.Id}'"));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM pg_trigger WHERE tgname = '{RR.TrRow}' AND tgenabled <> 'O'"));                // the rollback restored the trigger
    }

    [PostgresFact]
    public async Task Records_are_append_only_and_every_bypass_attempt_is_refused()
    {
        await PrepareRevenue();
        var d = await NewDelivery(4m);
        var j = await NewJournal(d.Doc.Id, 10m, RevKey(d.Doc.Id));
        Assert.Equal((null, ""), await Rc(RHead(d.Doc.Id, 1, 1, 1, 2, j), RLine1(d.Doc.Id, 1, 1, d.Line, d.Event, 1, 4m, 10m, 0m)));
        var snapshot = await RSnapshot();
        // UPDATE, DELETE and TRUNCATE by anybody, on the header and on the lines
        Assert.Equal(Guard, (await Tx($"UPDATE {RR.Table} SET {RR.Attempt} = 7")).State);
        Assert.Equal(Guard, (await Tx($"UPDATE {RR.Table} SET {RR.Outcome} = 2, {RR.JournalEntryId} = NULL, {RR.ZeroReason} = 1")).State);        // a record can never change its meaning
        Assert.Equal(Guard, (await Tx($"UPDATE {RRL.Table} SET {RRL.Amount} = 0, {RRL.Discount} = {RRL.Gross}")).State);
        Assert.Equal(Guard, (await Tx($"DELETE FROM {RR.Table}")).State);
        Assert.Equal(Guard, (await Tx($"DELETE FROM {RRL.Table}")).State);
        Assert.Equal(Guard, (await Tx($"TRUNCATE {RR.Table}, {RRL.Table}")).State);
        Assert.NotNull((await Tx($"TRUNCATE {RRL.Table}")).State);
        Assert.NotNull((await Tx($"TRUNCATE {RR.Table}")).State);
        // an UPDATE and a DELETE INSIDE the inserting transaction (the TG_OP clause: the same-transaction rules alone would let them pass)
        var g = await NewDelivery(2m);
        var jg = await NewJournal(g.Doc.Id, 5m, RevKey(g.Doc.Id));
        string[] Std() => [RHead(g.Doc.Id, 1, 1, 1, 2, jg), RLine1(g.Doc.Id, 1, 1, g.Line, g.Event, 1, 2m, 5m, 0m)];
        Assert.Equal(Guard, (await Rc([.. Std(), $"UPDATE {RR.Table} SET {RR.RecordedAtUtc} = now() WHERE {RR.DocumentId} = '{g.Doc.Id}'"])).State);
        Assert.Equal(Guard, (await Rc([.. Std(), $"UPDATE {RRL.Table} SET {RRL.IsFinal} = true WHERE {RRL.DocumentId} = '{g.Doc.Id}'"])).State);
        Assert.Equal(Guard, (await Rc([.. Std(), $"DELETE FROM {RRL.Table} WHERE {RRL.DocumentId} = '{g.Doc.Id}'"])).State);
        Assert.Equal(Guard, (await Rc([.. Std(), $"DELETE FROM {RR.Table} WHERE {RR.DocumentId} = '{g.Doc.Id}'"])).State);
        // a line in a LATER transaction than its header
        var later = await Rc(RLine1(d.Doc.Id, 1, 2, d.Line, d.Event, 1, 4m, 0m, 0m));
        Assert.Equal(Guard, later.State);
        Assert.Contains("transaction that wrote its record", later.Message);
        // ON CONFLICT: DO NOTHING and DO UPDATE are both refused (the guard fires before the conflict is looked at)
        Assert.Equal(Guard, (await Tx(RHead(d.Doc.Id, 1, 1, 1, 2, j) + " ON CONFLICT DO NOTHING")).State);
        Assert.Equal(Guard, (await Tx(RHead(d.Doc.Id, 1, 1, 1, 2, j) + $" ON CONFLICT ({RR.DocumentId}, {RR.EventKind}, {RR.Attempt}) DO UPDATE SET {RR.Attempt} = 9")).State);
        Assert.Equal(Guard, (await Tx(RLine1(d.Doc.Id, 1, 1, d.Line, d.Event, 1, 4m, 10m, 0m) + " ON CONFLICT DO NOTHING")).State);
        // COPY (binary import) of a header (attempt 2 while attempt 1 is live) and of a line in a later transaction
        await using (var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName)))
        {
            await conn.OpenAsync();
            var header = await Assert.ThrowsAsync<PostgresException>(async () =>
            {
                await using var importer = await conn.BeginBinaryImportAsync($"COPY {RR.Table} ({RR.DocumentId}, {RR.EventKind}, {RR.Attempt}, {RR.EventKey}, {RR.Outcome}, {RR.ZeroReason}, {RR.Mode}, {RR.Presentation}, {RR.MappingVersionId}, {RR.ReceivableAccountId}, {RR.UnbilledAccountId}, {RR.JournalEntryId}, {RR.CreatedBy}, {RR.RecordedAtUtc}) FROM STDIN (FORMAT BINARY)");
                await importer.StartRowAsync();
                await importer.WriteAsync(d.Doc.Id, NpgsqlDbType.Uuid); await importer.WriteAsync((short)1, NpgsqlDbType.Smallint); await importer.WriteAsync(2, NpgsqlDbType.Integer); await importer.WriteAsync(RevKey(d.Doc.Id), NpgsqlDbType.Varchar);
                await importer.WriteAsync((short)1, NpgsqlDbType.Smallint); await importer.WriteNullAsync(); await importer.WriteAsync((short)2, NpgsqlDbType.Smallint); await importer.WriteAsync((short)2, NpgsqlDbType.Smallint);
                await importer.WriteAsync(Mapping, NpgsqlDbType.Uuid); await importer.WriteAsync(R, NpgsqlDbType.Uuid); await importer.WriteAsync(U, NpgsqlDbType.Uuid); await importer.WriteAsync(j, NpgsqlDbType.Uuid); await importer.WriteAsync(Admin.Id, NpgsqlDbType.Uuid); await importer.WriteAsync(DateTime.UtcNow, NpgsqlDbType.TimestampTz);
                await importer.CompleteAsync();
            });
            Assert.Equal(Guard, header.SqlState);
        }
        Assert.Equal("42501", (await Tx("SET session_replication_role = replica")).State);
        Assert.Equal(snapshot, await RSnapshot());
        Assert.Equal((1L, 1L), (await RHeaders(), await RLines()));                                                                              // only the original record: every refused attempt left nothing
    }

    [PostgresFact]
    public async Task Every_recorded_fact_is_company_scoped_a_second_company_has_its_own_empty_tables_and_no_reference_crosses()
    {
        await PrepareRevenue();
        var d = await NewDelivery(4m);
        var j = await NewJournal(d.Doc.Id, 10m, RevKey(d.Doc.Id));
        Assert.Equal((null, ""), await Rc(RHead(d.Doc.Id, 1, 1, 1, 2, j), RLine1(d.Doc.Id, 1, 1, d.Line, d.Event, 1, 4m, 10m, 0m)));
        var other = await ReadyCompany();
        Assert.NotEqual(Company.PhysicalDatabaseName, other.PhysicalDatabaseName);
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(other.PhysicalDatabaseName));
        await conn.OpenAsync();
        foreach (var table in new[] { RR.Table, RRL.Table })
            await using (var q = new NpgsqlCommand($"SELECT count(*) FROM {table}", conn)) Assert.Equal(0L, (long)(await q.ExecuteScalarAsync())!);
        foreach (var sql in new[] { RHead(d.Doc.Id, 1, 1, 1, 2, j), RLine1(d.Doc.Id, 1, 1, d.Line, d.Event, 1, 4m, 10m, 0m) })
        {
            await using var tx = await conn.BeginTransactionAsync();
            var refused = await Assert.ThrowsAsync<PostgresException>(async () =>
            {
                await using var ins = new NpgsqlCommand(sql, conn, tx);                                                                          // the other company holds neither the document, the journal nor the event
                await ins.ExecuteNonQueryAsync();
            });
            Assert.Contains(refused.SqlState, new[] { Guard, Fk });
            await tx.RollbackAsync();
        }
        Assert.Equal((1L, 1L), (await RHeaders(), await RLines()));
    }
}

/// <summary>
/// The CANCELLATION guard of migration 0053 (plan risk 9; the exact shape of 0044 reading accounting facts): an approved document with a journal that is not cancelled under ANY of its three accounting keys, or a live record header of either outcome, cannot be cancelled, sent back
/// or materially changed; a cancelled journal frees it; every legacy cancellation is unchanged; READ COMMITTED for a status change; and the guard serialises with the record write on the document row in both orders.
/// </summary>
public class RevenueRecordCancelGuardTests : RevenueRecordBase
{
    private static string Upd(Guid id, string set) => $"UPDATE {CD.Table} SET {set}, {CD.Revision} = {CD.Revision} + 1 WHERE {CD.Id} = '{id}'";
    private static string Cancel(Guid id) => Upd(id, $"{CD.Status} = 5");

    private async Task Refused(string what, Guid id)
    {
        foreach (var (name, sql) in new[] { ("cancel", Cancel(id)), ("send back", Upd(id, $"{CD.Status} = 1")), ("currency", Upd(id, $"{CD.Currency} = 'usd'")), ("date", Upd(id, $"{CD.DocumentDate} = '2026-06-16'")), ("mode", Upd(id, $"{CD.Mode} = 3 - {CD.Mode}")), ("party", Upd(id, $"{CD.PartyId} = '{Guid.NewGuid()}'")) })
        {
            var r = await Tx(sql);
            Assert.True(r.State == Guard, $"{what}: {name} must be refused by a guard: {r.State} {r.Message}");
        }
        Assert.Equal((short)CommercialStatus.Approved, await Sql<short>($"SELECT {CD.Status} FROM {CD.Table} WHERE {CD.Id} = '{id}'"));
    }

    [PostgresFact]
    public async Task An_approved_document_with_a_live_journal_under_any_of_its_three_keys_or_a_live_record_cannot_leave_approved_and_every_legacy_cancellation_is_unchanged()
    {
        await PrepareRevenue();
        // ACCEPT TABLE: every legacy cancellation, all roles and shapes, with and without links, unchanged (no accounting key, no record)
        var order = await Approved(1, 0, (Item, Unit, 5m));
        var order2 = await Approved(1, 0, (Item, Unit, 5m));
        var direct = await Approved(1, 1, (Item, Unit, 5m));
        var separate = await Approved(2, 1, (Item, Unit, 5m));
        var delivery = await Approved(2, 2, (Item, Unit, 5m));
        var returnDoc = await Approved(1, 3, (Item, Unit, 5m));
        Assert.Equal((null, ""), await Rc(LinkSql(order.Id, await LineId(order.Id, 1), order2.Id, await LineId(order2.Id, 1), 1, "1")));
        var unlinked = await Approved(1, 0, (Item, Unit, 5m));
        foreach (var doc in new[] { unlinked, direct, separate, delivery, returnDoc }) Assert.Equal((null, ""), await Tx(Cancel(doc.Id)));
        var linked = await Tx(Cancel(order.Id));                                                                                                      // a document that is the source of a link stays uncancellable (D-075, the 0030 rule: unchanged, not this guard)
        Assert.Equal((Guard, true), (linked.State, linked.Message.Contains("has links")));
        var edit = await Approved(1, 1, (Item, Unit, 5m));
        var materialEdit = await Tx(Upd(edit.Id, $"{CD.Currency} = 'usd'"));                                                                         // an approved document changes only its note (the 0028 rule, unchanged, not this guard)
        Assert.Equal((Guard, true), (materialEdit.State, materialEdit.Message.Contains("only its note")));
        // a CANCELLED journal under each of the three keys frees the document
        foreach (var suffix in new[] { "revenue", "reconciliation", "cogs" })
        {
            var doc = await Approved(2, 1, (Item, Unit, 1m));
            var stray = await NewJournal(doc.Id, 5m, $"commdoc:{doc.Id:D}:accounting:{suffix}");
            await CancelJournal(stray);
            Assert.Equal((null, ""), await Tx(Cancel(doc.Id)));
        }

        // REFUSALS: a journal that is not cancelled under each key, in each of its states (Draft, Pending, Posted, Reversed)
        foreach (var suffix in new[] { "revenue", "reconciliation", "cogs" })
        {
            var doc = await Approved(2, 1, (Item, Unit, 1m));
            var j = await NewJournal(doc.Id, 5m, $"commdoc:{doc.Id:D}:accounting:{suffix}");
            await Refused($"{suffix} journal Draft", doc.Id);
            var draft = (await Journal.GetAsync(Company.Id, j))!;
            Ok(await Journal.SubmitAsync(Admin.Id, Company.Id, j, draft.Header.Revision));
            await Refused($"{suffix} journal Pending", doc.Id);
            await PostPending(j);
            await Refused($"{suffix} journal Posted", doc.Id);
            var posted = (await Journal.GetAsync(Company.Id, j))!;
            var rev = Ok(await Journal.ReverseAsync(Admin.Id, Company.Id, j, posted.Header.Revision, new ReversalInput(Day, "reverse")));
            await PostJournal(rev.Header.Id);
            await Refused($"{suffix} journal Reversed", doc.Id);
            // a note is not a material field: still allowed on an effected document
            Assert.Equal((null, ""), await Tx(Upd(doc.Id, $"{CD.Note} = 'n'")));
        }
        // a Draft journal that is then CANCELLED frees the document again
        var freed = await Approved(2, 1, (Item, Unit, 1m));
        var jf = await NewJournal(freed.Id, 5m, RecKey(freed.Id));
        await Refused("journal Draft before the cancellation", freed.Id);
        await CancelJournal(jf);
        Assert.Equal((null, ""), await Tx(Cancel(freed.Id)));

        // a LIVE zero-value (outcome 2) record header has no journal at all: it still counts (a service line has no event, so only THIS guard refuses)
        var sv = await ServiceDocument(1, 1, 1m);
        Assert.Equal((null, ""), await Rc(RHead(sv.Id, 1, 1, 2, 1, null, 1, unbilled: "NULL"), RLine1(sv.Id, 1, 1, await LineId(sv.Id, 1), null, null, 1m, 5m, 5m)));
        await Refused("zero-value record", sv.Id);
        // the isolation rule: the status change of an approved document is written at READ COMMITTED only (the check reads the journal table)
        var iso = await Approved(2, 1, (Item, Unit, 1m));
        var r = await Isolated(IsolationLevel.RepeatableRead, Cancel(iso.Id));
        Assert.Equal((Guard, true), (r.State, r.Message.Contains("READ COMMITTED")));
        Assert.Equal((null, ""), await Tx(Cancel(iso.Id)));
    }

    [PostgresFact]
    public async Task The_cancellation_guard_and_the_record_write_serialise_on_the_document_row_in_both_orders_and_never_deadlock()
    {
        await PrepareRevenue();
        // a direct-mode invoice with a SERVICE line has no event and no link: only THIS guard can refuse its cancellation once a record exists
        string[] Rec(Guid doc, Guid line) => [RHead(doc, 1, 1, 2, 1, null, 1, unbilled: "NULL"), RLine1(doc, 1, 1, line, null, null, 1m, 5m, 5m)];
        // ORDER A: the record is written first and holds the document row; the cancellation waits and, after the commit, is refused
        var x = await ServiceDocument(1, 1, 1m);
        var xl = await LineId(x.Id, 1);
        await using var a = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await using var b = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await a.OpenAsync(); await b.OpenAsync();
        var ta = await a.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        foreach (var sql in Rec(x.Id, xl)) { await using var c = new NpgsqlCommand(sql, a, ta); await c.ExecuteNonQueryAsync(); }
        var cancel = Task.Run(async () =>
        {
            await using var tb = await b.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            try { await using var c = new NpgsqlCommand(Cancel(x.Id), b, tb) { CommandTimeout = 30 }; await c.ExecuteNonQueryAsync(); await tb.CommitAsync(); return (string?)null; }
            catch (PostgresException ex) { await tb.RollbackAsync(); return ex.SqlState; }
        });
        await Task.Delay(700);
        Assert.False(cancel.IsCompleted);                                                                                                         // the cancellation waits for the record
        await ta.CommitAsync();
        Assert.Equal(Guard, await cancel);
        Assert.Equal((short)CommercialStatus.Approved, await Sql<short>($"SELECT {CD.Status} FROM {CD.Table} WHERE {CD.Id} = '{x.Id}'"));

        // ORDER B: the cancellation is first and holds the document row; the record waits and, after the commit, is refused (the document is no longer approved)
        var y = await ServiceDocument(1, 1, 1m);
        var yl = await LineId(y.Id, 1);
        var tb2 = await b.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        await using (var c = new NpgsqlCommand(Cancel(y.Id), b, tb2)) await c.ExecuteNonQueryAsync();
        var write = Task.Run(async () =>
        {
            await using var ta2 = await a.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            try { foreach (var sql in Rec(y.Id, yl)) { await using var c = new NpgsqlCommand(sql, a, ta2) { CommandTimeout = 30 }; await c.ExecuteNonQueryAsync(); } await ta2.CommitAsync(); return (string?)null; }
            catch (PostgresException ex) { await ta2.RollbackAsync(); return ex.SqlState; }
        });
        await Task.Delay(700);
        Assert.False(write.IsCompleted);
        await tb2.CommitAsync();
        Assert.Equal(Guard, await write);
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {RR.Table} WHERE {RR.DocumentId} = '{x.Id}'"));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {RR.Table} WHERE {RR.DocumentId} = '{y.Id}'"));
    }
}

/// <summary>
/// The reconciliation LATE-LINK guard of migration 0053 (its own D-354 ledger row): an Invoices link into an invoice with a journal under its reconciliation key that is not cancelled, or a LIVE kind 2 header of either outcome, is refused; every legacy link and every invoice with
/// no such fact is accepted. Each in THREE trigger firing orders (the default one, this trigger renamed to fire first and last: the verdict never depends on it), next to the 0030, 0039, 0045 and 0052 triggers; and its lock serialises with the record write.
/// </summary>
public class RevenueRecordLateLinkTests : RevenueRecordBase
{
    private const string First = "r_00000000", Last = "r_ffffffff";

    private async Task<(string? State, string Message)> Probe(string linkSql, string? renameTo)
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        try
        {
            if (renameTo is not null) { await using var rn = new NpgsqlCommand($"ALTER TRIGGER {Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReconciliationLateLinkGuard.TrGuard} ON {DL.Table} RENAME TO {renameTo}", conn, tx); await rn.ExecuteNonQueryAsync(); }
            await using var ins = new NpgsqlCommand(linkSql, conn, tx);
            await ins.ExecuteNonQueryAsync();
            return (null, "");
        }
        catch (PostgresException ex) { return (ex.SqlState, ex.MessageText); }
        finally { await tx.RollbackAsync(); }
    }

    private async Task Accepted(string what, string linkSql)
    {
        foreach (var order in new string?[] { null, First, Last }) { var r = await Probe(linkSql, order); Assert.True(r == (null, ""), $"{what} must be accepted (trigger order {order ?? "default"}): {r.Message}"); }
    }

    private async Task Refused(string what, string linkSql, string message)
    {
        foreach (var order in new string?[] { null, First, Last })
        {
            var r = await Probe(linkSql, order);
            Assert.True(r.State == Guard && r.Message.Contains(message), $"{what} must be refused with '{message}' (trigger order {order ?? "default"}): {r.State} {r.Message}");
        }
    }

    /// <summary>A two-line separate-mode invoice whose line 1 is covered by a delivery (the recognition of that delivery is outcome 1, Posted, or zero-net) and the candidate link of line 2 from a second delivery.</summary>
    private async Task<Step> WithJournal(Step s, decimal amount) => s with { Journal = await NewJournal(s.Invoice, amount, RecKey(s.Invoice)) };

    private async Task<(Deliv First, Step Step, string Candidate, Guid InvoiceLine1, Guid Invoice)> Pair(decimal gross, decimal discount)
    {
        var d1 = await NewDelivery(1m);
        await Recognize(d1, gross, discount);
        var d2 = await NewDelivery(1m);
        var invoice = await Approved(2, 1, (Item, Unit, 1m), (Item, Unit, 1m));
        var line1 = await LineId(invoice.Id, 1);
        var link = Guid.NewGuid();
        Assert.Equal((null, ""), await Rc(LinkSqlWithId(link, d1.Doc.Id, d1.Line, invoice.Id, line1, 2, "1")));
        var step = new Step(invoice.Id, line1, link, null, 1m);
        var candidate = LinkSql(d2.Doc.Id, d2.Line, invoice.Id, await LineId(invoice.Id, 2), 2, "1");
        return (d1, step, candidate, line1, invoice.Id);
    }

    [PostgresFact]
    public async Task The_accept_table_every_legacy_link_and_every_invoice_with_no_live_reconciliation_fact_is_accepted_the_live_facts_refuse_in_every_trigger_order_and_a_cancelled_reconciliation_frees_the_invoice()
    {
        await PrepareRevenue();
        var order = await Approved(1, 0, (Item, Unit, 10m));
        var order2 = await Approved(1, 0, (Item, Unit, 10m));
        var legacyInvoice = await Approved(1, 0, (Item, Unit, 10m));
        async Task<Guid> L1(CommercialDocumentView d) => await LineId(d.Id, 1);
        await Accepted("kind 1, order to order (legacy)", LinkSql(order.Id, await L1(order), order2.Id, await L1(order2), 1, "1"));
        await Accepted("kind 2, order to a role 0 invoice (invoice-based legacy)", LinkSql(order.Id, await L1(order), legacyInvoice.Id, await L1(legacyInvoice), 2, "1"));
        await Accepted("kind 4, amendment between role 0 documents", LinkSql(order.Id, await L1(order), order2.Id, await L1(order2), 4, "1"));
        var delivery = await NewDelivery(5m);
        var returnDoc = await Approved(1, 3, (Item, Unit, 10m));
        var separate = await Approved(2, 1, (Item, Unit, 10m));
        await Accepted("kind 3, delivery to a return document", LinkSql(delivery.Doc.Id, delivery.Line, returnDoc.Id, await L1(returnDoc), 3, "1"));
        await Accepted("kind 2, delivery to a separate-mode invoice with no reconciliation fact", LinkSql(delivery.Doc.Id, delivery.Line, separate.Id, await L1(separate), 2, "1"));

        // an invoice with links but NO record and NO journal: accepted; then a LIVE record (outcome 1) in each state of its journal: refused in every trigger order
        var (d1, step, candidate, _, invoice) = await Pair(5m, 0m);
        await Accepted("kind 2 into a separate-mode invoice with links but no record", candidate);
        step = await WithJournal(step, 5m);
        Assert.Equal((null, ""), await Rc(Rec2(step, d1, 5m, true)));
        await Refused("a live record, journal Draft", candidate, "unbilled reconciliation");
        await PostJournal(step.Journal!.Value);
        await Refused("a live record, journal Posted", candidate, "unbilled reconciliation");
        var posted = (await Journal.GetAsync(Company.Id, step.Journal!.Value))!;
        var rev = Ok(await Journal.ReverseAsync(Admin.Id, Company.Id, step.Journal!.Value, posted.Header.Revision, new ReversalInput(Day, "reverse")));
        await PostJournal(rev.Header.Id);
        await Refused("a live record, journal Reversed (a reversed journal keeps its key)", candidate, "unbilled reconciliation");

        // a record whose journal is CANCELLED is history: the invoice is free again
        var (e1, step2, candidate2, _, _) = await Pair(5m, 0m);
        step2 = await WithJournal(step2, 5m);
        Assert.Equal((null, ""), await Rc(Rec2(step2, e1, 5m, true)));
        await Refused("a live record before its journal is cancelled", candidate2, "unbilled reconciliation");
        await CancelJournal(step2.Journal!.Value);
        await Accepted("kind 2 into an invoice whose only record is cancelled", candidate2);

        // a zero-value (outcome 2) record is live for good: refused; before it is written the invoice accepts
        var (z1, step3, candidate3, _, _) = await Pair(5m, 5m);
        await Accepted("kind 2 into an invoice before its zero-value record", candidate3);
        Assert.Equal((null, ""), await Rc(Rec2(step3, z1, 0m, true)));
        await Refused("a live zero-value record", candidate3, "unbilled reconciliation");

        // a stray journal under the reconciliation key with NO record (written outside the approval) refuses too; cancelled it frees the invoice
        var (s1, step4, candidate4, _, invoice4) = await Pair(5m, 0m);
        var stray = await NewJournal(invoice4, 5m, RecKey(invoice4));
        await Refused("a journal under the reconciliation key without a record", candidate4, "unbilled reconciliation");
        await CancelJournal(stray);
        await Accepted("kind 2 after the stray journal is cancelled", candidate4);
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {DL.Table} WHERE {DL.ToDocumentId} = '{invoice4}' AND {DL.Kind} = 2 AND {DL.Quantity} = 1 AND {DL.ToLineId} <> '{step4.Line}'"));   // every probe was rolled back
        Assert.NotEqual(invoice, invoice4);
    }

    [PostgresFact]
    public async Task The_late_link_lock_serialises_with_the_record_write_the_link_waits_for_a_record_in_flight_is_refused_after_it_commits_and_the_other_order_never_deadlocks()
    {
        await PrepareRevenue();
        // ORDER A: the record is written first (document row FOR UPDATE held, uncommitted); the late link waits and, after the commit, is refused
        var (d1, step, candidate, _, _) = await Pair(5m, 0m);
        step = await WithJournal(step, 5m);
        await using var a = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await using var b = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await a.OpenAsync(); await b.OpenAsync();
        var ta = await a.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        foreach (var sql in Rec2(step, d1, 5m, true)) { await using var c = new NpgsqlCommand(sql, a, ta); await c.ExecuteNonQueryAsync(); }
        var link = Task.Run(async () =>
        {
            await using var tb = await b.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            try { await using var c = new NpgsqlCommand(candidate, b, tb) { CommandTimeout = 30 }; await c.ExecuteNonQueryAsync(); await tb.CommitAsync(); return (string?)null; }
            catch (PostgresException ex) { await tb.RollbackAsync(); return ex.SqlState; }
        });
        await Task.Delay(700);
        Assert.False(link.IsCompleted);
        await ta.CommitAsync();
        Assert.Equal(Guard, await link);
        // ORDER B: the link is first (documents FOR SHARE, lines FOR NO KEY UPDATE held, uncommitted); the record write waits for the document row and then proceeds: both commit, nobody deadlocks (the approval holds the invoice row FOR UPDATE for its whole transaction, so in production no link can slip in between)
        var (e1, step2, candidate2, _, _) = await Pair(5m, 5m);                                                                                   // a zero-value reconciliation needs no journal, so the link can precede it
        var tb2 = await b.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        await using (var c = new NpgsqlCommand(candidate2, b, tb2)) await c.ExecuteNonQueryAsync();
        var write = Task.Run(async () =>
        {
            await using var ta2 = await a.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            try { foreach (var sql in Rec2(step2, e1, 0m, true)) { await using var c = new NpgsqlCommand(sql, a, ta2) { CommandTimeout = 30 }; await c.ExecuteNonQueryAsync(); } await ta2.CommitAsync(); return (string?)null; }
            catch (PostgresException ex) { await ta2.RollbackAsync(); return ex.SqlState; }
        });
        await Task.Delay(700);
        Assert.False(write.IsCompleted);
        await tb2.CommitAsync();
        Assert.Null(await write);
    }
}

/// <summary>
/// REAL concurrency (one READ COMMITTED transaction per connection, started together) against the lock order of migration 0053 (the header guard locks the document row FOR UPDATE first; the kind 2 line guard locks the delivery line FOR NO KEY UPDATE and reads the cumulative
/// state AFTER the lock): two invoices of one delivery line serialise and the second reads the first's committed rows; the same record written sixteen times has one winner; two documents never block each other; a failed statement is a refusal, never a deadlock (40P01).
/// </summary>
public class RevenueRecordConcurrencyTests : RevenueRecordBase
{
    [PostgresFact]
    public async Task Two_invoices_of_one_delivery_line_serialise_on_the_line_lock_and_the_second_reads_the_first_across_many_interleavings_without_a_deadlock()
    {
        await PrepareRevenue();
        for (var round = 0; round < 12; round++)
        {
            var d = await NewDelivery(2m);
            await Recognize(d, 4m, 0m);
            var s1 = await NewStep(d, 1m, 2m);
            var s2 = await NewStep(d, 1m, 2m);
            if (round % 2 == 0)
            {
                // both claim to be the first half (not final): without the line lock both would read cumulative 0 and both commit; with it the second sees the first and is refused (cumulative quantity 2 of 2 needs the final flag)
                var r = await Race(Rec2(s1, d, 2m, false), Rec2(s2, d, 2m, false));
                Assert.Equal(1, r.Count(x => x.State is null));
                Assert.All(r.Where(x => x.State is not null), x => Assert.Equal(Guard, x.State));
                Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {RRL.Table} WHERE {RRL.EventKind} = 2 AND {RRL.RecDocumentId} = '{d.Doc.Id}'"));
            }
            else
            {
                // one claims the first half, the other the final half: either order of arrival is legal for the first; the final one succeeds only AFTER the first is committed (never both without the other; cumulative equality at the end)
                var r = await Race(Rec2(s1, d, 2m, false), Rec2(s2, d, 2m, true));
                Assert.Null(r[0].State);
                Assert.All(r, x => Assert.NotEqual("40P01", x.State));
                var total = await Sql<decimal>($"SELECT COALESCE(sum({RRL.Amount}), 0) FROM {RRL.Table} WHERE {RRL.EventKind} = 2 AND {RRL.RecDocumentId} = '{d.Doc.Id}'");
                Assert.Equal(r[1].State is null ? 4m : 2m, total);                                                                               // the final link is accepted exactly when it brings the cumulative amount to the recognised net
            }
        }
    }

    [PostgresFact]
    public async Task Sixteen_transactions_writing_the_same_header_have_one_winner_and_two_documents_never_block_each_other()
    {
        await PrepareRevenue();
        var d = await NewDelivery(2m);
        var j = await NewJournal(d.Doc.Id, 5m, RevKey(d.Doc.Id));
        string[] Std(Guid doc, Guid line, Guid ev, Guid jr) => [RHead(doc, 1, 1, 1, 2, jr), RLine1(doc, 1, 1, line, ev, 1, 2m, 5m, 0m)];
        var first = await Race(Enumerable.Range(0, 16).Select(_ => Std(d.Doc.Id, d.Line, d.Event, j)).ToArray());
        Assert.Equal(1, first.Count(r => r.State is null));
        Assert.All(first.Where(r => r.State is not null), r => Assert.True(r.State is Guard or Unique, r.State));
        Assert.Equal((1L, 1L), (await RHeaders(), await RLines()));
        // two documents at the same time: the lock is per document, both records are written
        var g = await NewDelivery(2m);
        var h = await NewDelivery(2m);
        var jg = await NewJournal(g.Doc.Id, 5m, RevKey(g.Doc.Id));
        var jh = await NewJournal(h.Doc.Id, 5m, RevKey(h.Doc.Id));
        var both = await Race(Std(g.Doc.Id, g.Line, g.Event, jg), Std(h.Doc.Id, h.Line, h.Event, jh));
        Assert.All(both, r => Assert.Equal((null, ""), r));
        Assert.Equal(3L, await RHeaders());
        // sixteen concurrent re-creations of one cancelled recognition: one winner, attempts contiguous
        await CancelJournal(j);
        var j2 = await NewJournal(d.Doc.Id, 5m, RevKey(d.Doc.Id));
        var second = await Race(Enumerable.Range(0, 16).Select(_ => new[] { RHead(d.Doc.Id, 1, 2, 1, 2, j2), RLine1(d.Doc.Id, 2, 1, d.Line, d.Event, 1, 2m, 5m, 0m) }).ToArray());
        Assert.Equal(1, second.Count(r => r.State is null));
        Assert.Equal("1,2", await Sql<string>($"SELECT string_agg({RR.Attempt}::text, ',' ORDER BY {RR.Attempt}) FROM {RR.Table} WHERE {RR.DocumentId} = '{d.Doc.Id}'"));
    }
}

/// <summary>The pre-merge DRILL for migration 0053: a POPULATED 0052 database (documents with events, links, journals under the three keys, an accounting event record) upgrades with every old row unchanged and nothing backfilled, a rerun is a no-op with identical checksums, the PREVIOUS build is refused as designed, and the new build then writes records and accepts the legacy statements.</summary>
public class RevenueRecordMigrationDrillTests : RevenueRecordBase
{
    private List<MigrationScript>? scripts;
    protected override IReadOnlyList<MigrationScript>? CompanyScripts => scripts ??= [.. MigrationScript.LoadEmbeddedCompany().Where(s => s.Version <= 52)];
    private static IReadOnlyList<MigrationScript> UpTo52 => [.. MigrationScript.LoadEmbeddedCompany().Where(s => s.Version <= 52)];

    /// <summary>The runtime-access check of this build requires the tables of the migration under test, so they exist as EMPTY placeholders while the old data is written and are dropped again just before the migration (nothing writes to them).</summary>
    protected override async Task OnCompanyProvisioned(CompanyRecord company)
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(company.PhysicalDatabaseName));
        await conn.OpenAsync();
        foreach (var table in new[] { RR.Table, RRL.Table, CompanySchema.ItemLot.Table, CompanySchema.ItemSerial.Table, CompanySchema.TrackingGate.Table, CompanySchema.ItemTrackingLine.Table, CompanySchema.ItemTrackingEntry.Table, CompanySchema.ItemTrackingBalance.Table, CompanySchema.ItemExpiryCorrection.Table, CompanySchema.TrackingSettings.Table, CompanySchema.TrackingReassignment.Table, CompanySchema.TrackingReassignmentLine.Table, CompanySchema.StocktakeTrackingCount.Table, CompanySchema.CashPostingReview.Table, CompanySchema.CashVoucherApproval.Table, CompanySchema.CashVoucherVoid.Table, CompanySchema.CashTransferApproval.Table, CompanySchema.CashTransferVoid.Table, CompanySchema.PurchaseAccountingDraft.Table, CompanySchema.PurchaseAccountingDraftTax.Table, CompanySchema.PurchaseAccountingVersion.Table, CompanySchema.PurchaseAccountingVersionTax.Table, CompanySchema.ReceiptValuation.Table, CompanySchema.SalesDocumentHeader.Table, CompanySchema.AllocationRecord.Table, CompanySchema.Cheque.Table, CompanySchema.ChequeTransition.Table, CompanySchema.ChequePolicyVersion.Table }.Concat(CommercialAccountingTestTables.Since0072))   // the tables of 0054, 0056 and 0059 stay as placeholders: this drill migrates to 0053 only
        {
            await using var create = new NpgsqlCommand($"CREATE TABLE {table} ({TrackingGateTestSupport.PlaceholderColumns(table)})", conn);
            await create.ExecuteNonQueryAsync();
        }
    }

    private async Task<string> Digest() => string.Join("|", await Task.WhenAll(new[] { PE.Table, CompanySchema.DocumentPhysicalEventLine.Table, CompanySchema.StockPosting.Table, CompanySchema.StockPostingLine.Table, JE.Table, CompanySchema.JournalLine.Table, CompanySchema.StockDocument.Table, CD.Table, CL.Table, CompanySchema.Account.Table, CompanySchema.IssueLineRecord.Table, DL.Table, CompanySchema.AccountingEventRecord.Table, CompanySchema.AccountingEventRecordLine.Table }
        .Select(t => Sql<string>($"SELECT COALESCE(md5(string_agg(r::text, ',' ORDER BY r::text)), '-') FROM {t} r"))));

    [PostgresFact]
    public async Task A_populated_0052_database_upgrades_with_every_old_row_unchanged_the_rerun_is_a_noop_and_the_previous_build_is_refused()
    {
        await PrepareRevenue();
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM information_schema.columns WHERE table_name = '{RR.Table}' AND column_name = 'placeholder'"));   // really the pre-0053 schema
        Assert.Equal(52L, await Sql<long>($"SELECT count(*) FROM {SystemSchema.MigrationJournalTable}"));
        // legacy data written by the 0052 build: an issued direct document with its cost record, a delivery/invoice pair with its Invoices link, journals under the revenue, reconciliation and cogs keys (one cancelled)
        var f = await Fix();
        var ev = await Issued(f);
        var jc = await NewJournal(f.Doc.Id);
        Assert.Equal((null, ""), await Rc(Std(f, ev, jc)));
        var pair = await MakeShape2();
        await NewJournal(pair.Delivery.Doc.Id, 5m, RevKey(pair.Delivery.Doc.Id));
        var spare = await Approved(2, 1, (Item, Unit, 1m));
        var jr = await NewJournal(spare.Id, 5m, RecKey(spare.Id));
        await CancelJournal(jr);
        var before = await Digest();
        var journalsBefore = await Sql<long>($"SELECT count(*) FROM {JE.Table}");
        Assert.Equal((null, ""), await Tx($"DROP TABLE {RR.Table}", $"DROP TABLE {RRL.Table}"));

        var outcome = Assert.Single(await new CompanyMigrator(Options, Registry, UpTo53).MigrateAsync(), o => o.CompanyId == Company.Id);
        Assert.Equal(CompanyMigrationStatus.Migrated, outcome.Status);
        Assert.Equal([53], outcome.Applied);
        scripts!.AddRange(MigrationScript.LoadEmbeddedCompany().Where(s => s.Version == 53));                                                       // the SAME list the resolver holds

        Assert.Equal(before, await Digest());                                                                                                      // every old row is identical
        Assert.Equal(journalsBefore, await Sql<long>($"SELECT count(*) FROM {JE.Table}"));
        Assert.Equal((0L, 0L), (await RHeaders(), await RLines()));                                                                                // nothing is backfilled
        Assert.Equal(53L, await Sql<long>($"SELECT count(*) FROM {SystemSchema.MigrationJournalTable}"));
        var checksums = await Sql<string>($"SELECT string_agg(checksum, ',' ORDER BY version) FROM {SystemSchema.MigrationJournalTable}");

        // the new build on the old data: the legacy cancellations of documents WITHOUT a live accounting fact are still accepted, those with one (the cogs journal of the issued document) are now refused by the new guard, the legacy links are accepted
        Assert.Equal((null, ""), await Tx($"UPDATE {CD.Table} SET {CD.Status} = 5, {CD.Revision} = {CD.Revision} + 1 WHERE {CD.Id} = '{spare.Id}'"));   // its only reconciliation-key journal is cancelled: the new guard frees it
        Assert.Equal(Guard, (await Tx($"UPDATE {CD.Table} SET {CD.Currency} = 'usd', {CD.Revision} = {CD.Revision} + 1 WHERE {CD.Id} = '{f.Doc.Id}'")).State);
        var d = await NewDelivery(2m);
        var j = await NewJournal(d.Doc.Id, 5m, RevKey(d.Doc.Id));
        Assert.Equal((null, ""), await Rc(RHead(d.Doc.Id, 1, 1, 1, 2, j), RLine1(d.Doc.Id, 1, 1, d.Line, d.Event, 1, 2m, 5m, 0m)));
        var o1 = await Approved(1, 0, (Item, Unit, 1m));
        var o2 = await Approved(1, 0, (Item, Unit, 1m));
        Assert.Equal((null, ""), await Rc(LinkSql(o1.Id, await LineId(o1.Id, 1), o2.Id, await LineId(o2.Id, 1), 1, "1")));

        // the rerun is a no-op with the same checksums
        var second = Assert.Single(await new CompanyMigrator(Options, Registry, UpTo53).MigrateAsync(), o => o.CompanyId == Company.Id);
        Assert.Equal(CompanyMigrationStatus.UpToDate, second.Status);
        Assert.Empty(second.Applied);
        Assert.Equal(checksums, await Sql<string>($"SELECT string_agg(checksum, ',' ORDER BY version) FROM {SystemSchema.MigrationJournalTable}"));

        // the previous build (it does not know 0053) is refused: the migrator fails closed and changes nothing, the runtime gate answers schema_incompatible
        var older = Assert.Single(await new CompanyMigrator(Options, Registry, UpTo52).MigrateAsync(), o => o.CompanyId == Company.Id);
        Assert.Equal(CompanyMigrationStatus.Failed, older.Status);
        Assert.Equal("migration", older.ErrorCode);
        Assert.Equal(53L, await Sql<long>($"SELECT count(*) FROM {SystemSchema.MigrationJournalTable}"));
        Assert.Equal(ProvisioningState.Ready, (await Registry.GetAsync(Company.Id))!.State);
        var ex = await Assert.ThrowsAsync<CompanyDatabaseException>(() => SinglePrincipalResolver(Company, scripts: UpTo52).OpenAsync(Company.Id));
        Assert.Equal(CompanyDatabaseException.SchemaIncompatible, ex.Code);
    }

    private static IReadOnlyList<MigrationScript> UpTo53 => [.. MigrationScript.LoadEmbeddedCompany().Where(s => s.Version <= 53)];
}

/// <summary>The two new tables and the two new triggers as the REAL per-company runtime role (role-capable disposable cluster only): exactly SELECT and INSERT on the new tables, nothing for PUBLIC, no violation and no missing access; the locks the guards take are within its privileges; UPDATE, DELETE, TRUNCATE, switching a trigger off, dropping one and changing session_replication_role are refused; an INSERT reaches the structural guards.</summary>
public class RevenueRecordRuntimeRoleTests : IssueCounterTestBase
{
    protected override bool RolesRequired => true;

    private CompanyRuntimeProvisioner Provisioner() => new(Configured(useRoleAdmin: true), Registry);

    [PostgresRoleFact]
    public async Task As_the_runtime_role_the_tables_are_insert_only_every_bypass_is_refused_the_guards_answer_inserts_and_the_locks_are_allowed()
    {
        await PrepareIc();
        await Provisioner().GrantAsync(Co.Id);
        var role = CompanyRuntimeRole.NameFor(Db);
        var credential = (await new FileCompanyCredentialStore(CredentialDirectory).GetAsync(Co.Id))!;
        var cs = new NpgsqlConnectionStringBuilder(Configured().BuildCompanyRuntimeConnectionString(Db, credential.Username, credential.Password)) { Pooling = false };
        await using var rt = new NpgsqlConnection(cs.ConnectionString);
        await rt.OpenAsync();
        Assert.Empty(await CompanyRuntimePrivileges.FindViolationsAsync(rt, role));
        Assert.True(await CompanyRuntimePrivileges.HasRequiredAccessAsync(rt, role));
        foreach (var table in new[] { RR.Table, RRL.Table })
        {
            Assert.Equal("INSERT,SELECT", await InCompany<string>(Db, $"SELECT string_agg(privilege_type, ',' ORDER BY privilege_type) FROM aclexplode((SELECT relacl FROM pg_class WHERE oid = '{table}'::regclass)) WHERE grantee = (SELECT oid FROM pg_roles WHERE rolname = '{role}')"));
            Assert.Equal(0L, await InCompany<long>(Db, $"SELECT count(*) FROM aclexplode((SELECT relacl FROM pg_class WHERE oid = '{table}'::regclass)) WHERE grantee = 0"));   // nothing for PUBLIC
            Assert.Equal(0L, await InCompany<long>(Db, $"SELECT count(*) FROM {table}"));
        }
        // INSERTs as the role reach the structural guards (P0001): an unknown document for a header, a header that was not written in this transaction for a line
        var header = $"INSERT INTO {RR.Table} ({RR.DocumentId}, {RR.EventKind}, {RR.Attempt}, {RR.EventKey}, {RR.Outcome}, {RR.ZeroReason}, {RR.Mode}, {RR.Presentation}, {RR.MappingVersionId}, {RR.ReceivableAccountId}, {RR.UnbilledAccountId}, {RR.JournalEntryId}, {RR.CreatedBy}, {RR.RecordedAtUtc}) " +
                     "VALUES (gen_random_uuid(), 1, 1, 'k', 2, 1, 2, 2, gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), NULL, gen_random_uuid(), now())";
        var line = $"INSERT INTO {RRL.Table} ({RRL.DocumentId}, {RRL.EventKind}, {RRL.Attempt}, {RRL.LineNo}, {RRL.DocumentLineId}, {RRL.Quantity}, {RRL.Gross}, {RRL.Discount}, {RRL.Amount}, {RRL.IsFinal}) " +
                   "VALUES (gen_random_uuid(), 1, 1, 1, gen_random_uuid(), 1, 0, 0, 0, false)";
        Assert.Equal(Guard, (await Commit(rt, header)).State);
        Assert.Equal(Guard, (await Commit(rt, line)).State);
        // the reads and locks the guards take as the invoker: the tables read by the guards and the checks, and the three lock modes
        Assert.Equal((null, ""), await Commit(rt, $"SELECT count(*) FROM {RR.Table}", $"SELECT count(*) FROM {RRL.Table}", $"SELECT count(*) FROM {CompanySchema.AccountingEventRecord.Table}", $"SELECT count(*) FROM {JE.Table}", $"SELECT count(*) FROM {CompanySchema.JournalLine.Table}",
            $"SELECT count(*) FROM {CompanySchema.Item.Table}", $"SELECT count(*) FROM {PE.Table}", $"SELECT count(*) FROM {CompanySchema.DocumentPhysicalEventLine.Table}", $"SELECT count(*) FROM {DL.Table}",
            $"SELECT 1 FROM {CD.Table} WHERE false FOR UPDATE", $"SELECT 1 FROM {CD.Table} WHERE false FOR SHARE", $"SELECT 1 FROM {CL.Table} WHERE false FOR NO KEY UPDATE"));
        // the role cannot update, delete or truncate, switch a trigger off or drop it (including the two new triggers on the legacy tables), drop a table, or change how triggers fire
        var rll = CompanySchema.ReconciliationLateLinkGuard.TrGuard;
        var cg = CompanySchema.CommercialCancelGuard.TrGuard;
        foreach (var sql in new[] { $"UPDATE {RR.Table} SET {RR.Attempt} = 2", $"UPDATE {RRL.Table} SET {RRL.Amount} = 0", $"DELETE FROM {RR.Table}", $"DELETE FROM {RRL.Table}", $"TRUNCATE {RR.Table}", $"TRUNCATE {RRL.Table}",
                     $"ALTER TABLE {RR.Table} DISABLE TRIGGER {RR.TrRow}", $"ALTER TABLE {RR.Table} DISABLE TRIGGER {RR.TrCheck}", $"ALTER TABLE {RRL.Table} DISABLE TRIGGER {RRL.TrRow}", $"ALTER TABLE {RRL.Table} DISABLE TRIGGER {RRL.TrCheck}",
                     $"ALTER TABLE {DL.Table} DISABLE TRIGGER {rll}", $"DROP TRIGGER {rll} ON {DL.Table}", $"ALTER TABLE {CD.Table} DISABLE TRIGGER {cg}", $"DROP TRIGGER {cg} ON {CD.Table}", $"DROP TRIGGER {RR.TrRow} ON {RR.Table}", $"DROP TABLE {RR.Table}", $"DROP TABLE {RRL.Table}", "SET session_replication_role = replica" })
            Assert.Equal("42501", (await Commit(rt, sql)).State);
        Assert.Equal(0L, await InCompany<long>(Db, $"SELECT count(*) FROM pg_trigger WHERE tgenabled <> 'O' AND tgname IN ('{RR.TrRow}', '{RR.TrTruncate}', '{RR.TrCheck}', '{RRL.TrRow}', '{RRL.TrTruncate}', '{RRL.TrCheck}', '{rll}', '{cg}')"));
    }
}
