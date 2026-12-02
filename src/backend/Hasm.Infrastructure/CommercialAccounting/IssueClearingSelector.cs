using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Infrastructure.CommercialAccounting;

/// <summary>
/// Stable refusal codes that the COGS clearing design names and that did not exist yet (Phase 3.13 S4d3-5a; data, not error codes: no AR/EN text until the slice that wires them). Every other code the slice uses is REUSED from its single definition:
/// <see cref="CommercialEffectReasons"/> (<c>cogs_revenue_timing_unproven</c>, <c>cogs_issue_counter_unknown</c>), <see cref="CogsClearingRefusals"/> (<c>cogs_account_changed</c>) and <see cref="CommercialAccountingEffectCodes"/> (<c>accounting_effect_inconsistent</c>).
/// </summary>
public static class IssueClearingRefusals
{
    /// <summary>The delivery type and the invoice type paired with it do not both declare a differing COGS account, or neither (design OQ-2, `cogs_pairing_inconsistent`).</summary>
    public const string PairingInconsistent = "cogs_pairing_inconsistent";
    /// <summary>The recorded cost holder or amount of an issued line cannot be read reliably (design C1/C3: a missing row after the recorded-line table, a row without its marker, an unreadable issue journal, the provisional-value variant).</summary>
    public const string IssueSourceUnreadable = "cogs_issue_source_unreadable";
}

/// <summary>The shape of the revenue event relative to the issue (design C2; derived by the caller from mode and revenue trigger, never stored): Shape1 = the issue and the revenue event are the same approval; Shape2 = separate mode, invoice-based revenue; Unresolved = no reviewed shape applies.</summary>
public enum ClearingShape { Unresolved = 0, Shape1 = 1, Shape2 = 2 }

/// <summary>Which counter holds the cost of an issued line: the company-wide counter K or the commercial counter KC.</summary>
public enum CostHolderKind { CompanyCounter = 1, CommercialCounter = 2 }

/// <summary>
/// Facts for the choice of the debit account of ONE commercial issue, all supplied by the caller: the flag, the shape, the COGS account C of the effective mapping line of the type that CARRIES the issue (null = none), the company counter K (null = no inventory accounting version)
/// and the commercial counter KC (null = not set).
/// </summary>
public sealed record IssueSelectorInput(bool ClearingEnabled, ClearingShape Shape, Guid? CogsAccountId, Guid? CompanyCounterId, Guid? CommercialCounterId);

/// <summary>The choice: the account to debit (the recorded cost holder H), its kind, <c>reclass_required</c> and, instead of all of them, a refusal. <c>issue_on_company_k</c> is <c>Holder = CompanyCounter</c> with no reclass.</summary>
public sealed record IssueClearingChoice(Guid HolderAccountId, CostHolderKind Holder, bool ReclassRequired, string? Refusal)
{
    public bool IsRefused => Refusal is not null;
    public bool IssueOnCompanyK => Refusal is null && Holder == CostHolderKind.CompanyCounter && !ReclassRequired;
    internal static IssueClearingChoice Refuse(string code) => new(Guid.Empty, CostHolderKind.CompanyCounter, false, code);
}

/// <summary>
/// PURE selector of the issue counter (design OQ-2, plan 5a; no I/O, no clock, unwired, nothing activated). Rule: with the flag OFF the company counter K is always chosen and nothing is refused (today's behavior, recorded as <c>issue_on_company_k</c>).
/// With the flag ON: KC only when C differs from K AND KC is set; C differs with KC unset is a pass-through on K (reclass required), valid in shape 1 only; C null or equal to K stays on K with no reclass in shape 1; in shape 2 anything but (C differs AND KC set) is
/// <c>cogs_revenue_timing_unproven</c>; an unresolved shape with a COGS account is refused the same way; KC equal to C is <c>cogs_account_changed</c> (the holder would equal C). K unknown is <c>cogs_issue_counter_unknown</c>. Malformed input throws.
/// </summary>
public static class IssueCounterSelector
{
    public static IssueClearingChoice Select(IssueSelectorInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (!Enum.IsDefined(input.Shape)) throw new ArgumentOutOfRangeException(nameof(input));
        if (input.CogsAccountId == Guid.Empty || input.CompanyCounterId == Guid.Empty || input.CommercialCounterId == Guid.Empty) throw new ArgumentException("An account id must not be empty.", nameof(input));
        if (input.CompanyCounterId is not { } k) return IssueClearingChoice.Refuse(CommercialEffectReasons.CogsIssueCounterUnknown);
        var onK = new IssueClearingChoice(k, CostHolderKind.CompanyCounter, false, null);
        if (!input.ClearingEnabled) return onK;
        var differs = input.CogsAccountId is { } c0 && c0 != k;
        switch (input.Shape)
        {
            case ClearingShape.Unresolved:
                return input.CogsAccountId is null ? onK : IssueClearingChoice.Refuse(CommercialEffectReasons.CogsRevenueTimingUnproven);
            case ClearingShape.Shape2:
                if (!differs || input.CommercialCounterId is null) return IssueClearingChoice.Refuse(CommercialEffectReasons.CogsRevenueTimingUnproven);
                break;
        }
        if (!differs) return onK;
        var c = input.CogsAccountId!.Value;
        if (input.CommercialCounterId is not { } kc) return new IssueClearingChoice(k, CostHolderKind.CompanyCounter, true, null);   // shape-1 pass-through
        if (kc == c) return IssueClearingChoice.Refuse(CogsClearingRefusals.AccountChanged);
        return new IssueClearingChoice(kc, CostHolderKind.CommercialCounter, true, null);
    }
}

/// <summary>What the K-class rule can find wrong with the commercial counter KC (the caller maps each to its own message or code; none is a new user-visible code here).</summary>
public enum ClearingAccountViolation { NotFound = 1, NotPostable = 2, Inactive = 3, NotAsset = 4, CurrencyNotBase = 5, IsInventoryAccount = 6, EqualsCogsAccount = 7 }

/// <summary>The facts of an account as the K-class rule needs them (same fields and meaning as the S4a mapping validation: group = not postable, currency policy Specific must equal the base currency).</summary>
public sealed record ClearingAccountFacts(Guid Id, AccountType Type, bool IsGroup, bool IsActive, AccountCurrencyPolicy CurrencyPolicy, string? CurrencyCode);

/// <summary>Input of the K-class rule: KC (null = not set, nothing to judge), its facts (null = the account was not found), the base currency code, the inventory accounts of the SAME inventory accounting version and every COGS account C of the effective commercial version.</summary>
public sealed record ClearingAccountInput(Guid? CommercialCounterId, ClearingAccountFacts? Facts, string? BaseCurrencyCode, IReadOnlyCollection<Guid> InventoryAccountIds, IReadOnlyCollection<Guid> CogsAccountIds);

/// <summary>The violations in the fixed enum order (empty = valid).</summary>
public sealed record ClearingAccountResult(IReadOnlyList<ClearingAccountViolation> Violations)
{
    public bool IsValid => Violations.Count == 0;
}

/// <summary>The recorded line of the issue-line table (design C3): the cost holder H and <c>reclass_required</c>.</summary>
public sealed record RecordedIssueLine(Guid HolderAccountId, bool ReclassRequired);

/// <summary>
/// Facts about one issued commercial line, all supplied by the caller from the database: the recorded row (null = no row), whether the stock posting carries the marker written by the database trigger of the recorded-line migration (the boundary is this DATABASE fact, never application time),
/// the account the line's issue journal debited (null = none readable) and whether that issue journal carries the negative-stock provisional value.
/// </summary>
public sealed record IssueLineFacts(RecordedIssueLine? Row, bool PostingHasMarker, Guid? IssueJournalDebitAccountId, bool IssueHasProvisionalValue);

public enum IssueLineOrigin { Recorded = 1, LegacyBeforeRecord = 2 }

/// <summary>What the reader found: the holder, <c>reclass_required</c>, where it came from, or a refusal (then no holder).</summary>
public sealed record IssueLineSource(Guid HolderAccountId, bool ReclassRequired, IssueLineOrigin Origin, string? Refusal)
{
    public bool IsRefused => Refusal is not null;
    public bool IssueOnCompanyK => Refusal is null && !ReclassRequired;
    internal static IssueLineSource Refuse() => new(Guid.Empty, false, IssueLineOrigin.Recorded, IssueClearingRefusals.IssueSourceUnreadable);
}

/// <summary>
/// PURE judges of the issue-clearing design (S4d3-5a, unwired): the obligation-follows-the-issue rule, the KC balance on a final line, the pairing check, the K-class rule and the legacy-line reader rule. Each returns a stable code (null = fine) or a result; malformed input throws.
/// This delivers the pure K-class and pairing judges of S4d3-3 (plus the obligation and final-line judges its text names); the effect-time re-reads, the shape-2 guard wiring and every caller stay with later slices.
/// </summary>
public static class IssueClearingJudges
{
    /// <summary>THE OBLIGATION FOLLOWS THE ISSUE (OQ-2, C4): a line recorded as reclass-required must be reclassified, so the revenue-event mapping must declare a COGS account C that differs from the recorded holder H; otherwise <c>cogs_account_changed</c>. A line not reclass-required has no obligation (any C is fine here).</summary>
    public static string? JudgeObligation(bool reclassRequired, Guid holderAccountId, Guid? revenueEventCogsAccountId)
    {
        if (holderAccountId == Guid.Empty || revenueEventCogsAccountId == Guid.Empty) throw new ArgumentException("An account id must not be empty.");
        if (!reclassRequired) return null;
        return revenueEventCogsAccountId is not { } c || c == holderAccountId ? CogsClearingRefusals.AccountChanged : null;
    }

    /// <summary>The holder balance of a reclass-required line (issued cost minus the cost cleared from the holder): negative is always inconsistent (the holder would be credited beyond its issue, invariant C1), a remainder on a FINAL line is inconsistent (blocks the close); both are <c>accounting_effect_inconsistent</c>. A line not reclass-required keeps its cost in the company counter by design and is never judged.</summary>
    public static string? JudgeFinalLineBalance(bool reclassRequired, bool lineIsFinal, decimal holderBalance)
    {
        if (!reclassRequired) return null;
        if (holderBalance < 0m || (lineIsFinal && holderBalance != 0m)) return CommercialAccountingEffectCodes.EffectInconsistent;
        return null;
    }

    /// <summary>The pairing check (OQ-2): the delivery type and the paired invoice type must both declare a COGS account that differs from the company counter K, or both declare none or an equal one. Only the differing-ness is compared, never which account. K unknown with any C declared is <c>cogs_issue_counter_unknown</c>.</summary>
    public static string? JudgePairing(Guid? deliveryCogsAccountId, Guid? invoiceCogsAccountId, Guid? companyCounterId)
    {
        if (deliveryCogsAccountId == Guid.Empty || invoiceCogsAccountId == Guid.Empty || companyCounterId == Guid.Empty) throw new ArgumentException("An account id must not be empty.");
        if (deliveryCogsAccountId is null && invoiceCogsAccountId is null) return null;
        if (companyCounterId is not { } k) return CommercialEffectReasons.CogsIssueCounterUnknown;
        return (deliveryCogsAccountId is { } d && d != k) == (invoiceCogsAccountId is { } i && i != k) ? null : IssueClearingRefusals.PairingInconsistent;
    }

    /// <summary>The K-class rule for KC (OQ-2; judged by the same function from both sides: when a commercial version enables a differing C and when an inventory accounting version sets KC): KC exists, is postable, active, of asset class, in the base currency, is not an inventory account of the same version and is not equal to any C.
    /// There is NO constraint on the company counter K itself. KC not set is valid.</summary>
    public static ClearingAccountResult JudgeClearingAccount(ClearingAccountInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(input.InventoryAccountIds);
        ArgumentNullException.ThrowIfNull(input.CogsAccountIds);
        var v = new List<ClearingAccountViolation>();
        if (input.CommercialCounterId is not { } kc) return new(v);
        if (kc == Guid.Empty) throw new ArgumentException("An account id must not be empty.", nameof(input));
        if (input.Facts is not { } f || f.Id != kc) v.Add(ClearingAccountViolation.NotFound);
        else
        {
            if (f.IsGroup) v.Add(ClearingAccountViolation.NotPostable);
            if (!f.IsActive) v.Add(ClearingAccountViolation.Inactive);
            if (f.Type != AccountType.Asset) v.Add(ClearingAccountViolation.NotAsset);
            if (f.CurrencyPolicy == AccountCurrencyPolicy.Specific && !string.Equals(f.CurrencyCode, input.BaseCurrencyCode, StringComparison.Ordinal)) v.Add(ClearingAccountViolation.CurrencyNotBase);
        }
        if (input.InventoryAccountIds.Contains(kc)) v.Add(ClearingAccountViolation.IsInventoryAccount);
        if (input.CogsAccountIds.Contains(kc)) v.Add(ClearingAccountViolation.EqualsCogsAccount);
        return new(v);
    }

    /// <summary>
    /// THE LEGACY-LINE READER RULE (OQ-2, plan 5b): a row is read as recorded; no row and no marker on the posting = a line issued BEFORE the recorded-line table: <c>issue_on_company_k</c> with H taken from that line's issue journal (no reclass); no row WITH a marker = <c>cogs_issue_source_unreadable</c>;
    /// a row WITHOUT a marker (impossible by construction), an empty recorded holder, an unreadable issue journal for a legacy line, and a reclass-required line whose issue carries the provisional value (C1) are likewise <c>cogs_issue_source_unreadable</c>. Nothing here reads time.
    /// </summary>
    public static IssueLineSource ReadIssueLine(IssueLineFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        if (facts.Row is { } row)
        {
            if (!facts.PostingHasMarker || row.HolderAccountId == Guid.Empty) return IssueLineSource.Refuse();
            if (row.ReclassRequired && facts.IssueHasProvisionalValue) return IssueLineSource.Refuse();
            return new(row.HolderAccountId, row.ReclassRequired, IssueLineOrigin.Recorded, null);
        }
        if (facts.PostingHasMarker) return IssueLineSource.Refuse();
        if (facts.IssueJournalDebitAccountId is not { } h || h == Guid.Empty) return IssueLineSource.Refuse();
        return new(h, false, IssueLineOrigin.LegacyBeforeRecord, null);
    }
}
