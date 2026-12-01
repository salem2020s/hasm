using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Inventory;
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
public class ExecutionInvariantPropertyTests : ExecutionApprovalBase
{
    private const int Sequences = 200, MinSteps = 5, MaxSteps = 8;   // see D-304 for the measured duration; the hosted budget is about 180 seconds
    private const decimal Initial = 100000m;

    private sealed class Ord(CommercialDocumentView doc, decimal qty) { public CommercialDocumentView Doc = doc; public decimal Qty = qty; public decimal Executed; public bool Linked; public bool Cancelled; }
    private sealed class Exec(CommercialDocumentView doc, decimal qty) { public CommercialDocumentView Doc = doc; public decimal Qty = qty; public decimal Invoiced; public bool IsDelivery; }

    private static readonly string[] AllowedRefusals = ["quantity_already_executed", "exceeds_line_quantity"];

    private async Task<(bool Ok, CommercialDocumentView? Doc)> Try(string type, int mode, decimal q, CommercialDocumentView source, int kind)
    {
        var d = await Draft(type, mode, q, From(source, q, kind));
        if (!d.IsOk) { Assert.Equal(ConfigStatus.Invalid, d.Status); Assert.Contains(d.Fields!, f => AllowedRefusals.Contains(f.Code)); return (false, null); }
        var a = await Approve(d.Value);
        if (!a.IsOk) { Assert.Equal(ConfigStatus.Invalid, a.Status); Assert.Contains(a.Fields!, f => AllowedRefusals.Contains(f.Code)); return (false, null); }
        return (true, a.Value);
    }

    [PostgresFact]
    public async Task Random_sequences_of_the_execution_steps_always_match_the_model_and_keep_every_invariant_and_the_stock_reconciliation()
    {
        await Setup(stocked: Initial);
        var executedTotal = 0m;
        var committedSteps = 0;
        for (var seq = 1; seq <= Sequences; seq++)
        {
            var rnd = new Random(seq);   // the seed IS the sequence number: a failure names it
            var orders = new List<Ord>(); var execs = new List<Exec>();
            var steps = rnd.Next(MinSteps, MaxSteps + 1);
            for (var step = 0; step < steps; step++)
            {
                var where = $"sequence {seq} step {step}";
                var live = orders.Where(o => !o.Cancelled).ToList();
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
                    Assert.True(ok == (q <= o.Qty - o.Executed), $"{where}: delivery of {q} with {o.Qty - o.Executed} left, outcome {ok}");
                    if (ok) { o.Executed += q; o.Linked = true; execs.Add(new Exec(doc!, q) { IsDelivery = true }); executedTotal += q; await AssertExecuted(doc!, q, where); }
                }
                else if (pick < 62)   // direct invoice
                {
                    var o = live[rnd.Next(live.Count)]; var q = rnd.Next(1, (int)o.Qty + 1);
                    var (ok, doc) = await Try(InvoiceType, 1, q, o.Doc, 1);
                    Assert.True(ok == (q <= o.Qty - o.Executed), $"{where}: direct invoice of {q} with {o.Qty - o.Executed} left, outcome {ok}");
                    if (ok) { o.Executed += q; o.Linked = true; execs.Add(new Exec(doc!, q)); executedTotal += q; await AssertExecuted(doc!, q, where); }
                }
                else if (pick < 77)   // separate-mode invoice of a delivery
                {
                    var deliveries = execs.Where(e => e.IsDelivery).ToList();
                    if (deliveries.Count == 0) continue;
                    var dlv = deliveries[rnd.Next(deliveries.Count)]; var q = rnd.Next(1, (int)dlv.Qty + 1);
                    var (ok, doc) = await Try(InvoiceType, 2, q, dlv.Doc, 2);
                    Assert.True(ok == (q <= dlv.Qty - dlv.Invoiced), $"{where}: separate invoice of {q} with {dlv.Qty - dlv.Invoiced} not yet invoiced, outcome {ok}");
                    if (ok) { dlv.Invoiced += q; Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {PE.Table} WHERE {PE.DocumentId} = '{doc!.Id}'")); }   // I2: a separate-mode invoice has no event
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
                    var o = live[rnd.Next(live.Count)]; var left = o.Qty - o.Executed;
                    if (left < 1) continue;
                    var q1 = rnd.Next(1, (int)left + 1); var q2 = rnd.Next(1, (int)left + 1);
                    var delivery1 = rnd.Next(2) == 0; var delivery2 = rnd.Next(2) == 0;
                    var d1 = await Draft(delivery1 ? DeliveryType : InvoiceType, delivery1 ? 2 : 1, q1, From(o.Doc, q1));
                    var d2 = await Draft(delivery2 ? DeliveryType : InvoiceType, delivery2 ? 2 : 1, q2, From(o.Doc, q2));
                    Assert.True(d1.IsOk && d2.IsOk, $"{where}: both drafts are valid when written (a draft reserves nothing): {d1.Code} {d2.Code}");
                    var a1 = await Approve(d1.Value!);
                    Assert.True(a1.IsOk, $"{where}: the first approval of {q1} with {left} left must commit: {a1.Code}");
                    o.Executed += q1; o.Linked = true; execs.Add(new Exec(a1.Value!, q1) { IsDelivery = delivery1 }); executedTotal += q1; await AssertExecuted(a1.Value!, q1, where);
                    var a2 = await Approve(d2.Value!);
                    Assert.True(a2.IsOk == (q2 <= left - q1), $"{where}: the second approval of {q2} with {left - q1} left gave {a2.Status} {a2.Code}");
                    if (a2.IsOk) { o.Executed += q2; execs.Add(new Exec(a2.Value!, q2) { IsDelivery = delivery2 }); executedTotal += q2; await AssertExecuted(a2.Value!, q2, where); }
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
        Assert.True(committedSteps >= Sequences * MinSteps);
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
