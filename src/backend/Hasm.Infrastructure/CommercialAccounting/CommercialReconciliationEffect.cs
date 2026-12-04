using System.Globalization;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;

namespace Hasm.Infrastructure.CommercialAccounting;

/// <summary>
/// The UNBILLED RECONCILIATION effect of a separate-mode invoice of a symmetric (2,2) pair (Phase 3.13 S4d-6d; docs/PHASE-3.13-S4D-6-DESIGN.md 3.3, 3.5 and the zero-value addendum section 5). INERT: reached only through <see cref="CommercialRevenueAccountingEffect"/> constructed with
/// <c>reconcileSeparateInvoices: true</c> (a test composition; the production registry is empty until S4d-8), and fail closed otherwise. It invents no accounting rule: every number is the merged pure <see cref="CommercialReconciliationPlanner"/> and <see cref="CommercialReconciliationJudge"/>, the journal is the existing journal service, the record is the migration 0053 table.
/// <para>Steps, all inside the caller's approval transaction (the invoice row is already FOR UPDATE and every involved line FOR NO KEY UPDATE, design 3.5): (1) REPLAY: a live reconciliation header, or a journal under the reconciliation key, is returned and nothing is written; (2) the judge (S4d-3, with the reconciliation lifted for this one caller); (3) the sealed amounts of every
/// invoice line (whole minor units, tax and the 10^15 bound); (4) the Invoices links into the invoice (ALL of them, read after the invoice lock), the live kind 1 recognitions of the delivery lines they leave, the return links and the stored reconciliation history of those delivery lines; (5) the planner (every planner refusal aborts the approval, except a missing configuration, which is Pending, like every other pending state of the seam);
/// (6) the judge over the stored history plus the proposed links of every delivery line (the stored state must be what the method produces); (7) the period gate of the document date (also for a no-journal event); (8) a journal (Draft, Automatic, under the reconciliation key, dated the DOCUMENT date) and an OUTCOME 1 record, or, when the planner says <c>NoJournalRequired</c>, an OUTCOME 2 record
/// (<c>zero_reason</c> 2) WITHOUT a journal and an audit event, never a Pending state (owner answer OWNER-S4D-6-ZERO-VALUE, option 2). The effect never reads or writes an inventory table: the physical and COGS effects are independent of the revenue outcome.</para>
/// </summary>
internal static class CommercialReconciliationEffect
{
    private const decimal Max = 1_000_000_000_000_000m;   // the planner's bound (10^15) on every input and on the total
    private const int MaxRecordLines = 10_000;             // the line number range of the record (CHECK of migration 0053)

    /// <summary>
    /// (1) REPLAY: a live reconciliation header (either outcome) or a journal under the reconciliation key means the event already happened; the existing result is returned and nothing is written (the caller refuses a replay inside an approval as an inconsistency). Null when nothing exists.
    /// </summary>
    public static async Task<AccountingEffectResult?> ReplayAsync(CompanyAuditedWork work, Guid documentId, string key, CancellationToken ct)
    {
        if (await RevenueRecognitionRecordStore.LiveReconciliationAsync(work, documentId, ct) is { } live)
            return live.Outcome == 2 || live.JournalId is null ? AccountingEffectResult.ZeroValue(key, replayed: true) : AccountingEffectResult.Journaled(key, live.JournalId.Value, replayed: true);
        if (await RevenueRecognitionRecordStore.KeyJournalAsync(work, key, ct) is { } stray) return AccountingEffectResult.Journaled(key, stray, replayed: true);
        return null;
    }

    /// <summary>
    /// Steps 3 to 8, called by <see cref="CommercialRevenueAccountingEffect"/> AFTER its judgment came back Ok for the invoice side of the pair (the judgment, the effective mapping versions and the mapping line of the invoice type are the caller's; <paramref name="effectiveLineOf"/> answers the effective mapping line of a document type from the SAME versions).
    /// </summary>
    public static async Task<AccountingEffectResult> ApplyAsync(JournalService journal, CompanyAuditedWork work, CommercialDocumentView document, SealedAccountingQuote quote, Guid approver, MappingLineView thisLine, IReadOnlyList<MappingVersionView> versions,
        Func<string, MappingLineView?> effectiveLineOf, CarrierKind carrier, string key, CancellationToken ct)
    {
        // unreachable for a judgment that came back Ok for this pair: fail closed
        if (carrier != CarrierKind.UnbilledReconciliation || document.Mode != CommercialMode.Separate || versions.Count == 0) return AccountingEffectResult.Refused(CommercialEffectReasons.InputInvalid);

        // (3) the sealed amounts of the invoice lines, whole minor units of the base currency only (nothing is rounded: no rounding rule is invented)
        var minor = await CommercialRevenueAccountingEffect.BaseMinorUnitsAsync(work, ct);
        if (minor is not (>= 0 and <= 8)) return AccountingEffectResult.Pending(CommercialAccountingPendingReasons.ConfigurationMissing);
        var lineIds = await RevenueRecognitionRecordStore.LineIdsAsync(work, document.Id, ct);
        if (document.Lines.Count == 0 || quote.Pricing.Count != document.Lines.Count || quote.Tax.Result.Lines.Count != document.Lines.Count || document.Lines.Any(l => !lineIds.ContainsKey(l.LineNo)))
            return AccountingEffectResult.Pending(CommercialAccountingEffectCodes.SnapshotNotRepresentable);
        bool Whole(decimal v) => v >= 0m && decimal.Round(v, minor.Value, MidpointRounding.AwayFromZero) == v;
        decimal total = 0m;
        for (var i = 0; i < document.Lines.Count; i++)
        {
            var net = quote.Pricing[i].LineNet; var tax = quote.Tax.Result.Lines[i].TaxTotal; var q = document.Lines[i].Quantity;
            if (q > Max || net > Max || tax > Max) return AccountingEffectResult.Refused(CommercialAccountingEffectCodes.AmountOutOfRange);
            total += net;
            if (total > Max) return AccountingEffectResult.Refused(CommercialAccountingEffectCodes.AmountOutOfRange);
            if (q <= 0m || quote.Tax.Result.Lines[i].Net != net || !Whole(net) || !Whole(tax)) return AccountingEffectResult.Pending(CommercialAccountingEffectCodes.SnapshotNotRepresentable);
        }

        // (4) the links (ALL of them), the live recognitions of the delivery lines they leave, the return links and the stored history
        var links = await RevenueRecognitionRecordStore.InvoiceLinksAsync(work, document.Id, ct);
        var deliveryLines = links.Select(l => l.FromLineId).Distinct().ToList();
        var recognitions = await RevenueRecognitionRecordStore.RecognitionsAsync(work, deliveryLines, ct);
        var returned = await RevenueRecognitionRecordStore.ReturnLinkedAsync(work, deliveryLines, ct);
        var history = await RevenueRecognitionRecordStore.HistoryAsync(work, deliveryLines, ct);
        var effectiveVersion = versions.OrderByDescending(v => v.Version).First();
        var deliveries = new List<RecognizedDeliveryLine>();
        foreach (var line in deliveryLines)
        {
            if (!recognitions.TryGetValue(line, out var r)) continue;   // no live recognition at all: the planner refuses (accounting_recognition_not_posted)
            var prior = history.Where(h => h.DeliveryLineId == line).ToList();
            var effectiveUnbilled = effectiveLineOf(r.DeliveryDocType)?.UnbilledReceivableAccountId ?? Guid.Empty;
            deliveries.Add(new RecognizedDeliveryLine(Key(line), r.Quantity, r.Net, r.UnbilledAccountId ?? Guid.Empty, r.ReceivableAccountId, effectiveUnbilled, r.IsLive, returned.Contains(line), prior.Sum(p => p.Quantity), prior.Sum(p => p.Amount)));
        }
        var invoiceLines = new List<ReconciliationInvoiceLine>();
        for (var i = 0; i < document.Lines.Count; i++)
        {
            var no = document.Lines[i].LineNo;
            invoiceLines.Add(new ReconciliationInvoiceLine(Key(lineIds[no]), document.Lines[i].Quantity, quote.Pricing[i].LineNet, quote.Tax.Result.Lines[i].TaxTotal,
                [.. links.Where(l => l.InvoiceLineNo == no).Select(l => new ReconciliationLink(Key(l.LinkId), Key(l.FromLineId), l.Quantity))]));
        }
        // a link into a line that is not a line of the document cannot exist (the link guard); a link whose line number is missing from the document is an inconsistency that must not be silently dropped
        if (links.Any(l => document.Lines.All(x => x.LineNo != l.InvoiceLineNo))) return AccountingEffectResult.Refused(CommercialReconciliationRefusals.UnbilledInconsistent);

        // (5) the plan: the receivable is the INVOICE type's line (A2), every planner refusal but a missing configuration aborts the approval (design 3.3: "refuse unreconciled differences")
        var plan = CommercialReconciliationPlanner.Plan(thisLine.ReceivableAccountId, quote.IsBaseCurrency, minor.Value, deliveries, invoiceLines);
        if (plan.IsRefused) return plan.Refusal == CommercialReconciliationRefusals.ConfigurationMissing ? AccountingEffectResult.Pending(plan.Refusal) : AccountingEffectResult.Refused(plan.Refusal!);
        if (plan.Attributions.Count == 0 || plan.Attributions.Count > MaxRecordLines) return AccountingEffectResult.Refused(CommercialEffectReasons.InputInvalid);   // unreachable for a valid document: fail closed

        // (6) the judge over the stored history PLUS the proposed links of every delivery line
        foreach (var line in deliveryLines)
        {
            var r = recognitions[line];   // present: the planner refused otherwise
            var sequence = history.Where(h => h.DeliveryLineId == line).Select(h => new ReconciledLinkState(h.Quantity, h.Amount, h.Final))
                .Concat(plan.Attributions.Where(a => a.DeliveryLineKey == Key(line)).Select(a => new ReconciledLinkState(a.Quantity, a.Amount, a.Final))).ToList();
            var judged = CommercialReconciliationJudge.Judge(r.Quantity, r.Net, minor.Value, sequence);
            if (!judged.IsOk) return AccountingEffectResult.Refused(judged.Refusal!);
        }

        // (7) the period gate (the approval already holds the period FOR SHARE; repeated at the point of recording, also for a no-journal event)
        var gate = await FiscalPeriodGate.CheckAsync(work.Connection, work.Transaction!, document.DocumentDate, false, ct);
        if (!gate.Allowed) return AccountingEffectResult.Refused(gate.Reason!);

        // (8) the record: a journal and an OUTCOME 1 header, or an OUTCOME 2 header without a journal
        var attempt = await RevenueRecognitionRecordStore.NextAttemptAsync(work, document.Id, 2, ct);
        Guid? journalId = null;
        if (!plan.NoJournalRequired)
        {
            try
            {
                var lines = plan.Lines.Select(l => new JournalLineInput(l.AccountId, null, null, l.Debit > 0m ? l.Debit : null, l.Credit > 0m ? l.Credit : null, document.BranchId, null, null, null)).ToList();
                var entry = await journal.CreateInWorkAsync(work, approver, new JournalInput(document.DocumentDate, $"Unbilled reconciliation {document.OfficialNumber ?? document.Id.ToString("D")}", document.BranchId, lines, null), false, DocumentSource.Automatic, key, ct);
                journalId = entry.Header.Id;
            }
            catch (JournalService.Abort a) { return AccountingEffectResult.Refused(a.Message == "duplicate_source" ? CommercialAccountingEffectCodes.EffectInconsistent : a.Message); }
        }
        await RevenueRecognitionRecordStore.InsertHeaderAsync(work, document.Id, 2, attempt, key, journalId is null ? (short)2 : (short)1, journalId is null ? (short)2 : null, 2, (short)thisLine.DiscountPresentation, effectiveVersion.Id, thisLine.ReceivableAccountId, null, journalId, approver, ct);
        var no2 = 0;
        foreach (var a in plan.Attributions)
        {
            var rec = recognitions[Guid.Parse(a.DeliveryLineKey, CultureInfo.InvariantCulture)];
            await RevenueRecognitionRecordStore.InsertReconciliationLineAsync(work, document.Id, attempt, ++no2, Guid.Parse(a.InvoiceLineKey, CultureInfo.InvariantCulture), Guid.Parse(a.LinkKey, CultureInfo.InvariantCulture), rec, a.Quantity, a.Amount, a.Final, ct);
        }
        if (journalId is { } id) return AccountingEffectResult.Journaled(key, id, replayed: false);
        await work.AppendAuditAsync(new AuditEventData(CommercialAccountingAuditEvents.ZeroValueRecorded, ActorUserId: approver, SubjectId: document.Id,
            Detail: string.Create(CultureInfo.InvariantCulture, $"commercial unbilled reconciliation recorded without journal document {document.Id:D} kind 2 outcome 2 reason 2 lines {plan.Attributions.Count}")), ct);
        return AccountingEffectResult.ZeroValue(key, replayed: false);
    }

    private static string Key(Guid id) => id.ToString("D", CultureInfo.InvariantCulture);
}
