namespace Hasm.Infrastructure.Ledger.Fx;

/// <summary>Kind of a sourced rate (0080 draft FXQ-2): spot feeds posting, closing feeds revaluation, estimated feeds neither.</summary>
public enum FxRateKind { Spot = 1, Closing = 2, Estimated = 3 }

public enum FxRateStatus { Proposed = 1, Confirmed = 2, Superseded = 3 }

/// <summary>A sourced rate record (evidence and confirmation layer; D-646 FX-3). Rate direction as <see cref="CurrencyMath"/>: base units per one foreign unit.</summary>
public sealed record FxSourcedRate(long Id, string CurrencyCode, FxRateKind Kind, decimal Rate, DateOnly EffectiveDate, Guid EnteredBy, FxRateStatus Status, Guid? ConfirmedBy, string? EvidenceReference, string? MethodNote);

/// <summary>Catalogue permission codes this contract relies on (all already in PermissionCatalog; no gap, none invented).</summary>
public static class FxPermissionCodes
{
    public const string EnterRate = "company.exchangerates.create";
    public const string ConfirmClosingRate = "company.exchangerates.closing.approve";
    public const string RequestRevaluation = "company.fxrevaluation.request";
    public const string ApproveRevaluation = "company.fxrevaluation.approve";
    public const string ConfigureClassification = "company.fxclassification.configure";
}

public enum FxRateIssue { None, InvalidRate, SelfConfirmation, NotPermitted, NotProposed, EstimatedNeedsEvidence, EstimatedNotConfirmableAsClosing, DuplicateActive }

/// <summary>Pure rate-control rules: independent confirmation, no duplicate active rate, estimated rates controlled separately.</summary>
public static class FxRateControl
{
    /// <summary>Validates entry of a new rate against the existing active (Proposed or Confirmed) rates of the same currency, kind and date.</summary>
    public static FxRateIssue CheckEntry(FxSourcedRate candidate, IEnumerable<FxSourcedRate> existing)
    {
        ArgumentNullException.ThrowIfNull(candidate); ArgumentNullException.ThrowIfNull(existing);
        if (!ExchangeRateValidator.IsValid(candidate.Rate)) return FxRateIssue.InvalidRate;
        if (candidate.Kind == FxRateKind.Estimated && (string.IsNullOrWhiteSpace(candidate.EvidenceReference) || string.IsNullOrWhiteSpace(candidate.MethodNote)))
            return FxRateIssue.EstimatedNeedsEvidence;
        var dup = existing.Any(e => e.Id != candidate.Id && e.Status != FxRateStatus.Superseded && e.Kind == candidate.Kind
            && e.EffectiveDate == candidate.EffectiveDate && string.Equals(e.CurrencyCode, candidate.CurrencyCode, StringComparison.OrdinalIgnoreCase));
        return dup ? FxRateIssue.DuplicateActive : FxRateIssue.None;
    }

    /// <summary>Independent confirmation (F18 maker-checker): the confirmer holds the approve permission and is not the enterer.</summary>
    public static FxRateIssue CheckConfirmation(FxSourcedRate rate, Guid confirmer, bool confirmerHoldsApprovePermission)
    {
        ArgumentNullException.ThrowIfNull(rate);
        if (!confirmerHoldsApprovePermission) return FxRateIssue.NotPermitted;
        if (rate.Status != FxRateStatus.Proposed) return FxRateIssue.NotProposed;
        if (rate.EnteredBy == confirmer) return FxRateIssue.SelfConfirmation;
        return FxRateIssue.None;
    }

    /// <summary>Only a confirmed closing rate may drive revaluation; estimated and spot rates never do (FXQ-1).</summary>
    public static bool UsableForRevaluation(FxSourcedRate rate) => rate.Kind == FxRateKind.Closing && rate.Status == FxRateStatus.Confirmed && ExchangeRateValidator.IsValid(rate.Rate);
}

public enum FxAccountClass { Monetary = 1, NonMonetary = 2, Excluded = 3 }

/// <summary>Explicit, approved account classification (FX-2). No inference from account type or name: an account absent from the approved config is unclassified and blocks the run.</summary>
public sealed class FxClassificationConfig(IReadOnlyDictionary<Guid, FxAccountClass> approvedEntries)
{
    private readonly IReadOnlyDictionary<Guid, FxAccountClass> _entries = approvedEntries ?? throw new ArgumentNullException(nameof(approvedEntries));
    public bool TryClassify(Guid accountId, out FxAccountClass cls) => _entries.TryGetValue(accountId, out cls);
}

/// <summary>Ports (no implementation, no DI wiring in this slice).</summary>
public interface IFxClosingRateSource { FxSourcedRate? FindConfirmedClosing(string currencyCode, DateOnly asOf); }
public interface IFxClassificationStore { FxClassificationConfig? LoadApproved(); }

/// <summary>A foreign-currency monetary balance: outstanding foreign amount and the base carrying including earlier remeasurements (delta basis, FX-1).</summary>
public sealed record FxOpenBalance(Guid AccountId, string CurrencyCode, FxItemSide Side, decimal ForeignOutstanding, decimal CarryingBase);

public sealed record FxRevaluationLine(Guid AccountId, string CurrencyCode, decimal ClosingRate, decimal Delta);

public enum FxRevaluationBlock { None, GateOff, NoApprovedClassification, UnclassifiedAccount, MissingConfirmedClosingRate }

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
    public FxRevaluationPlan Plan(IEnumerable<FxOpenBalance> balances, DateOnly asOf, int baseMinorUnits)
    {
        ArgumentNullException.ThrowIfNull(balances);
        if (!gate.Enabled) return Blocked(FxRevaluationBlock.GateOff, null, null);
        var cfg = classification.LoadApproved();
        if (cfg is null) return Blocked(FxRevaluationBlock.NoApprovedClassification, null, null);
        var lines = new List<FxRevaluationLine>();
        foreach (var b in balances)
        {
            if (!cfg.TryClassify(b.AccountId, out var cls)) return Blocked(FxRevaluationBlock.UnclassifiedAccount, b.AccountId, b.CurrencyCode);
            if (cls != FxAccountClass.Monetary) continue;   // NonMonetary and Excluded are never remeasured
            var rate = rates.FindConfirmedClosing(b.CurrencyCode, asOf);
            if (rate is null || !FxRateControl.UsableForRevaluation(rate)) return Blocked(FxRevaluationBlock.MissingConfirmedClosingRate, b.AccountId, b.CurrencyCode);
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

/// <summary>FX-5: presentation translation is a reporting conversion only. It returns a value for display, never a ledger amount, and shares no path with transaction revaluation.</summary>
public static class FxPresentationTranslation
{
    public static decimal Translate(decimal baseAmount, decimal rate, int presentationMinorUnits) => CurrencyMath.ConvertToBase(baseAmount, rate, presentationMinorUnits);
}
