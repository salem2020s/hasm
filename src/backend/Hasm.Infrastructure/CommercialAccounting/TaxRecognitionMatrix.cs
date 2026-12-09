using Hasm.Infrastructure.Taxes;

namespace Hasm.Infrastructure.CommercialAccounting;

/// <summary>Stable reason codes of the tax-recognition matrix (Phase 3.13 S4d0, design section B4). Data, not error codes; INERT in this slice (nothing calls the matrix, so no user can see them yet: their Arabic and English texts join the <c>ca.error.*</c> parity set in the slice that wires them).</summary>
public static class TaxRecognitionReasons
{
    /// <summary>Generic refusal: any scenario outside the closed allow-list (also the code S4a still returns for every declared tax policy).</summary>
    public const string ScenarioUnsupported = "tax_scenario_unsupported";
    /// <summary>R2: delivery-based tax with invoice-based revenue (tax before revenue).</summary>
    public const string RequiresRevenueTrigger = "tax_trigger_requires_revenue_trigger";
    /// <summary>R4: more than one distinct non-zero Standard tax code in one document.</summary>
    public const string MultipleCodesUnsupported = "tax_multiple_codes_unsupported";
    /// <summary>Compound tax (a component whose base includes earlier taxes).</summary>
    public const string CompoundUnsupported = "tax_compound_unsupported";
    /// <summary>OQ-4 (D-336): the company has no audited administrator confirmation for this trigger (absence of a confirmation is never permission).</summary>
    public const string TriggerNotConfirmed = "tax_trigger_not_confirmed";
    /// <summary>A return whose original document has no recorded tax recognition (R5 of the return row).</summary>
    public const string OriginalRecognitionMissing = "tax_original_recognition_missing";
    /// <summary>R3 (OQ-6): delivery-based tax and invoice tax differ by any amount; no tolerance, no adjustment.</summary>
    public const string ReconciliationMismatch = "tax_reconciliation_mismatch";
}

/// <summary>
/// OQ-4 (D-336), a PURE INPUT: which tax triggers the company has confirmed through an audited, administrator-made confirmation. This slice stores nothing and reads nothing: the caller of a later slice supplies it.
/// The default (<see cref="NotConfirmed"/>) confirms nothing, so every trigger is refused.
/// </summary>
public sealed record TaxTriggerConfirmation(bool InvoiceApprovalConfirmed, bool DeliveryApprovalConfirmed)
{
    public static TaxTriggerConfirmation NotConfirmed { get; } = new(false, false);
    internal bool Confirms(int trigger) => trigger switch { RecognitionTriggers.InvoiceApproval => InvoiceApprovalConfirmed, RecognitionTriggers.DeliveryApproval => DeliveryApprovalConfirmed, _ => false };
}

/// <summary>The operation of the taxed document. Only <see cref="SalesOutput"/> is in scope (purchase input tax is S4e).</summary>
public enum TaxRecognitionOperation { SalesOutput = 1, PurchaseInput = 2 }

/// <summary>One sealed tax component of a document line (values copied from the sealed snapshot; no live tax reference). <paramref name="IsCompound"/> is true when the component's base includes earlier taxes.</summary>
public sealed record TaxRecognitionComponent(Guid TaxId, string Code, TaxTreatment Treatment, decimal RatePercent, decimal Amount, bool IsCompound);

/// <summary>One sealed document line: its components and whether its price includes tax (inclusive prices are not produced today and are refused).</summary>
public sealed record TaxRecognitionLine(int LineNo, bool PriceIncludesTax, IReadOnlyList<TaxRecognitionComponent> Components);

/// <summary>The sealed tax snapshot values the document judgment needs. <paramref name="IsBaseCurrency"/> false (foreign currency) is refused in the first activation.</summary>
public sealed record TaxRecognitionSnapshot(TaxRecognitionOperation Operation, bool IsBaseCurrency, IReadOnlyList<TaxRecognitionLine> Lines);

/// <summary>The recorded tax recognition of the ORIGINAL effect of a return (the trigger that was applied, 1 or 2; 0 or a missing record means nothing was recorded).</summary>
public sealed record OriginalTaxRecognition(int Trigger);

/// <summary>A judgment: supported, or refused with a stable reason code. Never partial.</summary>
public sealed record TaxRecognitionVerdict(bool Supported, string? Reason)
{
    public static TaxRecognitionVerdict Ok { get; } = new(true, null);
    public static TaxRecognitionVerdict Refuse(string reason) => new(false, reason);
}

/// <summary>
/// The tax-recognition rule matrix (Phase 3.13 S4d0, first slice; <c>docs/PHASE-3.13-S4D0-TAX-RECOGNITION-MATRIX.md</c> B2/B4, owner answers D-336): a code-owned CLOSED table with two PURE functions (no I/O, no clock, no state).
/// Implemented as explicit guard clauses (a fail-closed if-chain), not a data table. INERT: nothing calls it; S4a still refuses every declared tax policy and its database guard is unchanged. FAIL CLOSED: anything not explicitly allowed is refused, unknown inputs included.
/// </summary>
public static class TaxRecognitionMatrix
{
    /// <summary>MAPPING level (no document): the trigger combination (R2) and the company confirmation (OQ-4). Tax trigger 0 declares no policy and is not judged here (it carries no tax). The revenue trigger is validated only when tax trigger is above 0: <c>JudgeMapping(7, 0)</c> returns Ok (validating the revenue trigger itself stays with S4a). Delivery-based tax is supported only with delivery-based revenue; invoice-based tax with either revenue trigger (R1, OQ-3).</summary>
    public static TaxRecognitionVerdict JudgeMapping(int revenueTrigger, int taxTrigger, TaxTriggerConfirmation? confirmation = null)
    {
        if (taxTrigger == RecognitionTriggers.NoTaxRecognition) return TaxRecognitionVerdict.Ok;
        if (taxTrigger is not (RecognitionTriggers.InvoiceApproval or RecognitionTriggers.DeliveryApproval)) return TaxRecognitionVerdict.Refuse(TaxRecognitionReasons.ScenarioUnsupported);
        if (revenueTrigger is not (RecognitionTriggers.InvoiceApproval or RecognitionTriggers.DeliveryApproval)) return TaxRecognitionVerdict.Refuse(TaxRecognitionReasons.ScenarioUnsupported);
        if (taxTrigger == RecognitionTriggers.DeliveryApproval && revenueTrigger != RecognitionTriggers.DeliveryApproval) return TaxRecognitionVerdict.Refuse(TaxRecognitionReasons.RequiresRevenueTrigger);
        if (!(confirmation ?? TaxTriggerConfirmation.NotConfirmed).Confirms(taxTrigger)) return TaxRecognitionVerdict.Refuse(TaxRecognitionReasons.TriggerNotConfirmed);
        return TaxRecognitionVerdict.Ok;
    }

    /// <summary>
    /// DOCUMENT level, from the sealed snapshot values only. Not a return: <paramref name="taxTrigger"/> must be 1 or 2 and confirmed (under trigger 0 a document carrying a Standard component has no approved policy and is refused; one without components, or whose components are all explicit zero-rated, exempt or not-applicable ones charging no tax, has nothing to recognise: P1-9, D-520, which supersedes D-342 item 8).
    /// Return (<paramref name="isReturn"/>): the trigger is the one recorded with the ORIGINAL effect (not re-judged, so <paramref name="taxTrigger"/> and the confirmation are ignored); a missing or empty record refuses a TAXED return, while a snapshot with no component at all (untaxed original) is accepted like an untaxed document; the snapshot elements are still judged. Zero-rated, exempt and not-applicable components (explicit categories, P1-9 D-520) are accepted under trigger 0 for a DOCUMENT when no component carries a rate or amount; for a RETURN they need the recorded original recognition, as before.
    /// R2 (delivery tax needs delivery revenue) is NOT re-judged here (no revenue trigger input): the wiring slice must call <see cref="JudgeMapping"/> at effect time as well.
    /// Judged per snapshot: sales output only, base currency, tax-exclusive prices, no compound component, treatment in the closed set, amounts consistent with the treatment (zero-rated, exempt and not-applicable carry no amount and no rate), at most one distinct non-zero Standard tax code.
    /// Cross-document consistency (one code per document TYPE, R4) is not judgeable from one snapshot and stays with the caller.
    /// </summary>
    public static TaxRecognitionVerdict JudgeDocument(int taxTrigger, TaxRecognitionSnapshot? snapshot, OriginalTaxRecognition? original = null, bool isReturn = false, TaxTriggerConfirmation? confirmation = null)
    {
        if (snapshot is null) return TaxRecognitionVerdict.Refuse(TaxRecognitionReasons.ScenarioUnsupported);
        // a snapshot with no tax component at all (an untaxed document) has nothing to recognise: the same rule for a document and for a return
        var untaxed = snapshot.Lines is { } ls && ls.All(l => l is not null && l.Components is { Count: 0 });
        // P1-9 (D-520): a missing rule is now refused upstream (no_tax_rule), so an untaxed document is an EXPLICIT one: every component is zero-rated, exempt or not applicable. Such a document charges no tax (the loop below still refuses any rate or amount on it),
        // so under tax trigger 0 it has nothing to recognise, like a document without components. Standard components under trigger 0 stay refused; returns are unchanged (an explicit-category original needs its recorded recognition).
        var explicitNoTax = !untaxed && snapshot.Lines is { } el && el.All(l => l is not null && l.Components is not null && l.Components.All(c => c is not null && c.Treatment is TaxTreatment.ZeroRated or TaxTreatment.Exempt or TaxTreatment.NotApplicable));
        if (isReturn)
        {
            if (!untaxed && (original is null || original.Trigger is not (RecognitionTriggers.InvoiceApproval or RecognitionTriggers.DeliveryApproval))) return TaxRecognitionVerdict.Refuse(TaxRecognitionReasons.OriginalRecognitionMissing);
        }
        else
        {
            if (taxTrigger is not (RecognitionTriggers.InvoiceApproval or RecognitionTriggers.DeliveryApproval) && !(taxTrigger == RecognitionTriggers.NoTaxRecognition && (untaxed || explicitNoTax)))
                return TaxRecognitionVerdict.Refuse(TaxRecognitionReasons.ScenarioUnsupported);
            if (taxTrigger != RecognitionTriggers.NoTaxRecognition && !(confirmation ?? TaxTriggerConfirmation.NotConfirmed).Confirms(taxTrigger)) return TaxRecognitionVerdict.Refuse(TaxRecognitionReasons.TriggerNotConfirmed);
        }
        if (snapshot.Operation != TaxRecognitionOperation.SalesOutput) return TaxRecognitionVerdict.Refuse(TaxRecognitionReasons.ScenarioUnsupported);
        if (!snapshot.IsBaseCurrency) return TaxRecognitionVerdict.Refuse(TaxRecognitionReasons.ScenarioUnsupported);
        if (snapshot.Lines is null) return TaxRecognitionVerdict.Refuse(TaxRecognitionReasons.ScenarioUnsupported);

        var standardIds = new HashSet<Guid>();
        var standardCodes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in snapshot.Lines)
        {
            if (line is null || line.Components is null || line.PriceIncludesTax) return TaxRecognitionVerdict.Refuse(TaxRecognitionReasons.ScenarioUnsupported);
            foreach (var c in line.Components)
            {
                if (c is null) return TaxRecognitionVerdict.Refuse(TaxRecognitionReasons.ScenarioUnsupported);
                if (c.IsCompound) return TaxRecognitionVerdict.Refuse(TaxRecognitionReasons.CompoundUnsupported);
                switch (c.Treatment)
                {
                    case TaxTreatment.Standard:
                        if (c.RatePercent < 0 || c.Amount < 0) return TaxRecognitionVerdict.Refuse(TaxRecognitionReasons.ScenarioUnsupported);
                        if (c.RatePercent > 0) { standardIds.Add(c.TaxId); standardCodes.Add(c.Code ?? string.Empty); }
                        else if (c.Amount != 0) return TaxRecognitionVerdict.Refuse(TaxRecognitionReasons.ScenarioUnsupported);
                        break;
                    case TaxTreatment.ZeroRated:
                    case TaxTreatment.Exempt:
                    case TaxTreatment.NotApplicable:
                        if (c.RatePercent != 0 || c.Amount != 0) return TaxRecognitionVerdict.Refuse(TaxRecognitionReasons.ScenarioUnsupported);
                        break;
                    default:
                        return TaxRecognitionVerdict.Refuse(TaxRecognitionReasons.ScenarioUnsupported);
                }
            }
        }
        if (standardIds.Count > 1 || standardCodes.Count > 1) return TaxRecognitionVerdict.Refuse(TaxRecognitionReasons.MultipleCodesUnsupported);
        return TaxRecognitionVerdict.Ok;
    }

    /// <summary>R3 / OQ-6 (D-336, no tolerance, no adjustment): under delivery-based tax the tax recognised at delivery must EQUAL the tax sealed on the invoice; any difference (one minor unit included) is refused so nothing is posted; an equal amount posts no tax again (the caller posts nothing more). Negative amounts are refused.</summary>
    public static TaxRecognitionVerdict JudgeReconciliation(decimal recognisedAtDelivery, decimal invoiceTax) =>
        recognisedAtDelivery >= 0 && invoiceTax >= 0 && recognisedAtDelivery == invoiceTax ? TaxRecognitionVerdict.Ok : TaxRecognitionVerdict.Refuse(TaxRecognitionReasons.ReconciliationMismatch);
}
