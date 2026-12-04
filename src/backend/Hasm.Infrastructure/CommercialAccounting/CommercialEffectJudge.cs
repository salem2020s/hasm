using Hasm.Infrastructure.Commercial;

namespace Hasm.Infrastructure.CommercialAccounting;

/// <summary>The three kinds of effect-time judgment: nothing wrong (the seam may continue), unresolved (nothing posts, the document stays pending, the approval is NOT aborted) or refused (the approval is aborted).</summary>
public enum EffectJudgmentKind { Ok = 1, Pending = 2, Refused = 3 }

/// <summary>
/// Stable reason codes of the effect-time judge (Phase 3.13 S4d-3). Data, not error codes; the REFUSALS have AR/EN texts under <c>ca.error.*</c>; the pending codes are S4b-style states (their display belongs to the slice that wires the screens; the tax codes already have texts).
/// This class is the SINGLE definition of <see cref="CogsRevenueTimingUnproven"/> and of the two COGS equality codes of S4a.
/// </summary>
public static class CommercialEffectReasons
{
    /// <summary>REFUSED per document (aborts the approval inside the seam): a separate-mode invoice on invoice-based revenue, where issue and revenue may fall in different periods (D-322 conflict, plan section 4 row (1,1)), until S4d3-3/-5. Never judged at mapping approval (the mode is known only on the document).</summary>
    public const string CogsRevenueTimingUnproven = "cogs_revenue_timing_unproven";
    /// <summary>REFUSED: the mapping declares a COGS account but no inventory accounting version exists, so the issue counter account is unknown (same code and notion as S4a).</summary>
    public const string CogsIssueCounterUnknown = "cogs_issue_counter_unknown";
    /// <summary>REFUSED: the mapping's COGS account differs from the issue counter account of the LATEST inventory accounting version (same code and notion as S4a; at effect time this catches an inventory version changed after the mapping was approved).</summary>
    public const string CogsClearingNotSupported = "cogs_clearing_not_supported";
    /// <summary>REFUSED (plan Q6, S4d-4): a direct-mode invoice on invoice-based revenue carries a discount (a discount percent above zero on any line) while its mapping line uses the GROSS presentation without a discount account, so the discount could not be posted as a contra-revenue amount. A configuration error found at effect time; the net presentation is allowed and untouched. Distinct from the S4b pending code <c>accounting_configuration_missing</c> (the refusal and pending sets never overlap).</summary>
    public const string DiscountAccountMissing = "accounting_discount_account_missing";
    /// <summary>REFUSED: the judge input is malformed (null input, unknown role, mode or trigger). Never a legitimate pending state.</summary>
    public const string InputInvalid = CommercialEventCarrierReasons.InputInvalid;

    /// <summary>PENDING (nothing posts, the approval is NOT aborted): the carrier resolved a delivery-based shape that is not judged yet. Since S4d-5 the DELIVERY event of a symmetric pair is judged (Q1, Q9, Q10 are owner-approved, D-350); this code now covers the INVOICE side of a separate pair (the unbilled reconciliation, Q1), disabled until S4d-6 (it needs the recognised-amount record and the cancel guard, which need a migration approval). Fail closed: a resolved carrier is NOT permission to post. A neutral name chosen in D-347.</summary>
    public const string DeliveryRevenueDisabled = "accounting_delivery_revenue_disabled";

    /// <summary>The refusal codes this judge can return (closed list, used by the tests and the AR/EN parity set): ONLY true aborts (plan Q12 and S4d3 C4: timing, COGS equality) and malformed input. Tax codes are never refusals here (plan Q7).</summary>
    public static IReadOnlyList<string> Refusals { get; } = [CogsRevenueTimingUnproven, CogsIssueCounterUnknown, CogsClearingNotSupported, DiscountAccountMissing, InputInvalid];

    /// <summary>The pending codes this judge can return: the carrier's unresolved reasons other than timing and invalid input, the delivery-revenue-disabled code, and every code of the tax matrix (plan Q7, S4d0: the document stays pending with the matrix reason).</summary>
    public static IReadOnlyList<string> Pendings { get; } =
    [
        CommercialEventCarrierReasons.TriggerUnresolved, CommercialEventCarrierReasons.ConfigurationMissing,
        CommercialEventCarrierReasons.RoleModeUnsupported, CommercialEventCarrierReasons.TaxCarrierUnresolved, DeliveryRevenueDisabled,
        TaxRecognitionReasons.ScenarioUnsupported, TaxRecognitionReasons.RequiresRevenueTrigger, TaxRecognitionReasons.MultipleCodesUnsupported,
        TaxRecognitionReasons.CompoundUnsupported, TaxRecognitionReasons.TriggerNotConfirmed, TaxRecognitionReasons.OriginalRecognitionMissing,
    ];
}

/// <summary>The latest inventory accounting version as the judge needs it, READ by the caller at effect time: whether any version exists and its issue counter account (null when the version has none).</summary>
public sealed record InventoryIssueCounterState(bool VersionExists, Guid? IssueCounterAccountId);

/// <summary>
/// Everything the effect-time judge needs for ONE document, all supplied by the caller (nothing is read here): the document's role and MODE (known only on the document), the EFFECTIVE mapping line of this document's type and of the paired type
/// (null when absent), the latest issue counter, the sealed tax snapshot, the original-effect tax record (carried for the matrix contract; ignored for a non-return) and the OQ-4 confirmation (default: nothing confirmed).
/// <c>ReconciliationEnabled</c> (S4d-6d, default FALSE, fail closed) lifts <c>accounting_delivery_revenue_disabled</c> for the INVOICE side of a symmetric separate pair ONLY (the unbilled reconciliation); it is set by exactly one caller, the reconciliation effect, which a test composition alone constructs with the flag on (production registers no accounting effect until S4d-8).
/// </summary>
public sealed record EffectJudgeInput(CarrierDocumentRole Role, CarrierFlowMode Mode, MappingLineView? ThisLine, MappingLineView? PairedLine, InventoryIssueCounterState IssueCounter,
    TaxRecognitionSnapshot? TaxSnapshot, OriginalTaxRecognition? OriginalTaxRecognition = null, TaxTriggerConfirmation? Confirmation = null, bool DocumentHasDiscount = false,
    bool ReconciliationEnabled = false);

/// <summary>The combined judgment: its kind, a stable reason (null only for Ok) and the resolved event carrier (null only when the input itself was null).</summary>
public sealed record EffectJudgment(EffectJudgmentKind Kind, string? Reason, CarrierResolution? Carrier)
{
    public bool IsOk => Kind == EffectJudgmentKind.Ok;
    public bool IsPending => Kind == EffectJudgmentKind.Pending;
    public bool IsRefused => Kind == EffectJudgmentKind.Refused;
    internal static EffectJudgment Refuse(string reason, CarrierResolution? carrier) => new(EffectJudgmentKind.Refused, reason, carrier);
    internal static EffectJudgment Pend(string reason, CarrierResolution carrier) => new(EffectJudgmentKind.Pending, reason, carrier);
}

/// <summary>
/// The effect-time judge (Phase 3.13 S4d-3; docs/PHASE-3.13-S4D-IMPLEMENTATION-PLAN.md section 3): PURE library code (no I/O, no clock, no state). <see cref="Judge"/> and <see cref="EffectiveLine"/> are UNWIRED: they are called only from the registered <c>ICommercialAccountingEffect</c> seam (S4d-4), never from SubmitAsync, ApproveAsync or the mapping service; the mapping service calls ONLY <see cref="JudgeCogsEquality"/> (the shared definition).
/// FAIL CLOSED: anything not explicitly Ok is Pending or Refused. Refused (aborts the approval) is reserved for true aborts: (1) malformed input, (2) the COGS equality (S4a notion, reused; S4d3 C4), (3) <c>cogs_revenue_timing_unproven</c> (carrier: separate-mode invoice, both types on invoice-based revenue), (4) <c>accounting_discount_account_missing</c> (plan Q6: a discount on a direct invoice whose mapping is gross without a discount account), reported in that order. Everything else is Pending with its reason (plan Q7, Q12: nothing posts, the approval continues, S4b blocks the close), in this order: the carrier's unresolved revenue reason; <c>accounting_delivery_revenue_disabled</c> for the invoice side of a separate pair (reconciliation, S4d-6); the first refusal of <see cref="TaxRecognitionMatrix.JudgeMapping"/>, then of <see cref="TaxRecognitionMatrix.JudgeDocument"/> (their codes, as pending); the carrier's tax reason (every tax trigger above 0 stays unresolved until S4d-7 even when the matrix allows it).
/// Ok only for a direct-mode invoice on invoice-based revenue with no tax (S4d-4) and, since S4d-5, for a delivery of a symmetric separate pair with no tax (its posting needs the cumulative recognised state, which the effect still cannot derive without a migration, so the effect keeps such a delivery Pending).
/// Since S4d-6d it is also Ok for the INVOICE side of a symmetric separate pair (the unbilled reconciliation) with no tax, but ONLY when <c>EffectJudgeInput.ReconciliationEnabled</c> is set (default false: still Pending <c>accounting_delivery_revenue_disabled</c>).
/// </summary>
public static class CommercialEffectJudge
{
    /// <summary>The ONE definition of the COGS equality (D-325), shared with the S4a mapping service: null when the line declares no COGS account or the account equals the latest issue counter account; otherwise the stable code.</summary>
    public static string? JudgeCogsEquality(Guid? cogsAccountId, bool inventoryVersionExists, Guid? issueCounterAccountId)
    {
        if (cogsAccountId is null) return null;
        if (!inventoryVersionExists) return CommercialEffectReasons.CogsIssueCounterUnknown;
        return issueCounterAccountId == cogsAccountId ? null : CommercialEffectReasons.CogsClearingNotSupported;
    }

    /// <summary>The effective mapping line of a document type (D-325: the highest approved version; null when there is none, the version has no line for the type, or two versions share the highest number, which is ambiguous and never guessed).</summary>
    public static MappingLineView? EffectiveLine(IEnumerable<MappingVersionView>? approvedVersions, string? docType)
    {
        if (approvedVersions is null || docType is null) return null;
        var all = approvedVersions.Where(v => v is not null).ToList();
        if (all.Count == 0) return null;
        var top = all.Max(v => v.Version);
        var winners = all.Where(v => v.Version == top).ToList();
        if (winners.Count != 1 || winners[0].Lines is null) return null;
        var matches = winners[0].Lines.Where(l => l is not null && string.Equals(l.DocType, docType, StringComparison.Ordinal)).Take(2).ToList();
        return matches.Count == 1 ? matches[0] : null;
    }

    public static EffectJudgment Judge(EffectJudgeInput? input)
    {
        if (input is null || input.IssueCounter is null) return EffectJudgment.Refuse(CommercialEffectReasons.InputInvalid, null);
        var carrier = CommercialEventCarrier.Resolve(Line(input.ThisLine), Line(input.PairedLine), input.Role, input.Mode);
        if (carrier.Revenue.Reason == CommercialEffectReasons.InputInvalid) return EffectJudgment.Refuse(CommercialEffectReasons.InputInvalid, carrier);

        if (input.ThisLine is { } line)
        {
            if (JudgeCogsEquality(line.CogsAccountId, input.IssueCounter.VersionExists, input.IssueCounter.IssueCounterAccountId) is { } cogs) return EffectJudgment.Refuse(cogs, carrier);
        }
        if (carrier.Revenue.Reason == CommercialEffectReasons.CogsRevenueTimingUnproven) return EffectJudgment.Refuse(CommercialEffectReasons.CogsRevenueTimingUnproven, carrier);
        // plan Q6 (S4d-4): the one configuration refusal of the posting shape, judged before any pending (refused beats pending); only for the shape that would post (a direct-mode invoice carrying revenue)
        if (input.DocumentHasDiscount && carrier.Revenue.Kind == CarrierKind.ThisDocument && input.Role == CarrierDocumentRole.Invoice && input.Mode == CarrierFlowMode.Direct
            && input.ThisLine is { DiscountPresentation: RecognitionTriggers.GrossWithDiscountAccount, DiscountAccountId: null }) return EffectJudgment.Refuse(CommercialEffectReasons.DiscountAccountMissing, carrier);
        if (!carrier.Revenue.IsResolved) return EffectJudgment.Pend(carrier.Revenue.Reason!, carrier);
        var directInvoice = carrier.Revenue.Kind == CarrierKind.ThisDocument && input.Role == CarrierDocumentRole.Invoice && input.Mode == CarrierFlowMode.Direct;
        // S4d-5 (D-350 Q9/Q10): the DELIVERY event of a symmetric (2,2) pair is judged like the direct invoice; the INVOICE side of a separate pair (the unbilled reconciliation, Q1) stays Pending/disabled until S4d-6
        var delivery = carrier.Revenue.Kind == CarrierKind.ThisDocument && input.Role == CarrierDocumentRole.Delivery && input.Mode == CarrierFlowMode.Separate;
        // S4d-6d: the invoice side of the pair (the unbilled reconciliation) is judged only when the caller says so (default false: still Pending/disabled)
        var reconciliation = input.ReconciliationEnabled && carrier.Revenue.Kind == CarrierKind.UnbilledReconciliation && input.Role == CarrierDocumentRole.Invoice && input.Mode == CarrierFlowMode.Separate;
        if (!directInvoice && !delivery && !reconciliation) return EffectJudgment.Pend(CommercialEffectReasons.DeliveryRevenueDisabled, carrier);
        // Q10: the delivery type supplies the unbilled receivable account, the paired INVOICE type the receivable account; both must exist (S4a requires them; a legacy or inconsistent line fails closed)
        // plan Q6 for a delivery: a discount that a gross mapping cannot post (no discount account) is a deliberate divergence from plan Q6 (D-353): Pending, not a refusal; the delivery stays Pending with the configuration code (the planner would refuse it the same way)
        if (delivery && input.DocumentHasDiscount && input.ThisLine is { DiscountPresentation: RecognitionTriggers.GrossWithDiscountAccount, DiscountAccountId: null }) return EffectJudgment.Pend(CommercialEventCarrierReasons.ConfigurationMissing, carrier);
        if (delivery && (input.ThisLine?.UnbilledReceivableAccountId is null || input.ThisLine.UnbilledReceivableAccountId == Guid.Empty || input.PairedLine is null || input.PairedLine.ReceivableAccountId == Guid.Empty))
            return EffectJudgment.Pend(CommercialEventCarrierReasons.ConfigurationMissing, carrier);
        // Q10 for the reconciliation: the invoice type supplies the receivable account (checked against the one recorded at delivery by the planner), the paired DELIVERY type the unbilled account (compared with the recorded one); both must exist
        if (reconciliation && (input.ThisLine is null || input.ThisLine.ReceivableAccountId == Guid.Empty || input.PairedLine?.UnbilledReceivableAccountId is null || input.PairedLine.UnbilledReceivableAccountId == Guid.Empty))
            return EffectJudgment.Pend(CommercialEventCarrierReasons.ConfigurationMissing, carrier);
        if (input.ThisLine is { } l2)
        {
            var mapping = TaxRecognitionMatrix.JudgeMapping(l2.RevenueTrigger, l2.TaxTrigger, input.Confirmation);
            if (!mapping.Supported) return EffectJudgment.Pend(mapping.Reason!, carrier);
            var document = TaxRecognitionMatrix.JudgeDocument(l2.TaxTrigger, input.TaxSnapshot, input.OriginalTaxRecognition, isReturn: false, input.Confirmation);
            if (!document.Supported) return EffectJudgment.Pend(document.Reason!, carrier);
        }
        if (!carrier.Tax.IsResolved) return EffectJudgment.Pend(carrier.Tax.Reason!, carrier);
        return new EffectJudgment(EffectJudgmentKind.Ok, null, carrier);
    }

    private static CarrierLine? Line(MappingLineView? l) => l is null ? null : new CarrierLine(l.RevenueTrigger, l.TaxTrigger);
}
