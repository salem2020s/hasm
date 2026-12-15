namespace Hasm.Infrastructure.Ledger.Fx;

/// <summary>Kind of a sourced rate (0080 draft FXQ-2): spot feeds posting, closing feeds revaluation, estimated feeds neither.</summary>
public enum FxRateKind { Spot = 1, Closing = 2, Estimated = 3 }

/// <summary>Status model of the 0082 FX draft FXQ-4: only Confirmed is ACTIVE. A correction is a new Proposed rate naming the confirmed one in <c>SupersedesId</c>; rejected proposals are kept with a mandatory note.</summary>
public enum FxRateStatus { Proposed = 1, Confirmed = 2, Superseded = 3, Rejected = 4 }

/// <summary>A sourced rate record (evidence and confirmation layer; D-646 FX-3). Rate direction as <see cref="CurrencyMath"/>: base units per one foreign unit.</summary>
public sealed record FxSourcedRate(long Id, string CurrencyCode, FxRateKind Kind, decimal Rate, DateOnly EffectiveDate, Guid EnteredBy, FxRateStatus Status, Guid? ConfirmedBy, string? EvidenceReference, string? MethodNote, long? SupersedesId = null, string? DecisionNote = null);

/// <summary>Catalogue permission codes this contract relies on (all already in PermissionCatalog; none invented). FXQ-6 of the 0082 package names DRAFT codes (company.fx.rates.enter/.confirm, classification propose/approve) that do not exist in the catalogue; reconciling or adding codes needs the owner's permission authorization (D-554 pattern), so these existing codes stay until then (see docs/review-records/idn004-cu10-followups.md).</summary>
public static class FxPermissionCodes
{
    public const string EnterRate = "company.exchangerates.create";
    public const string ConfirmClosingRate = "company.exchangerates.closing.approve";
    public const string RequestRevaluation = "company.fxrevaluation.request";
    public const string ApproveRevaluation = "company.fxrevaluation.approve";
    public const string ConfigureClassification = "company.fxclassification.configure";
}

public enum FxRateIssue { None, InvalidRate, SelfConfirmation, NotPermitted, NotProposed, EstimatedNeedsEvidence, DuplicateActive, RejectionNeedsNote, InvalidSupersession }

/// <summary>Pure rate-control rules: independent confirmation, no duplicate active rate, estimated rates controlled separately.</summary>
public static class FxRateControl
{
    private static bool SameKey(FxSourcedRate a, FxSourcedRate b) => a.Id != b.Id && a.Kind == b.Kind && a.EffectiveDate == b.EffectiveDate
        && string.Equals(a.CurrencyCode, b.CurrencyCode, StringComparison.OrdinalIgnoreCase);

    /// <summary>A named SupersedesId must exist, be Confirmed and share currency, kind and date. Contract: the persistence layer confirms the new rate and marks the old one Superseded in ONE transaction.</summary>
    private static bool ValidSupersession(FxSourcedRate r, IEnumerable<FxSourcedRate> existing)
        => r.SupersedesId is null || existing.Any(e => e.Id == r.SupersedesId && e.Status == FxRateStatus.Confirmed && SameKey(e, r));

    /// <summary>A Confirmed rate of the same currency, kind and date that the candidate does not name as superseded (the only ACTIVE state is Confirmed).</summary>
    private static bool ConflictsWithActive(FxSourcedRate candidate, IEnumerable<FxSourcedRate> existing)
        => existing.Any(e => SameKey(e, candidate) && e.Status == FxRateStatus.Confirmed && candidate.SupersedesId != e.Id);

    /// <summary>Validates entry of a new proposed rate: valid, estimated rates carry evidence and method, and no conflict with an active (Confirmed) rate unless it is an explicit correction.</summary>
    public static FxRateIssue CheckEntry(FxSourcedRate candidate, IEnumerable<FxSourcedRate> existing)
    {
        ArgumentNullException.ThrowIfNull(candidate); ArgumentNullException.ThrowIfNull(existing);
        if (!ExchangeRateValidator.IsValid(candidate.Rate)) return FxRateIssue.InvalidRate;
        if (candidate.Kind == FxRateKind.Estimated && (string.IsNullOrWhiteSpace(candidate.EvidenceReference) || string.IsNullOrWhiteSpace(candidate.MethodNote)))
            return FxRateIssue.EstimatedNeedsEvidence;
        if (!ValidSupersession(candidate, existing)) return FxRateIssue.InvalidSupersession;
        return ConflictsWithActive(candidate, existing) ? FxRateIssue.DuplicateActive : FxRateIssue.None;
    }

    /// <summary>Independent confirmation (F18 maker-checker): approve permission, not the enterer, still Proposed, and no other active rate unless this one supersedes it.</summary>
    public static FxRateIssue CheckConfirmation(FxSourcedRate rate, Guid confirmer, bool confirmerHoldsApprovePermission, IEnumerable<FxSourcedRate> existing)
    {
        ArgumentNullException.ThrowIfNull(rate);
        if (!confirmerHoldsApprovePermission) return FxRateIssue.NotPermitted;
        if (rate.Kind != FxRateKind.Closing) return FxRateIssue.NotPermitted;   // closing.approve confirms CLOSING rates only; a confirm code for spot/estimated is a catalogue GAP (not invented)
        if (rate.Status != FxRateStatus.Proposed) return FxRateIssue.NotProposed;
        if (rate.EnteredBy == confirmer) return FxRateIssue.SelfConfirmation;
        ArgumentNullException.ThrowIfNull(existing);
        if (!ValidSupersession(rate, existing)) return FxRateIssue.InvalidSupersession;
        if (ConflictsWithActive(rate, existing)) return FxRateIssue.DuplicateActive;
        return FxRateIssue.None;
    }

    /// <summary>Rejection by an independent decider with a mandatory note; the proposal is kept (status Rejected).</summary>
    public static FxRateIssue CheckRejection(FxSourcedRate rate, Guid decider, bool holdsApprovePermission, string? note)
    {
        ArgumentNullException.ThrowIfNull(rate);
        if (!holdsApprovePermission) return FxRateIssue.NotPermitted;
        if (rate.Status != FxRateStatus.Proposed) return FxRateIssue.NotProposed;
        if (rate.EnteredBy == decider) return FxRateIssue.SelfConfirmation;
        return string.IsNullOrWhiteSpace(note) ? FxRateIssue.RejectionNeedsNote : FxRateIssue.None;
    }

    /// <summary>Only a confirmed closing rate may drive revaluation; estimated and spot rates never do (FXQ-1).</summary>
    public static bool UsableForRevaluation(FxSourcedRate rate) => rate.Kind == FxRateKind.Closing && rate.Status == FxRateStatus.Confirmed && rate.ConfirmedBy is { } c && c != rate.EnteredBy && ExchangeRateValidator.IsValid(rate.Rate);
}

public enum FxAccountClass { Monetary = 1, NonMonetary = 2, Excluded = 3 }

/// <summary>One insert-only, effective-dated classification of an account (FXQ-5): proposed by one user, approved by a different one.</summary>
public sealed record FxClassificationEntry(Guid AccountId, FxAccountClass Class, DateOnly EffectiveFrom, Guid ProposedBy, Guid? ApprovedBy);

/// <summary>
/// Explicit, approved account classification (FX-2). No inference from account type or name. An account is classified only by an entry effective on the
/// run date that has an independent approver (ApprovedBy set and different from ProposedBy); otherwise it is unclassified and blocks the run.
/// GAP: the catalogue has company.fxclassification.configure (proposer) but NO distinct approve code; the approver mechanism needs a catalogue code (owner permission authorization, D-554 pattern). No code is invented here.
/// </summary>
public sealed class FxClassificationConfig(IEnumerable<FxClassificationEntry> entries)
{
    private readonly List<FxClassificationEntry> _entries = (entries ?? throw new ArgumentNullException(nameof(entries))).ToList();
    public bool TryClassify(Guid accountId, DateOnly asOf, out FxAccountClass cls)
    {
        var ok = _entries.Where(x => x.AccountId == accountId && x.EffectiveFrom <= asOf && x.ApprovedBy is { } a && a != x.ProposedBy).ToList();
        cls = default;
        if (ok.Count == 0) return false;
        var latest = ok.Max(x => x.EffectiveFrom);
        var classes = ok.Where(x => x.EffectiveFrom == latest).Select(x => x.Class).Distinct().ToList();
        if (classes.Count != 1) return false;   // conflicting approved entries on the same date: fail closed, never resolved by input order
        cls = classes[0];
        return true;
    }
}

/// <summary>Ports (no implementation, no DI wiring in this slice).</summary>
public interface IFxClosingRateSource { FxSourcedRate? FindConfirmedClosing(string currencyCode, DateOnly asOf); }
public interface IFxClassificationStore { FxClassificationConfig? LoadApproved(); }

/// <summary>A foreign-currency monetary balance: outstanding foreign amount and the base carrying including earlier remeasurements (delta basis, FX-1).</summary>
public sealed record FxOpenBalance(Guid AccountId, string CurrencyCode, FxItemSide Side, decimal ForeignOutstanding, decimal CarryingBase);

public sealed record FxRevaluationLine(Guid AccountId, string CurrencyCode, decimal ClosingRate, decimal Delta);

public enum FxRevaluationBlock { None, GateOff, SeparationOfDuties, NoApprovedClassification, UnclassifiedAccount, MissingConfirmedClosingRate, InvalidBalance }

/// <summary>Result of a dry run: lines only, never a posting. <see cref="Delta"/> signed, positive = gain; a blocked result has no lines.</summary>
public sealed record FxRevaluationPlan(FxRevaluationBlock Block, Guid? BlockedAccount, string? BlockedCurrency, IReadOnlyList<FxRevaluationLine> Lines)
{
    public decimal NetGain => Lines.Sum(l => l.Delta);
}

public sealed class FxRevaluationGate { public bool Enabled { get; init; } /* default OFF */ }

/// <summary>
/// INERT incremental (delta) revaluation planner (D-646 FX-1): the difference is closing-rate value minus the CURRENT carrying
/// (original plus earlier remeasurements), so re-running never double counts. Gate default OFF; fail closed on any unclassified account
/// or missing confirmed closing rate. Posts nothing, reads nothing but its ports, is not registered in DI.
/// </summary>
public sealed class FxRevaluationService(FxRevaluationGate gate, IFxClassificationStore classification, IFxClosingRateSource rates)
{
    /// <summary>Requester (company.fxrevaluation.request) and approver (company.fxrevaluation.approve) of the run must be two different users.</summary>
    public FxRevaluationPlan Plan(IEnumerable<FxOpenBalance> balances, DateOnly asOf, int baseMinorUnits, Guid requester, bool requesterHoldsRequest, Guid approver, bool approverHoldsApprove)
    {
        ArgumentNullException.ThrowIfNull(balances);
        if (!gate.Enabled) return Blocked(FxRevaluationBlock.GateOff, null, null);
        if (requester == Guid.Empty || approver == Guid.Empty || requester == approver || !requesterHoldsRequest || !approverHoldsApprove) return Blocked(FxRevaluationBlock.SeparationOfDuties, null, null);   // two distinct users, each holding the matching catalogue code
        var cfg = classification.LoadApproved();
        if (cfg is null) return Blocked(FxRevaluationBlock.NoApprovedClassification, null, null);
        var lines = new List<FxRevaluationLine>();
        foreach (var b in balances)
        {
            if (!cfg.TryClassify(b.AccountId, asOf, out var cls)) return Blocked(FxRevaluationBlock.UnclassifiedAccount, b.AccountId, b.CurrencyCode);
            if (cls != FxAccountClass.Monetary) continue;   // NonMonetary and Excluded are never remeasured
            if (b.ForeignOutstanding < 0 || b.CarryingBase < 0) return Blocked(FxRevaluationBlock.InvalidBalance, b.AccountId, b.CurrencyCode);
            var rate = rates.FindConfirmedClosing(b.CurrencyCode, asOf);
            if (rate is null || !FxRateControl.UsableForRevaluation(rate) || !string.Equals(rate.CurrencyCode, b.CurrencyCode, StringComparison.OrdinalIgnoreCase) || rate.EffectiveDate != asOf) return Blocked(FxRevaluationBlock.MissingConfirmedClosingRate, b.AccountId, b.CurrencyCode);
            var delta = FxDifferenceArithmetic.RemeasurementDifference(b.Side, b.ForeignOutstanding, b.CarryingBase, rate.Rate, baseMinorUnits);
            if (delta != 0) lines.Add(new(b.AccountId, b.CurrencyCode, rate.Rate, delta));
        }
        return new(FxRevaluationBlock.None, null, null, lines);
    }

    private static FxRevaluationPlan Blocked(FxRevaluationBlock block, Guid? acct, string? ccy) => new(block, acct, ccy, []);
}

/// <summary>FX-4: exact residual release over a sequence of partial settlements; the last one releases exactly what remains, so releases sum to the carrying.</summary>
public static class FxResidual
{
    public static IReadOnlyList<decimal> ReleaseSchedule(decimal foreignTotal, decimal carryingBase, IReadOnlyList<decimal> settlements, int baseMinorUnits)
    {
        ArgumentNullException.ThrowIfNull(settlements);
        var releases = new List<decimal>(); var remF = foreignTotal; var remC = carryingBase;
        foreach (var s in settlements)
        {
            var r = FxDifferenceArithmetic.ReleaseCarrying(remF, remC, s, baseMinorUnits);
            releases.Add(r); remF -= s; remC -= r;
        }
        return releases;
    }
}

/// <summary>Thrown when a presentation translation is requested where the method is not determinable (fail closed).</summary>
public sealed class FxPresentationBlockedException(string reason) : Exception(reason);

/// <summary>
/// FX-5 CONTRACT ONLY: presentation translation is a reporting conversion, never a ledger amount, and shares no path with revaluation.
/// OPEN (not decided here): the IAS 21.39 method (assets/liabilities at closing rate, income/expense at transaction or average rate), the OCI / cumulative translation reserve
/// handling and the IAS 29 treatment. Rate direction is as <see cref="CurrencyMath"/> (target units per one source unit). Fails closed for a hyperinflationary currency.
/// This helper only multiplies one amount by one supplied rate with exact rounding; it is not a complete translation.
/// </summary>
public static class FxPresentationTranslation
{
    public static decimal Translate(decimal amount, decimal rate, int presentationMinorUnits, bool hyperinflationary)
    {
        if (hyperinflationary) throw new FxPresentationBlockedException("hyperinflationary_currency_not_supported");
        return CurrencyMath.ConvertToBase(amount, rate, presentationMinorUnits);
    }
}
