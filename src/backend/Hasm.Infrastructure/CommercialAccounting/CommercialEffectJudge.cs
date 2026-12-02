using Hasm.Infrastructure.Commercial;

namespace Hasm.Infrastructure.CommercialAccounting;

/// <summary>The three kinds of effect-time judgment: nothing wrong (the seam may continue), unresolved (nothing posts, the document stays pending, the approval is NOT aborted) or refused (the approval is aborted).</summary>
public enum EffectJudgmentKind { Ok = 1, Pending = 2, Refused = 3 }

/// <summary>
/// Stable reason codes of the effect-time judge (Phase 3.13 S4d-3). Data, not error codes; the REFUSALS are the ones a user can see (AR/EN texts under <c>ca.error.*</c>), the pending codes are S4b-style states (their display belongs to the slice that wires the screens).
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
    /// <summary>REFUSED: the judge input is malformed (null input, unknown role, mode or trigger). Never a legitimate pending state.</summary>
    public const string InputInvalid = CommercialEventCarrierReasons.InputInvalid;

    /// <summary>The refusal codes this judge can return, the tax codes included (closed list, used by the tests and the AR/EN parity set).</summary>
    public static IReadOnlyList<string> Refusals { get; } =
    [
        CogsRevenueTimingUnproven, CogsIssueCounterUnknown, CogsClearingNotSupported, InputInvalid,
        TaxRecognitionReasons.ScenarioUnsupported, TaxRecognitionReasons.RequiresRevenueTrigger, TaxRecognitionReasons.MultipleCodesUnsupported,
        TaxRecognitionReasons.CompoundUnsupported, TaxRecognitionReasons.TriggerNotConfirmed, TaxRecognitionReasons.OriginalRecognitionMissing,
    ];

    /// <summary>The pending (unresolved) codes this judge can return (the carrier's unresolved reasons other than timing and invalid input).</summary>
    public static IReadOnlyList<string> Pendings { get; } =
    [
        CommercialEventCarrierReasons.TriggerUnresolved, CommercialEventCarrierReasons.ConfigurationMissing,
        CommercialEventCarrierReasons.RoleModeUnsupported, CommercialEventCarrierReasons.TaxCarrierUnresolved,
    ];
}

/// <summary>The latest inventory accounting version as the judge needs it, READ by the caller at effect time: whether any version exists and its issue counter account (null when the version has none).</summary>
public sealed record InventoryIssueCounterState(bool VersionExists, Guid? IssueCounterAccountId);

/// <summary>
/// Everything the effect-time judge needs for ONE document, all supplied by the caller (nothing is read here): the document's role and MODE (known only on the document), the EFFECTIVE mapping line of this document's type and of the paired type
/// (null when absent), the latest issue counter, the sealed tax snapshot, the original-effect tax record (carried for the matrix contract; ignored for a non-return) and the OQ-4 confirmation (default: nothing confirmed).
/// </summary>
public sealed record EffectJudgeInput(CarrierDocumentRole Role, CarrierFlowMode Mode, MappingLineView? ThisLine, MappingLineView? PairedLine, InventoryIssueCounterState IssueCounter,
    TaxRecognitionSnapshot? TaxSnapshot, OriginalTaxRecognition? OriginalTaxRecognition = null, TaxTriggerConfirmation? Confirmation = null);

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
/// The effect-time judge (Phase 3.13 S4d-3; docs/PHASE-3.13-S4D-IMPLEMENTATION-PLAN.md section 3): PURE library code (no I/O, no clock, no state), UNWIRED: it is called only from the registered <c>ICommercialAccountingEffect</c> seam (S4d-4), never from
/// SubmitAsync, ApproveAsync or the mapping service. FAIL CLOSED: anything not explicitly Ok is Pending or Refused. Precedence: Refused beats Pending beats Ok; among refusals the FIRST in this order is reported (deterministic):
/// (1) malformed input, (2) the COGS account equals the latest issue counter (S4a notion, reused), (3) <c>cogs_revenue_timing_unproven</c> (from the carrier: separate-mode invoice, both types on invoice-based revenue), (4) <see cref="TaxRecognitionMatrix.JudgeMapping"/>, (5) <see cref="TaxRecognitionMatrix.JudgeDocument"/>.
/// Pending (nothing posts, the approval continues): the carrier's other unresolved reasons for revenue, then for tax (every tax trigger above 0 stays unresolved until S4d-7 even when the matrix allows it). Ok only when the revenue and tax carriers are both resolved.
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
        return winners[0].Lines.SingleOrDefault(l => l is not null && string.Equals(l.DocType, docType, StringComparison.Ordinal));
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
        if (input.ThisLine is { } l2)
        {
            var mapping = TaxRecognitionMatrix.JudgeMapping(l2.RevenueTrigger, l2.TaxTrigger, input.Confirmation);
            if (!mapping.Supported) return EffectJudgment.Refuse(mapping.Reason!, carrier);
            var document = TaxRecognitionMatrix.JudgeDocument(l2.TaxTrigger, input.TaxSnapshot, input.OriginalTaxRecognition, isReturn: false, input.Confirmation);
            if (!document.Supported) return EffectJudgment.Refuse(document.Reason!, carrier);
        }

        if (!carrier.Revenue.IsResolved) return EffectJudgment.Pend(carrier.Revenue.Reason!, carrier);
        if (!carrier.Tax.IsResolved) return EffectJudgment.Pend(carrier.Tax.Reason!, carrier);
        return new EffectJudgment(EffectJudgmentKind.Ok, null, carrier);
    }

    private static CarrierLine? Line(MappingLineView? l) => l is null ? null : new CarrierLine(l.RevenueTrigger, l.TaxTrigger);
}
