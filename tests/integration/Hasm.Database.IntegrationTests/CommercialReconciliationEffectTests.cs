using System.Data;
using System.Globalization;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CommercialAccounting;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Pricing;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using CL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentLine;
using DL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentLink;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using JL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalLine;
using PE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentPhysicalEvent;
using PEL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentPhysicalEventLine;
using RR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.RevenueRecognitionRecord;
using RRL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.RevenueRecognitionRecordLine;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Shared composition of the Phase 3.13 S4d-6d classes (no tests here): the S4d-4 composition with a symmetric delivery-based pair (invoice AND delivery type on invoice-based... no: both on DELIVERY-based revenue, trigger 2) and the unbilled RECONCILIATION effect switched ON for the invoice type only
/// (<c>reconcileSeparateInvoices: true</c>, a test composition: production registers no accounting effect). Nothing writes the KIND 1 recognition record yet (slice S4d-5b), so the recognition of a delivery is written here by DIRECT SQL as the database owner, exactly the rows 5b will write
/// (a header, one line naming the delivery line and its outbound event line, and for an outcome 1 record a real Draft journal under the revenue key, posted through the journal service). Expectations are hand-written. Disposable cluster only.
/// </summary>
public abstract class ReconciliationBase : RevenueEffectBase
{
    protected Guid MappingId;
    protected readonly List<(string DocType, AccountingEffectResult Result)> Outcomes = [];

    /// <summary>The composition and the approved mapping (both types on delivery-based revenue, so the invoice carries only the reconciliation); the reconciliation switch is the argument.</summary>
    protected async Task Prepare(bool reconcile = true)
    {
        await SetupRevenue(true, InvoiceType);
        MappingId = (await ApproveMapping(Line(InvoiceType, 2), Line(DeliveryType, 2))).Id;
        Effects(reconcile);
    }

    protected void Effects(bool reconcile) => ComposeWith(true, [new RecordingEffect(new CommercialRevenueAccountingEffect(InvoiceType, Reg2(), Journal, reconcile), Outcomes)]);

    protected static string RecKey(Guid doc) => CommercialAccountingEventKey.Of(doc, CommercialAccountingEventKey.Reconciliation);
    private static string D(decimal v) => v.ToString(CultureInfo.InvariantCulture);

    protected async Task<(string? State, string Message)> Tx(params string[] sqls)
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        try
        {
            foreach (var sql in sqls) { await using var cmd = new NpgsqlCommand(sql, conn, tx); await cmd.ExecuteNonQueryAsync(); }
            await tx.CommitAsync();
            return (null, "");
        }
        catch (PostgresException ex) { await tx.RollbackAsync(); return (ex.SqlState, ex.MessageText); }
    }

    protected async Task<List<object?[]>> Rows(string sql)
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        await using var r = await cmd.ExecuteReaderAsync();
        var rows = new List<object?[]>();
        while (await r.ReadAsync()) { var row = new object?[r.FieldCount]; r.GetValues(row); rows.Add(row.Select(v => v is DBNull ? null : v).ToArray()); }
        return rows;
    }

    /// <summary>A delivery (role 2, separate mode) of one line of <paramref name="qty"/> that really issued stock, with its recognition record when <paramref name="net"/> is given.</summary>
    protected sealed record Deliv(CommercialDocumentView Doc, Guid Line, Guid Event, int EventLineNo, decimal Qty, Guid? Journal);

    protected async Task<Deliv> Delivered(decimal qty, decimal? net, bool post = true, decimal discount = 0m, int presentation = 2)
    {
        var order = await ApprovedOrder(Math.Max(qty, 10m));
        var doc = Ok(await Approve(await Submitted(DeliveryType, 2, qty, From(order, qty))));
        var line = await Sql<Guid>($"SELECT {CL.Id} FROM {CL.Table} WHERE {CL.DocumentId} = '{doc.Id}' AND {CL.LineNo} = 1");
        var ev = await Sql<Guid>($"SELECT e.{PE.Id} FROM {PE.Table} e JOIN {PEL.Table} l ON l.{PEL.EventId} = e.{PE.Id} WHERE e.{PE.DocumentId} = '{doc.Id}' AND e.{PE.Kind} = 1 AND l.{PEL.DocumentLineId} = '{line}'");
        var evNo = await Sql<int>($"SELECT l.{PEL.LineNo} FROM {PEL.Table} l WHERE l.{PEL.EventId} = '{ev}' AND l.{PEL.DocumentLineId} = '{line}'");
        var d = new Deliv(doc, line, ev, evNo, qty, null);
        return net is { } n ? d with { Journal = await Recognize(d, n + discount, discount, presentation, post) } : d;
    }

    /// <summary>The KIND 1 record of a delivery (what slice 5b will write): outcome 1 with a Draft journal under the revenue key (posted unless told otherwise) or, for a zero net, outcome 2 without a journal. The journal debits the unbilled account U (gross under gross presentation) and credits revenue.</summary>
    protected async Task<Guid?> Recognize(Deliv d, decimal gross, decimal discount, int presentation = 2, bool post = true, int zeroReason = 1)
    {
        var net = gross - discount; var doc = d.Doc.Id;
        string Head(int outcome, Guid? journal) =>
            $"INSERT INTO {RR.Table} ({RR.DocumentId}, {RR.EventKind}, {RR.Attempt}, {RR.EventKey}, {RR.Outcome}, {RR.ZeroReason}, {RR.Mode}, {RR.Presentation}, {RR.MappingVersionId}, {RR.ReceivableAccountId}, {RR.UnbilledAccountId}, {RR.JournalEntryId}, {RR.CreatedBy}, {RR.RecordedAtUtc}) " +
            $"VALUES ('{doc}', 1, 1, '{KeyOf(doc)}', {outcome}, {(outcome == 2 ? zeroReason.ToString(CultureInfo.InvariantCulture) : "NULL")}, 2, {presentation}, '{MappingId}', '{Receivable}', '{Unbilled}', {(journal is { } j ? $"'{j}'" : "NULL")}, '{Admin.Id}', now())";
        var line = $"INSERT INTO {RRL.Table} ({RRL.DocumentId}, {RRL.EventKind}, {RRL.Attempt}, {RRL.LineNo}, {RRL.DocumentLineId}, {RRL.EventId}, {RRL.EventLineNo}, {RRL.Quantity}, {RRL.Gross}, {RRL.Discount}, {RRL.Amount}, {RRL.IsFinal}) " +
                   $"VALUES ('{doc}', 1, 1, 1, '{d.Line}', '{d.Event}', {d.EventLineNo}, {D(d.Qty)}, {D(gross)}, {D(discount)}, {D(net)}, false)";
        if (net == 0m && (presentation == 2 || gross == 0m))
        {
            Assert.Equal((null, ""), await Tx(Head(2, null), line));
            return null;
        }
        var amount = presentation == 1 ? gross : net;
        JournalLineInput L(Guid account, bool debit) => new(account, null, "jod", debit ? amount : null, debit ? null : amount, Branch, null, null, null);
        var journal = Ok(await Journal.CreateAutomaticAsync(Admin.Id, Company.Id, new AutomaticJournalInput(KeyOf(doc), new JournalInput(Day, "recognition", Branch, [L(Unbilled, true), L(Revenue, false)], null)), false)).Header.Id;
        Assert.Equal((null, ""), await Tx(Head(1, journal), line));
        if (post) await Post(journal);
        return journal;
    }

    /// <summary>A submitted SEPARATE-mode invoice of one line covered by the delivery through an Invoices link of <paramref name="qty"/> (the approval turns the source into the link).</summary>
    protected Task<CommercialDocumentView> Invoice(Deliv d, decimal qty) => Submitted(InvoiceType, 2, qty, From(d.Doc, qty, kind: 2));

    protected sealed record Rel(decimal Quantity, decimal Amount, bool Final);

    /// <summary>The kind 2 headers of an invoice as "outcome|zero reason|has journal", one per attempt.</summary>
    protected async Task<string[]> Headers(Guid doc) =>
        [.. (await Rows($"SELECT {RR.Outcome}, COALESCE({RR.ZeroReason}, 0), {RR.JournalEntryId} IS NOT NULL FROM {RR.Table} WHERE {RR.DocumentId} = '{doc}' AND {RR.EventKind} = 2 ORDER BY {RR.Attempt}")).Select(r => $"{r[0]}|{r[1]}|{r[2]}")];

    protected async Task<Rel[]> Lines2(Guid doc) =>
        [.. (await Rows($"SELECT {RRL.Quantity}, {RRL.Amount}, {RRL.IsFinal} FROM {RRL.Table} WHERE {RRL.DocumentId} = '{doc}' AND {RRL.EventKind} = 2 ORDER BY {RRL.Attempt}, {RRL.LineNo}")).Select(r => new Rel((decimal)r[0]!, (decimal)r[1]!, (bool)r[2]!))];

    protected async Task<Guid?> RecJournal(Guid invoice) => (await SqlList<Guid>($"SELECT {JE.Id} FROM {JE.Table} WHERE {JE.SourceKey} = '{RecKey(invoice)}' AND {JE.Status} <> 6")).Cast<Guid?>().SingleOrDefault();

    protected async Task<long> RecordRows() => await Sql<long>($"SELECT (SELECT count(*) FROM {RR.Table}) + (SELECT count(*) FROM {RRL.Table})");
    protected async Task<long> MovementLines(Guid deliveryLine) => await Sql<long>($"SELECT count(*) FROM {PEL.Table} WHERE {PEL.DocumentLineId} = '{deliveryLine}'");

    /// <summary>The state a refused approval must leave untouched, with the record rows.</summary>
    protected async Task<string> Untouched() => string.Join("|", await Everything2(), await RecordRows());

    private long policyVersion;

    /// <summary>The company pricing policy (unit price decimals, line amount decimals): the default 2/2 cannot express a rounding-sensitive recognition in a 3-decimal base currency.</summary>
    protected async Task SetPolicy(int priceDecimals, int moneyDecimals)
    {
        Ok(await Pricing.SavePolicyAsync(Admin.Id, Company.Id, policyVersion++, new PricingPolicyInput(priceDecimals, moneyDecimals, null, (int)MarginAction.Warn, (int)PriceListPrecedence.ScopeThenPriority, (int)DiscountPrecedence.SpecificityThenPriority)));
        Ok(await Tax.AddPolicyAsync(Admin.Id, Company.Id, new Hasm.Infrastructure.Taxes.TaxPolicyInput(moneyDecimals, Hasm.Infrastructure.Taxes.TaxRoundingMode.HalfAwayFromZero, Hasm.Infrastructure.Taxes.TaxRoundingLevel.PerLine)));   // the tax snapshot must carry the same rounded net as the pricing result
    }

    /// <summary>Runs the same effect again inside a transaction (a replay) and returns what it answered; a harmless audit event keeps the transaction legal (a business mutation must audit), the effect itself writes nothing.</summary>
    protected async Task<AccountingEffectResult> ReplayProbe(CommercialDocumentView approved)
    {
        var effect = new CommercialRevenueAccountingEffect(InvoiceType, Reg2(), Journal, true);
        return await AuditedTx.ExecuteAsync(Company.Id, async work =>
        {
            var r = await effect.ApplyAsync(work, approved, new SealedAccountingQuote([], null!, true), Approver.Id);
            await work.AppendAuditAsync(new AuditEventData(CommercialAccountingAuditEvents.Edited, ActorUserId: Admin.Id, SubjectId: approved.Id, Detail: "replay probe"), default);
            return r;
        });
    }

    protected async Task SetPrice(decimal price)
    {
        var revision = await Sql<long>($"SELECT {Hasm.Infrastructure.CompanyDatabase.CompanySchema.PriceEntry.Revision} FROM {Hasm.Infrastructure.CompanyDatabase.CompanySchema.PriceEntry.Table} WHERE {Hasm.Infrastructure.CompanyDatabase.CompanySchema.PriceEntry.Id} = '{Prices[Item].Entry}'");
        Ok(await Pricing.UpdateEntryAsync(Admin.Id, Company.Id, Prices[Item].Entry, revision, new PriceEntryInput(Item, null, Unit, 0m, price, null)));
    }
}

/// <summary>
/// Phase 3.13 S4d-6d (design 3.3, 3.5, the zero-value addendum 5): the unbilled RECONCILIATION effect of a separate-mode invoice of a symmetric delivery-based pair, behind the seam and a test-only switch: a journal Dr invoice receivable / Cr the unbilled account of the delivery (never revenue)
/// and an OUTCOME 1 record, or an OUTCOME 2 record WITHOUT a journal for a zero release; cumulative rounding, partial invoicing and the final link; every refusal rolls the whole approval back; the stock effect is untouched. Disposable cluster only.
/// </summary>
public class CommercialReconciliationEffectTests : ReconciliationBase
{
    [PostgresFact]
    public async Task A_full_invoice_of_a_recognised_delivery_posts_only_the_reconciliation_never_revenue_moves_no_stock_and_a_replay_writes_nothing()
    {
        await Prepare();
        var d = await Delivered(4m, 40m);
        var inv = await Invoice(d, 4m);
        Assert.Empty(await Nonzero());                                                                        // the approved delivery is recognised and Posted, the submitted invoice is not yet a considered document: only what is approved counts
        var before = await Everything();
        Assert.Equal(1L, await MovementLines(d.Line));
        var approved = Ok(await Approve(inv));
        var j = (await RecJournal(inv.Id))!.Value;
        var entry = (await Journal.GetAsync(Company.Id, j))!;
        Assert.Equal((JournalStatus.Draft, DocumentSource.Automatic, RecKey(inv.Id), Day, Branch, true), (entry.Header.Status, entry.Header.Source, entry.Header.SourceKey, entry.Header.EntryDate, entry.Header.BranchId, entry.Balanced));
        Assert.Equal([(Receivable, 40m, 0m), (Unbilled, 0m, 40m)], await LinesOf(j));                       // Dr receivable / Cr unbilled receivable for the recognised amount
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {JL.Table} WHERE {JL.Entry} = '{j}' AND {JL.Account} = '{Revenue}'"));   // I1: revenue is never touched by the invoice
        Assert.Equal(["1|0|True"], await Headers(inv.Id));
        Assert.Equal([new Rel(4m, 40m, true)], await Lines2(inv.Id));                                       // one line: the whole link quantity, the whole net, final
        // the stock effect is untouched: exactly one outbound movement line for the delivery line, no new stock document, cost operation, posting or event
        var after = await Everything();
        Assert.Equal(before with { Journals = before.Journals + 1, Numbers = before.Numbers + 1, ApprovedDocuments = before.ApprovedDocuments + 1 }, after);
        Assert.Equal(1L, await MovementLines(d.Line));
        Assert.Equal(96m, await OnHand());
        Assert.Contains(Outcomes, o => o.DocType == InvoiceType && o.Result.Kind == AccountingEffectKind.Journaled && !o.Result.Replayed && o.Result.JournalId == j);
        // S4b: a Draft reconciliation journal is pending, a Posted one is done
        Assert.Contains("accounting_effect_pending=1", await Nonzero());
        await Post(j);
        Assert.Empty(await Nonzero());
        // an effected document is not cancellable (service and database)
        Refuses(await Docs.CancelAsync(Admin.Id, Company.Id, inv.Id, approved.Revision, "mistake"), "document_has_effects");
        Assert.Equal(CommercialStatus.Approved, (await Reload(inv.Id)).Status);
        // REPLAY: the same effect again inside a transaction returns the existing journal and writes nothing
        var rows = await RecordRows(); var journals = await AccountingJournals();
        var again = await ReplayProbe(approved);
        Assert.Equal((AccountingEffectKind.Journaled, true, j), (again.Kind, again.Replayed, again.JournalId));
        Assert.Equal((rows, journals), (await RecordRows(), await AccountingJournals()));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        await AssertBusinessAuditSound();
    }

    [PostgresFact]
    public async Task Partial_invoicing_releases_by_cumulative_rounding_the_residual_lands_on_the_final_link_and_an_over_invoice_is_refused()
    {
        await Prepare();
        var d = await Delivered(5m, 50m);
        var a = Ok(await Approve(await Invoice(d, 2m)));
        Assert.Equal([new Rel(2m, 20m, false)], await Lines2(a.Id));                                         // 2 of 5 at 50: 20, not final
        var b = Ok(await Approve(await Invoice(d, 3m)));
        Assert.Equal([new Rel(3m, 30m, true)], await Lines2(b.Id));                                          // the rest, 30, final: the whole net 50 is released exactly
        Assert.Equal(50m, await Sql<decimal>($"SELECT sum(l.{RRL.Amount}) FROM {RRL.Table} l WHERE l.{RRL.EventKind} = 2"));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {RRL.Table} WHERE {RRL.EventKind} = 2 AND {RRL.IsFinal}"));   // exactly one final line
        var more = await Draft(InvoiceType, 2, 1m, From(d.Doc, 1m, kind: 2));                                 // nothing is left to invoice: refused at creation or at approval, never reconciled
        if (more.IsOk) Assert.False((await Approve(more.Value)).IsOk);
        Assert.Equal(2L, await Sql<long>($"SELECT count(*) FROM {RR.Table} WHERE {RR.EventKind} = 2"));
        Assert.Equal(1L, await MovementLines(d.Line));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    [PostgresFact]
    public async Task A_zero_release_link_is_recorded_without_a_journal_advances_the_quantity_and_the_final_link_releases_the_rest()
    {
        await Prepare();
        await SetPolicy(4, 3);                                                                                // unit prices of 4 decimals, line amounts of 3 (the base currency's minor units)
        await SetPrice(0.0004m);                                                                              // 5 units recognised at 0.002: cumulative rounding releases 0 for the first unit and 0.002 for the last four
        var d = await Delivered(5m, 0.002m);
        var a = await Invoice(d, 1m);                                                                         // priced 0.0004 = 0.000 (a zero invoice line)
        var approvedA = Ok(await Approve(a));
        Assert.Equal(["2|2|False"], await Headers(a.Id));                                                     // OUTCOME 2, zero reason 2 (zero release), no journal
        Assert.Equal([new Rel(1m, 0m, false)], await Lines2(a.Id));                                          // the quantity IS recorded: the next invoice plans from 1
        Assert.Null(await RecJournal(a.Id));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Audit_.Table} WHERE {Audit_.EventType} = {CommercialAccountingAuditEvents.ZeroValueRecorded}"));
        Assert.Contains(Outcomes, o => o.Result.Kind == AccountingEffectKind.ZeroValueRecorded && !o.Result.Replayed && o.Result.JournalId is null);
        Assert.Empty(await Nonzero());                                                                        // a legitimate zero event leaves the S4b pending set only through its record (never from the absence of a journal)
        Refuses(await Docs.CancelAsync(Admin.Id, Company.Id, a.Id, approvedA.Revision, "mistake"), "document_has_effects");   // an outcome 2 record is an effect too
        var direct = await Tx($"UPDATE {CD.Table} SET {CD.Status} = 5, {CD.Revision} = {CD.Revision} + 1 WHERE {CD.Id} = '{a.Id}'");   // and the database refuses it for every other writer
        Assert.NotNull(direct.State);
        Assert.Equal(CommercialStatus.Approved, (await Reload(a.Id)).Status);
        var b = Ok(await Approve(await Invoice(d, 4m)));                                                      // net 0.0016 -> 0.002
        Assert.Equal(["1|0|True"], await Headers(b.Id));
        Assert.Equal([new Rel(4m, 0.002m, true)], await Lines2(b.Id));                                       // the final link releases the whole remainder: cumulative 0.002 = the recognised net
        var j = (await RecJournal(b.Id))!.Value;
        Assert.Equal([(Receivable, 0.002m, 0m), (Unbilled, 0m, 0.002m)], await LinesOf(j));
        Assert.Equal(1L, await MovementLines(d.Line));
        // REPLAY of the zero-value effect writes nothing
        var rows = await RecordRows(); var journals = await AccountingJournals();
        var again = await ReplayProbe(approvedA);
        Assert.Equal((AccountingEffectKind.ZeroValueRecorded, true), (again.Kind, again.Replayed));
        Assert.Equal((rows, journals), (await RecordRows(), await AccountingJournals()));
    }

    [PostgresFact]
    public async Task Cumulative_rounding_releases_the_hand_written_amounts_for_every_matching_split_with_zero_release_links_and_refuses_a_split_whose_invoice_amount_differs()
    {
        await Prepare();
        await SetPolicy(4, 3);                                                                                // unit prices of 4 decimals, line amounts of 3: the recognised nets below are 1 to 3 minor units
        // (quantity, unit price, recognised net, split of the quantity over invoices, the released amount of each link by cumulative rounding: round(net x c1 / qty) - round(net x c0 / qty), half away from zero)
        var cases = new (decimal Qty, decimal Price, decimal Net, decimal[] Split, decimal[] Released)[]
        {
            (5m, 0.0002m, 0.001m, [1m, 4m], [0m, 0.001m]),                    // qty 5 / net 1: 0 then 1 (the first link is a zero release)
            (5m, 0.0002m, 0.001m, [3m, 2m], [0.001m, 0m]),                    // 1 then 0: the FINAL link releases nothing and still ends exactly on the recognised net
            (2m, 0.0005m, 0.001m, [2m], [0.001m]),                            // qty 2 / net 1 in one invoice
            (3m, 0.0007m, 0.002m, [1m, 2m], [0.001m, 0.001m]),                // qty 3 / net 2: 1 then 1
            (3m, 0.0007m, 0.002m, [2m, 1m], [0.001m, 0.001m]),
            (5m, 0.0006m, 0.003m, [2m, 3m], [0.001m, 0.002m]),                // qty 5 / net 3: cumulative 1, 1, 2, 2, 3
            (5m, 0.0006m, 0.003m, [3m, 2m], [0.002m, 0.001m]),
        };
        foreach (var c in cases)
        {
            await SetPrice(c.Price);
            var d = await Delivered(c.Qty, c.Net);
            for (var i = 0; i < c.Split.Length; i++)
            {
                var inv = Ok(await Approve(await Invoice(d, c.Split[i])));
                var line = Assert.Single(await Lines2(inv.Id));
                Assert.Equal((c.Split[i], c.Released[i], i == c.Split.Length - 1), (line.Quantity, line.Amount, line.Final));
                Assert.Equal([c.Released[i] > 0m ? "1|0|True" : "2|2|False"], await Headers(inv.Id));      // a journal for an amount, none for a zero release
            }
            Assert.Equal(c.Net, await Sql<decimal>($"SELECT COALESCE(sum(l.{RRL.Amount}), 0) FROM {RRL.Table} l JOIN {RRL.Table} r ON r.{RRL.DocumentId} = l.{RRL.RecDocumentId} AND r.{RRL.EventKind} = 1 WHERE l.{RRL.EventKind} = 2 AND r.{RRL.DocumentLineId} = '{d.Line}'"));   // the whole recognised net, never more
            Assert.Equal(1L, await MovementLines(d.Line));
        }
        // qty 5 / net 3 invoiced one unit at a time: the second unit is priced 0.001 but the cumulative method releases 0 for it: refused, never absorbed (no tolerance is invented)
        await SetPrice(0.0006m);
        var e = await Delivered(5m, 0.003m);
        Ok(await Approve(await Invoice(e, 1m)));
        var second = await Invoice(e, 1m);
        var untouched = await Untouched();
        Refuses(await Approve(second), "accounting_reconciliation_mismatch");
        Assert.Equal(untouched, await Untouched());
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    [PostgresFact]
    public async Task A_zero_net_delivery_and_a_fully_discounted_recognition_reconcile_with_a_zero_release_and_an_unposted_recognition_is_refused()
    {
        await Prepare();
        await SetPrice(0m);
        var zero = await Delivered(3m, 0m);                                                                   // zero-net delivery: a kind 1 OUTCOME 2 record (no recognition journal exists)
        Assert.Null(zero.Journal);
        var inv = Ok(await Approve(await Invoice(zero, 3m)));                                                 // its invoice is accepted: releases 0 and reaches the final link
        Assert.Equal(["2|2|False"], await Headers(inv.Id));
        Assert.Equal([new Rel(3m, 0m, true)], await Lines2(inv.Id));                                         // final: cumulative quantity = recognised quantity, amount 0 = recognised net 0
        Assert.Empty(await Nonzero());
        // GROSS presentation: a fully discounted recognition has gross above 0, so it is JOURNALED (outcome 1, debit = gross) with a net of 0; its fully discounted invoice releases 0
        await SetPrice(10m);
        Ok(await Pricing.CreateDiscountAsync(Admin.Id, Company.Id, new DiscountRuleInput("D100", "خصم", "Discount 100", 1, new DateOnly(2026, 1, 1), null, true, 100m, null, null, Item, null)));
        var gross = await Delivered(2m, 0m, post: true, discount: 20m, presentation: 1);
        Assert.NotNull(gross.Journal);
        var fully = Ok(await Approve(await Invoice(gross, 2m)));
        Assert.Equal([new Rel(2m, 0m, true)], await Lines2(fully.Id));
        Assert.Equal(["2|2|False"], await Headers(fully.Id));
        // an UNPOSTED (Draft) recognition journal is refused: "previously recognised" is a Posted recognition; the whole approval rolls back
        var draftRecognition = await Delivered(2m, 20m, post: false);
        var blocked = await Invoice(draftRecognition, 2m);
        var untouched = await Untouched();
        Refuses(await Approve(blocked), "accounting_recognition_not_posted");
        Assert.Equal(untouched, await Untouched());
        Assert.Equal(CommercialStatus.Submitted, (await Reload(blocked.Id)).Status);
        // no recognition record at all (a delivery nothing recognised) is refused the same way
        var none = await Delivered(2m, null);
        var unrecognised = await Invoice(none, 2m);
        untouched = await Untouched();
        Refuses(await Approve(unrecognised), "accounting_recognition_not_posted");
        Assert.Equal(untouched, await Untouched());
    }

    [PostgresFact]
    public async Task Every_refusal_aborts_the_whole_approval_and_leaves_nothing_behind()
    {
        await Prepare();
        // an invoice priced above the recognised terms: the released amount differs from the invoice's own sealed net (no tolerance is invented)
        var d = await Delivered(5m, 50m);
        await SetPrice(12m);
        var dear = await Invoice(d, 5m);
        var untouched = await Untouched();
        Refuses(await Approve(dear), "accounting_reconciliation_mismatch");
        Assert.Equal(untouched, await Untouched());
        await SetPrice(10m);
        // an invoice line with no delivery link covers nothing
        var unlinked = await Submitted(InvoiceType, 2, 1m);
        untouched = await Untouched();
        Refuses(await Approve(unlinked), "accounting_reconciliation_link_missing");
        Assert.Equal(untouched, await Untouched());
        // the receivable of the invoice type differs from the one checked at delivery (A2), then the unbilled account of the delivery type differs from the recorded one
        var ok1 = await Invoice(d, 5m);
        await ApproveMapping(Line(InvoiceType, 2, receivable: Receivable2), Line(DeliveryType, 2));
        untouched = await Untouched();
        Refuses(await Approve(ok1), "accounting_account_changed");
        Assert.Equal(untouched, await Untouched());
        await ApproveMapping(Line(InvoiceType, 2), new MappingLineInput(DeliveryType, 2, 0, 2, Revenue, Receivable, Receivable2, null, null, null));
        untouched = await Untouched();
        Refuses(await Approve(ok1), "accounting_account_changed");
        Assert.Equal(untouched, await Untouched());
        // restored: the same invoice then reconciles
        await ApproveMapping(Line(InvoiceType, 2), Line(DeliveryType, 2));
        Ok(await Approve(ok1));
        Assert.Equal([new Rel(5m, 50m, true)], await Lines2(ok1.Id));
        Assert.Equal(1L, await MovementLines(d.Line));
    }

    [PostgresFact]
    public async Task A_delivery_line_with_a_return_is_refused_and_a_switched_off_composition_changes_nothing()
    {
        await Prepare();
        var d = await Delivered(4m, 40m);
        var ret = Ok(await Approve(await Submitted(ReturnType, 1, 3m, From(d.Doc, 3m, kind: 3))));      // 3 of the 4 delivered units are returned: G4 counts them
        Assert.Equal(CommercialStatus.Approved, ret.Status);
        var inv = await Invoice(d, 1m);
        var untouched = await Untouched();
        Refuses(await Approve(inv), "accounting_return_not_supported");
        Assert.Equal(untouched, await Untouched());
        // SWITCH OFF (the default): the same shape approves, the invoice side stays Pending/disabled, nothing is recorded and nothing posts
        Outcomes.Clear();
        Effects(false);
        var rows = await Untouched();
        var approved = Ok(await Approve(inv));
        Assert.Equal(CommercialStatus.Approved, approved.Status);
        Assert.Contains(Outcomes, o => o.DocType == InvoiceType && o.Result.IsPending && o.Result.Code == CommercialEffectReasons.DeliveryRevenueDisabled);
        Assert.Equal(2L, await RecordRows());                                                                 // only the two rows of the delivery's recognition
        Assert.Null(await RecJournal(inv.Id));
        Assert.Equal(1L, await AccountingJournals());                                                     // only the delivery's own recognition journal
        Assert.NotEqual(rows, await Untouched());                                                              // (the approval itself changed the document state)
    }

    [PostgresFact]
    public async Task Sixteen_invoices_approved_at_once_reconcile_exactly_the_recognised_net_and_over_subscribed_invoices_are_refused()
    {
        await Prepare();
        var d = await Delivered(16m, 160m);
        var invoices = new List<CommercialDocumentView>();
        for (var i = 0; i < 16; i++) invoices.Add(await Invoice(d, 1m));
        var results = await Task.WhenAll(invoices.Select(i => Approve(i)));
        Assert.All(results, r => Assert.True(r.IsOk, r.Code));
        Assert.Equal(16L, await Sql<long>($"SELECT count(*) FROM {RR.Table} WHERE {RR.EventKind} = 2"));
        Assert.Equal((160m, 16m, 1L), (await Sql<decimal>($"SELECT sum({RRL.Amount}) FROM {RRL.Table} WHERE {RRL.EventKind} = 2"), await Sql<decimal>($"SELECT sum({RRL.Quantity}) FROM {RRL.Table} WHERE {RRL.EventKind} = 2"),
            await Sql<long>($"SELECT count(*) FROM {RRL.Table} WHERE {RRL.EventKind} = 2 AND {RRL.IsFinal}")));           // the whole net, the whole quantity, exactly ONE final link
        Assert.Equal(1L, await MovementLines(d.Line));
        // over-subscription: 4 delivered, 7 one-unit invoices drafted, approved at once: exactly four succeed
        var small = await Delivered(4m, 40m);
        var drafts = new List<CommercialDocumentView>();
        for (var i = 0; i < 7; i++) { var c = await Draft(InvoiceType, 2, 1m, From(small.Doc, 1m, kind: 2)); if (c.IsOk) drafts.Add(c.Value); }
        var raced = await Task.WhenAll(drafts.Select(x => Approve(x)));
        Assert.Equal(4, raced.Count(r => r.IsOk));
        Assert.Equal(40m, await Sql<decimal>($"SELECT COALESCE(sum(l.{RRL.Amount}), 0) FROM {RRL.Table} l JOIN {RRL.Table} r ON r.{RRL.DocumentId} = l.{RRL.RecDocumentId} AND r.{RRL.EventKind} = 1 WHERE l.{RRL.EventKind} = 2 AND r.{RRL.DocumentLineId} = '{small.Line}'"));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        await AssertBusinessAuditSound();
    }

    [PostgresFact]
    public async Task The_journal_paths_refuse_what_a_live_reconciliation_depends_on_and_a_zero_value_record_refuses_a_journal_beside_it()
    {
        await Prepare();
        var d = await Delivered(4m, 40m);
        var inv = Ok(await Approve(await Invoice(d, 4m)));
        var j = d.Journal!.Value;
        var head = (await Journal.GetAsync(Company.Id, j))!.Header;
        const string Dep = "accounting_journal_has_dependents";
        void Is(ConfigResult<JournalEntryView> r) => Assert.Equal((ConfigStatus.Conflict, Dep), (r.Status, r.Code));
        Is(await Journal.ReverseAsync(Admin.Id, Company.Id, j, head.Revision, new ReversalInput(Day, "r")));                            // ReverseInWorkAsync
        Is(await Journal.CancelAsync(Admin.Id, Company.Id, j, head.Revision));                                                          // CancelInWorkAsync
        Is(await Journal.UpdateDraftAsync(Admin.Id, Company.Id, j, head.Revision, new JournalInput(Day, "x", Branch, [], null), false)); // UpdateDraftAsync
        Is(await Journal.WithdrawAsync(Admin.Id, Company.Id, j, head.Revision));                                                        // WithdrawAsync
        Is(await Journal.DecideAsync(Admin.Id, Company.Id, j, head.Revision, new ApprovalDecisionInput(false, "no"), default, null));   // DecideAsync (reject)
        Assert.Equal(JournalStatus.Posted, (await Journal.GetAsync(Company.Id, j))!.Header.Status);
        // PostAsync, REVERSAL branch: a reversal entry drafted behind the guard's back (direct SQL) is refused when posted
        var rid = Guid.NewGuid();
        await Sql($"INSERT INTO {JE.Table} ({JE.Id}, {JE.Status}, {JE.Type}, {JE.Source}, {JE.Date}, {JE.Desc}, {JE.Branch}, {JE.BaseCur}, {JE.BaseTotal}, {JE.Rev}, {JE.CreatedBy}, {JE.CreatedAt}, {JE.UpdatedAt}, {JE.Reverses}) " +
                  $"SELECT '{rid}', 1, 2, 1, e.{JE.Date}, 'forced reversal', e.{JE.Branch}, e.{JE.BaseCur}, e.{JE.BaseTotal}, 1, '{Admin.Id}', now(), now(), e.{JE.Id} FROM {JE.Table} e WHERE e.{JE.Id} = '{j}'");
        await Sql($"INSERT INTO {JL.Table} ({JL.Id}, {JL.Entry}, {JL.No}, {JL.Account}, {JL.Desc}, {JL.Cur}, {JL.Debit}, {JL.Credit}, {JL.Rate}, {JL.RateId}, {JL.RateReason}, {JL.BaseDebit}, {JL.BaseCredit}, {JL.Branch}, {JL.IsRounding}, {JL.ReversesLine}) " +
                  $"SELECT gen_random_uuid(), '{rid}', l.{JL.No}, l.{JL.Account}, l.{JL.Desc}, l.{JL.Cur}, l.{JL.Credit}, l.{JL.Debit}, l.{JL.Rate}, l.{JL.RateId}, l.{JL.RateReason}, l.{JL.BaseCredit}, l.{JL.BaseDebit}, l.{JL.Branch}, l.{JL.IsRounding}, l.{JL.Id} FROM {JL.Table} l WHERE l.{JL.Entry} = '{j}'");
        var submitted = Ok(await Journal.SubmitAsync(Admin.Id, Company.Id, rid, 1));
        var poster = (await Member([Hasm.Infrastructure.Access.PermissionCatalog.Codes.JournalView, Hasm.Infrastructure.Access.PermissionCatalog.Codes.JournalPost], Hasm.Infrastructure.Access.ScopeKind.Company, null)).User;
        var posting = await Journal.PostAsync(poster.Id, Company.Id, rid, submitted.Header.Revision, false);
        Assert.Equal((ConfigStatus.Conflict, Dep), (posting.Status, posting.Code));
        Assert.Equal(JournalStatus.Posted, (await Journal.GetAsync(Company.Id, j))!.Header.Status);                                      // the recognition is still posted and unreversed
        // a journal under the key of an event that already has a ZERO-VALUE (outcome 2) record is refused at creation (addendum 6, OQ-6)
        await SetPrice(0m);
        var zero = await Delivered(2m, 0m);
        var zinv = Ok(await Approve(await Invoice(zero, 2m)));
        Assert.Equal(["2|2|False"], await Headers(zinv.Id));
        JournalLineInput L(Guid account, bool debit) => new(account, null, "jod", debit ? 5m : null, debit ? null : 5m, Branch, null, null, null);
        var refusedCreate = await Journal.CreateAutomaticAsync(Admin.Id, Company.Id, new AutomaticJournalInput(RecKey(zinv.Id), new JournalInput(Day, "stray", Branch, [L(Receivable, true), L(Unbilled, false)], null)), false);
        Assert.Equal((ConfigStatus.Conflict, "accounting_record_journal_conflict"), (refusedCreate.Status, refusedCreate.Code));
        Assert.Null(await RecJournal(zinv.Id));
    }

    [PostgresFact]
    public async Task Approving_an_invoice_and_reversing_its_recognition_race_with_exactly_one_winner_and_no_deadlock_in_both_orders()
    {
        await Prepare();
        for (var round = 0; round < 6; round++)
        {
            var d = await Delivered(2m, 20m);
            var inv = await Invoice(d, 2m);
            var j = d.Journal!.Value;
            var rev = (await Journal.GetAsync(Company.Id, j))!.Header.Revision;
            Task<ConfigResult<CommercialDocumentView>> approve() => Approve(inv);
            Task<ConfigResult<JournalEntryView>> reverse() => Journal.ReverseAsync(Admin.Id, Company.Id, j, rev, new ReversalInput(Day, "race"));
            Task<ConfigResult<CommercialDocumentView>> a; Task<ConfigResult<JournalEntryView>> r;
            if (round % 2 == 0) { a = Task.Run(approve); r = Task.Run(reverse); } else { r = Task.Run(reverse); a = Task.Run(approve); }
            var finished = Task.WhenAll(a, r);
            Assert.True(await Task.WhenAny(finished, Task.Delay(TimeSpan.FromSeconds(90))) == finished, "deadlock: neither path finished");
            var approved = (await a).IsOk; var reversed = (await r).IsOk;
            Assert.True(approved ^ reversed, $"exactly one winner expected (approved {approved}, reversed {reversed}, codes {(await a).Code}/{(await r).Code})");
            if (approved) Assert.Equal(Dep, (await r).Code); else Assert.Equal("accounting_recognition_not_posted", (await a).Code);
        }
    }

    private const string Dep = "accounting_journal_has_dependents";

    private async Task<Hasm.Infrastructure.Identity.UserRecord> Poster() => (await Member([Hasm.Infrastructure.Access.PermissionCatalog.Codes.JournalView, Hasm.Infrastructure.Access.PermissionCatalog.Codes.JournalPost], Hasm.Infrastructure.Access.ScopeKind.Company, null)).User;

    [PostgresFact]
    public async Task A_drafted_reversal_of_the_recognition_in_flight_refuses_the_approval_until_it_is_cancelled_and_the_posted_reversal_refuses_it_for_good()
    {
        await Prepare();
        var d = await Delivered(4m, 40m);
        var inv = await Invoice(d, 4m);
        var j = d.Journal!.Value;
        // the recognition is Posted and live, and nothing reconciles it yet: the guard lets the reversal be DRAFTED
        var reversal = Ok(await Journal.ReverseAsync(Admin.Id, Company.Id, j, (await Journal.GetAsync(Company.Id, j))!.Header.Revision, new ReversalInput(Day, "in flight"))).Header.Id;
        Assert.Equal(JournalStatus.Posted, (await Journal.GetAsync(Company.Id, j))!.Header.Status);
        var untouched = await Untouched();
        Refuses(await Approve(inv), "accounting_recognition_not_posted");                                     // the reversal in flight (a journal that is not cancelled reverses it): not live, so nothing is reconciled against it
        Assert.Equal(untouched, await Untouched());                                                           // the approval rolled back whole
        Assert.Equal(CommercialStatus.Submitted, (await Reload(inv.Id)).Status);
        // withdrawing the draft frees the recognition: the same invoice now approves and the reconciliation exists
        var rd = (await Journal.GetAsync(Company.Id, reversal))!.Header;
        Ok(await Journal.CancelAsync(Admin.Id, Company.Id, reversal, rd.Revision));
        Ok(await Approve(inv));
        Assert.Equal(["1|0|True"], await Headers(inv.Id));
        // and once a reconciliation lives, the recognition can no longer be reversed (the guard), so the in-flight window cannot reopen
        var head = (await Journal.GetAsync(Company.Id, j))!.Header;
        var again = await Journal.ReverseAsync(Admin.Id, Company.Id, j, head.Revision, new ReversalInput(Day, "late"));
        Assert.Equal((ConfigStatus.Conflict, Dep), (again.Status, again.Code));
        // a POSTED reversal (no reconciliation yet) is a Reversed recognition: the approval is refused for good
        var e = await Delivered(2m, 20m);
        var einv = await Invoice(e, 2m);
        var rev2 = Ok(await Journal.ReverseAsync(Admin.Id, Company.Id, e.Journal!.Value, (await Journal.GetAsync(Company.Id, e.Journal!.Value))!.Header.Revision, new ReversalInput(Day, "posted")));
        await Post(rev2.Header.Id);
        Assert.Equal(JournalStatus.Reversed, (await Journal.GetAsync(Company.Id, e.Journal!.Value))!.Header.Status);
        var before = await Untouched();
        Refuses(await Approve(einv), "accounting_recognition_not_posted");
        Assert.Equal(before, await Untouched());
        await AssertBusinessAuditSound();
    }

    [PostgresFact]
    public async Task Approving_an_invoice_races_the_posting_cancelling_or_rejecting_of_a_drafted_reversal_with_one_consistent_outcome_and_no_deadlock()
    {
        await Prepare();
        var poster = await Poster();
        foreach (var path in new[] { "post", "cancel" })
        for (var round = 0; round < 4; round++)
        {
            var d = await Delivered(2m, 20m);
            var inv = await Invoice(d, 2m);
            var j = d.Journal!.Value;
            var reversal = Ok(await Journal.ReverseAsync(Admin.Id, Company.Id, j, (await Journal.GetAsync(Company.Id, j))!.Header.Revision, new ReversalInput(Day, "race"))).Header.Id;
            var revision = (await Journal.GetAsync(Company.Id, reversal))!.Header.Revision;
            if (path != "cancel") revision = Ok(await Journal.SubmitAsync(Admin.Id, Company.Id, reversal, revision)).Header.Revision;
            Task<ConfigResult<CommercialDocumentView>> approve() => Approve(inv);
            Task<(bool Ok, string? Code)> other() => path switch
            {
                "post" => Task.Run(async () => { var r = await Journal.PostAsync(poster.Id, Company.Id, reversal, revision, false); return (r.IsOk, r.Code); }),
                _ => Task.Run(async () => { var r = await Journal.CancelAsync(Admin.Id, Company.Id, reversal, revision); return (r.IsOk, r.Code); }),   // the reject path needs an approval workflow (not configured here: entry_not_pending_approval), and its guard is proven by the journal-path test
            };
            Task<ConfigResult<CommercialDocumentView>> a; Task<(bool Ok, string? Code)> o;
            if (round % 2 == 0) { a = Task.Run(approve); o = other(); } else { o = other(); a = Task.Run(approve); }
            var finished = Task.WhenAll(a, o);
            Assert.True(await Task.WhenAny(finished, Task.Delay(TimeSpan.FromSeconds(90))) == finished, "deadlock: neither path finished");
            var approved = (await a).IsOk; var done = await o;
            var recognition = (await Journal.GetAsync(Company.Id, j))!.Header.Status;
            var reversalStatus = (await Journal.GetAsync(Company.Id, reversal))!.Header.Status;
            if (path == "post")
            {
                Assert.True(approved ^ done.Ok, $"exactly one winner expected (approved {approved}, posted {done.Ok}, codes {(await a).Code}/{done.Code})");
                if (approved) { Assert.Equal(Dep, done.Code); Assert.Equal(JournalStatus.Posted, recognition); Assert.NotEqual(JournalStatus.Posted, reversalStatus); }
                else { Assert.Equal("accounting_recognition_not_posted", (await a).Code); Assert.Equal(JournalStatus.Reversed, recognition); }
            }
            else
            {
                // approval first: the reversal is in flight, the approval is refused and the cancel/reject then succeeds; the other way round the approval wins, and the guard has no say in the reversal (it can no longer be cancelled once a live reconciliation depends on the recognition)
                if (approved) Assert.True(done.Ok || done.Code == Dep, $"unexpected code {done.Code}");
                else Assert.Equal("accounting_recognition_not_posted", (await a).Code);
                Assert.True(approved || done.Ok, $"a refused approval means the reversal path was not yet applied ({path}: {done.Code})");
                Assert.Equal(JournalStatus.Posted, recognition);
            }
            Assert.Equal(approved ? 1L : 0L, await Sql<long>($"SELECT count(*) FROM {RR.Table} WHERE {RR.DocumentId} = '{inv.Id}' AND {RR.EventKind} = 2"));   // a refusal wrote nothing
            Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        }
        await AssertBusinessAuditSound();
    }

    [PostgresFact]
    public async Task The_period_gate_refuses_a_zero_value_event_without_a_journal_in_a_soft_or_final_closed_period_and_changes_nothing()
    {
        await Prepare();
        await SetPrice(0m);
        var zero = await Delivered(2m, 0m);
        var may = await On(InvoiceType, 2, new DateOnly(2026, 5, 31), 2m, From(zero.Doc, 2m, kind: 2));       // a zero-net invoice dated in the adjacent period, submitted while it is open
        var year = (await Calendar.ListAsync(Company.Id)).Single();
        var pMay = year.Periods.Single(p => p.StartDate == new DateOnly(2026, 5, 1));
        var soft = Ok(await Calendar.SoftCloseAsync(Admin.Id, Company.Id, pMay.Id, pMay.Revision));
        var before = await Untouched();
        Refuses(await Approve(may), "fiscal_period_soft_closed");
        Assert.Equal(before, await Untouched());
        Ok(await Calendar.FinalCloseAsync(Admin.Id, Company.Id, pMay.Id, soft.Revision));
        before = await Untouched();
        Refuses(await Approve(may), "fiscal_period_final_closed");
        Assert.Equal(before, await Untouched());
        Assert.Empty(await Headers(may.Id));                                                                  // no record, no journal: a zero event is gated like any other
        Assert.Null(await RecJournal(may.Id));
        Assert.Equal(CommercialStatus.Submitted, (await Reload(may.Id)).Status);
    }

    [PostgresFact]
    public async Task The_judge_over_the_stored_history_refuses_a_further_invoice_when_the_stored_links_are_not_what_the_release_method_produces()
    {
        await Prepare();
        var d = await Delivered(4m, 40m);
        var first = Ok(await Approve(await Invoice(d, 1m)));
        Assert.Equal([new Rel(1m, 10m, false)], await Lines2(first.Id));
        // the stored history is tampered behind the writer's back (the user triggers off): the first link is flagged FINAL although a quarter of the quantity is released. The planner reads quantities and amounts only, so the pure judge over history is what stops it
        await Raw(RRL.Table, $"UPDATE {RRL.Table} SET {RRL.IsFinal} = true WHERE {RRL.DocumentId} = '{first.Id}' AND {RRL.EventKind} = 2");
        var second = await Invoice(d, 3m);
        var before = await Untouched();
        Refuses(await Approve(second), "accounting_unbilled_inconsistent");
        Assert.Equal(before, await Untouched());
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {RR.Table} WHERE {RR.EventKind} = 2"));
        // restored, the same invoice approves and the line ends exactly on the recognised net
        await Raw(RRL.Table, $"UPDATE {RRL.Table} SET {RRL.IsFinal} = false WHERE {RRL.DocumentId} = '{first.Id}' AND {RRL.EventKind} = 2");
        var ok = Ok(await Approve(second));
        Assert.Equal([new Rel(3m, 30m, true)], await Lines2(ok.Id));
    }

    /// <summary>Runs the real effect and then fails (an exception, or a refusal), AFTER the effect has written its journal, its record and its audit event: the approval must roll all of it back.</summary>
    private sealed class AfterEffect(ICommercialAccountingEffect inner, bool throwAfter) : ICommercialAccountingEffect
    {
        public string DocType => inner.DocType;
        public async Task<AccountingEffectResult> ApplyAsync(CompanyAuditedWork work, CommercialDocumentView document, SealedAccountingQuote quote, Guid approver, CancellationToken ct = default)
        {
            var r = await inner.ApplyAsync(work, document, quote, approver, ct);
            if (throwAfter) throw new InvalidOperationException("forced failure after the effect");
            return AccountingEffectResult.Refused("forced_refusal");
        }
    }

    private async Task FailsAt(CommercialDocumentView invoice, string table, string when, string? inside = null)
    {
        var before = await Untouched();
        var function = inside is null ? FailFunction : $"CREATE FUNCTION zz_forced_failure() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN IF {inside} THEN RAISE EXCEPTION 'forced failure' USING ERRCODE = 'P0001'; END IF; RETURN NEW; END $$;";
        await Sql(function + $" CREATE TRIGGER zz_forced_failure BEFORE INSERT ON {table} FOR EACH ROW {when} EXECUTE FUNCTION zz_forced_failure();");
        try
        {
            var r = await Approve(invoice);
            Assert.Equal((ConfigStatus.Conflict, "invariant_violation"), (r.Status, r.Code));
            await AssertUntouched(invoice, before);
        }
        finally { await Sql($"DROP TRIGGER zz_forced_failure ON {table}; DROP FUNCTION zz_forced_failure();"); }
    }

    private async Task AssertUntouched(CommercialDocumentView invoice, string before)
    {
        Assert.Equal(before, await Untouched());                                                              // approval, number, link, journal, record, stock, audit: nothing survives
        var doc = await Reload(invoice.Id);
        Assert.Equal((CommercialStatus.Submitted, invoice.Revision, (string?)null), (doc.Status, doc.Revision, doc.OfficialNumber));
        await AssertBusinessAuditSound();
    }

    [PostgresFact]
    public async Task A_failure_after_any_step_of_the_reconciliation_rolls_the_whole_approval_back_and_the_retry_succeeds_exactly_once()
    {
        await Prepare();
        var d = await Delivered(4m, 40m);
        var inv = await Invoice(d, 4m);
        var before = await Untouched();
        // the effect itself wrote everything, then the approval fails: an exception, a refusal
        foreach (var throws in new[] { true, false })
        {
            ComposeWith(true, [new AfterEffect(new CommercialRevenueAccountingEffect(InvoiceType, Reg2(), Journal, true), throws)]);
            if (throws) { try { await Docs.ApproveAsync(Approver.Id, Company.Id, inv.Id, inv.Revision); } catch (InvalidOperationException) { } }
            else Refuses(await Docs.ApproveAsync(Approver.Id, Company.Id, inv.Id, inv.Revision), "forced_refusal");
            await AssertUntouched(inv, before);
        }
        Effects(true);
        // the database fails at each write of the reconciliation: the journal header, its lines, its audit event, the record header, the record line
        await FailsAt(inv, JE.Table, $"WHEN (NEW.{JE.SourceKey} LIKE 'commdoc:%:accounting:reconciliation')");
        await FailsAt(inv, JL.Table, "", inside: $"EXISTS (SELECT 1 FROM {JE.Table} j WHERE j.{JE.Id} = NEW.{JL.Entry} AND j.{JE.SourceKey} LIKE 'commdoc:%:accounting:reconciliation')");
        await FailsAt(inv, Audit_.Table, $"WHEN (NEW.{Audit_.EventType} = {Hasm.Infrastructure.Ledger.LedgerAuditEvents.JournalCreated})");
        await FailsAt(inv, RR.Table, "");
        await FailsAt(inv, RRL.Table, "");
        // the retry of the journaled invoice succeeds exactly once (before the price changes: its quote is sealed at the current price)
        Ok(await Approve(inv));
        Assert.Equal(["1|0|True"], await Headers(inv.Id));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {JE.Table} WHERE {JE.SourceKey} = '{RecKey(inv.Id)}'"));
        // the zero-value event: the audit event of the record fails after the record rows were written
        await SetPrice(0m);
        var zero = await Delivered(2m, 0m);
        var zinv = await Invoice(zero, 2m);
        var zeroBefore = await Untouched();
        await FailsAt(zinv, Audit_.Table, $"WHEN (NEW.{Audit_.EventType} = {CommercialAccountingAuditEvents.ZeroValueRecorded})");
        Assert.Equal(zeroBefore, await Untouched());
        // the retry of the zero-value invoice succeeds exactly once
        Ok(await Approve(zinv));
        Assert.Equal(["2|2|False"], await Headers(zinv.Id));
        Assert.Equal(1L, await MovementLines(d.Line));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        await AssertBusinessAuditSound();
    }

    [PostgresFact]
    public async Task A_late_link_into_a_reconciled_invoice_is_refused_by_the_service_and_a_second_company_holds_none_of_it()
    {
        await Prepare();
        var d = await Delivered(5m, 50m);
        var a = Ok(await Approve(await Invoice(d, 2m)));
        var link = await Links.CreateAsync(Admin.Id, Company.Id, new DocumentLinkInput(d.Doc.Id, 1, a.Id, 1, 2, 1m, "late-link-00001"));
        Assert.Equal((ConfigStatus.Conflict, "document_already_reconciled"), (link.Status, link.Code));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {DL.Table} WHERE {DL.ToDocumentId} = '{a.Id}'"));
        // company isolation: a second company has no record, no journal under the key, and the record reads of its own database find nothing of the first
        var second = await ReadyCompany();
        Assert.NotEqual(Company.PhysicalDatabaseName, second.PhysicalDatabaseName);
        Assert.Equal((0L, 0L, 0L), (await Sql<long>($"SELECT count(*) FROM {RR.Table}", second), await Sql<long>($"SELECT count(*) FROM {RRL.Table}", second), await Sql<long>($"SELECT count(*) FROM {JE.Table} WHERE {JE.SourceKey} = '{RecKey(a.Id)}'", second)));
    }

    [PostgresFact]
    public async Task A_journal_under_the_reconciliation_key_that_no_record_names_is_reported_and_never_satisfies_the_requirement()
    {
        await Prepare(reconcile: false);                                                                      // switch OFF: the invoice approves Pending and writes nothing
        var d = await Delivered(4m, 40m);
        var inv = Ok(await Approve(await Invoice(d, 4m)));
        Assert.Equal(2L, await RecordRows());                                                                  // only the two rows of the delivery's recognition
        Assert.Equal(["accounting_effect_missing=1"], await Nonzero());
        JournalLineInput L(Guid account, bool debit) => new(account, null, "jod", debit ? 40m : null, debit ? null : 40m, Branch, null, null, null);
        var stray = Ok(await Journal.CreateAutomaticAsync(Admin.Id, Company.Id, new AutomaticJournalInput(RecKey(inv.Id), new JournalInput(Day, "stray", Branch, [L(Receivable, true), L(Unbilled, false)], null)), false)).Header.Id;
        Assert.Equal(["accounting_journal_without_record=1"], await Nonzero());                               // written outside the approval
        await Post(stray);
        Assert.Equal(["accounting_journal_without_record=1"], await Nonzero());                               // a POSTED stray never satisfies the requirement
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {RR.Table} WHERE {RR.DocumentId} = '{inv.Id}'"));
    }

    private async Task Raw(string table, string statement) => await Sql($"ALTER TABLE {table} DISABLE TRIGGER USER; {statement}; ALTER TABLE {table} ENABLE TRIGGER USER");

    [PostgresFact]
    public async Task The_zero_value_record_satisfies_the_requirement_and_every_inconsistency_of_a_reconciliation_is_a_blocking_finding()
    {
        await Prepare();
        // a legitimate zero event is complete, a posted reconciliation is complete
        await SetPrice(0m);
        var zero = await Delivered(2m, 0m);
        var zinv = Ok(await Approve(await Invoice(zero, 2m)));
        Assert.Equal(["2|2|False"], await Headers(zinv.Id));
        Assert.Empty(await Nonzero());
        await SetPrice(10m);
        var d = await Delivered(4m, 40m);
        var inv = Ok(await Approve(await Invoice(d, 4m)));
        await Post((await RecJournal(inv.Id))!.Value);
        Assert.Empty(await Nonzero());
        // the recognition journal is Reversed behind the paths' back: a live reconciliation now exceeds a recognition that is not a live Posted one
        await Raw(JE.Table, $"UPDATE {JE.Table} SET {JE.Status} = 5 WHERE {JE.Id} = '{d.Journal}'");
        try { Assert.Equal(["accounting_unbilled_inconsistent=1"], await Nonzero()); }
        finally { await Raw(JE.Table, $"UPDATE {JE.Table} SET {JE.Status} = 4 WHERE {JE.Id} = '{d.Journal}'"); }
        Assert.Empty(await Nonzero());
        // a journal that is not Cancelled appears under the key of the zero-value record: a zero event cannot have a journal
        JournalLineInput L(Guid account, bool debit) => new(account, null, "jod", debit ? 5m : null, debit ? null : 5m, Branch, null, null, null);
        var planted = Ok(await Journal.CreateAutomaticAsync(Admin.Id, Company.Id, new AutomaticJournalInput("other:key", new JournalInput(Day, "planted", Branch, [L(Receivable, true), L(Unbilled, false)], null)), false)).Header.Id;
        await Raw(JE.Table, $"UPDATE {JE.Table} SET {JE.SourceKey} = '{RecKey(zinv.Id)}' WHERE {JE.Id} = '{planted}'");
        Assert.Equal(["accounting_record_journal_conflict=1"], await Nonzero());                              // detected, never treated as satisfying
        await Raw(JE.Table, $"UPDATE {JE.Table} SET {JE.SourceKey} = 'other:key' WHERE {JE.Id} = '{planted}'");
        Assert.Empty(await Nonzero());
        // under-reconciliation (review PR 458 L-4): a link of the invoice without a live reconciliation line strands the unbilled balance
        await Raw(RRL.Table, $"DELETE FROM {RRL.Table} WHERE {RRL.DocumentId} = '{inv.Id}' AND {RRL.EventKind} = 2");
        Assert.Equal(["accounting_unbilled_inconsistent=1"], await Nonzero());
    }
}
