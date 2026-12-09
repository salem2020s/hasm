using System.Globalization;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CommercialAccounting;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Pricing;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using CDS = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentSnapshot;
using CL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentLine;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using PE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentPhysicalEvent;
using PEL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentPhysicalEventLine;
using RR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.RevenueRecognitionRecord;
using RRL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.RevenueRecognitionRecordLine;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Shared composition of the Phase 3.13 S4d-5b classes (no tests here): the S4d-6d composition (both types on delivery-based revenue, trigger 2) with the DELIVERY type registered with the delivery revenue effect switched ON
/// (<c>recognizeSeparateDeliveries: true</c>, a test composition: production registers no accounting effect and a source scan proves no production source passes it). Expectations are written by hand from the design
/// (docs/PHASE-3.13-S4D-5B-DESIGN.md) and D-471 P1-3 (the ORIGINAL order-line terms). Disposable cluster only.
/// </summary>
public abstract class DeliveryRevenueBase : ReconciliationBase
{
    private sealed class GatedEffect(ICommercialAccountingEffect inner, Func<Guid, Task> before) : ICommercialAccountingEffect
    {
        public string DocType => inner.DocType;
        public async Task<AccountingEffectResult> ApplyAsync(CompanyAuditedWork work, CommercialDocumentView document, SealedAccountingQuote quote, Guid approver, CancellationToken ct = default)
        {
            await before(document.Id);   // runs AFTER the approval took its locks: where a second session must not be able to follow
            return await inner.ApplyAsync(work, document, quote, approver, ct);
        }
    }

    /// <summary>The composition and the approved mapping; <paramref name="recognize"/> is the 5b switch, <paramref name="reconcile"/> adds the 6d invoice side, <paramref name="gate"/> runs inside the approval of every delivery just before the effect.</summary>
    protected async Task PrepareDelivery(bool recognize = true, bool grossPresentation = false, bool reconcile = false, Func<Guid, Task>? gate = null)
    {
        await SetupRevenue(true, DeliveryType);
        var presentation = grossPresentation ? 1 : 2; Guid? discount = grossPresentation ? DiscountAcc : null;
        MappingId = (await ApproveMapping(Line(InvoiceType, 2, presentation, discount), Line(DeliveryType, 2, presentation, discount))).Id;
        ICommercialAccountingEffect delivery = new RecordingEffect(new CommercialRevenueAccountingEffect(DeliveryType, Reg2(), Journal, false, recognize), Outcomes);
        if (gate is not null) delivery = new GatedEffect(delivery, gate);
        var effects = new List<ICommercialAccountingEffect> { delivery };
        if (reconcile) effects.Add(new RecordingEffect(new CommercialRevenueAccountingEffect(InvoiceType, Reg2(), Journal, true), Outcomes));
        ComposeWith(true, effects);
    }

    /// <summary>Approves a separate-mode delivery of <paramref name="qty"/> of an approved order (the approval turns the stored source into the Fulfils link and issues the stock).</summary>
    protected async Task<CommercialDocumentView> Deliver(CommercialDocumentView order, decimal qty) => Ok(await Approve(await Submitted(DeliveryType, 2, qty, From(order, qty))));

    protected (AccountingEffectKind Kind, string? Code) Last => (Outcomes[^1].Result.Kind, Outcomes[^1].Result.Code);

    protected static string R(decimal v) => v.ToString(CultureInfo.InvariantCulture);

    /// <summary>The kind 1 headers of a delivery as "attempt|outcome|zero reason|has journal|presentation".</summary>
    protected async Task<string[]> Heads1(Guid doc) =>
        [.. (await Rows($"SELECT {RR.Attempt}, {RR.Outcome}, COALESCE({RR.ZeroReason}, 0), {RR.JournalEntryId} IS NOT NULL, {RR.Presentation} FROM {RR.Table} WHERE {RR.DocumentId} = '{doc}' AND {RR.EventKind} = 1 ORDER BY {RR.Attempt}")).Select(r => $"{r[0]}|{r[1]}|{r[2]}|{r[3]}|{r[4]}")];

    protected sealed record Rec1(decimal Quantity, decimal Gross, decimal Discount, decimal Net, bool Final, bool HasEventLine);

    protected async Task<Rec1[]> Lines1(Guid doc) =>
        [.. (await Rows($"SELECT {RRL.Quantity}, {RRL.Gross}, {RRL.Discount}, {RRL.Amount}, {RRL.IsFinal}, {RRL.EventId} IS NOT NULL FROM {RRL.Table} WHERE {RRL.DocumentId} = '{doc}' AND {RRL.EventKind} = 1 ORDER BY {RRL.Attempt}, {RRL.LineNo}"))
            .Select(r => new Rec1((decimal)r[0]!, (decimal)r[1]!, (decimal)r[2]!, (decimal)r[3]!, (bool)r[4]!, (bool)r[5]!))];

    protected async Task<Guid> RevJournal(Guid delivery) => Assert.Single(await KeyJournals(delivery));

    /// <summary>Runs the delivery effect again inside a transaction (a replay) and returns what it answered; a harmless audit event keeps the transaction legal, the effect itself must write nothing.</summary>
    protected async Task<AccountingEffectResult> DeliveryReplayProbe(CommercialDocumentView approved)
    {
        var effect = new CommercialRevenueAccountingEffect(DeliveryType, Reg2(), Journal, false, true);
        return await AuditedTx.ExecuteAsync(Company.Id, async work =>
        {
            var r = await effect.ApplyAsync(work, approved, new SealedAccountingQuote([], null!, true), Approver.Id);
            await work.AppendAuditAsync(new AuditEventData(CommercialAccountingAuditEvents.Edited, ActorUserId: Admin.Id, SubjectId: approved.Id, Detail: "replay probe"), default);
            return r;
        });
    }

    /// <summary>Runs the approval and asserts the effect answered Pending with the code and wrote no journal and no record row (the approval and the stock issue are untouched by the Pending outcome).</summary>
    protected async Task AssertPendingWritesNothing(Func<Task> act, string code)
    {
        var rows = await RecordRows(); var journals = await AccountingJournals();
        await act();
        Assert.Equal((AccountingEffectKind.Pending, code), Last);
        Assert.Equal((rows, journals), (await RecordRows(), await AccountingJournals()));
    }
}

/// <summary>
/// Phase 3.13 S4d-5b (design docs/PHASE-3.13-S4D-5B-DESIGN.md): the delivery of a symmetric (2,2) separate-mode pair recognises revenue and the unbilled receivable (Dr unbilled receivable, Cr revenue) on the ORIGINAL order-line terms, writes the kind 1 record (header and lines) in the approval transaction, counts
/// every non-cancelled earlier recognition of the order line as prior, and stays Pending for everything the design leaves open (Amends links, a mixed direct-mode execution). Inert: only the test composition switches it on. Disposable cluster only.
/// </summary>
public class CommercialDeliveryRevenueEffectTests : DeliveryRevenueBase
{
    [PostgresFact]
    public async Task A_partial_delivery_posts_the_prorated_original_terms_and_the_final_delivery_the_residual_with_the_record_the_stock_and_a_replay_that_writes_nothing()
    {
        await PrepareDelivery();
        var order = await ApprovedOrder(10m);                                                                 // 10 units at 10 = 100.000
        var d1 = await Deliver(order, 4m);
        var j1 = await RevJournal(d1.Id);
        var entry = (await Journal.GetAsync(Company.Id, j1))!;
        Assert.Equal((JournalStatus.Draft, DocumentSource.Automatic, KeyOf(d1.Id), Day, Branch, true), (entry.Header.Status, entry.Header.Source, entry.Header.SourceKey, entry.Header.EntryDate, entry.Header.BranchId, entry.Balanced));
        Assert.Equal([(Unbilled, 40m, 0m), (Revenue, 0m, 40m)], await LinesOf(j1));                          // Dr unbilled receivable 40 / Cr revenue 40: 4 of 10 of the order line
        Assert.Equal(["1|1|0|True|2"], await Heads1(d1.Id));
        Assert.Equal([new Rec1(4m, 40m, 0m, 40m, false, true)], await Lines1(d1.Id));                        // the whole delivery line quantity, not final, the outbound event line named (goods)
        Assert.Equal(96m, await OnHand());                                                                    // the stock issue is untouched and in the same transaction
        Assert.Equal(1L, await MovementLines(await Sql<Guid>($"SELECT {CL.Id} FROM {CL.Table} WHERE {CL.DocumentId} = '{d1.Id}'")));
        Assert.Contains(Outcomes, o => o.Result.Kind == AccountingEffectKind.Journaled && !o.Result.Replayed && o.Result.JournalId == j1);
        Assert.Equal(1L, await AccountingJournals());
        Assert.Contains("accounting_effect_pending=1", await Nonzero());                                      // S4b: a Draft recognition journal is pending, nothing else is
        // the Draft first journal counts as prior (it already consumed the quantity): the FINAL delivery of the other 6 takes the whole remainder
        var d2 = await Deliver(order, 6m);
        var j2 = await RevJournal(d2.Id);
        Assert.Equal([(Unbilled, 60m, 0m), (Revenue, 0m, 60m)], await LinesOf(j2));
        Assert.Equal([new Rec1(6m, 60m, 0m, 60m, true, true)], await Lines1(d2.Id));                         // final: the recognised quantity reached the order line quantity
        Assert.Equal(90m, await OnHand());
        // REPLAY: the same effect again writes nothing and says so (inside the real approval this aborts it with accounting_effect_inconsistent)
        var rows = await RecordRows(); var journals = await AccountingJournals();
        var again = await DeliveryReplayProbe(d1);
        Assert.Equal((AccountingEffectKind.Journaled, true, j1), (again.Kind, again.Replayed, again.JournalId));
        Assert.Equal((rows, journals), (await RecordRows(), await AccountingJournals()));
        Refuses(await Docs.CancelAsync(Admin.Id, Company.Id, d1.Id, d1.Revision, "mistake"), "document_has_effects");   // a recognised delivery is never cancelled
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        await AssertBusinessAuditSound();
    }

    [PostgresFact]
    public async Task The_terms_are_the_ORDER_terms_a_later_price_change_cannot_reprice_the_delivery_and_the_gross_presentation_posts_the_discount_share()
    {
        await PrepareDelivery(grossPresentation: true);
        Ok(await Pricing.CreateDiscountAsync(Admin.Id, Company.Id, new DiscountRuleInput("D10", "خصم", "Discount 10", 1, new DateOnly(2026, 1, 1), null, true, 10m, null, null, Item, null)));   // 10 %: 10 x 10 = 100 gross, 10 discount, 90 net
        var order = await ApprovedOrder(10m);
        await SetPrice(20m);                                                                                   // the delivery is priced at 20 by its own quote; the recognition is NOT
        var d1 = await Deliver(order, 4m);
        Assert.Equal([(Unbilled, 36m, 0m), (DiscountAcc, 4m, 0m), (Revenue, 0m, 40m)], await LinesOf(await RevJournal(d1.Id)));   // 4 of 10 of the ORIGINAL 100 / 10 / 90: Dr unbilled 36, Dr discount 4, Cr revenue 40
        Assert.Equal(["1|1|0|True|1"], await Heads1(d1.Id));
        Assert.Equal([new Rec1(4m, 40m, 4m, 36m, false, true)], await Lines1(d1.Id));
        var d2 = await Deliver(order, 6m);
        Assert.Equal([(Unbilled, 54m, 0m), (DiscountAcc, 6m, 0m), (Revenue, 0m, 60m)], await LinesOf(await RevJournal(d2.Id)));  // the residual of the line: 60 / 6 / 54
        Assert.Equal([new Rec1(6m, 60m, 6m, 54m, true, true)], await Lines1(d2.Id));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    [PostgresFact]
    public async Task A_delivery_recognised_by_5b_is_reconciled_by_the_invoice_side_6d_end_to_end_once_its_journal_is_posted()
    {
        await PrepareDelivery(reconcile: true);
        var order = await ApprovedOrder(10m);
        var d = await Deliver(order, 4m);
        var j = await RevJournal(d.Id);
        await Post(j);
        var line = await Sql<Guid>($"SELECT {CL.Id} FROM {CL.Table} WHERE {CL.DocumentId} = '{d.Id}'");
        var inv = Ok(await Approve(await Submitted(InvoiceType, 2, 4m, From(d, 4m, kind: 2))));
        var rj = (await RecJournal(inv.Id))!.Value;
        Assert.Equal([(Receivable, 40m, 0m), (Unbilled, 0m, 40m)], await LinesOf(rj));                      // the invoice moves the unbilled receivable the delivery created, never revenue
        Assert.Equal(["1|0|True"], await Headers(inv.Id));
        Assert.Equal([new Rel(4m, 40m, true)], await Lines2(inv.Id));
        Assert.Equal(1L, await MovementLines(line));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    [PostgresFact]
    public async Task A_Reversed_first_journal_still_counts_as_prior_so_the_next_delivery_is_final_with_the_whole_remainder()
    {
        await PrepareDelivery();
        var order = await ApprovedOrder(10m);
        var d1 = await Deliver(order, 4m);
        var j1 = await RevJournal(d1.Id);
        await Post(j1);
        var head = (await Journal.GetAsync(Company.Id, j1))!.Header;
        var reversal = Ok(await Journal.ReverseAsync(Admin.Id, Company.Id, j1, head.Revision, new ReversalInput(Day, "r")));
        await Post(reversal.Header.Id);                                                                       // the reversal entry posts and the original becomes Reversed
        Assert.Equal(JournalStatus.Reversed, (await Journal.GetAsync(Company.Id, j1))!.Header.Status);
        var d2 = await Deliver(order, 6m);
        Assert.Equal([new Rec1(6m, 60m, 0m, 60m, true, true)], await Lines1(d2.Id));                         // 4 (reversed, still prior) + 6 = the order line: final, 60 (never 60 as a non-final share)
        Assert.Equal([(Unbilled, 60m, 0m), (Revenue, 0m, 60m)], await LinesOf(await RevJournal(d2.Id)));
    }

    [PostgresFact]
    public async Task A_zero_net_order_and_a_rounded_share_are_recorded_as_outcome_2_without_a_journal_with_the_addendum_reasons_and_a_replay_writes_nothing()
    {
        await PrepareDelivery();
        await SetPolicy(4, 3);
        await SetPrice(0m);
        var zeroOrder = await ApprovedOrder(2m);
        var z = await Deliver(zeroOrder, 2m);
        Assert.Equal(["1|2|1|False|2"], await Heads1(z.Id));                                                  // zero net recognition: reason 1
        Assert.Equal([new Rec1(2m, 0m, 0m, 0m, true, true)], await Lines1(z.Id));
        Assert.Empty(await KeyJournals(z.Id));
        Assert.Equal(AccountingEffectKind.ZeroValueRecorded, Last.Kind);
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Audit_.Table} WHERE {Audit_.EventType} = {CommercialAccountingAuditEvents.ZeroValueRecorded}"));
        Assert.Empty(await Nonzero());
        await SetPrice(0.0002m);                                                                              // 5 units: net 0.001, the first unit's share 0.0002 rounds to 0.000
        var valued = await ApprovedOrder(5m);
        var s = await Deliver(valued, 1m);
        Assert.Equal(["1|2|3|False|2"], await Heads1(s.Id));                                                  // rounded share of a VALUED line: reason 3
        Assert.Equal([new Rec1(1m, 0m, 0m, 0m, false, true)], await Lines1(s.Id));
        var rows = await RecordRows(); var journals = await AccountingJournals();
        var again = await DeliveryReplayProbe(s);
        Assert.Equal((AccountingEffectKind.ZeroValueRecorded, true), (again.Kind, again.Replayed));
        Assert.Equal((rows, journals), (await RecordRows(), await AccountingJournals()));
        // the quantity is consumed by the zero-value record (prior counts outcome 2): the final delivery of the other 4 takes the whole 0.001
        var rest = await Deliver(valued, 4m);
        Assert.Equal([new Rec1(4m, 0.001m, 0m, 0.001m, true, true)], await Lines1(rest.Id));
        Assert.Equal([(Unbilled, 0.001m, 0m), (Revenue, 0m, 0.001m)], await LinesOf(await RevJournal(rest.Id)));
    }

    [PostgresFact]
    public async Task A_fully_discounted_order_under_net_presentation_is_an_outcome_2_record_with_a_gross_above_zero_and_the_deferred_check_accepts_it()
    {
        await PrepareDelivery();                                                                              // net presentation
        Ok(await Pricing.CreateDiscountAsync(Admin.Id, Company.Id, new DiscountRuleInput("D100", "خصم", "Discount 100", 1, new DateOnly(2026, 1, 1), null, true, 100m, null, null, Item, null)));
        var order = await ApprovedOrder(2m);                                                                  // gross 20, discount 20, net 0
        var d = await Deliver(order, 2m);
        Assert.Equal(["1|2|1|False|2"], await Heads1(d.Id));                                                  // no journal, zero reason 1 (zero net recognition)
        Assert.Equal([new Rec1(2m, 20m, 20m, 0m, true, true)], await Lines1(d.Id));
        Assert.Empty(await KeyJournals(d.Id));
        Assert.Equal(AccountingEffectKind.ZeroValueRecorded, Last.Kind);
    }

    [PostgresFact]
    public async Task A_cancelled_first_attempt_is_never_recognised_again_by_the_effect_and_the_journal_cancel_leaves_the_document_effect_protected()
    {
        await PrepareDelivery();
        var order = await ApprovedOrder(10m);
        var d = await Deliver(order, 4m);
        var j = await RevJournal(d.Id);
        var head = (await Journal.GetAsync(Company.Id, j))!.Header;
        Ok(await Journal.CancelAsync(Admin.Id, Company.Id, j, head.Revision));
        var rows = await RecordRows(); var journals = await AccountingJournals();
        var again = await DeliveryReplayProbe(d);                                                             // no live header, no key journal: an earlier attempt exists, so this is not a replay and not a recovery
        Assert.Equal((AccountingEffectKind.Refused, CommercialAccountingEffectCodes.EffectInconsistent), (again.Kind, again.Code));
        Assert.Equal((rows, journals), (await RecordRows(), await AccountingJournals()));
        Assert.Equal(["1|1|0|True|2"], await Heads1(d.Id));                                                   // still exactly attempt 1
    }

    [PostgresFact]
    public async Task A_soft_closed_period_aborts_the_delivery_with_its_stock_movement_and_leaves_no_record()
    {
        await PrepareDelivery();
        var order = await ApprovedOrder(10m);
        var may = await On(DeliveryType, 2, new DateOnly(2026, 5, 31), 4m, From(order, 4m));
        var year = (await Calendar.ListAsync(Company.Id)).Single();
        var pMay = year.Periods.Single(p => p.StartDate == new DateOnly(2026, 5, 1));
        Ok(await Calendar.SoftCloseAsync(Admin.Id, Company.Id, pMay.Id, pMay.Revision));
        var before = await Untouched();
        Refuses(await Approve(may), "fiscal_period_soft_closed");
        Assert.Equal(before, await Untouched());
        Assert.Equal(100m, await OnHand());
        Assert.Equal(0L, await RecordRows());
        Assert.Equal(CommercialStatus.Submitted, (await Reload(may.Id)).Status);
    }

    // ---- the open points stay Pending: the approval and the stock issue continue, nothing is recognised ----
    [PostgresFact]
    public async Task A_source_order_with_an_Amends_link_in_either_direction_leaves_the_delivery_Pending_while_an_unrelated_order_is_recognised()
    {
        await PrepareDelivery();
        var amended = await ApprovedOrder(10m); var replacement = await ApprovedOrder(10m); var unrelated = await ApprovedOrder(10m);
        Assert.Equal((null, ""), await Link(amended, replacement, 4, "1"));                                   // an Amends link between two non-executing orders: one is its first end, the other its second
        await AssertPendingWritesNothing(async () => await Deliver(amended, 4m), CommercialAccountingEffectCodes.SnapshotNotRepresentable);        // the first end of the Amends link
        await AssertPendingWritesNothing(async () => await Deliver(replacement, 4m), CommercialAccountingEffectCodes.SnapshotNotRepresentable);    // the second end of the Amends link (the design's "Amends target"): both directions are refused
        Assert.Equal(92m, await OnHand());                                                                    // both deliveries really moved stock: Pending never aborts the approval
        var ok = await Deliver(unrelated, 4m);
        Assert.Equal(AccountingEffectKind.Journaled, Last.Kind);
        Assert.Equal([new Rec1(4m, 40m, 0m, 40m, false, true)], await Lines1(ok.Id));
    }

    [PostgresFact]
    public async Task An_order_line_also_executed_through_a_direct_mode_invoice_leaves_the_delivery_Pending()
    {
        await PrepareDelivery();
        var order = await ApprovedOrder(10m);
        Ok(await Approve(await Submitted(InvoiceType, 1, 3m, From(order, 3m))));                              // a direct-mode invoice executes 3 of the order line (its revenue is recognised at the invoice, not in the kind 1 prior)
        await AssertPendingWritesNothing(async () => await Deliver(order, 4m), CommercialAccountingEffectCodes.SnapshotNotRepresentable);
    }

    [PostgresFact]
    public async Task The_gate_is_closed_by_default_a_delivery_stays_Pending_disabled_and_writes_nothing_without_the_test_switch()
    {
        await PrepareDelivery(recognize: false);
        var order = await ApprovedOrder(10m);
        await AssertPendingWritesNothing(async () => await Deliver(order, 4m), CommercialEffectReasons.DeliveryRevenueDisabled);
        Assert.Equal(96m, await OnHand());
    }

    [PostgresFact]
    public async Task The_sealed_terms_of_an_order_line_are_trusted_only_when_hash_verifier_net_and_quantity_all_agree()
    {
        await PrepareDelivery();
        var order = await ApprovedOrder(10m);
        var line = await Sql<Guid>($"SELECT {CL.Id} FROM {CL.Table} WHERE {CL.DocumentId} = '{order.Id}'");
        var json = await Sql<string>($"SELECT {CDS.PricingSnapshot} FROM {CL.Table} WHERE {CL.Id} = '{line}'");
        var hash = await Sql<string>($"SELECT {CDS.PricingHash} FROM {CL.Table} WHERE {CL.Id} = '{line}'");
        var net = await Sql<decimal>($"SELECT {CDS.LineNet} FROM {CL.Table} WHERE {CL.Id} = '{line}'");
        var ok = CommercialDeliveryRevenueEffect.Terms(json, hash, net, 10m);
        Assert.NotNull(ok);
        Assert.Equal((10m, 100m), (ok!.ListUnitPrice, ok.LineNet));
        Assert.Null(CommercialDeliveryRevenueEffect.Terms(json, hash.Replace(hash[0], hash[0] == 'a' ? 'b' : 'a'), net, 10m));   // a hash that does not match
        Assert.Null(CommercialDeliveryRevenueEffect.Terms(json.Replace("\"ListUnitPrice\":10", "\"ListUnitPrice\":11"), hash, net, 10m));   // a tampered snapshot (the verifier recomputes it)
        Assert.Null(CommercialDeliveryRevenueEffect.Terms(json, hash, net + 1m, 10m));                       // a line net that is not the snapshot's
        Assert.Null(CommercialDeliveryRevenueEffect.Terms(json, hash, net, 9m));                             // a snapshot priced for another quantity
        Assert.Null(CommercialDeliveryRevenueEffect.Terms("{not json", hash, net, 10m));
        Assert.Null(CommercialDeliveryRevenueEffect.Terms(null, hash, net, 10m));
        Assert.Null(CommercialDeliveryRevenueEffect.Terms(json, null, net, 10m));
        Assert.Null(CommercialDeliveryRevenueEffect.Terms(json, hash, null, 10m));
    }

    // ---- concurrency: two sessions approving deliveries of ONE order line ----
    [PostgresFact]
    public async Task Two_concurrent_deliveries_of_one_order_line_are_serialized_the_second_reads_the_first_as_prior_and_nothing_is_over_or_under_recognised()
    {
        var first = new TaskCompletionSource<Guid>(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondReached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Guid? holder = null; var overlapped = false;
        await PrepareDelivery(gate: async id =>
        {
            if (holder is null) { holder = id; first.TrySetResult(id); await Task.WhenAny(secondReached.Task, Task.Delay(TimeSpan.FromSeconds(3))); overlapped = secondReached.Task.IsCompleted; }   // the holder keeps its locks while the other session tries to follow
            else secondReached.TrySetResult();
        });
        var order = await ApprovedOrder(3m);                                                                   // 3 units at 10 = 30.000
        var a = await Submitted(DeliveryType, 2, 1m, From(order, 1m));
        var b = await Submitted(DeliveryType, 2, 2m, From(order, 2m));
        var ta = Task.Run(() => Approve(a));
        await first.Task;                                                                                      // a holds the approval locks inside its transaction
        var tb = Task.Run(() => Approve(b));
        var ra = Ok(await ta); var rb = Ok(await tb);
        Assert.False(overlapped);                                                                              // the second session could not enter its effect while the first held the locks
        var la = await Lines1(ra.Id); var lb = await Lines1(rb.Id);
        Assert.Equal([new Rec1(1m, 10m, 0m, 10m, false, true)], la);                                          // the first: a third of the order line, not final
        Assert.Equal([new Rec1(2m, 20m, 0m, 20m, true, true)], lb);                                           // the second read the first as prior: final, the exact remainder
        Assert.Equal(30m, la.Sum(x => x.Net) + lb.Sum(x => x.Net));
        Assert.Equal(1, la.Concat(lb).Count(x => x.Final));
        Assert.Equal([(Unbilled, 10m, 0m), (Revenue, 0m, 10m)], await LinesOf(await RevJournal(ra.Id)));
        Assert.Equal([(Unbilled, 20m, 0m), (Revenue, 0m, 20m)], await LinesOf(await RevJournal(rb.Id)));
        Assert.Equal(97m, await OnHand());                                                                     // 100 - 1 - 2
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }
}

/// <summary>
/// Phase 3.13 S4d-5b design 5.3 and section 6: the MANDATORY two-session proof at the level of the EFFECT. The approval of a document is serialized by several independent layers (the company advisory lock, the id-ordered line locks, the line locks of the 0030, 0045 and 0052 link triggers and the
/// audit chain lock), so a full-approval race cannot isolate any one of them. This class therefore drives the effect itself from two real transactions, each taking the id-ordered line lock with the SAME production method the approval's step 4 calls (<c>DocumentLinkService.LockLinesAsync</c>), and proves
/// (1) with that lock the second transaction cannot enter before the first commits and then reads the first as prior (no duplicate or over-recognition, exactly one final line), and (2) without it the second transaction DOES enter while the first holds its work (the control that makes (1) meaningful: removing the lock reuse fails
/// the first test). Disposable cluster only.
/// </summary>
public class CommercialDeliveryRevenueConcurrencyTests : DeliveryRevenueBase
{
    private async Task<(CommercialDocumentView Doc, SealedAccountingQuote Quote, Guid Line)> Approved(CommercialDocumentView order, decimal qty)
    {
        var d = Ok(await Approve(await Submitted(DeliveryType, 2, qty, From(order, qty))));           // recognition switched OFF in this composition: the approval leaves it Pending and writes no record
        var line = await Sql<Guid>($"SELECT {CL.Id} FROM {CL.Table} WHERE {CL.DocumentId} = '{d.Id}'");
        var json = await Sql<string>($"SELECT {Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentApproval.TaxSnapshot} FROM {CD.Table} WHERE {CD.Id} = '{d.Id}'");
        var snap = await Sql<string>($"SELECT {CDS.PricingSnapshot} FROM {CL.Table} WHERE {CL.Id} = '{line}'");
        var tax = System.Text.Json.JsonSerializer.Deserialize<Hasm.Infrastructure.Taxes.TaxSnapshot>(json)!;
        var pricing = System.Text.Json.JsonSerializer.Deserialize<PricingSnapshot>(snap)!.Result;
        return (d, new SealedAccountingQuote([pricing], tax, true), line);
    }

    /// <summary>Runs the effect for each approved delivery in its own transaction, in two overlapping sessions; <paramref name="takeLock"/> is the id-ordered line lock of the approval's step 4.</summary>
    private async Task<(bool Overlapped, AccountingEffectResult A, AccountingEffectResult B)> Race(bool takeLock, (CommercialDocumentView Doc, SealedAccountingQuote Quote, Guid Line) a, (CommercialDocumentView Doc, SealedAccountingQuote Quote, Guid Line) b, Guid orderLine)
    {
        var effect = new CommercialRevenueAccountingEffect(DeliveryType, Reg2(), Journal, false, true);
        var aHolds = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var bEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var overlapped = false;
        async Task<AccountingEffectResult> Session((CommercialDocumentView Doc, SealedAccountingQuote Quote, Guid Line) x, bool first) =>
            await AuditedTx.ExecuteAsync(Company.Id, async work =>
            {
                if (takeLock) await Hasm.Infrastructure.Commercial.DocumentLinkService.LockLinesAsync(work, [orderLine, x.Line], default);   // the id-ordered FOR NO KEY UPDATE of LockExecutionAsync step 4
                if (first)
                {
                    aHolds.TrySetResult();
                    await Task.WhenAny(bEntered.Task, Task.Delay(TimeSpan.FromSeconds(3)));   // a holds its locks while b tries to follow
                    overlapped = bEntered.Task.IsCompleted;
                    if (!takeLock) { await work.AppendAuditAsync(new AuditEventData(CommercialAccountingAuditEvents.Edited, ActorUserId: Admin.Id, SubjectId: x.Doc.Id, Detail: "control"), default); return AccountingEffectResult.None; }   // the control never runs the effect
                }
                else
                {
                    bEntered.TrySetResult();
                    if (!takeLock) { await work.AppendAuditAsync(new AuditEventData(CommercialAccountingAuditEvents.Edited, ActorUserId: Admin.Id, SubjectId: x.Doc.Id, Detail: "control"), default); return AccountingEffectResult.None; }
                }
                return await effect.ApplyAsync(work, x.Doc, x.Quote, Approver.Id);
            });
        var ta = Task.Run(() => Session(a, true));
        await aHolds.Task;
        var tb = Task.Run(() => Session(b, false));
        var ra = await ta; var rb = await tb;                                                                  // read the flag only after a's session has finished
        return (overlapped, ra, rb);
    }

    [PostgresFact]
    public async Task With_the_id_ordered_line_lock_the_second_session_cannot_enter_before_the_first_commits_and_reads_it_as_prior()
    {
        await PrepareDelivery(recognize: false);
        var order = await ApprovedOrder(3m);                                                                   // 3 units at 10 = 30.000
        var orderLine = await Sql<Guid>($"SELECT {CL.Id} FROM {CL.Table} WHERE {CL.DocumentId} = '{order.Id}'");
        var a = await Approved(order, 1m); var b = await Approved(order, 2m);
        Assert.Equal(0L, await RecordRows());
        var (overlapped, ra, rb) = await Race(true, a, b, orderLine);
        Assert.False(overlapped);                                                                              // b was still waiting for the lock when a's wait ended
        Assert.Equal((AccountingEffectKind.Journaled, AccountingEffectKind.Journaled), (ra.Kind, rb.Kind));
        var la = await Lines1(a.Doc.Id); var lb = await Lines1(b.Doc.Id);
        Assert.Equal([new Rec1(1m, 10m, 0m, 10m, false, true)], la);
        Assert.Equal([new Rec1(2m, 20m, 0m, 20m, true, true)], lb);                                           // b read a's COMMITTED rows as prior: final, the exact remainder
        Assert.Equal(1, la.Concat(lb).Count(x => x.Final));
        Assert.Equal(30m, la.Sum(x => x.Net) + lb.Sum(x => x.Net));                                          // never more than the order line
    }

    [PostgresFact]
    public async Task Without_the_lock_the_second_session_does_enter_while_the_first_holds_its_work_the_control_that_makes_the_lock_test_meaningful()
    {
        await PrepareDelivery(recognize: false);
        var order = await ApprovedOrder(3m);
        var orderLine = await Sql<Guid>($"SELECT {CL.Id} FROM {CL.Table} WHERE {CL.DocumentId} = '{order.Id}'");
        var a = await Approved(order, 1m); var b = await Approved(order, 2m);
        var (overlapped, ra, rb) = await Race(false, a, b, orderLine);
        Assert.True(overlapped);                                                                               // with nothing taking the lines, b is in while a is still open: only the lock stops it
        Assert.Equal((AccountingEffectKind.None, AccountingEffectKind.None), (ra.Kind, rb.Kind));
        Assert.Equal(0L, await RecordRows());
    }
}
