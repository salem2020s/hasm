using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Inventory;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using NI = Hasm.Infrastructure.CompanyDatabase.CompanySchema.NumberIssue;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using CL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentLine;
using DL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentLink;
using PE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentPhysicalEvent;
using PEL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentPhysicalEventLine;
using Role = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentRole;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.13 S3h sub-slice 2 (D-304), the PROPERTY test of the execution invariant (design 6.4): seeded, reproducible random sequences of orders, deliveries, direct invoices, separate invoices, cancels, repeated approvals and generic stock reversals
/// run through the REAL services against a model. Every step's outcome must equal the model's prediction (the quantity left on the order line, the delivered quantity not yet invoiced), and after every committed step the database invariants hold:
/// I1/I2 (an executing document has exactly one whole-line event, a separate-mode invoice none), I3 (no link between two executing documents), I4 (the executions of an order line never exceed its quantity), I6 (invoicing a delivery never exceeds what it
/// delivered) and the stock reconciliation (on hand = initial minus the model's executed quantity; the costing ledger reconciles). Returns (S3f) and short close are not part of the step set (their effects are not delivered yet). The sequence count and
/// length are fixed (seeds 1..N), tuned to the CI budget, never the assertions. Disposable cluster only.
/// </summary>
public abstract class ExecutionInvariantPropertyBase : ExecutionApprovalBase
{
    private const decimal Initial = 100000m;

    private sealed class Ord(CommercialDocumentView doc, decimal qty) { public CommercialDocumentView Doc = doc; public decimal Qty = qty; public decimal Executed; public decimal Closed; public bool Linked; public bool Cancelled; }
    private sealed class Exec(CommercialDocumentView doc, decimal qty) { public CommercialDocumentView Doc = doc; public decimal Qty = qty; public decimal Invoiced; public bool IsDelivery; public Ord? Source; }
    private sealed record Separate(CommercialDocumentView Doc, Exec Source);

    private static readonly string[] AllowedRefusals = ["quantity_already_executed", "exceeds_line_quantity"];

    private async Task<(bool Ok, CommercialDocumentView? Doc)> Try(string type, int mode, decimal q, CommercialDocumentView source, int kind)
    {
        var d = await Draft(type, mode, q, From(source, q, kind));
        if (!d.IsOk) { Assert.Equal(ConfigStatus.Invalid, d.Status); Assert.Contains(d.Fields!, f => AllowedRefusals.Contains(f.Code)); return (false, null); }
        var a = await Approve(d.Value);
        if (!a.IsOk) { Assert.Equal(ConfigStatus.Invalid, a.Status); Assert.Contains(a.Fields!, f => AllowedRefusals.Contains(f.Code)); return (false, null); }
        return (true, a.Value);
    }

    /// <summary>
    /// The engine. <paramref name="extended"/> adds the two steps of D-312 (2): the SHORT CLOSE of an order (design 6.4: the open quantity is ordered - executed - closed; a close creates no link, stock document, event or number; a submitted draft written before the close
    /// is judged against the reduced quantity at approval) and the PUBLIC LINK route (D-308 (1): every link the model knows to be refused is refused with exactly its stable code and writes nothing). The extra roll is taken only when extended, so the
    /// random stream, and therefore every sequence, of the standard profile is exactly what it was before.
    /// </summary>
    protected async Task RunAsync(int firstSeq, int sequences, int minSteps, int maxSteps, bool extended)
    {
        await Setup(stocked: Initial);
        var executedTotal = 0m;
        var committedSteps = 0;
        var shortCloses = 0; var draftsHitByClose = 0; var publicRefusals = 0;
        var codeHits = new Dictionary<string, int>();   // per refusal code of the public link step: each must be hit (review M-1)
        for (var seq = firstSeq; seq < firstSeq + sequences; seq++)
        {
            var rnd = new Random(seq);   // the seed IS the sequence number: a failure names it
            var orders = new List<Ord>(); var execs = new List<Exec>(); var separates = new List<Separate>();
            var steps = rnd.Next(minSteps, maxSteps + 1);
            for (var step = 0; step < steps; step++)
            {
                var where = $"sequence {seq} step {step}";
                var live = orders.Where(o => !o.Cancelled).ToList();
                if (extended && live.Count > 0)
                {
                    var extra = rnd.Next(100);
                    if (extra < 13)   // SHORT CLOSE of an order (design 6.4, D-201): open = ordered - executed - closed; creates no link, stock document, event or number
                    {
                        var o = live[rnd.Next(live.Count)];
                        var open = o.Qty - o.Executed - o.Closed;
                        var whole = rnd.Next(2) == 0;
                        var c = open >= 1 ? rnd.Next(1, (int)open + 1) : 1;
                        // a draft written BEFORE the close takes part when the close can succeed (it reserved nothing; the close hides capacity from it)
                        CommercialDocumentView? pending = null; int pendingQty = 0; var pendingDelivery = false;
                        if (o.Linked && open >= 1 && rnd.Next(3) == 0)
                        {
                            pendingQty = rnd.Next(1, (int)open + 1); pendingDelivery = rnd.Next(2) == 0;
                            var d = await Draft(pendingDelivery ? DeliveryType : InvoiceType, pendingDelivery ? 2 : 1, pendingQty, From(o.Doc, pendingQty));
                            Assert.True(d.IsOk, $"{where}: a draft reserves nothing and is valid when written: {d.Code}");
                            pending = d.Value;
                        }
                        var before = (await Everything(), await LinkCount(), await Sql<long>($"SELECT count(*) FROM {NI.Table}"), await OnHand());
                        var auditBefore = await Sql<long>($"SELECT count(*) FROM {Audit_.Table}"); var closedEventsBefore = await AuditCount(CommercialAuditEvents.ShortClosed);
                        var closeResult = await Links.ShortCloseAsync(Admin.Id, Company.Id, o.Doc.Id, (await Reload(o.Doc.Id)).Revision, new ShortCloseInput("model", whole ? null : [new ShortCloseLineInput(1, c)], $"sc-{seq:D4}-{step:D3}"));
                        var closed = 0m;
                        if (!o.Linked) { Assert.Equal((ConfigStatus.Conflict, "document_not_partially_fulfilled"), (closeResult.Status, closeResult.Code)); }
                        else if (open < 1) { Assert.Equal((ConfigStatus.Conflict, whole ? "nothing_to_close" : "exceeds_open_quantity"), (closeResult.Status, closeResult.Code)); }
                        else
                        {
                            Assert.True(closeResult.IsOk, $"{where}: closing {(whole ? "the whole remainder" : c.ToString())} of {open} open: {closeResult.Status} {closeResult.Code}");
                            closed = whole ? open : c;
                            Assert.Equal([new ShortCloseLineView(1, closed)], closeResult.Value.Lines);
                            o.Closed += closed; shortCloses++;
                        }
                        // a close (or its refusal) invents no delivery, invoice, link, event, stock movement or number; a refusal writes no audit event, a success exactly one
                        Assert.Equal(before, (await Everything(), await LinkCount(), await Sql<long>($"SELECT count(*) FROM {NI.Table}"), await OnHand()));
                        Assert.Equal(auditBefore + (closed > 0 ? 1 : 0), await Sql<long>($"SELECT count(*) FROM {Audit_.Table}"));
                        Assert.Equal(closedEventsBefore + (closed > 0 ? 1 : 0), await AuditCount(CommercialAuditEvents.ShortClosed));   // the one event is a ShortClosed event (review L-3)
                        if (pending is not null)
                        {
                            var a = await Approve(pending);
                            Assert.True(a.IsOk == (pendingQty <= open - closed), $"{where}: the submitted draft of {pendingQty} approved after a close of {closed} with {open} open gave {a.Status} {a.Code}");
                            if (a.IsOk) { o.Executed += pendingQty; execs.Add(new Exec(a.Value!, pendingQty) { IsDelivery = pendingDelivery, Source = o }); executedTotal += pendingQty; await AssertExecuted(a.Value!, pendingQty, where); }
                            else
                            {
                                Assert.Equal(ConfigStatus.Invalid, a.Status);
                                Assert.Contains(a.Fields!, f => f.Field == "lines[0].sources[0].quantity" && f.Code == "quantity_already_executed");
                                Assert.Equal(CommercialStatus.Submitted, (await Reload(pending.Id)).Status);
                                draftsHitByClose++;
                            }
                        }
                        committedSteps++;
                        Assert.True(initialMinus(executedTotal) == await OnHand(), $"{where}: stock does not match the model");
                        continue;
                    }
                    if (extra < 25)   // PUBLIC LINK route (D-308 (1)): the refusals the model knows, with their exact codes; nothing is written
                    {
                        var cases = new List<(CommercialDocumentView From, CommercialDocumentView To, int Kind, ConfigStatus Status, string Field, string Code)>();
                        var deliveries = execs.Where(e => e.IsDelivery).ToList(); var directs = execs.Where(e => !e.IsDelivery).ToList();
                        if (deliveries.Count > 0 && directs.Count > 0)   // G2: no invoicing link between two executing documents
                            cases.Add((deliveries[rnd.Next(deliveries.Count)].Doc, directs[rnd.Next(directs.Count)].Doc, 2, ConfigStatus.Invalid, "toDocumentId", "link_between_executing_documents"));
                        if (execs.Count > 0)
                        {
                            var e = execs[rnd.Next(execs.Count)];
                            cases.Add((e.Source!.Doc, e.Doc, 1, ConfigStatus.Conflict, "", "link_exists"));   // the approval already wrote this link
                            var others = orders.Where(x => x != e.Source && !x.Cancelled).ToList();
                            if (others.Count > 0) cases.Add((others[rnd.Next(others.Count)].Doc, e.Doc, 1, ConfigStatus.Conflict, "", "over_fulfilment"));   // the executed line is already fully covered
                            var cancelled = orders.Where(x => x.Cancelled).ToList();
                            if (cancelled.Count > 0) cases.Add((cancelled[rnd.Next(cancelled.Count)].Doc, e.Doc, 1, ConfigStatus.Conflict, "", "document_not_approved"));
                            var invoice = execs.Where(x => !x.IsDelivery).Select(x => x.Doc).Concat(separates.Select(x => x.Doc)).ToList();
                            if (invoice.Count > 0) cases.Add((live[rnd.Next(live.Count)].Doc, invoice[rnd.Next(invoice.Count)], 2, ConfigStatus.Invalid, "kind", "link_not_allowed"));   // an order is never the source of an invoicing link
                        }
                        if (separates.Count > 0 && deliveries.Count > 0)
                        {
                            var sep = separates[rnd.Next(separates.Count)]; var dlv = deliveries[rnd.Next(deliveries.Count)];
                            cases.Add((dlv.Doc, sep.Doc, 2, ConfigStatus.Conflict, "", dlv == sep.Source ? "link_exists" : "over_fulfilment"));
                        }
                        if (cases.Count > 0)
                        {
                            // EVERY candidate case of the step is tried (each is a refusal that writes nothing), so the coverage of each code does not depend on a random pick (review M-1)
                            var before = (await Footprint(), await OnHand());
                            for (var ci = 0; ci < cases.Count; ci++)
                            {
                                var k = cases[ci];
                                var r = await Links.CreateAsync(Admin.Id, Company.Id, new DocumentLinkInput(k.From.Id, 1, k.To.Id, 1, k.Kind, 1m, $"pl-{seq:D4}-{step:D3}-{ci}"));
                                Assert.Equal(k.Status, r.Status);
                                if (k.Status == ConfigStatus.Invalid) Assert.Contains(r.Fields!, f => f.Field == k.Field && f.Code == k.Code); else Assert.Equal(k.Code, r.Code);
                                codeHits[k.Code] = codeHits.GetValueOrDefault(k.Code) + 1;
                                publicRefusals++;
                            }
                            Assert.Equal(before, (await Footprint(), await OnHand()));   // nothing written: no link, event, stock document, number or audit event
                        }
                        committedSteps++;
                        continue;
                    }
                }
                var pick = rnd.Next(100);
                if (live.Count == 0 || pick < 12)
                {
                    var q = rnd.Next(1, 9);
                    orders.Add(new Ord(await ApprovedOrder(q), q));
                }
                else if (pick < 42)   // delivery of a part of an order line
                {
                    var o = live[rnd.Next(live.Count)]; var q = rnd.Next(1, (int)o.Qty + 1);
                    var (ok, doc) = await Try(DeliveryType, 2, q, o.Doc, 1);
                    Assert.True(ok == (q <= o.Qty - o.Executed - o.Closed), $"{where}: delivery of {q} with {o.Qty - o.Executed - o.Closed} left, outcome {ok}");
                    if (ok) { o.Executed += q; o.Linked = true; execs.Add(new Exec(doc!, q) { IsDelivery = true, Source = o }); executedTotal += q; await AssertExecuted(doc!, q, where); }
                }
                else if (pick < 62)   // direct invoice
                {
                    var o = live[rnd.Next(live.Count)]; var q = rnd.Next(1, (int)o.Qty + 1);
                    var (ok, doc) = await Try(InvoiceType, 1, q, o.Doc, 1);
                    Assert.True(ok == (q <= o.Qty - o.Executed - o.Closed), $"{where}: direct invoice of {q} with {o.Qty - o.Executed - o.Closed} left, outcome {ok}");
                    if (ok) { o.Executed += q; o.Linked = true; execs.Add(new Exec(doc!, q) { Source = o }); executedTotal += q; await AssertExecuted(doc!, q, where); }
                }
                else if (pick < 77)   // separate-mode invoice of a delivery
                {
                    var deliveries = execs.Where(e => e.IsDelivery).ToList();
                    if (deliveries.Count == 0) continue;
                    var dlv = deliveries[rnd.Next(deliveries.Count)]; var q = rnd.Next(1, (int)dlv.Qty + 1);
                    var (ok, doc) = await Try(InvoiceType, 2, q, dlv.Doc, 2);
                    Assert.True(ok == (q <= dlv.Qty - dlv.Invoiced), $"{where}: separate invoice of {q} with {dlv.Qty - dlv.Invoiced} not yet invoiced, outcome {ok}");
                    if (ok) { dlv.Invoiced += q; separates.Add(new Separate(doc!, dlv)); Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {PE.Table} WHERE {PE.DocumentId} = '{doc!.Id}'")); }   // I2: a separate-mode invoice has no event
                }
                else if (pick < 85)   // cancel an order
                {
                    var o = live[rnd.Next(live.Count)];
                    var r = await Docs.CancelAsync(Admin.Id, Company.Id, o.Doc.Id, o.Doc.Revision, "model");
                    Assert.True(r.IsOk == !o.Linked, $"{where}: cancel of an order (linked: {o.Linked}) gave {r.Status} {r.Code}");
                    if (r.IsOk) o.Cancelled = true; else Assert.Equal("document_has_links", r.Code);
                }
                else if (pick < 90 && execs.Count > 0)   // cancel an executed document
                {
                    var e = execs[rnd.Next(execs.Count)];
                    var r = await Docs.CancelAsync(Admin.Id, Company.Id, e.Doc.Id, e.Doc.Revision, "model");
                    Assert.Equal((ConfigStatus.Conflict, "document_has_effects"), (r.Status, r.Code));
                }
                else if (pick < 93 && execs.Count > 0)   // generic stock reversal of an owned stock document
                {
                    var e = execs[rnd.Next(execs.Count)];
                    var stockDoc = await Sql<Guid>($"SELECT {PE.StockDocumentId} FROM {PE.Table} WHERE {PE.DocumentId} = '{e.Doc.Id}'");
                    var r = await Posting.ReverseAsync(Admin.Id, Company.Id, stockDoc, new StockReverseInput("2026-06-15", "model"));
                    Assert.Equal((ConfigStatus.Conflict, "stock_document_owned_by_commercial_document"), (r.Status, r.Code));
                }
                else if (pick < 96 && execs.Count > 0)   // a second approval of an executed document changes nothing and is refused with exactly this code (PR 336 review L-1)
                {
                    var e = execs[rnd.Next(execs.Count)];
                    var r = await Docs.ApproveAsync(Approver.Id, Company.Id, e.Doc.Id, (await Reload(e.Doc.Id)).Revision);   // the CURRENT revision, so the status rule decides, not the revision check
                    Assert.Equal((ConfigStatus.Conflict, "document_not_submitted"), (r.Status, r.Code));
                }
                else   // TWO competing drafts of one order line are written BEFORE either is approved, so the approval-time re-validation under the locks (not the draft-time check) decides the second one (PR 336 review L-1)
                {
                    var o = live[rnd.Next(live.Count)]; var left = o.Qty - o.Executed - o.Closed;
                    if (left < 1) continue;
                    var q1 = rnd.Next(1, (int)left + 1); var q2 = rnd.Next(1, (int)left + 1);
                    var delivery1 = rnd.Next(2) == 0; var delivery2 = rnd.Next(2) == 0;
                    var d1 = await Draft(delivery1 ? DeliveryType : InvoiceType, delivery1 ? 2 : 1, q1, From(o.Doc, q1));
                    var d2 = await Draft(delivery2 ? DeliveryType : InvoiceType, delivery2 ? 2 : 1, q2, From(o.Doc, q2));
                    Assert.True(d1.IsOk && d2.IsOk, $"{where}: both drafts are valid when written (a draft reserves nothing): {d1.Code} {d2.Code}");
                    var a1 = await Approve(d1.Value!);
                    Assert.True(a1.IsOk, $"{where}: the first approval of {q1} with {left} left must commit: {a1.Code}");
                    o.Executed += q1; o.Linked = true; execs.Add(new Exec(a1.Value!, q1) { IsDelivery = delivery1, Source = o }); executedTotal += q1; await AssertExecuted(a1.Value!, q1, where);
                    var a2 = await Approve(d2.Value!);
                    Assert.True(a2.IsOk == (q2 <= left - q1), $"{where}: the second approval of {q2} with {left - q1} left gave {a2.Status} {a2.Code}");
                    if (a2.IsOk) { o.Executed += q2; execs.Add(new Exec(a2.Value!, q2) { IsDelivery = delivery2, Source = o }); executedTotal += q2; await AssertExecuted(a2.Value!, q2, where); }
                    else
                    {
                        Assert.Equal(ConfigStatus.Invalid, a2.Status);   // the exact refusal of the re-validation under the locks
                        Assert.Contains(a2.Fields!, f => f.Field == "lines[0].sources[0].quantity" && f.Code == "quantity_already_executed");
                        Assert.Equal(CommercialStatus.Submitted, (await Reload(d2.Value!.Id)).Status);
                    }
                }
                committedSteps++;
                Assert.True(initialMinus(executedTotal) == await OnHand(), $"{where}: stock does not match the model");
            }
            if (seq % 20 == 0) { await AssertInvariants(); Assert.Empty(await Cost.ReconcileAsync(Company.Id)); }   // the database-wide invariants and the costing reconciliation scan whole tables: every 20th sequence and at the end (the per-step assertions run every time)
        }
        Assert.True(committedSteps >= sequences * minSteps);
        if (extended)
        {
            Assert.True(shortCloses > 0 && draftsHitByClose > 0 && publicRefusals > 0, $"the extended steps ran: short closes {shortCloses}, drafts reduced by a close {draftsHitByClose}, refused public links {publicRefusals}");
            foreach (var code in new[] { "link_between_executing_documents", "link_exists", "over_fulfilment", "document_not_approved", "link_not_allowed" })
                Assert.True(codeHits.GetValueOrDefault(code) > 0, $"the public link refusal {code} was never exercised ({string.Join(", ", codeHits.Select(h => h.Key + "=" + h.Value))})");
        }
        await AssertInvariants();
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        await AssertBusinessAuditSound();
        static decimal initialMinus(decimal executed) => Initial - executed;
    }


    /// <summary>I1: one whole-line outbound event for the executed document, its quantity the line quantity.</summary>
    private async Task AssertExecuted(CommercialDocumentView doc, decimal qty, string where)
    {
        var context = where;
        Assert.True(1L == await Sql<long>($"SELECT count(*) FROM {PE.Table} WHERE {PE.DocumentId} = '{doc.Id}'"), context);
        Assert.Equal(qty, await Sql<decimal>($"SELECT COALESCE(sum(l.{PEL.Quantity}), 0) FROM {PEL.Table} l JOIN {PE.Table} e ON e.{PE.Id} = l.{PEL.EventId} WHERE e.{PE.DocumentId} = '{doc.Id}'"));
        Assert.Equal(qty, (await Links.DeliveredQuantitiesAsync(Company.Id, doc.Id)).Single().Delivered);
    }

    /// <summary>The database-wide invariants, evaluated by plain SQL independent of the services (the model checker).</summary>
    private async Task AssertInvariants()
    {
        // I1/I2: every approved executing document (role 2, or role 1 in direct mode) has exactly one event with all its lines; a separate-mode invoice (role 1, mode 2) has none; role 0 has none
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {CD.Table} d WHERE d.{CD.Status} = 3 AND (d.{Role.PhysicalRole} = 2 OR (d.{Role.PhysicalRole} = 1 AND d.{CD.Mode} = 1)) AND (SELECT count(*) FROM {PE.Table} e WHERE e.{PE.DocumentId} = d.{CD.Id}) <> 1"));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {CD.Table} d WHERE NOT (d.{Role.PhysicalRole} = 2 OR (d.{Role.PhysicalRole} = 1 AND d.{CD.Mode} = 1)) AND EXISTS (SELECT 1 FROM {PE.Table} e WHERE e.{PE.DocumentId} = d.{CD.Id})"));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {PE.Table} e WHERE (SELECT count(*) FROM {PEL.Table} l WHERE l.{PEL.EventId} = e.{PE.Id}) <> e.{PE.LineCount}"));
        // the event line carries the whole document line quantity
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {PEL.Table} l JOIN {CL.Table} c ON c.{CL.Id} = l.{PEL.DocumentLineId} WHERE l.{PEL.Quantity} <> c.{CL.Quantity}"));
        // I3: no kind 1 or 2 link between two executing documents
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {DL.Table} k JOIN {CD.Table} f ON f.{CD.Id} = k.{DL.FromDocumentId} JOIN {CD.Table} t ON t.{CD.Id} = k.{DL.ToDocumentId} WHERE k.{DL.Kind} IN (1, 2) AND (f.{Role.PhysicalRole} = 2 OR (f.{Role.PhysicalRole} = 1 AND f.{CD.Mode} = 1)) AND (t.{Role.PhysicalRole} = 2 OR (t.{Role.PhysicalRole} = 1 AND t.{CD.Mode} = 1))"));
        // I4: the executions of an order line never exceed its quantity
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {CL.Table} l JOIN {CD.Table} d ON d.{CD.Id} = l.{CL.DocumentId} WHERE d.{Role.PhysicalRole} = 0 AND (SELECT COALESCE(sum(k.{DL.Quantity}), 0) FROM {DL.Table} k JOIN {CD.Table} t ON t.{CD.Id} = k.{DL.ToDocumentId} WHERE k.{DL.FromLineId} = l.{CL.Id} AND k.{DL.Kind} IN (1, 2) AND (t.{Role.PhysicalRole} = 2 OR (t.{Role.PhysicalRole} = 1 AND t.{CD.Mode} = 1))) > l.{CL.Quantity}"));
        // I6: what is invoiced from an executing line never exceeds what it executed
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {CL.Table} l WHERE (SELECT COALESCE(sum(k.{DL.Quantity}), 0) FROM {DL.Table} k WHERE k.{DL.FromLineId} = l.{CL.Id} AND k.{DL.Kind} = 2) > COALESCE((SELECT sum(el.{PEL.Quantity}) FROM {PEL.Table} el WHERE el.{PEL.DocumentLineId} = l.{CL.Id}), 0)"));
        // every executing document that is approved is covered by exactly its source links (here: whole quantity from exactly one source)
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {CL.Table} l JOIN {CD.Table} d ON d.{CD.Id} = l.{CL.DocumentId} WHERE d.{Role.PhysicalRole} <> 0 AND d.{CD.Status} = 3 AND (SELECT COALESCE(sum(k.{DL.Quantity}), 0) FROM {DL.Table} k WHERE k.{DL.ToLineId} = l.{CL.Id}) <> l.{CL.Quantity}"));
    }
}

/// <summary>The standard profile, exactly the test of D-304 (seeds 1 to 200, 5 to 8 steps, the steps of D-304): its coverage is unchanged by D-312 (2).</summary>
public class ExecutionInvariantPropertyTests : ExecutionInvariantPropertyBase
{
    [PostgresFact]
    public Task Random_sequences_of_the_execution_steps_always_match_the_model_and_keep_every_invariant_and_the_stock_reconciliation() => RunAsync(1, 200, 5, 8, extended: false);   // see D-304 for the measured duration; the hosted budget is about 180 seconds
}

/// <summary>
/// Phase 3.13 S3h sub-slice 5 (D-312 (2)): the same engine with the SHORT CLOSE and PUBLIC LINK steps added (about a quarter of the steps), on its own seeds (1001 to 1100), in its OWN class so that it runs in parallel with the standard profile instead of
/// adding to its duration (the standard profile is not reduced). Disposable cluster only.
/// </summary>
public class ExecutionInvariantPropertyExtendedTests : ExecutionInvariantPropertyBase
{
    [PostgresFact]
    public Task Random_sequences_with_short_close_and_public_link_steps_always_match_the_model_and_keep_every_invariant_and_the_stock_reconciliation() => RunAsync(1001, 100, 6, 10, extended: true);
}
