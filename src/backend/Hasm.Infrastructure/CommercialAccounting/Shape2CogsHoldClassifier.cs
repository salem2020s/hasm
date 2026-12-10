namespace Hasm.Infrastructure.CommercialAccounting;

/// <summary>Phase 3.13 O2-1 (docs/PHASE-3.13-SHAPE2-O2-DESIGN.md sections 3.2, 3.3, 8; owner direction D-548). The stable codes the shape-2 classifier introduces. Data, not error codes of an endpoint yet: the refusals have AR/EN texts under <c>ca.error.*</c>; the pending-only codes get their display with the slices that wire the screens (O2-5, O2-8), like the S4b codes. Exact strings are team names under D-048, fixed here and pinned by the table test.</summary>
public static class Shape2ClassificationCodes
{
    /// <summary>REFUSED (row 9): the outcome code is not in the hold-or-run table; never a silent hold and never a silent run.</summary>
    public const string HoldUnclassified = "accounting_cogs_hold_unclassified";
    /// <summary>REFUSED (3.3, review M-2): a kind-2 link with non-zero quantity cannot be resolved to its stock issue.</summary>
    public const string LinkIssueUnresolved = "cogs_link_issue_unresolved";
    /// <summary>REFUSED at approval (P-SOD, D-553): the approver recorded the control evidence.</summary>
    public const string AttestorNotIndependent = "accounting_attestor_not_independent";
    /// <summary>REFUSED at recovery, no write (P-SOD, D-553): the recovering actor recorded the control evidence.</summary>
    public const string RecoveryAttestorConflict = "recovery_attestor_conflict";
    /// <summary>REFUSED (row 6, O4, D-549): the evidence record states no right-to-consideration classification.</summary>
    public const string RightClassificationRequired = "accounting_right_classification_required";
    /// <summary>Row 12: p(ck) is not Open although p(ck) is not earlier than p(i). A REFUSAL at approval (defence in depth), HOLD at recovery.</summary>
    public const string ControlPeriodClosed = "accounting_control_period_closed";
    /// <summary>Row 4a (recovery only, pending): evidence recorded later with ck after the invoice date.</summary>
    public const string ControlAfterInvoice = "accounting_control_after_invoice";
    /// <summary>Row 10 (pending): evidence missing, voided or inconsistent for a linked delivery.</summary>
    public const string ControlEvidenceMissing = "accounting_control_evidence_missing";
    /// <summary>Row 11 (pending, QE-3 = no): p(ck) earlier than p(i).</summary>
    public const string ControlDateCrossPeriod = "accounting_control_date_cross_period";
    /// <summary>Row 13 (pending, QE-5 phase 1): two or more distinct control dates.</summary>
    public const string ControlDateSplit = "accounting_control_date_split";
    /// <summary>Row 14 (pending): the right to consideration is conditional.</summary>
    public const string ContractAssetUnsupported = "accounting_contract_asset_unsupported";
    /// <summary>Row 15 (pending): partial invoice over a delivery line, cumulative amounts not derivable.</summary>
    public const string PartialInvoiceUnsupported = "accounting_partial_invoice_unsupported";
    // Copies of the revenue planner's refusal codes (rows 16-20). The planner is kept unreferenced by other production files (its inertness test), so the values are repeated here and a unit test pins them equal to the planner's refusal class.
    public const string TaxNotSupported = "accounting_tax_not_supported";
    public const string CurrencyNotSupported = "accounting_currency_not_supported";
    public const string ConfigurationInvalid = "accounting_configuration_invalid";
    public const string EventExceedsDocument = "accounting_event_exceeds_document";
    public const string EventEmpty = "accounting_event_empty";
    public const string ResidualNegative = "accounting_residual_negative";
    /// <summary>Row 22 (pending-class input, future): outcome 2 once M-3 exists. Not produced by any effect today.</summary>
    public const string ZeroValueRecorded = "accounting_zero_value_recorded";
}

/// <summary>The rows of the 3.2 table that are REFUSALS, in table order (the lowest row is the code shown). The numbers are the design rows; 10 and 11 are the O2-1 placement of the link-unresolved and evidence-SoD refusals (no design row; they come after the as-built rows).</summary>
public enum Shape2RefusalRow
{
    /// <summary>Row 1. Carries the as-built code.</summary>
    NoExecutingDelivery = 1,
    /// <summary>Row 2, <see cref="CogsClearingRefusals.InvoiceExceedsUnrecognised"/>.</summary>
    InvoiceExceedsUnrecognised = 2,
    /// <summary>Row 3 (exclusivity guard). Carries the as-built code.</summary>
    ExclusivityGuard = 3,
    /// <summary>Row 4, <see cref="CogsEffectJudgeRefusals.RevenueBeforeIssue"/>: ck before the issue date; at approval also the invoice date before ck.</summary>
    RevenueBeforeIssue = 4,
    /// <summary>Row 5 (invoice period Soft or Final Closed). Carries the as-built code.</summary>
    InvoicePeriodClosed = 5,
    /// <summary>Row 6, <see cref="Shape2ClassificationCodes.RightClassificationRequired"/>.</summary>
    RightClassificationMissing = 6,
    /// <summary>Row 7, <see cref="CommercialAccountingEffectCodes.AmountOutOfRange"/>.</summary>
    AmountOutOfRange = 7,
    /// <summary>Row 8: effect-time judge refusal or journal service abort. Carries the as-built code.</summary>
    EffectRefusal = 8,
    /// <summary>3.3 row 96, <see cref="Shape2ClassificationCodes.LinkIssueUnresolved"/>.</summary>
    LinkIssueUnresolved = 10,
    /// <summary>P-SOD: the actor recorded the evidence. The code depends on the mode.</summary>
    AttestorConflict = 11,
}

/// <summary>One refusal condition that hit. <see cref="Code"/> is REQUIRED for rows 1, 3, 5 and 8 (the as-built code is carried through) and ignored for the other rows (their code is fixed).</summary>
public sealed record Shape2RefusalHit(Shape2RefusalRow Row, string? Code = null);

public enum Shape2Mode { Approval = 1, Recovery = 2 }

/// <summary>The complete set of facts evaluated for one invoice (3.2 steps 1 and 2): every refusal that hit, EVERY failing pending code (never only the first), and whether the cost planner or legacy lines require no reclass journal (3.3 rows 97 and 98).</summary>
public sealed record Shape2Facts(Shape2Mode Mode, IReadOnlyCollection<Shape2RefusalHit> Refusals, IReadOnlyCollection<string> PendingCodes, bool ReclassNotRequired = false);

public enum Shape2OutcomeKind { Refused = 1, Hold = 2, Proceed = 3 }

public enum Shape2RevenueAction { None = 0, PostAtControlDate = 1 }
public enum Shape2ReclassAction { None = 0, RunAtControlDate = 1 }

/// <summary>The decision. <see cref="Code"/> is the refusal code (Refused) or the reason SHOWN to the user (Hold), null for Proceed. <see cref="Failing"/> is the full failing set in table order (Hold). <see cref="ShownIsDateReason"/> tells the recovery path and the close-blocker range whether the shown reason is a date reason (3.2).</summary>
public sealed record Shape2Decision(Shape2OutcomeKind Kind, string? Code, IReadOnlyList<string> Failing, bool ShownIsDateReason, Shape2RevenueAction Revenue, Shape2ReclassAction Reclass, bool ZeroValueRevenue)
{
    internal static Shape2Decision Refuse(string code) => new(Shape2OutcomeKind.Refused, code, [], false, Shape2RevenueAction.None, Shape2ReclassAction.None, false);
}

/// <summary>
/// The PURE shape-2 hold-or-run classifier of the O2 design (slice O2-1, INERT: nothing calls it before O2-4). It never reads a database and never writes. The decision follows the COMPLETE set of failing conditions, never the first failing row (resolves F-1);
/// the first failing row only selects the reason shown. An outcome code unknown to the table is a refusal (<see cref="Shape2ClassificationCodes.HoldUnclassified"/>).
/// </summary>
public static class Shape2CogsHoldClassifier
{
    private readonly record struct Entry(int Row, bool IsDate);

    /// <summary>The pending table: every known code, its design row (3.2) and its date flag. The ONE definition; the exhaustiveness test checks it against the effect source.</summary>
    private static readonly IReadOnlyDictionary<string, Entry> Pending = BuildPending();

    private static Dictionary<string, Entry> BuildPending()
    {
        var t = new Dictionary<string, Entry>(StringComparer.Ordinal)
        {
            [Shape2ClassificationCodes.ControlAfterInvoice] = new(4, true),
            [Shape2ClassificationCodes.ControlEvidenceMissing] = new(10, true),
            [Shape2ClassificationCodes.ControlDateCrossPeriod] = new(11, true),
            [Shape2ClassificationCodes.ControlPeriodClosed] = new(12, true),
            [Shape2ClassificationCodes.ControlDateSplit] = new(13, true),
            [Shape2ClassificationCodes.ContractAssetUnsupported] = new(14, false),
            [Shape2ClassificationCodes.PartialInvoiceUnsupported] = new(15, false),
            [CommercialAccountingEffectCodes.SnapshotNotRepresentable] = new(16, false),
            [Shape2ClassificationCodes.TaxNotSupported] = new(17, false),
            [Shape2ClassificationCodes.CurrencyNotSupported] = new(18, false),
            [CommercialAccountingPendingReasons.ConfigurationMissing] = new(19, false),
            [Shape2ClassificationCodes.ConfigurationInvalid] = new(19, false),
        };
        // row 20: every other pending code of the effect source (judge pendings, remaining planner refusals); non-date, ordered after the named rows
        foreach (var c in CommercialEffectReasons.Pendings.Concat([CommercialAccountingPendingReasons.TriggerUnresolved, Shape2ClassificationCodes.EventExceedsDocument, Shape2ClassificationCodes.EventEmpty, Shape2ClassificationCodes.ResidualNegative]))
            t.TryAdd(c, new(20, false));
        return t;
    }

    /// <summary>The codes treated as the zero-value carve-out (rows 21 and 22).</summary>
    private static bool IsZeroValue(string code) => code is CommercialAccountingEffectCodes.ZeroValueEvent or Shape2ClassificationCodes.ZeroValueRecorded;

    /// <summary>Every pending code the table knows (including the zero-value codes), for tests and the exhaustiveness check.</summary>
    public static IReadOnlyCollection<string> KnownPendingCodes { get; } = [.. Pending.Keys, CommercialAccountingEffectCodes.ZeroValueEvent, Shape2ClassificationCodes.ZeroValueRecorded];

    public static Shape2Decision Classify(Shape2Facts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        if (facts.Mode is not (Shape2Mode.Approval or Shape2Mode.Recovery)) throw new ArgumentOutOfRangeException(nameof(facts), facts.Mode, "Unknown mode.");   // L-1: never guess a mode
        // M-1: missing lists are a programming error (ArgumentNullException); a null or empty pending code is an unclassifiable outcome and is REFUSED at row 9, never dropped (a dropped code would post the pair)
        ArgumentNullException.ThrowIfNull(facts.Refusals);
        ArgumentNullException.ThrowIfNull(facts.PendingCodes);
        var refusals = new List<(int Order, string Code)>();
        foreach (var h in facts.Refusals)
            refusals.Add(((int)(h ?? throw new ArgumentException("A refusal hit is null.", nameof(facts))).Row, RefusalCode(h, facts.Mode)));
        var pending = facts.PendingCodes.Select(c => string.IsNullOrWhiteSpace(c) ? "" : c).Distinct(StringComparer.Ordinal).ToList();
        // mode rules: at approval p(ck) = p(i), so "control after invoice" is row 4 and "control period not open" is the as-built defence-in-depth refusal (rows 4 and 12)
        if (facts.Mode == Shape2Mode.Approval)
        {
            if (pending.Remove(Shape2ClassificationCodes.ControlAfterInvoice)) refusals.Add(((int)Shape2RefusalRow.RevenueBeforeIssue, CogsEffectJudgeRefusals.RevenueBeforeIssue));
            if (pending.Remove(Shape2ClassificationCodes.ControlPeriodClosed)) refusals.Add(((int)Shape2RefusalRow.EffectRefusal, Shape2ClassificationCodes.ControlPeriodClosed));
        }
        // an unknown pending code is a refusal at row 9 (after the as-built refusal rows 1-8, before the placement rows 10 and 11)
        if (pending.Any(c => !Pending.ContainsKey(c) && !IsZeroValue(c))) refusals.Add((9, Shape2ClassificationCodes.HoldUnclassified));
        if (refusals.Count > 0) return Shape2Decision.Refuse(refusals.OrderBy(r => r.Order).First().Code);

        var zero = pending.Any(IsZeroValue);
        var failing = pending.Where(c => !IsZeroValue(c)).OrderBy(c => Pending[c].Row).ThenBy(c => c, StringComparer.Ordinal).ToList();
        if (failing.Count > 0) return new(Shape2OutcomeKind.Hold, failing[0], failing, Pending[failing[0]].IsDate, Shape2RevenueAction.None, Shape2ReclassAction.None, false);
        var reclass = facts.ReclassNotRequired ? Shape2ReclassAction.None : Shape2ReclassAction.RunAtControlDate;
        return zero
            ? new(Shape2OutcomeKind.Proceed, null, [], false, Shape2RevenueAction.None, reclass, true)
            : new(Shape2OutcomeKind.Proceed, null, [], false, Shape2RevenueAction.PostAtControlDate, reclass, false);
    }

    private static string RefusalCode(Shape2RefusalHit h, Shape2Mode mode) => h.Row switch
    {
        Shape2RefusalRow.NoExecutingDelivery or Shape2RefusalRow.ExclusivityGuard or Shape2RefusalRow.InvoicePeriodClosed or Shape2RefusalRow.EffectRefusal
            => string.IsNullOrWhiteSpace(h.Code) ? throw new ArgumentException($"Refusal row {h.Row} requires its as-built code.", nameof(h)) : h.Code,
        Shape2RefusalRow.InvoiceExceedsUnrecognised => CogsClearingRefusals.InvoiceExceedsUnrecognised,
        Shape2RefusalRow.RevenueBeforeIssue => CogsEffectJudgeRefusals.RevenueBeforeIssue,
        Shape2RefusalRow.RightClassificationMissing => Shape2ClassificationCodes.RightClassificationRequired,
        Shape2RefusalRow.AmountOutOfRange => CommercialAccountingEffectCodes.AmountOutOfRange,
        Shape2RefusalRow.LinkIssueUnresolved => Shape2ClassificationCodes.LinkIssueUnresolved,
        Shape2RefusalRow.AttestorConflict => mode == Shape2Mode.Approval ? Shape2ClassificationCodes.AttestorNotIndependent : Shape2ClassificationCodes.RecoveryAttestorConflict,
        _ => throw new ArgumentOutOfRangeException(nameof(h), h.Row, "Unknown refusal row."),
    };
}
