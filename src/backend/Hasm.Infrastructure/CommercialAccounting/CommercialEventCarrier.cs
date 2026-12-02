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

/// <summary>The pairing result for one document approval.</summary>
public sealed record CarrierResolution(CarrierOutcome Revenue, CarrierOutcome Tax);

/// <summary>Stable reason codes of the carrier resolver (data, not error codes; INERT: no user sees them yet, so AR/EN texts join the ca.error.* parity set in the wiring slice).</summary>
public static class CommercialEventCarrierReasons
{
    /// <summary>Existing S4b code: the document's own approval is not the declared trigger and no carrier exists yet.</summary>
    public const string TriggerUnresolved = CommercialAccountingPendingReasons.TriggerUnresolved;
    /// <summary>Existing S4a code: invoice-based revenue on a separate-mode type (issue and revenue may fall in different periods, D-322 conflict).</summary>
    public const string CogsRevenueTimingUnproven = "cogs_revenue_timing_unproven";
    /// <summary>A role and mode combination the design does not define (a delivery in direct mode).</summary>
    public const string RoleModeUnsupported = "carrier_role_mode_unsupported";
    /// <summary>A tax trigger different from the revenue trigger: the pairing of tax with revenue is not defined before S4d-7.</summary>
    public const string TaxPairingUnsupported = "carrier_tax_pairing_unsupported";
    /// <summary>Any input outside the closed sets (unknown role, mode or trigger).</summary>
    public const string InputInvalid = "carrier_input_invalid";
}

/// <summary>
/// The event-carrier (pairing) resolver (Phase 3.13 S4d-1; PROPOSED table of docs/PHASE-3.13-S4D-IMPLEMENTATION-PLAN.md section 4): a PURE function (no I/O, no clock, no state) resolving which document approval carries revenue and tax.
/// INERT: nothing calls it; S4b still reports accounting_trigger_unresolved by its own SQL. FAIL CLOSED: anything not explicitly listed is Unresolved with a stable reason.
/// Revenue: invoice+direct+1 and delivery+separate+2 carry on this document; invoice+separate+2 carries only the unbilled reconciliation; invoice+separate+1 is refused (timing unproven); invoice+direct+2 and delivery+separate+1 stay unresolved; delivery+direct is undefined.
/// Tax: trigger 0 has no event; a tax trigger equal to the revenue trigger follows the revenue outcome; a different one is refused (design silent before S4d-7).
/// </summary>
public static class CommercialEventCarrier
{
    public static CarrierResolution Resolve(CarrierDocumentRole role, CarrierFlowMode mode, int revenueTrigger, int taxTrigger)
    {
        if (!Enum.IsDefined(role) || !Enum.IsDefined(mode) || revenueTrigger is not (RecognitionTriggers.InvoiceApproval or RecognitionTriggers.DeliveryApproval)
            || taxTrigger is not (RecognitionTriggers.NoTaxRecognition or RecognitionTriggers.InvoiceApproval or RecognitionTriggers.DeliveryApproval))
            return Both(CarrierOutcome.Refuse(CommercialEventCarrierReasons.InputInvalid));

        var revenue = ResolveRevenue(role, mode, revenueTrigger);
        var tax = taxTrigger == RecognitionTriggers.NoTaxRecognition ? CarrierOutcome.Of(CarrierKind.NoEvent)
            : taxTrigger == revenueTrigger ? revenue
            : CarrierOutcome.Refuse(CommercialEventCarrierReasons.TaxPairingUnsupported);
        return new CarrierResolution(revenue, tax);
    }

    private static CarrierResolution Both(CarrierOutcome o) => new(o, o);

    private static CarrierOutcome ResolveRevenue(CarrierDocumentRole role, CarrierFlowMode mode, int trigger) => (role, mode, trigger) switch
    {
        (CarrierDocumentRole.Invoice, CarrierFlowMode.Direct, RecognitionTriggers.InvoiceApproval) => CarrierOutcome.Of(CarrierKind.ThisDocument),
        (CarrierDocumentRole.Delivery, CarrierFlowMode.Separate, RecognitionTriggers.DeliveryApproval) => CarrierOutcome.Of(CarrierKind.ThisDocument),
        (CarrierDocumentRole.Invoice, CarrierFlowMode.Separate, RecognitionTriggers.DeliveryApproval) => CarrierOutcome.Of(CarrierKind.UnbilledReconciliation),
        (CarrierDocumentRole.Invoice, CarrierFlowMode.Separate, RecognitionTriggers.InvoiceApproval) => CarrierOutcome.Refuse(CommercialEventCarrierReasons.CogsRevenueTimingUnproven),
        (CarrierDocumentRole.Invoice, CarrierFlowMode.Direct, RecognitionTriggers.DeliveryApproval) => CarrierOutcome.Refuse(CommercialEventCarrierReasons.TriggerUnresolved),
        (CarrierDocumentRole.Delivery, CarrierFlowMode.Separate, RecognitionTriggers.InvoiceApproval) => CarrierOutcome.Refuse(CommercialEventCarrierReasons.TriggerUnresolved),
        _ => CarrierOutcome.Refuse(CommercialEventCarrierReasons.RoleModeUnsupported)
    };
}
