using System.Numerics;

namespace Hasm.Infrastructure.CommercialAccounting;

/// <summary>Stable refusal codes of the pure revenue planner (Phase 3.13 S4d-2; data, not error codes: nothing surfaces them before the seam slices, whose AR/EN texts join the <c>ca.error.*</c> parity set).</summary>
public static class CommercialRevenueRefusals
{
    /// <summary>Foreign-currency documents are refused in the first activation (plan Q2).</summary>
    public const string CurrencyNotSupported = "accounting_currency_not_supported";
    /// <summary>Any tax before S4d-7: a tax trigger above 0 in the mapping, or a tax amount above 0 in the document (the receivable would have to include tax that is not posted; plan Q7, D-325).</summary>
    public const string TaxNotSupported = "accounting_tax_not_supported";
    /// <summary>The event being planned is not the trigger the mapping declares (or the trigger value is unknown): nothing posts.</summary>
    public const string TriggerUnresolved = "accounting_trigger_unresolved";
    /// <summary>A required account or policy value is missing (D-202 default code; includes the gross-presentation discount account when the event carries a discount, plan Q6).</summary>
    public const string ConfigurationMissing = "accounting_configuration_missing";
    /// <summary>The mapping contradicts its own shape (the S4a rules: unbilled account only on delivery trigger, discount account only on gross presentation, the used accounts distinct).</summary>
    public const string ConfigurationInvalid = "accounting_configuration_invalid";
    /// <summary>The event quantity of a line exceeds what is left of the document line after the earlier events.</summary>
    public const string EventExceedsDocument = "accounting_event_exceeds_document";
    /// <summary>The event quantities are all zero: there is no event to plan.</summary>
    public const string EventEmpty = "accounting_event_empty";
    /// <summary>Rounding made a residual (final event) or an event amount negative (for example a discount share above the gross share): no negative amount is ever posted and no tolerance is invented.</summary>
    public const string ResidualNegative = "accounting_residual_negative";
}

/// <summary>
/// Rounding variant of a NON-final event (OR-2 (i), D-472 P1-3). <see cref="PerEvent"/> (option A, the only variant any caller selects today) prorates each event from the line total. <see cref="CumulativeGrossAndDiscount"/> (option B) rounds the CUMULATIVE gross and discount separately,
/// round(total x cumulative quantity / whole) minus what earlier events took. INERT: nothing passes it before S4d-8 (the seam default is A); it is reachable only from tests.
/// </summary>
public enum RevenueRounding { PerEvent = 0, CumulativeGrossAndDiscount = 1 }

/// <summary>The mapping line values the revenue event needs (copied from the effective approved version of the document type: D-325). Policy values use <see cref="RecognitionTriggers"/>.</summary>
public sealed record RevenueMapping(int RevenueTrigger, int TaxTrigger, int DiscountPresentation, Guid? RevenueAccountId, Guid? ReceivableAccountId, Guid? UnbilledReceivableAccountId, Guid? DiscountAccountId);

/// <summary>
/// One document line as sealed by the approved quote (gross, discount, net and tax snapshots, D-322) and what the event consumes of it. <paramref name="Quantity"/> is the whole line quantity; <paramref name="EventQuantity"/> the quantity of THIS event;
/// <paramref name="PriorQuantity"/>, <paramref name="PriorGross"/> and <paramref name="PriorDiscount"/> are what the earlier events of the same line already recognised (zero for the first event).
/// </summary>
public sealed record RevenueEventLine(string LineKey, decimal Quantity, decimal GrossAmount, decimal DiscountAmount, decimal NetAmount, decimal TaxAmount, decimal EventQuantity, decimal PriorQuantity, decimal PriorGross, decimal PriorDiscount);

/// <summary>One journal line of a plan: exactly one of debit and credit is positive.</summary>
public sealed record RevenuePlanLine(Guid AccountId, decimal Debit, decimal Credit);

/// <summary>What the event recognised of one document line (for the event record): amounts of THIS event; <paramref name="Final"/> when it brought the recognised quantity to the whole line quantity.</summary>
public sealed record RevenueAttribution(string LineKey, decimal Quantity, decimal Gross, decimal Discount, decimal Net, bool Final);

/// <summary>The result: balanced draft lines (empty = "no journal required" for an all-zero event, never an empty journal), the per-line attributions, or a refusal code (then no lines).</summary>
public sealed record RevenuePlan(IReadOnlyList<RevenuePlanLine> Lines, IReadOnlyList<RevenueAttribution> Attributions, string? Refusal)
{
    public bool IsRefused => Refusal is not null;
    public bool NoJournalRequired => Refusal is null && Lines.Count == 0;
    internal static RevenuePlan Refuse(string code) => new([], [], code);
}

/// <summary>
/// PURE planner of the revenue journal of a commercial document event (Phase 3.13 S4d-2; no database, no wiring, nothing activated; returns lines only, the caller creates the Draft journal). Rules, from D-322, D-325, D-204 and the S4d plan:
/// invoice-approval event: Dr receivable / Cr revenue; delivery-approval event: Dr UNBILLED receivable / Cr revenue (no reconciliation here: plan Q1). Gross presentation: Dr receivable-side with the NET, Dr discount account with the discount, Cr revenue with the GROSS; net presentation: Dr receivable-side NET / Cr revenue NET
/// (gross, discount and net are always returned in the attributions). Tax is NOT posted before S4d-7: any tax trigger or tax amount is refused. Zero-rated and exempt lines carry no tax amount and need no tax line.
/// PARTIAL INVOICING (D-204): the amounts of a non-final event are the original line amounts prorated by the event quantity (round half away from zero to the minor unit, exact integer arithmetic, gross and discount each); the event that brings the recognised quantity to the line quantity takes the whole remainder
/// (the residual), so the set of events sums exactly to the document and the residual lands exactly once. A non-final event may never take the recognised gross, discount or net above the document's, so the final remainder is always valid; a violation is refused, never absorbed. PARTIAL DELIVERIES (plan Q9, owner-approved D-350, S4d-5) use the same allocation: deterministic proportional amounts from the sealed snapshots, the residual on the FINAL delivery, finality derived from the verified quantities (<c>PriorQuantity + EventQuantity == Quantity</c>; there is no flag input), over-allocation refused as <c>accounting_event_exceeds_document</c>. The caller must supply the prior state from approved records; this planner reads none. Rounding is per document line. Foreign currency is refused. Malformed input throws; business refusals are returned as stable codes.
/// Check order of refusals: currency, trigger, tax, configuration, quantities, amounts.
/// </summary>
public static class CommercialRevenuePlanner
{
    private const int QuantityScale = 10;
    private const decimal MaxInput = 1_000_000_000_000_000m;   // inputs above 10^15 are refused before any scaling (no overflow paths)
    private static readonly BigInteger QuantityUnit = BigInteger.Pow(10, QuantityScale);

    public static RevenuePlan Plan(int eventTrigger, RevenueMapping mapping, bool isBaseCurrency, int minorUnits, IReadOnlyList<RevenueEventLine> lines, RevenueRounding rounding = RevenueRounding.PerEvent)
    {
        ArgumentNullException.ThrowIfNull(mapping);
        ArgumentNullException.ThrowIfNull(lines);
        if (!Enum.IsDefined(rounding)) throw new ArgumentOutOfRangeException(nameof(rounding));
        if (minorUnits is < 0 or > 8) throw new ArgumentOutOfRangeException(nameof(minorUnits));
        if (lines.Count == 0) throw new ArgumentException("At least one line is required.", nameof(lines));
        if (lines.Any(l => l is null || string.IsNullOrEmpty(l.LineKey))) throw new ArgumentException("Line keys are required.", nameof(lines));
        if (lines.Select(l => l.LineKey).Distinct(StringComparer.Ordinal).Count() != lines.Count) throw new ArgumentException("Duplicate line keys.", nameof(lines));
        var parsed = lines.Select(l => Parse(l, minorUnits)).ToList();

        if (!isBaseCurrency) return RevenuePlan.Refuse(CommercialRevenueRefusals.CurrencyNotSupported);
        if (eventTrigger is not (RecognitionTriggers.InvoiceApproval or RecognitionTriggers.DeliveryApproval) || mapping.RevenueTrigger != eventTrigger) return RevenuePlan.Refuse(CommercialRevenueRefusals.TriggerUnresolved);
        if (mapping.TaxTrigger != RecognitionTriggers.NoTaxRecognition || lines.Any(l => l.TaxAmount != 0m)) return RevenuePlan.Refuse(CommercialRevenueRefusals.TaxNotSupported);
        if (mapping.DiscountPresentation is not (RecognitionTriggers.GrossWithDiscountAccount or RecognitionTriggers.Net)) return RevenuePlan.Refuse(CommercialRevenueRefusals.ConfigurationInvalid);
        var delivery = eventTrigger == RecognitionTriggers.DeliveryApproval;
        var debitAccount = delivery ? mapping.UnbilledReceivableAccountId : mapping.ReceivableAccountId;
        if (Missing(mapping.RevenueAccountId) || Missing(mapping.ReceivableAccountId) || Missing(debitAccount)) return RevenuePlan.Refuse(CommercialRevenueRefusals.ConfigurationMissing);
        var gross = mapping.DiscountPresentation == RecognitionTriggers.GrossWithDiscountAccount;
        // the S4a shape: unbilled only on delivery trigger, discount account only on gross presentation, used accounts distinct
        if ((!delivery && mapping.UnbilledReceivableAccountId is not null) || (!gross && mapping.DiscountAccountId is not null)) return RevenuePlan.Refuse(CommercialRevenueRefusals.ConfigurationInvalid);
        var accounts = new[] { mapping.RevenueAccountId, mapping.ReceivableAccountId, mapping.UnbilledReceivableAccountId, mapping.DiscountAccountId }.Where(a => a is not null).ToList();
        if (accounts.Count != accounts.Distinct().Count()) return RevenuePlan.Refuse(CommercialRevenueRefusals.ConfigurationInvalid);

        if (parsed.All(p => p.EventQuantity.IsZero)) return RevenuePlan.Refuse(CommercialRevenueRefusals.EventEmpty);
        // Q9 (D-350): a delivery is planned exactly like a partial invoice: no special case. Finality is DERIVED below from the quantities (prior verified + this event reaching the line quantity), never supplied; over-allocation is refused next
        if (parsed.Any(p => p.EventQuantity > p.Quantity - p.PriorQuantity)) return RevenuePlan.Refuse(CommercialRevenueRefusals.EventExceedsDocument);

        BigInteger totalGross = 0, totalDiscount = 0, totalNet = 0;
        var attributions = new List<RevenueAttribution>();
        foreach (var p in parsed)
        {
            BigInteger g = 0, d = 0; var final = false;
            if (!p.EventQuantity.IsZero)
            {
                final = p.PriorQuantity + p.EventQuantity == p.Quantity;
                var cumulative = rounding == RevenueRounding.CumulativeGrossAndDiscount;
                g = final ? p.Gross - p.PriorGross : cumulative ? Prorate(p.Gross, p.PriorQuantity + p.EventQuantity, p.Quantity) - p.PriorGross : Prorate(p.Gross, p.EventQuantity, p.Quantity);
                d = final ? p.Discount - p.PriorDiscount : cumulative ? Prorate(p.Discount, p.PriorQuantity + p.EventQuantity, p.Quantity) - p.PriorDiscount : Prorate(p.Discount, p.EventQuantity, p.Quantity);
                // no negative amount, no discount share above the gross share, and a non-final event may never take the recognised gross, discount OR NET above the document's (all three running bounds hold, so the final residual of every line is always valid: g, d >= 0 and d <= g)
                if (g.Sign < 0 || d.Sign < 0 || d > g || p.PriorGross + g > p.Gross || p.PriorDiscount + d > p.Discount
                    || (p.PriorGross + g) - (p.PriorDiscount + d) > p.Gross - p.Discount) return RevenuePlan.Refuse(CommercialRevenueRefusals.ResidualNegative);
            }
            totalGross += g; totalDiscount += d; totalNet += g - d;
            attributions.Add(new(p.LineKey, p.EventQuantityDecimal, ToDecimal(g, minorUnits), ToDecimal(d, minorUnits), ToDecimal(g - d, minorUnits), final));
        }

        // document-level cap: the sums stay inside the same 10^15 bound as a single input (so the decimal conversion can never overflow)
        if (totalGross > new BigInteger(MaxInput) * new BigInteger(Pow10(minorUnits))) throw new ArgumentException("The document total exceeds 10^15.", nameof(lines));
        var plan = new List<RevenuePlanLine>();
        if (totalGross.IsZero) return new(plan, attributions, null);   // an all-zero event: no journal required
        if (gross)
        {
            if (totalDiscount.Sign > 0 && Missing(mapping.DiscountAccountId)) return RevenuePlan.Refuse(CommercialRevenueRefusals.ConfigurationMissing);   // Q6: a discount without its contra-revenue account
            AddDebit(plan, debitAccount!.Value, totalNet, minorUnits);
            if (totalDiscount.Sign > 0) AddDebit(plan, mapping.DiscountAccountId!.Value, totalDiscount, minorUnits);   // a zero discount adds no line
            plan.Add(new(mapping.RevenueAccountId!.Value, 0m, ToDecimal(totalGross, minorUnits)));
        }
        else if (totalNet.Sign > 0)
        {
            AddDebit(plan, debitAccount!.Value, totalNet, minorUnits);
            plan.Add(new(mapping.RevenueAccountId!.Value, 0m, ToDecimal(totalNet, minorUnits)));
        }
        if (plan.Sum(l => l.Debit) != plan.Sum(l => l.Credit)) throw new InvalidOperationException("The revenue plan is unbalanced.");
        return new(plan, attributions, null);
    }

    private static bool Missing(Guid? id) => id is null || id == Guid.Empty;

    private static void AddDebit(List<RevenuePlanLine> plan, Guid account, BigInteger units, int minor)
    {
        if (units.Sign > 0) plan.Add(new(account, ToDecimal(units, minor), 0m));
    }

    /// <summary>Round half away from zero of total x event / whole, exact (non-negative operands).</summary>
    private static BigInteger Prorate(BigInteger total, BigInteger eventQuantity, BigInteger quantity) => (2 * total * eventQuantity + quantity) / (2 * quantity);

    private static decimal ToDecimal(BigInteger units, int minor) => (decimal)units / Pow10(minor);

    private static decimal Pow10(int n) { var v = 1m; for (var i = 0; i < n; i++) v *= 10m; return v; }

    private sealed record Parsed(string LineKey, BigInteger Quantity, BigInteger EventQuantity, BigInteger PriorQuantity, BigInteger Gross, BigInteger Discount, BigInteger PriorGross, BigInteger PriorDiscount)
    {
        public decimal EventQuantityDecimal => (decimal)EventQuantity / 10_000_000_000m;
    }

    private static Parsed Parse(RevenueEventLine l, int minor)
    {
        BigInteger Money(decimal v, string what)
        {
            if (v < 0m || v > MaxInput) throw new ArgumentException($"{what} must be between 0 and 10^15.", nameof(l));
            if (decimal.Round(v, minor, MidpointRounding.AwayFromZero) != v) throw new ArgumentException($"{what} must be a whole number of minor units.", nameof(l));
            return new BigInteger(v * Pow10(minor));
        }
        BigInteger Qty(decimal v, string what)
        {
            if (v < 0m || v > MaxInput) throw new ArgumentException($"{what} must be between 0 and 10^15.", nameof(l));
            if (decimal.Round(v, QuantityScale, MidpointRounding.AwayFromZero) != v) throw new ArgumentException($"{what} has more than {QuantityScale} decimals.", nameof(l));
            return new BigInteger(v * 10_000_000_000m);
        }
        if (l.TaxAmount < 0m || l.TaxAmount > MaxInput) throw new ArgumentException("The tax amount must be between 0 and 10^15.", nameof(l));
        var qty = Qty(l.Quantity, "Quantity"); var ev = Qty(l.EventQuantity, "EventQuantity"); var prior = Qty(l.PriorQuantity, "PriorQuantity");
        if (qty.IsZero) throw new ArgumentException("The line quantity must be above zero.", nameof(l));
        if (prior > qty) throw new ArgumentException("The prior quantity exceeds the line quantity.", nameof(l));
        var gross = Money(l.GrossAmount, "GrossAmount"); var disc = Money(l.DiscountAmount, "DiscountAmount"); var net = Money(l.NetAmount, "NetAmount");
        var pg = Money(l.PriorGross, "PriorGross"); var pd = Money(l.PriorDiscount, "PriorDiscount");
        if (disc > gross || net != gross - disc) throw new ArgumentException("The sealed snapshot must satisfy net = gross - discount with discount <= gross.", nameof(l));
        if (pg > gross || pd > disc) throw new ArgumentException("The prior amounts exceed the line amounts.", nameof(l));
        if (prior.IsZero && (!pg.IsZero || !pd.IsZero)) throw new ArgumentException("Nothing was recognised before, so the prior amounts must be zero.", nameof(l));
        if (pg - pd > gross - disc) throw new ArgumentException("The prior net exceeds the line net.", nameof(l));
        if (prior == qty && (pg != gross || pd != disc)) throw new ArgumentException("A fully recognised line must have recognised its whole amounts.", nameof(l));
        return new(l.LineKey, qty, ev, prior, gross, disc, pg, pd);
    }
}
