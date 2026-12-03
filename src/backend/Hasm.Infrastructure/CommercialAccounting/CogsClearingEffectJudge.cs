using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Infrastructure.CommercialAccounting;

/// <summary>
/// Stable refusal codes of the S4d3-3 judgments that the design names (docs/PHASE-3.13-S4D3-COGS-CLEARING-DESIGN.md C4, "proposed" there) and that did not exist in code yet. Data, not error codes: no AR/EN text until the slice that wires them (5h), like the 5a codes.
/// Every other code is REUSED from its single definition (<see cref="CommercialEffectReasons"/>, <see cref="CogsClearingRefusals"/>, <see cref="IssueClearingRefusals"/>).
/// </summary>
public static class CogsEffectJudgeRefusals
{
    /// <summary>C4 (L3): the revenue-event document date is earlier than the issue document date of a reclass-required issued line. Only the DATE is judged here; the absence of an issue is the caller's responsibility (5h/5i).</summary>
    public const string RevenueBeforeIssue = "cogs_revenue_before_issue";
}

/// <summary>Where the K-class rule and the pairing rule are judged from (design C4, M4: from BOTH sides and at effect).</summary>
public enum ClearingJudgeSide
{
    /// <summary>A commercial mapping version is approved: judged only when that version declares a COGS account C that differs from the company counter K (the version enables a clearing configuration).</summary>
    CommercialVersion = 1,
    // value 2 (inventory version approval) is deliberately NOT a side here: S4d3-5d already owns it (InventoryAccounting.ValidateClearingAsync, re-run whenever K or KC changes).
    /// <summary>At every effect (the approval transaction): judged only when the document has a reclass-required issued line.</summary>
    Effect = 3,
}

/// <summary>Input of the two-sided configuration judgment: the K-class facts of <see cref="IssueClearingJudges.JudgeClearingAccount"/> plus the COGS accounts C of the delivery type and of the paired invoice type (pairing rule).</summary>
public sealed record ClearingConfigurationInput(ClearingJudgeSide Side, ClearingAccountInput Account, Guid? DeliveryCogsAccountId, Guid? InvoiceCogsAccountId, bool HasReclassRequiredLine = false);

/// <summary>The configuration judgment: whether the rule applied on that side, the K-class violations (fixed enum order) and the pairing refusal code (null = consistent). It never invents a code for a K-class violation (the design names none).</summary>
public sealed record ClearingConfigurationResult(bool Applies, IReadOnlyList<ClearingAccountViolation> Violations, string? PairingRefusal)
{
    public bool IsValid => Violations.Count == 0 && PairingRefusal is null;
}

/// <summary>One issued line of the document being judged at effect time, as RECORDED at the issue (the per-issued-line record: reclass flag, holder H and its kind), the live chart facts of H (null = not found) and the issue journal as it stands now.</summary>
public sealed record EffectIssuedLine(bool ReclassRequired, Guid HolderAccountId, CostHolderKind Holder, ClearingAccountFacts? HolderFacts, bool IssueJournalCancelledOrReversed, DateOnly IssueDocumentDate);

/// <summary>
/// The live facts re-read at effect time under lock (design C4): C and its chart facts (null C = no effective differing mapping), the base currency, the revenue-event document date and the issued lines the event
/// would clear. Everything is supplied by the caller; nothing is read here.
/// </summary>
public sealed record EffectClearingInput(Guid? CompanyCounterId, Guid? CogsAccountId, ClearingAccountFacts? CogsFacts, string? BaseCurrencyCode, DateOnly RevenueDocumentDate, IReadOnlyList<EffectIssuedLine> Lines);

/// <summary>
/// PURE remaining judgments of S4d3-3 (Phase 3.13; no I/O, no clock, UNWIRED, no migration, nothing activated: nothing calls it, <c>ClearingEnabled</c> stays false). Reuses the 5a judges; adds only what they lack.
/// Fixed, documented order, first refusal wins (fail closed): see <see cref="JudgeEffectTime"/>.
/// </summary>
public static class CogsClearingEffectJudge
{
    /// <summary>
    /// Effect-time re-check of C, K and the issue (design C4 items (1)-(3), L3). Lines that are not reclass-required have no obligation and judge nothing (the legacy <c>issue_on_company_k</c> delivery is invoiced without a reclass). For reclass-required lines, in this order:
    /// (1) K unknown: <c>cogs_issue_counter_unknown</c>; (2) the obligation (<see cref="IssueClearingJudges.JudgeObligation"/>: no effective C, C equal to K or to the recorded holder): <c>cogs_account_changed</c>; (3) C re-read from the live chart (found, active, postable, expense class, base currency)
    /// and the RECORDED holder H of each line, the account the reclass credits (found, active, postable; a commercial-counter holder also asset class and base currency; NO class rule on the company K, plan OQ-D): any mismatch is <c>cogs_account_changed</c>; the live company K is never re-judged beyond the obligation (OQ-2: a later K change affects new issues only); (4) a Cancelled or Reversed issue journal (plan M-1; a Draft, Pending or Approved one never refuses): <c>cogs_issue_source_unreadable</c>; (5) the revenue date earlier than an issue date: <c>cogs_revenue_before_issue</c> (a reading of the design's "any attributed link": applied to reclass-required lines only).
    /// Returns null when nothing is wrong.
    /// </summary>
    public static string? JudgeEffectTime(EffectClearingInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(input.Lines);
        if (input.CompanyCounterId == Guid.Empty || input.CogsAccountId == Guid.Empty) throw new ArgumentException("An account id must not be empty.", nameof(input));
        var clearing = input.Lines.Where(l => l.ReclassRequired).ToList();
        if (clearing.Count == 0) return null;
        if (input.CompanyCounterId is not { } k) return CommercialEffectReasons.CogsIssueCounterUnknown;
        foreach (var l in clearing)
            if (IssueClearingJudges.JudgeObligation(true, l.HolderAccountId, k, input.CogsAccountId) is { } obligation) return obligation;
        if (!CogsAccountUsable(input.CogsAccountId!.Value, input.CogsFacts, input.BaseCurrencyCode)) return CogsClearingRefusals.AccountChanged;
        foreach (var l in clearing)
            if (!HolderUsable(l, input.BaseCurrencyCode)) return CogsClearingRefusals.AccountChanged;
        if (clearing.Any(l => l.IssueJournalCancelledOrReversed)) return IssueClearingRefusals.IssueSourceUnreadable;
        if (clearing.Any(l => input.RevenueDocumentDate < l.IssueDocumentDate)) return CogsEffectJudgeRefusals.RevenueBeforeIssue;
        return null;
    }

    private static bool CogsAccountUsable(Guid c, ClearingAccountFacts? f, string? baseCurrency)
        => f is { } x && x.Id == c && !x.IsGroup && x.IsActive && x.Type == AccountType.Expense
           && !(x.CurrencyPolicy == AccountCurrencyPolicy.Specific && !string.Equals(x.CurrencyCode, baseCurrency, StringComparison.Ordinal));

    // H: found, active, postable; a commercial-counter holder (KC) also asset class and base currency (the KC facts of the K-class rule). The company K as holder has no class rule (plan OQ-D).
    private static bool HolderUsable(EffectIssuedLine l, string? baseCurrency)
    {
        if (l.HolderFacts is not { } x || x.Id != l.HolderAccountId || x.IsGroup || !x.IsActive) return false;
        if (l.Holder != CostHolderKind.CommercialCounter) return true;
        return x.Type == AccountType.Asset && !(x.CurrencyPolicy == AccountCurrencyPolicy.Specific && !string.Equals(x.CurrencyCode, baseCurrency, StringComparison.Ordinal));
    }

    /// <summary>
    /// The K-class rule and the pairing rule judged from BOTH sides and at effect (design C4 M4) by the SAME functions (<see cref="IssueClearingJudges.JudgeClearingAccount"/>, <see cref="IssueClearingJudges.JudgePairing"/>); the side only decides WHETHER they apply (see <see cref="ClearingJudgeSide"/>);
    /// a side where the configuration is not enabled is valid and judges nothing, so a company that never enables clearing is never newly refused.
    /// </summary>
    public static ClearingConfigurationResult JudgeConfiguration(ClearingConfigurationInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(input.Account);
        if (!Enum.IsDefined(input.Side)) throw new ArgumentOutOfRangeException(nameof(input));
        var k = input.Account.CompanyCounterId;
        var anyDiffering = input.Account.CogsAccountIds.Any(c => k is null || c != k);
        var applies = input.Side switch
        {
            ClearingJudgeSide.CommercialVersion => anyDiffering,
            _ => input.HasReclassRequiredLine,
        };
        if (!applies) return new(false, [], null);
        var klass = IssueClearingJudges.JudgeClearingAccount(input.Account);
        var pairing = IssueClearingJudges.JudgePairing(input.DeliveryCogsAccountId, input.InvoiceCogsAccountId, k);
        return new(true, klass.Violations, pairing);
    }

    /// <summary>
    /// The shape-2 guard (design C3/C4, plan S4d3-3): an invoice link quantity above the not-yet-recognised quantity of its delivery line is <c>cogs_invoice_exceeds_unrecognised</c> in SHAPE 2 ONLY; a shape-1 link is never refused by it (in shape 1 the reclass cleared the cost at the issue);
    /// a line that is not reclass-required is never refused; an unresolved shape with a declared COGS account is <c>cogs_revenue_timing_unproven</c>. The quantity arithmetic is the planner's (<see cref="CogsClearingPlanner.PlanReclass"/> refuses with the same code); this is the shape-aware entry the posting slice calls first.
    /// </summary>
    public static string? JudgeInvoiceLinkGuard(ClearingShape shape, bool reclassRequired, bool cogsAccountDeclared, decimal executedQuantity, decimal kConsumedQuantity, decimal linkQuantity)
    {
        if (!Enum.IsDefined(shape)) throw new ArgumentOutOfRangeException(nameof(shape));
        if (executedQuantity <= 0m || kConsumedQuantity < 0m || kConsumedQuantity > executedQuantity || linkQuantity <= 0m) throw new ArgumentException("Quantities are inconsistent.");
        if (!reclassRequired) return null;   // a line holding nothing in a clearing account (issue_on_company_k, no COGS account) can always be invoiced; same as PlanReclass
        return shape switch
        {
            ClearingShape.Shape1 => null,
            ClearingShape.Shape2 => linkQuantity > executedQuantity - kConsumedQuantity ? CogsClearingRefusals.InvoiceExceedsUnrecognised : null,
            _ => cogsAccountDeclared ? CommercialEffectReasons.CogsRevenueTimingUnproven : null,
        };
    }
}
