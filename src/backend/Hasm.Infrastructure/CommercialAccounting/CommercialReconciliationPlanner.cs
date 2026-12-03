using System.Numerics;

namespace Hasm.Infrastructure.CommercialAccounting;

/// <summary>Stable refusal codes of the pure unbilled reconciliation planner and judge (Phase 3.13 S4d-6a; data, not error codes: nothing surfaces them until the seam slices, 6d; their AR/EN texts under <c>ca.error.*</c> are already in the parity set). Currency, tax and configuration codes are the SAME strings as the revenue planner's (pinned by a test; declared here so the revenue planner stays referenced only by the seam).</summary>
public static class CommercialReconciliationRefusals
{
    /// <summary>Foreign-currency documents are refused in the first activation (A8).</summary>
    public const string CurrencyNotSupported = "accounting_currency_not_supported";
    /// <summary>Any tax before S4d-7 (A8).</summary>
    public const string TaxNotSupported = "accounting_tax_not_supported";
    /// <summary>A required account is missing.</summary>
    public const string ConfigurationMissing = "accounting_configuration_missing";
    /// <summary>The accounts contradict the S4a shape (the receivable and the unbilled account must differ).</summary>
    public const string ConfigurationInvalid = "accounting_configuration_invalid";
    /// <summary>A delivery line has no live recognition, or its recognition journal is not POSTED (or a reversal of it is in flight): "previously recognized" is a Posted recognition (OQ-3).</summary>
    public const string RecognitionNotPosted = "accounting_recognition_not_posted";
    /// <summary>A delivery line carries a return link: G4 counts the returned quantity, so the line could never reach its final condition; the release of a returned quantity belongs to S4f and O-3 (OQ-8).</summary>
    public const string ReturnNotSupported = "accounting_return_not_supported";
    /// <summary>The reconciled quantity or amount of a delivery line would exceed what was recognized.</summary>
    public const string ExceedsRecognized = "accounting_reconciliation_exceeds_recognized";
    /// <summary>The unbilled account recorded at delivery differs from the delivery line's effective one, or the invoice receivable differs from the one checked at delivery (A2).</summary>
    public const string AccountChanged = "accounting_account_changed";
    /// <summary>The invoice's own sealed net of a line differs from the sum reconciled for it (A1, OQ-2 b): no tolerance is invented.</summary>
    public const string Mismatch = "accounting_reconciliation_mismatch";
    /// <summary>An invoice line has no delivery links covering exactly its quantity (proposed code: the design names the refusal, not its code).</summary>
    public const string LinkMissing = "accounting_reconciliation_link_missing";
    /// <summary>The stored reconciliation state of a delivery line is not what the release method produces (a prior amount that is not the cumulative release of the prior quantity, a wrong stored link amount or final flag): the backstop code of design 3.5a, never absorbed.</summary>
    public const string UnbilledInconsistent = "accounting_unbilled_inconsistent";

    /// <summary>The closed list of refusal codes the planner and the judge can return (the AR/EN parity set).</summary>
    public static IReadOnlyList<string> All { get; } =
    [
        CurrencyNotSupported, TaxNotSupported, ConfigurationMissing, ConfigurationInvalid,
        RecognitionNotPosted, ReturnNotSupported, ExceedsRecognized, AccountChanged, Mismatch, LinkMissing, UnbilledInconsistent,
    ];
}

/// <summary>
/// What the recognition record says of ONE delivery line (read by the caller; nothing is read here): the recognized quantity and NET, the unbilled account U credited at delivery, the receivable account checked at delivery, the delivery line's EFFECTIVE unbilled account now,
/// whether the recognition is LIVE (a Posted journal, not Reversed, no reversal in flight), whether a return link exists, and what earlier LIVE reconciliations already reconciled (quantity and amount, 0 for the first).
/// </summary>
public sealed record RecognizedDeliveryLine(string DeliveryLineKey, decimal RecognizedQuantity, decimal RecognizedNet, Guid UnbilledAccountId, Guid DeliveryReceivableAccountId, Guid EffectiveUnbilledAccountId,
    bool RecognitionLive, bool HasReturnLink, decimal PriorReconciledQuantity, decimal PriorReconciledAmount);

/// <summary>One Invoices link of an invoice line: the delivery line it names and the quantity (above zero).</summary>
public sealed record ReconciliationLink(string LinkKey, string DeliveryLineKey, decimal Quantity);

/// <summary>One invoice line: its quantity, its OWN sealed net (the D-204 amount, compared, never overridden), its tax amount (refused above 0 before S4d-7) and its links in link order.</summary>
public sealed record ReconciliationInvoiceLine(string InvoiceLineKey, decimal Quantity, decimal SealedNet, decimal TaxAmount, IReadOnlyList<ReconciliationLink> Links);

/// <summary>What one link reconciled (for the record): quantity, released amount and whether it brought its delivery line to the recognized quantity.</summary>
public sealed record ReconciliationAttribution(string InvoiceLineKey, string LinkKey, string DeliveryLineKey, decimal Quantity, decimal Amount, bool Final);

/// <summary>The result: balanced draft lines (Dr invoice receivable / Cr each unbilled account; empty = no journal required for an all-zero release), attributions, or a refusal code (then nothing else).</summary>
public sealed record ReconciliationPlan(IReadOnlyList<RevenuePlanLine> Lines, IReadOnlyList<ReconciliationAttribution> Attributions, string? Refusal)
{
    public bool IsRefused => Refusal is not null;
    public bool NoJournalRequired => Refusal is null && Lines.Count == 0;
    internal static ReconciliationPlan Refuse(string code) => new([], [], code);
}

/// <summary>
/// PURE planner of the unbilled reconciliation journal of a separate-mode invoice of a symmetric (2,2) pair (Phase 3.13 S4d-6a; design <c>docs/PHASE-3.13-S4D-6-DESIGN.md</c> 3.3; no database, no wiring, nothing activated, behind ClearingEnabled false and the seam).
/// Release method (OQ-2 a, CUMULATIVE rounding): a link that moves the cumulative reconciled quantity of a delivery line from c0 to c1 releases round(net x c1 / qty) - round(net x c0 / qty) (half away from zero, exact integer arithmetic), so the cumulative release never exceeds the recognized net and equals it exactly at c1 = qty.
/// Journal: Dr the invoice receivable / Cr the delivery line's unbilled account, amount = the sum; revenue is never touched (A1, I1). Links are processed in the given order; several links of one delivery line (also across invoice lines) advance one running cumulative quantity.
/// Check order of refusals: currency, tax, configuration, links and recognition, accounts, bounds, amounts. Malformed input throws; business refusals are stable codes. Tax and foreign currency are refused (A8).
/// </summary>
public static class CommercialReconciliationPlanner
{
    private const int QuantityScale = 10;
    private const decimal MaxInput = 1_000_000_000_000_000m;
    private const decimal QuantityUnit = 10_000_000_000m;

    public static ReconciliationPlan Plan(Guid invoiceReceivableAccountId, bool isBaseCurrency, int minorUnits, IReadOnlyList<RecognizedDeliveryLine> deliveries, IReadOnlyList<ReconciliationInvoiceLine> invoiceLines)
    {
        ArgumentNullException.ThrowIfNull(deliveries);
        ArgumentNullException.ThrowIfNull(invoiceLines);
        if (minorUnits is < 0 or > 8) throw new ArgumentOutOfRangeException(nameof(minorUnits));
        if (invoiceLines.Count == 0) throw new ArgumentException("At least one invoice line is required.", nameof(invoiceLines));
        if (deliveries.Any(d => d is null || string.IsNullOrEmpty(d.DeliveryLineKey))) throw new ArgumentException("Delivery line keys are required.", nameof(deliveries));
        if (deliveries.Select(d => d.DeliveryLineKey).Distinct(StringComparer.Ordinal).Count() != deliveries.Count) throw new ArgumentException("Duplicate delivery line keys.", nameof(deliveries));
        if (invoiceLines.Any(l => l is null || string.IsNullOrEmpty(l.InvoiceLineKey) || l.Links is null)) throw new ArgumentException("Invoice line keys and links are required.", nameof(invoiceLines));
        if (invoiceLines.Select(l => l.InvoiceLineKey).Distinct(StringComparer.Ordinal).Count() != invoiceLines.Count) throw new ArgumentException("Duplicate invoice line keys.", nameof(invoiceLines));
        var rawLinks = invoiceLines.SelectMany(l => l.Links).ToList();
        if (rawLinks.Any(k => k is null || string.IsNullOrEmpty(k.LinkKey) || string.IsNullOrEmpty(k.DeliveryLineKey))) throw new ArgumentException("Link keys and delivery line keys are required.", nameof(invoiceLines));
        if (rawLinks.Select(k => k.LinkKey).Distinct(StringComparer.Ordinal).Count() != rawLinks.Count) throw new ArgumentException("Duplicate link keys.", nameof(invoiceLines));

        var recognized = deliveries.Select(d => ParseDelivery(d, minorUnits)).ToDictionary(r => r.Key, StringComparer.Ordinal);
        var invoice = invoiceLines.Select(l => ParseInvoiceLine(l, minorUnits)).ToList();

        if (!isBaseCurrency) return ReconciliationPlan.Refuse(CommercialReconciliationRefusals.CurrencyNotSupported);
        if (invoice.Any(l => l.Tax != 0m)) return ReconciliationPlan.Refuse(CommercialReconciliationRefusals.TaxNotSupported);
        var used = invoice.SelectMany(l => l.Links).Select(k => k.DeliveryLineKey).Distinct(StringComparer.Ordinal).Where(recognized.ContainsKey).Select(k => recognized[k]).ToList();
        if (Missing(invoiceReceivableAccountId) || used.Any(r => Missing(r.UnbilledAccountId) || Missing(r.DeliveryReceivableAccountId) || Missing(r.EffectiveUnbilledAccountId)))
            return ReconciliationPlan.Refuse(CommercialReconciliationRefusals.ConfigurationMissing);
        // the S4a shape: the receivable and the unbilled account of a pair are different accounts
        if (used.Any(r => r.UnbilledAccountId == invoiceReceivableAccountId || r.UnbilledAccountId == r.DeliveryReceivableAccountId)) return ReconciliationPlan.Refuse(CommercialReconciliationRefusals.ConfigurationInvalid);

        // every invoice line needs links covering exactly its quantity; every link names a delivery line with a live Posted recognition and no return link
        foreach (var l in invoice)
        {
            if (l.Links.Count == 0 || l.Links.Aggregate(BigInteger.Zero, (s, k) => s + k.Quantity) != l.Quantity) return ReconciliationPlan.Refuse(CommercialReconciliationRefusals.LinkMissing);
            foreach (var k in l.Links)
            {
                if (!recognized.TryGetValue(k.DeliveryLineKey, out var r) || !r.RecognitionLive) return ReconciliationPlan.Refuse(CommercialReconciliationRefusals.RecognitionNotPosted);
                if (r.HasReturnLink) return ReconciliationPlan.Refuse(CommercialReconciliationRefusals.ReturnNotSupported);
            }
        }
        // A2: the unbilled account credited is the one debited at delivery; the receivable is the one checked at delivery
        if (used.Any(r => r.UnbilledAccountId != r.EffectiveUnbilledAccountId || r.DeliveryReceivableAccountId != invoiceReceivableAccountId)) return ReconciliationPlan.Refuse(CommercialReconciliationRefusals.AccountChanged);
        // the stored prior state must be exactly what this method produces (fail closed, never absorbed)
        foreach (var r in used)
        {
            if (r.PriorQuantity > r.Quantity || r.PriorAmount > r.Net) return ReconciliationPlan.Refuse(CommercialReconciliationRefusals.ExceedsRecognized);
            if (r.PriorAmount != Cumulative(r.Net, r.PriorQuantity, r.Quantity)) return ReconciliationPlan.Refuse(CommercialReconciliationRefusals.UnbilledInconsistent);
        }

        var running = used.ToDictionary(r => r.Key, r => r.PriorQuantity, StringComparer.Ordinal);
        var attributions = new List<ReconciliationAttribution>();
        var credit = new Dictionary<Guid, BigInteger>();
        var creditOrder = new List<Guid>();
        BigInteger total = 0;
        foreach (var l in invoice)
        {
            BigInteger lineSum = 0;
            foreach (var k in l.Links)
            {
                var r = recognized[k.DeliveryLineKey];
                var c0 = running[k.DeliveryLineKey]; var c1 = c0 + k.Quantity;
                if (c1 > r.Quantity) return ReconciliationPlan.Refuse(CommercialReconciliationRefusals.ExceedsRecognized);
                var amount = Cumulative(r.Net, c1, r.Quantity) - Cumulative(r.Net, c0, r.Quantity);
                running[k.DeliveryLineKey] = c1;
                lineSum += amount; total += amount;
                if (!credit.TryAdd(r.UnbilledAccountId, amount)) credit[r.UnbilledAccountId] += amount; else creditOrder.Add(r.UnbilledAccountId);
                attributions.Add(new(l.Key, k.Key, k.DeliveryLineKey, ToQuantity(k.Quantity), ToDecimal(amount, minorUnits), c1 == r.Quantity));
            }
            if (lineSum != l.SealedNet) return ReconciliationPlan.Refuse(CommercialReconciliationRefusals.Mismatch);
        }
        if (total > new BigInteger(MaxInput) * new BigInteger(Pow10(minorUnits))) throw new ArgumentException("The reconciled total exceeds 10^15.", nameof(invoiceLines));

        var plan = new List<RevenuePlanLine>();
        if (total.Sign > 0)
        {
            plan.Add(new(invoiceReceivableAccountId, ToDecimal(total, minorUnits), 0m));
            foreach (var account in creditOrder.Where(a => credit[a].Sign > 0)) plan.Add(new(account, 0m, ToDecimal(credit[account], minorUnits)));
        }
        if (plan.Sum(x => x.Debit) != plan.Sum(x => x.Credit)) throw new InvalidOperationException("The reconciliation plan is unbalanced.");
        return new(plan, attributions, null);
    }

    /// <summary>
    /// The cumulative release of the release method: round(net x cumulativeQuantity / quantity), half away from zero, exact. The SINGLE definition used by the planner, the judge, the report and the tests (decimal form: net in currency units, quantities as decimals).
    /// </summary>
    public static decimal CumulativeRelease(decimal net, decimal cumulativeQuantity, decimal quantity, int minorUnits)
    {
        if (minorUnits is < 0 or > 8) throw new ArgumentOutOfRangeException(nameof(minorUnits));
        var n = Money(net, minorUnits); var q = Qty(quantity); var c = Qty(cumulativeQuantity);
        if (q.IsZero || c > q) throw new ArgumentException("The cumulative quantity must be within the recognized quantity (above zero).");
        return ToDecimal(Cumulative(n, c, q), minorUnits);
    }

    // ---- internals (integer minor units and quantity-scale units) ----
    private sealed record Rec(string Key, BigInteger Quantity, BigInteger Net, Guid UnbilledAccountId, Guid DeliveryReceivableAccountId, Guid EffectiveUnbilledAccountId, bool RecognitionLive, bool HasReturnLink, BigInteger PriorQuantity, BigInteger PriorAmount);
    private sealed record Inv(string Key, BigInteger Quantity, BigInteger SealedNet, decimal Tax, IReadOnlyList<Lnk> Links);
    private sealed record Lnk(string Key, string DeliveryLineKey, BigInteger Quantity);

    internal static BigInteger Cumulative(BigInteger net, BigInteger cumulativeQuantity, BigInteger quantity) => (2 * net * cumulativeQuantity + quantity) / (2 * quantity);

    private static bool Missing(Guid id) => id == Guid.Empty;

    internal static BigInteger Money(decimal v, int minor)
    {
        if (v < 0m || v > MaxInput) throw new ArgumentException("An amount must be between 0 and 10^15.");
        if (decimal.Round(v, minor, MidpointRounding.AwayFromZero) != v) throw new ArgumentException("An amount must be a whole number of minor units.");
        return new BigInteger(v * Pow10(minor));
    }

    internal static BigInteger Qty(decimal v)
    {
        if (v < 0m || v > MaxInput) throw new ArgumentException("A quantity must be between 0 and 10^15.");
        if (decimal.Round(v, QuantityScale, MidpointRounding.AwayFromZero) != v) throw new ArgumentException($"A quantity has more than {QuantityScale} decimals.");
        return new BigInteger(v * QuantityUnit);
    }

    private static Rec ParseDelivery(RecognizedDeliveryLine d, int minor)
    {
        var q = Qty(d.RecognizedQuantity);
        if (q.IsZero) throw new ArgumentException("The recognized quantity must be above zero.", nameof(d));
        return new(d.DeliveryLineKey, q, Money(d.RecognizedNet, minor), d.UnbilledAccountId, d.DeliveryReceivableAccountId, d.EffectiveUnbilledAccountId, d.RecognitionLive, d.HasReturnLink, Qty(d.PriorReconciledQuantity), Money(d.PriorReconciledAmount, minor));
    }

    private static Inv ParseInvoiceLine(ReconciliationInvoiceLine l, int minor)
    {
        if (l.TaxAmount < 0m || l.TaxAmount > MaxInput) throw new ArgumentException("The tax amount must be between 0 and 10^15.", nameof(l));
        var q = Qty(l.Quantity);
        if (q.IsZero) throw new ArgumentException("The invoice line quantity must be above zero.", nameof(l));
        var links = l.Links.Select(k =>
        {
            var kq = Qty(k.Quantity);
            if (kq.IsZero) throw new ArgumentException("A link quantity must be above zero.", nameof(l));
            return new Lnk(k.LinkKey, k.DeliveryLineKey, kq);
        }).ToList();
        return new(l.InvoiceLineKey, q, Money(l.SealedNet, minor), l.TaxAmount, links);
    }

    internal static decimal ToDecimal(BigInteger units, int minor) => (decimal)units / Pow10(minor);
    private static decimal ToQuantity(BigInteger units) => (decimal)units / QuantityUnit;
    private static decimal Pow10(int n) { var v = 1m; for (var i = 0; i < n; i++) v *= 10m; return v; }
}
