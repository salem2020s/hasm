using Hasm.Infrastructure.Pricing;

namespace Hasm.Infrastructure.CommercialAccounting;

/// <summary>One line of the delivery being approved: its id, line number, item, quantity and the tax of its OWN sealed quote (any tax keeps the delivery Pending).</summary>
internal sealed record DeliveryLineFact(Guid LineId, int LineNo, Guid ItemId, decimal Quantity, decimal TaxAmount);

/// <summary>
/// The ORIGINAL approved terms of one order line, as read (S4d-5b design section 4). <paramref name="Terms"/> is the order line's sealed pricing result, present only when its snapshot deserialised, hash-checked against the stored hash and recomputed by the pricing verifier, and matches the stored line net and
/// the line quantity (else null). <paramref name="Ineligible"/> is the stable Pending code when the order or its line cannot carry a delivery recognition (not approved, an executing document, another currency, tax on the order, a snapshot that cannot be trusted), else null.
/// </summary>
internal sealed record OrderLineFact(Guid LineId, Guid DocumentId, decimal Quantity, PricingResult? Terms, string? Ineligible);

/// <summary>The outbound physical event line a stock-bearing delivery line issued through (the 0053 line guard needs it for a goods line and refuses it for a service line).</summary>
internal sealed record DeliveryEventLineFact(Guid DeliveryLineId, Guid EventId, int EventLineNo, decimal Quantity);

/// <summary>Everything the pure decision reads, gathered by the effect after the id-ordered line lock of the approval.</summary>
internal sealed record DeliveryRevenueFacts(
    IReadOnlyList<DeliveryLineFact> Lines,
    IReadOnlyList<StoredFulfilsLink> Links,
    IReadOnlyDictionary<Guid, OrderLineFact> Orders,
    IReadOnlyDictionary<Guid, StoredPriorRecognition> Prior,
    IReadOnlySet<Guid> AmendsLinkedOrderLines,
    IReadOnlySet<Guid> DirectModeLinkedOrderLines,
    IReadOnlySet<Guid> StockItems,
    IReadOnlyList<DeliveryEventLineFact> EventLines);

/// <summary>One kind 1 record line to write.</summary>
internal sealed record DeliveryRecordLine(int LineNo, Guid DeliveryLineId, Guid? EventId, int? EventLineNo, decimal Quantity, decimal Gross, decimal Discount, decimal Net, bool Final);

/// <summary>The decision: a Pending code, a Refused code (aborts the approval), or a plan with its record lines and the zero reason (set only when the plan needs no journal).</summary>
internal sealed record DeliveryRevenueDecision(string? Pending, string? Refused, RevenuePlan? Plan, IReadOnlyList<DeliveryRecordLine> Record, short? ZeroReason)
{
    public bool IsPending => Pending is not null;
    public bool IsRefused => Refused is not null;
    public static DeliveryRevenueDecision PendingWith(string code) => new(code, null, null, [], null);
    public static DeliveryRevenueDecision RefusedWith(string code) => new(null, code, null, [], null);
}

/// <summary>
/// The PURE decision of the delivery revenue effect (Phase 3.13 S4d-5b; docs/PHASE-3.13-S4D-5B-DESIGN.md sections 4 and 5): no database, no clock, nothing activated. From the facts it maps the delivery lines to the planner's event lines on the ORIGINAL order-line terms (D-471 P1-3) with the prior
/// recognition of the order line (every non-cancelled kind 1 line), calls the merged planner with its default per-event rounding (variant A; variant B stays unselected: the owner direction D-472 P1-3 is implemented only after its measurement and its own slice), and builds the kind 1 record lines.
/// Fail closed: every point the design leaves open, and every fact that cannot be read EXACTLY, is a Pending code (nothing posts, the approval continues): no or several Fulfils links, a link quantity that is not the delivery line quantity, two delivery lines on one order line, a source order line with any Amends link in
/// either direction or whose order is an Amends target, an order line also executed through a direct-mode invoice, tax, a non-base currency, a snapshot that is not exactly representable (Q-5b-3, Q-5b-5), a prior recognition that cannot be attributed or that disagrees with the order terms. Only a quantity or amount above 10^15 is a REFUSAL, exactly as for the direct-mode effect.
/// </summary>
internal static class CommercialDeliveryRevenueDecision
{
    private const decimal Max = 1_000_000_000_000_000m;   // the planner's bound (10^15)
    private const int MaxRecordLines = 10_000;             // the line number range of the record (CHECK of migration 0053)
    private const string NotRepresentable = CommercialAccountingEffectCodes.SnapshotNotRepresentable;

    /// <summary>The gross of an order line: the sealed list unit price times the quantity when the line carries a discount, else the net (the derivation of the direct-mode effect, exact, never rounded).</summary>
    internal static decimal GrossOf(PricingResult p, decimal quantity) => p.DiscountPercent > 0m ? p.ListUnitPrice * quantity : p.LineNet;

    public static DeliveryRevenueDecision Decide(RevenueMapping mapping, bool isBaseCurrency, int minorUnits, DeliveryRevenueFacts f)
    {
        ArgumentNullException.ThrowIfNull(mapping);
        ArgumentNullException.ThrowIfNull(f);
        if (!isBaseCurrency) return DeliveryRevenueDecision.PendingWith(CommercialRevenueRefusals.CurrencyNotSupported);
        if (f.Lines.Count == 0 || f.Lines.Count > MaxRecordLines) return DeliveryRevenueDecision.PendingWith(NotRepresentable);
        bool Whole(decimal v) => v >= 0m && decimal.Round(v, minorUnits, MidpointRounding.AwayFromZero) == v;

        var eventLines = new List<RevenueEventLine>();
        var netOf = new Dictionary<Guid, decimal>();   // the order net per delivery line (a valued line decides the zero reason)
        var seenOrderLines = new HashSet<Guid>();
        decimal total = 0m;
        foreach (var line in f.Lines)
        {
            if (line.Quantity <= 0m) return DeliveryRevenueDecision.PendingWith(NotRepresentable);
            // exactly ONE Fulfils link per delivery line, covering the whole delivery line quantity
            var links = f.Links.Where(l => l.DeliveryLineId == line.LineId).ToList();
            if (links.Count != 1 || links[0].Quantity != line.Quantity) return DeliveryRevenueDecision.PendingWith(NotRepresentable);
            var orderLineId = links[0].OrderLineId;
            if (!seenOrderLines.Add(orderLineId)) return DeliveryRevenueDecision.PendingWith(NotRepresentable);   // two lines of one delivery on one order line: the per-line prior of each would ignore the other
            if (!f.Orders.TryGetValue(orderLineId, out var order) || order.DocumentId != links[0].OrderDocumentId) return DeliveryRevenueDecision.PendingWith(NotRepresentable);
            if (order.Ineligible is not null) return DeliveryRevenueDecision.PendingWith(order.Ineligible);
            if (f.AmendsLinkedOrderLines.Contains(orderLineId) || f.DirectModeLinkedOrderLines.Contains(orderLineId)) return DeliveryRevenueDecision.PendingWith(NotRepresentable);   // M-6 and the mixed-execution case: the terms and the prior are not provable
            if (order.Terms is not { } terms || order.Quantity <= 0m) return DeliveryRevenueDecision.PendingWith(NotRepresentable);

            // the original approved terms of the ORDER line (exact; the same bounds as the direct-mode effect)
            var net = terms.LineNet; var gross = GrossOf(terms, order.Quantity); var discount = gross - net;
            if (order.Quantity > Max || net > Max || gross > Max || line.TaxAmount > Max) return DeliveryRevenueDecision.RefusedWith(CommercialAccountingEffectCodes.AmountOutOfRange);
            total += gross;
            if (total > Max) return DeliveryRevenueDecision.RefusedWith(CommercialAccountingEffectCodes.AmountOutOfRange);
            if (!Whole(net) || !Whole(gross) || !Whole(discount) || !Whole(line.TaxAmount) || discount > gross) return DeliveryRevenueDecision.PendingWith(NotRepresentable);

            // the prior recognition of the order line; an unattributable line, or a prior that disagrees with the order terms (the planner would call it malformed input), is never guessed
            decimal pq = 0m, pg = 0m, pd = 0m;
            if (f.Prior.TryGetValue(orderLineId, out var prior))
            {
                if (prior.Unattributable > 0) return DeliveryRevenueDecision.PendingWith(NotRepresentable);
                (pq, pg, pd) = (prior.Quantity, prior.Gross, prior.Discount);
            }
            if (pq < 0m || pq > order.Quantity || pg < 0m || pd < 0m || pg > gross || pd > discount || !Whole(pg) || !Whole(pd) || (pq == 0m && (pg != 0m || pd != 0m)) || pg - pd > gross - discount || (pq == order.Quantity && (pg != gross || pd != discount)))
                return DeliveryRevenueDecision.PendingWith(NotRepresentable);
            netOf[line.LineId] = net;
            eventLines.Add(new RevenueEventLine(line.LineId.ToString("D", System.Globalization.CultureInfo.InvariantCulture), order.Quantity, gross, discount, net, line.TaxAmount, line.Quantity, pq, pg, pd));
        }

        // the plan: variant A (per-event rounding) is the planner default and the only variant selected here; every planner refusal leaves the delivery Pending with the planner's stable code
        var plan = CommercialRevenuePlanner.Plan(RecognitionTriggers.DeliveryApproval, mapping, isBaseCurrency, minorUnits, eventLines);
        if (plan.IsRefused) return DeliveryRevenueDecision.PendingWith(plan.Refusal!);

        // the record lines: a stock-bearing line names its outbound event line (exactly one, with the delivery line quantity), a service line none
        var record = new List<DeliveryRecordLine>();
        var no = 0;
        foreach (var a in plan.Attributions)
        {
            var line = f.Lines.Single(l => l.LineId.ToString("D", System.Globalization.CultureInfo.InvariantCulture) == a.LineKey);
            Guid? eventId = null; int? eventLineNo = null;
            var events = f.EventLines.Where(e => e.DeliveryLineId == line.LineId).ToList();
            if (f.StockItems.Contains(line.ItemId))
            {
                if (events.Count != 1 || events[0].Quantity != line.Quantity) return DeliveryRevenueDecision.PendingWith(NotRepresentable);
                (eventId, eventLineNo) = (events[0].EventId, events[0].EventLineNo);
            }
            else if (events.Count != 0) return DeliveryRevenueDecision.PendingWith(NotRepresentable);
            record.Add(new DeliveryRecordLine(++no, line.LineId, eventId, eventLineNo, line.Quantity, a.Gross, a.Discount, a.Net, a.Final));
        }
        // the zero reason of an event that needs no journal (addendum section 3): 3 when any line is a VALUED order line (net above 0) whose share or remainder rounded to zero, else 1 (zero net recognition)
        short? zero = plan.NoJournalRequired ? (netOf.Values.Any(n => n > 0m) ? (short)3 : (short)1) : null;
        return new DeliveryRevenueDecision(null, null, plan, record, zero);
    }
}
