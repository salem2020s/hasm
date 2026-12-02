namespace Hasm.Infrastructure.CommercialAccounting;

/// <summary>The physical role of the document whose approval is being judged (the registry's executing roles: 1 invoice, 2 delivery).</summary>
public enum CarrierDocumentRole { Invoice = 1, Delivery = 2 }

/// <summary>The flow mode of the document type: direct (the invoice itself issues the goods) or separate (a delivery issues, the invoice bills).</summary>
public enum CarrierFlowMode { Direct = 1, Separate = 2 }

/// <summary>What the document's own approval carries for one event (revenue or tax).</summary>
public enum CarrierKind
{
    /// <summary>Not resolved: see the reason code. Fail closed (the document stays pending, never silently judged).</summary>
    Unresolved = 0,
    /// <summary>This document's approval carries the event.</summary>
    ThisDocument = 1,
    /// <summary>This (invoice) approval carries only the reconciliation against what the delivery already recognised (no new revenue/tax; S4d-6).</summary>
    UnbilledReconciliation = 2,
    /// <summary>No event of this kind exists for the document (tax trigger 0: no tax recognition).</summary>
    NoEvent = 3
}

/// <summary>One resolved event: the kind and, when <see cref="CarrierKind.Unresolved"/>, a stable reason code.</summary>
public sealed record CarrierOutcome(CarrierKind Kind, string? Reason)
{
    public bool IsResolved => Kind != CarrierKind.Unresolved;
    internal static CarrierOutcome Of(CarrierKind kind) => new(kind, null);
    internal static CarrierOutcome Refuse(string reason) => new(CarrierKind.Unresolved, reason);
}

/// <summary>One document type's line as the resolver needs it (D-325 maps per document TYPE): that type's own revenue trigger (1 invoice approval, 2 delivery approval) and tax trigger (0, 1, 2).</summary>
public sealed record CarrierLine(int RevenueTrigger, int TaxTrigger);

/// <summary>The pairing result for one document approval.</summary>
public sealed record CarrierResolution(CarrierOutcome Revenue, CarrierOutcome Tax);

/// <summary>Stable reason codes of the carrier resolver (data, not error codes; INERT: no user sees them yet, so AR/EN texts join the ca.error.* parity set in the wiring slice).</summary>
public static class CommercialEventCarrierReasons
{
    /// <summary>Existing S4b code: pending, blocks close. The pair is asymmetric, or no carrier exists (for example an invoice in direct mode with delivery-based revenue; a delivery whose paired invoice would carry timing-unproven revenue).</summary>
    public const string TriggerUnresolved = CommercialAccountingPendingReasons.TriggerUnresolved;
    /// <summary>Existing S4b code: pending. This type has no line, or the paired type has no line in separate mode.</summary>
    public const string ConfigurationMissing = CommercialAccountingPendingReasons.ConfigurationMissing;
    /// <summary>Named in the design documents only (no definition in src yet; S4d-3 must re-point this to the single definition). Unlike the others it means REFUSED, not pending: it aborts the approval of a document, the plan's invoice-based separate-mode pair (1,1) until S4d3-3/-5.</summary>
    public const string CogsRevenueTimingUnproven = "cogs_revenue_timing_unproven";
    /// <summary>A role and mode combination the design does not define (a delivery in direct mode).</summary>
    public const string RoleModeUnsupported = "accounting_carrier_role_mode_unsupported";
    /// <summary>Tax carrier not resolved before S4d-7: every tax trigger above 0 (the matrix judgment, R1/R2, stays with the tax-recognition matrix); also a paired type with a different tax trigger in separate mode. Neutral: not an accounting rule.</summary>
    public const string TaxCarrierUnresolved = "accounting_tax_carrier_unresolved";
    /// <summary>Any input outside the closed sets (unknown role, mode or trigger).</summary>
    public const string InputInvalid = "accounting_carrier_input_invalid";
}

/// <summary>
/// The event-carrier (pairing) resolver (Phase 3.13 S4d-1; final table of docs/PHASE-3.13-S4D-IMPLEMENTATION-PLAN.md section 4): a PURE function (no I/O, no clock, no state).
/// Inputs are per TYPE: this document's type line and the paired type's line (invoice type for a delivery, delivery type for an invoice; null when absent). INERT: nothing calls it. FAIL CLOSED: anything not explicitly listed is Unresolved with a stable reason.
/// Revenue, separate: the pair is symmetric only when both lines declare the same trigger; (2,2): the delivery carries revenue and the invoice only the unbilled reconciliation; invoice (1,1): refused (timing unproven); delivery (1,1): unresolved; any asymmetric pair: unresolved (double revenue risk, D-322).
/// Revenue, direct: only the invoice exists, so the paired line is ignored (a both-mode company may hold invoice trigger 1 beside delivery trigger 2): trigger 1 carries, trigger 2 is unresolved; a delivery in direct mode is undefined.
/// Tax: trigger 0 has no event (separate mode: only if the paired type also has 0); every tax trigger above 0 is Unresolved (S4d-7); tax never changes the carrier of revenue (the tax-recognition matrix judges R1/R2 elsewhere).
/// </summary>
public static class CommercialEventCarrier
{
    public static CarrierResolution Resolve(CarrierLine? thisLine, CarrierLine? pairedLine, CarrierDocumentRole role, CarrierFlowMode mode)
    {
        if (!Enum.IsDefined(role) || !Enum.IsDefined(mode) || (thisLine is not null && !Valid(thisLine)) || (pairedLine is not null && !Valid(pairedLine)))
            return Both(CarrierOutcome.Refuse(CommercialEventCarrierReasons.InputInvalid));
        if (thisLine is null) return Both(CarrierOutcome.Refuse(CommercialEventCarrierReasons.ConfigurationMissing));

        var revenue = ResolveRevenue(role, mode, thisLine.RevenueTrigger, pairedLine?.RevenueTrigger);
        var asymmetricTax = mode == CarrierFlowMode.Separate && pairedLine is not null && pairedLine.TaxTrigger != thisLine.TaxTrigger;
        var tax = asymmetricTax || thisLine.TaxTrigger != RecognitionTriggers.NoTaxRecognition
            ? CarrierOutcome.Refuse(CommercialEventCarrierReasons.TaxCarrierUnresolved)
            : CarrierOutcome.Of(CarrierKind.NoEvent);
        return new CarrierResolution(revenue, tax);
    }

    private static bool Valid(CarrierLine l) => l.RevenueTrigger is RecognitionTriggers.InvoiceApproval or RecognitionTriggers.DeliveryApproval
        && l.TaxTrigger is RecognitionTriggers.NoTaxRecognition or RecognitionTriggers.InvoiceApproval or RecognitionTriggers.DeliveryApproval;

    private static CarrierResolution Both(CarrierOutcome o) => new(o, o);

    private static CarrierOutcome ResolveRevenue(CarrierDocumentRole role, CarrierFlowMode mode, int t, int? pair)
    {
        const int Inv = RecognitionTriggers.InvoiceApproval;
        if (mode == CarrierFlowMode.Direct)
        {
            if (role != CarrierDocumentRole.Invoice) return CarrierOutcome.Refuse(CommercialEventCarrierReasons.RoleModeUnsupported);
            return t == Inv ? CarrierOutcome.Of(CarrierKind.ThisDocument) : CarrierOutcome.Refuse(CommercialEventCarrierReasons.TriggerUnresolved);
        }
        if (pair is null) return CarrierOutcome.Refuse(CommercialEventCarrierReasons.ConfigurationMissing);
        if (t != pair) return CarrierOutcome.Refuse(CommercialEventCarrierReasons.TriggerUnresolved);
        if (t == Inv) return role == CarrierDocumentRole.Invoice ? CarrierOutcome.Refuse(CommercialEventCarrierReasons.CogsRevenueTimingUnproven) : CarrierOutcome.Refuse(CommercialEventCarrierReasons.TriggerUnresolved);
        return role == CarrierDocumentRole.Delivery ? CarrierOutcome.Of(CarrierKind.ThisDocument) : CarrierOutcome.Of(CarrierKind.UnbilledReconciliation);
    }
}
