using System.Globalization;
using System.Text.Json;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Pricing;
using Npgsql;
using NpgsqlTypes;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using CDA = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentApproval;
using CDR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentRole;
using CDS = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentSnapshot;
using CL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentLine;
using DL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentLink;
using Itm = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Item;
using PE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentPhysicalEvent;
using PEL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentPhysicalEventLine;

namespace Hasm.Infrastructure.CommercialAccounting;

/// <summary>
/// The DELIVERY REVENUE effect of a separate-mode delivery of a symmetric (2,2) pair (Phase 3.13 S4d-5b; docs/PHASE-3.13-S4D-5B-DESIGN.md). INERT: reached only through <see cref="CommercialRevenueAccountingEffect"/> constructed with <c>recognizeSeparateDeliveries: true</c> (a test composition; the production registry is empty until
/// S4d-8, and the judge keeps answering Pending <c>accounting_delivery_revenue_disabled</c> otherwise). It invents no accounting rule: every number is the merged pure planner on the ORIGINAL order-line terms (D-471 P1-3) with the per-event rounding of variant A, the decisions are <see cref="CommercialDeliveryRevenueDecision"/>, the journal is the existing journal service and the record is the migration 0053 table.
/// <para>Steps, all inside the caller's approval transaction. NO new lock: the approval's own <c>LockExecutionAsync</c> already holds the delivery lines and every order line it executes in ONE id-ordered <c>FOR NO KEY UPDATE</c> statement (0045 order), so two deliveries of one order line serialize on it and the later one reads only the earlier one's committed rows under READ COMMITTED.
/// (1) REPLAY (in the caller): a live kind 1 header or a journal under the key is returned as a replay and nothing is written (the approval refuses it as an inconsistency); an earlier cancelled attempt is refused as inconsistent; (2) the judge (S4d-3, by the caller); (3) the facts: the delivery lines, their Fulfils links, the sealed terms of the order lines, the prior recognition of each order line, the Amends and direct-mode links, the stock items and the outbound event lines;
/// (4) the pure decision (Pending for everything not provable); (5) a first attempt only (a later attempt exists only through the recovery path D-351, which this slice does not pre-empt); (6) the period gate of the document date; (7) a Draft journal under the revenue key and an OUTCOME 1 record, or an OUTCOME 2 record without a journal and an audit event when the plan needs no journal.</para>
/// </summary>
internal static class CommercialDeliveryRevenueEffect
{
    /// <summary>(1) A live kind 1 header (either outcome) or a journal under the revenue key means the event already happened; the existing result is returned and nothing is written. Null when nothing exists.</summary>
    public static async Task<AccountingEffectResult?> ReplayAsync(CompanyAuditedWork work, Guid documentId, string key, CancellationToken ct)
    {
        if (await RevenueRecognitionRecordStore.LiveHeaderAsync(work, documentId, 1, ct) is { } live)
            return live.Outcome == 2 || live.JournalId is null ? AccountingEffectResult.ZeroValue(key, replayed: true) : AccountingEffectResult.Journaled(key, live.JournalId.Value, replayed: true);
        if (await RevenueRecognitionRecordStore.KeyJournalAsync(work, key, ct) is { } stray) return AccountingEffectResult.Journaled(key, stray, replayed: true);
        // an EARLIER attempt exists but none is live (its journal was cancelled): the delivery is never recognised again here, a new attempt is the recovery path (D-351), which this slice does not pre-empt
        if (await RevenueRecognitionRecordStore.NextAttemptAsync(work, documentId, 1, ct) != 1) return AccountingEffectResult.Refused(CommercialAccountingEffectCodes.EffectInconsistent);
        return null;
    }

    /// <summary>Steps 3 to 7, called AFTER the judgment of the caller came back Ok for the delivery of the pair.</summary>
    public static async Task<AccountingEffectResult> ApplyAsync(JournalService journal, CompanyAuditedWork work, CommercialDocumentView document, SealedAccountingQuote quote, Guid approver, MappingLineView thisLine, IReadOnlyList<MappingVersionView> versions, string key, CancellationToken ct)
    {
        if (document.Mode != CommercialMode.Separate || versions.Count == 0) return AccountingEffectResult.Refused(CommercialEffectReasons.InputInvalid);   // unreachable for a judgment that came back Ok for this pair: fail closed
        var minor = await CommercialRevenueAccountingEffect.BaseMinorUnitsAsync(work, ct);
        if (minor is not (>= 0 and <= 8)) return AccountingEffectResult.Pending(CommercialAccountingPendingReasons.ConfigurationMissing);
        var lineIds = await RevenueRecognitionRecordStore.LineIdsAsync(work, document.Id, ct);
        if (document.Lines.Count == 0 || quote.Tax.Result.Lines.Count != document.Lines.Count || document.Lines.Any(l => !lineIds.ContainsKey(l.LineNo))) return AccountingEffectResult.Pending(CommercialAccountingEffectCodes.SnapshotNotRepresentable);

        // (3) the facts
        var lines = new List<DeliveryLineFact>();
        for (var i = 0; i < document.Lines.Count; i++) lines.Add(new DeliveryLineFact(lineIds[document.Lines[i].LineNo], document.Lines[i].LineNo, document.Lines[i].ItemId, document.Lines[i].Quantity, quote.Tax.Result.Lines[i].TaxTotal));
        var deliveryLineIds = lines.Select(l => l.LineId).ToList();
        var links = await RevenueRecognitionRecordStore.FulfilsLinksAsync(work, deliveryLineIds, ct);
        var orderLineIds = links.Select(l => l.OrderLineId).Distinct().ToList();
        var orders = await ReadOrderLinesAsync(work, document, orderLineIds, ct);
        var prior = await RevenueRecognitionRecordStore.PriorRecognitionsAsync(work, orderLineIds, ct);
        var amends = await AmendsLinkedAsync(work, orderLineIds, ct);
        var direct = await DirectModeLinkedAsync(work, orderLineIds, ct);
        var stock = await StockItemsAsync(work, lines.Select(l => l.ItemId).Distinct().ToList(), ct);
        var events = await EventLinesAsync(work, document.Id, ct);

        // (4) the pure decision
        var effectiveVersion = versions.OrderByDescending(v => v.Version).First();
        var mapping = new RevenueMapping(thisLine.RevenueTrigger, thisLine.TaxTrigger, thisLine.DiscountPresentation, thisLine.RevenueAccountId, thisLine.ReceivableAccountId, thisLine.UnbilledReceivableAccountId, thisLine.DiscountAccountId);
        var decision = CommercialDeliveryRevenueDecision.Decide(mapping, quote.IsBaseCurrency, minor.Value, new DeliveryRevenueFacts(lines, links, orders, prior, amends, direct, stock, events));
        if (decision.IsRefused) return AccountingEffectResult.Refused(decision.Refused!);
        if (decision.IsPending) return AccountingEffectResult.Pending(decision.Pending!);
        var plan = decision.Plan!;
        var receivable = thisLine.ReceivableAccountId;
        if (thisLine.UnbilledReceivableAccountId is not { } unbilled) return AccountingEffectResult.Pending(CommercialAccountingPendingReasons.ConfigurationMissing);   // the planner has refused a missing account already; unreachable, fail closed

        // (5) a first attempt only: a delivery whose earlier attempt was cancelled is never re-recognised here (recovery, D-351)
        var attempt = await RevenueRecognitionRecordStore.NextAttemptAsync(work, document.Id, 1, ct);
        if (attempt != 1) return AccountingEffectResult.Refused(CommercialAccountingEffectCodes.EffectInconsistent);

        // (6) the period gate (the approval already holds the period FOR SHARE; repeated at the point of recording, also for a no-journal event)
        var gate = await FiscalPeriodGate.CheckAsync(work.Connection, work.Transaction!, document.DocumentDate, false, ct);
        if (!gate.Allowed) return AccountingEffectResult.Refused(gate.Reason!);

        // (7) the record: a journal and an OUTCOME 1 header, or an OUTCOME 2 header without a journal
        Guid? journalId = null;
        if (!plan.NoJournalRequired)
        {
            try
            {
                var jl = plan.Lines.Select(l => new JournalLineInput(l.AccountId, null, null, l.Debit > 0m ? l.Debit : null, l.Credit > 0m ? l.Credit : null, document.BranchId, null, null, null)).ToList();
                var entry = await journal.CreateInWorkAsync(work, approver, new JournalInput(document.DocumentDate, $"Commercial delivery revenue {document.OfficialNumber ?? document.Id.ToString("D")}", document.BranchId, jl, null), false, DocumentSource.Automatic, key, ct);
                journalId = entry.Header.Id;
            }
            catch (JournalService.Abort a) { return AccountingEffectResult.Refused(a.Message == "duplicate_source" ? CommercialAccountingEffectCodes.EffectInconsistent : a.Message); }
        }
        await RevenueRecognitionRecordStore.InsertHeaderAsync(work, document.Id, 1, attempt, key, journalId is null ? (short)2 : (short)1, journalId is null ? decision.ZeroReason : null, 2, (short)thisLine.DiscountPresentation, effectiveVersion.Id, receivable, unbilled, journalId, approver, ct);
        foreach (var r in decision.Record)
            await RevenueRecognitionRecordStore.InsertRecognitionLineAsync(work, document.Id, attempt, r.LineNo, r.DeliveryLineId, r.EventId, r.EventLineNo, r.Quantity, r.Gross, r.Discount, r.Net, r.Final, ct);
        if (journalId is { } id) return AccountingEffectResult.Journaled(key, id, replayed: false);
        await work.AppendAuditAsync(new AuditEventData(CommercialAccountingAuditEvents.ZeroValueRecorded, ActorUserId: approver, SubjectId: document.Id,
            Detail: string.Create(CultureInfo.InvariantCulture, $"commercial delivery revenue recorded without journal document {document.Id:D} kind 1 outcome 2 reason {decision.ZeroReason} lines {decision.Record.Count}")), ct);
        return AccountingEffectResult.ZeroValue(key, replayed: false);
    }

    private static NpgsqlParameter Uuids(string name, IReadOnlyCollection<Guid> ids) => new(name, NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = ids.ToArray() };

    /// <summary>
    /// The ORIGINAL approved terms of each order line (design section 4): the sealed pricing snapshot of the line (written at submit, locked afterwards), accepted only when the order is APPROVED, non-executing (role 0), in the delivery's currency and tax-free, and the snapshot deserialises, equals its stored hash, passes the pricing verifier, carries the stored line net and was
    /// priced for the stored line quantity. Anything else is an ineligible line (Pending), never a guess (Q-5b-3, Q-5b-5).
    /// </summary>
    private static async Task<IReadOnlyDictionary<Guid, OrderLineFact>> ReadOrderLinesAsync(CompanyAuditedWork work, CommercialDocumentView delivery, IReadOnlyCollection<Guid> orderLineIds, CancellationToken ct)
    {
        var result = new Dictionary<Guid, OrderLineFact>();
        if (orderLineIds.Count == 0) return result;
        await using var q = new NpgsqlCommand(
            $"SELECT l.{CL.Id}, l.{CL.DocumentId}, l.{CL.Quantity}, l.{CDS.PricingSnapshot}, l.{CDS.PricingHash}, l.{CDS.LineNet}, d.{CD.Status}, d.{CDR.PhysicalRole}, d.{CD.Currency}, d.{CDA.TotalTax} " +
            $"FROM {CL.Table} l JOIN {CD.Table} d ON d.{CD.Id} = l.{CL.DocumentId} WHERE l.{CL.Id} = ANY(@lines)", work.Connection, work.Transaction);
        q.Parameters.Add(Uuids("lines", orderLineIds));
        await using var r = await q.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var id = r.GetGuid(0); var doc = r.GetGuid(1); var qty = r.GetDecimal(2);
            var json = r.IsDBNull(3) ? null : r.GetString(3); var hash = r.IsDBNull(4) ? null : r.GetString(4); decimal? net = r.IsDBNull(5) ? null : r.GetDecimal(5);
            var status = r.GetInt16(6); var role = r.GetInt16(7); var currency = r.GetString(8); decimal? tax = r.IsDBNull(9) ? null : r.GetDecimal(9);
            if (status != 3 || role != 0 || !string.Equals(currency.Trim(), delivery.Currency.Trim(), StringComparison.OrdinalIgnoreCase)) { result[id] = new OrderLineFact(id, doc, qty, null, CommercialAccountingEffectCodes.SnapshotNotRepresentable); continue; }
            if (tax is not 0m) { result[id] = new OrderLineFact(id, doc, qty, null, tax is null ? CommercialAccountingEffectCodes.SnapshotNotRepresentable : CommercialRevenueRefusals.TaxNotSupported); continue; }
            result[id] = new OrderLineFact(id, doc, qty, Terms(json, hash, net, qty), null);
            if (result[id].Terms is null) result[id] = new OrderLineFact(id, doc, qty, null, CommercialAccountingEffectCodes.SnapshotNotRepresentable);
        }
        return result;
    }

    /// <summary>The sealed pricing result of an order line when, and only when, it can be trusted exactly (hash, verifier, line net, line quantity); else null.</summary>
    internal static PricingResult? Terms(string? json, string? hash, decimal? lineNet, decimal quantity)
    {
        if (string.IsNullOrEmpty(json) || string.IsNullOrEmpty(hash) || lineNet is null) return null;
        try
        {
            var snapshot = JsonSerializer.Deserialize<PricingSnapshot>(json);
            if (snapshot is null || !string.Equals(snapshot.ContentHash, hash, StringComparison.Ordinal) || !PricingSnapshots.Verify(snapshot)) return null;
            if (snapshot.Result.LineNet != lineNet.Value || snapshot.Request.Quantity != quantity) return null;
            return snapshot.Result;
        }
        catch (JsonException) { return null; }
        catch (NotSupportedException) { return null; }
    }

    /// <summary>The order lines (of the given ones) that have ANY Amends link (kind 4) in either direction, or whose order document is itself an end of an Amends link (design Q-5b-1, M-6): their terms and their prior are not provable.</summary>
    private static async Task<IReadOnlySet<Guid>> AmendsLinkedAsync(CompanyAuditedWork work, IReadOnlyCollection<Guid> orderLineIds, CancellationToken ct)
    {
        var set = new HashSet<Guid>();
        if (orderLineIds.Count == 0) return set;
        await using var q = new NpgsqlCommand(
            $"SELECT l.{CL.Id} FROM {CL.Table} l WHERE l.{CL.Id} = ANY(@lines) AND EXISTS (SELECT 1 FROM {DL.Table} k WHERE k.{DL.Kind} = 4 AND (k.{DL.FromLineId} = l.{CL.Id} OR k.{DL.ToLineId} = l.{CL.Id} OR k.{DL.FromDocumentId} = l.{CL.DocumentId} OR k.{DL.ToDocumentId} = l.{CL.DocumentId}))", work.Connection, work.Transaction);
        q.Parameters.Add(Uuids("lines", orderLineIds));
        await using var r = await q.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) set.Add(r.GetGuid(0));
        return set;
    }

    /// <summary>The order lines (of the given ones) also executed through a DIRECT-mode invoice (a kind 1 or 2 link into a role 1 document in mode 1): such an execution is recognised at invoice approval and is not in the kind 1 prior of the line, so the delivery stays Pending (never a mixed recognition).</summary>
    private static async Task<IReadOnlySet<Guid>> DirectModeLinkedAsync(CompanyAuditedWork work, IReadOnlyCollection<Guid> orderLineIds, CancellationToken ct)
    {
        var set = new HashSet<Guid>();
        if (orderLineIds.Count == 0) return set;
        await using var q = new NpgsqlCommand(
            $"SELECT DISTINCT k.{DL.FromLineId} FROM {DL.Table} k JOIN {CD.Table} t ON t.{CD.Id} = k.{DL.ToDocumentId} WHERE k.{DL.FromLineId} = ANY(@lines) AND k.{DL.Kind} IN (1, 2) AND t.{CDR.PhysicalRole} = 1 AND t.{CD.Mode} = 1", work.Connection, work.Transaction);
        q.Parameters.Add(Uuids("lines", orderLineIds));
        await using var r = await q.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) set.Add(r.GetGuid(0));
        return set;
    }

    private static async Task<IReadOnlySet<Guid>> StockItemsAsync(CompanyAuditedWork work, IReadOnlyCollection<Guid> itemIds, CancellationToken ct)
    {
        var set = new HashSet<Guid>();
        if (itemIds.Count == 0) return set;
        await using var q = new NpgsqlCommand($"SELECT i.{Itm.Id} FROM {Itm.Table} i WHERE i.{Itm.Id} = ANY(@ids) AND i.{Itm.ItemType} = 1", work.Connection, work.Transaction);
        q.Parameters.Add(Uuids("ids", itemIds));
        await using var r = await q.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) set.Add(r.GetGuid(0));
        return set;
    }

    private static async Task<IReadOnlyList<DeliveryEventLineFact>> EventLinesAsync(CompanyAuditedWork work, Guid documentId, CancellationToken ct)
    {
        var rows = new List<DeliveryEventLineFact>();
        await using var q = new NpgsqlCommand($"SELECT l.{PEL.DocumentLineId}, l.{PEL.EventId}, l.{PEL.LineNo}, l.{PEL.Quantity} FROM {PE.Table} e JOIN {PEL.Table} l ON l.{PEL.EventId} = e.{PE.Id} WHERE e.{PE.DocumentId} = @d AND e.{PE.Kind} = 1 ORDER BY e.{PE.Ordinal}, l.{PEL.LineNo}", work.Connection, work.Transaction);
        q.Parameters.AddWithValue("d", documentId);
        await using var r = await q.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) rows.Add(new DeliveryEventLineFact(r.GetGuid(0), r.GetGuid(1), r.GetInt32(2), r.GetDecimal(3)));
        return rows;
    }
}
