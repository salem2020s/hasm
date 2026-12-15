using System.Text.RegularExpressions;
using Hasm.Infrastructure.Ledger.Fx;

namespace Hasm.Infrastructure.Ledger.FxRates;

/// <summary>
/// Domain model of the 0081 candidate (docs/strategy/mig/final/company/0081_company_fx_rate_sources.sql.candidate): rate sources, the rate-kind vocabulary, sourced rates and the write-once account classification.
/// INERT: no table, no seeding (NO source and NO rate is invented, FX-3), nothing posts, revalues or remeasures; Q-FX-003/006 remain external evidence and FX activation stays closed.
/// The kind enum is the single <see cref="FxRateKind"/> (numbers 1 spot, 2 closing, 3 estimated; D-666).
/// </summary>
public sealed record FxRateSource(Guid Id, string Code, string NameAr, string NameEn, string? Description, bool Active, long Revision, Guid CreatedBy, DateTimeOffset CreatedAtUtc, DateTimeOffset UpdatedAtUtc);

public sealed record FxRateSourceInput(string? Code, string? NameAr, string? NameEn, string? Description);

/// <summary>Row of the 0081 kind table: what a kind may do. Spot feeds the posting rate (0008); estimated is a separately controlled estimate (IAS 21.19A); closing feeds revaluation reads only. A new kind is a new row, never a changed rule.</summary>
public sealed record FxRateKindRule(FxRateKind Kind, string Name, bool FeedsPostingRate, bool IsEstimate);

public static class FxRateKindTable
{
    public static readonly IReadOnlyList<FxRateKindRule> All =
    [
        new(FxRateKind.Spot, "spot", true, false),
        new(FxRateKind.Closing, "closing", false, false),
        new(FxRateKind.Estimated, "estimated", false, true),
    ];

    public static FxRateKindRule? Find(FxRateKind kind) => All.FirstOrDefault(k => k.Kind == kind);
}

/// <summary>A sourced rate row in the shape of the 0081 table (Status numbering 1 proposed, 2 confirmed, 3 superseded, 4 rejected; the same <see cref="FxRateStatus"/> as the contract).</summary>
public sealed record FxRateRecord(
    Guid Id, Guid CompanyId, string CurrencyCode, FxRateKind Kind, decimal Rate, DateOnly AsOf, Guid? SourceId, string? SourceReference, string? EvidenceReference, string? EstimateNote,
    Guid EnteredBy, DateTimeOffset EnteredAtUtc, FxRateStatus Status, Guid? DecidedBy, DateTimeOffset? DecidedAtUtc, string? DecisionNote, Guid? SupersededBy, long? PostingRateLink, long Revision);

/// <summary>Stable refusal codes of the 0081 guards.</summary>
public static class FxRateCodes
{
    public const string SourceCodeInvalid = "fx_source_code_invalid";
    public const string SourceNameInvalid = "fx_source_name_invalid";
    public const string SourceDescriptionInvalid = "fx_source_description_invalid";
    public const string SourceDuplicateCode = "fx_source_code_duplicate";
    public const string SourceNotFound = "fx_source_not_found";
    public const string RateNotFound = "fx_rate_not_found";
    public const string KindInvalid = "fx_rate_kind_invalid";
    public const string CurrencyInvalid = "fx_currency_invalid";
    public const string RateInvalid = "fx_rate_invalid";
    public const string EvidenceInvalid = "fx_evidence_invalid";
    public const string ObservedNeedsSourceAndEvidence = "fx_observed_rate_needs_source_and_evidence";
    public const string EstimatedNeedsNoteAndEvidence = "fx_estimated_rate_needs_note_and_evidence";
    public const string NotProposed = "fx_rate_not_proposed";
    public const string SelfDecision = "fx_independent_decision_required";
    public const string NotPermitted = "fx_decision_not_permitted";
    public const string DuplicateConfirmed = "fx_confirmed_rate_exists";
    public const string DecisionNoteRequired = "fx_rejection_note_required";
    public const string LinkRule = "fx_posting_rate_link_rule";
    public const string SupersedeInvalid = "fx_supersede_invalid";
    public const string SupersedeSelf = "fx_rate_cannot_supersede_itself";
    public const string ClassificationInvalid = "fx_classification_invalid";
    public const string ClassificationExists = "fx_classification_exists";
    public const string ClassificationSelfApproval = "fx_classification_self_approval";
}

/// <summary>A write the 0081 trigger or CHECK would refuse (the in-memory stores throw it where the database raises an exception).</summary>
public sealed class FxRuleViolationException(string rule) : InvalidOperationException(rule)
{
    public string Rule { get; } = rule;
}

public static class FxRateSourceRules
{
    public const int MaxName = 120, MaxDescription = 1000, MaxReference = 200, MaxEvidence = 200, MaxEstimateNote = 2000, MaxDecisionNote = 500, MaxClassificationBasis = 500;
    private static readonly Regex CodePattern = new("^[A-Z0-9][A-Z0-9._-]{0,29}$", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    internal static bool Trimmed(string? s, int max) => s is not null && s == s.Trim() && s.Length >= 1 && s.Length <= max;

    /// <summary>The source CHECK k_f961c8bd: code pattern, names trimmed 1..120, description null or 1..1000. Returns a stable code or null.</summary>
    public static string? ValidateSource(FxRateSourceInput? i)
    {
        if (i is null || i.Code is null || !CodePattern.IsMatch(i.Code)) return FxRateCodes.SourceCodeInvalid;
        if (!Trimmed(i.NameAr, MaxName) || !Trimmed(i.NameEn, MaxName)) return FxRateCodes.SourceNameInvalid;
        if (i.Description is not null && (i.Description.Length < 1 || i.Description.Length > MaxDescription)) return FxRateCodes.SourceDescriptionInvalid;
        return null;
    }

    /// <summary>The proposal guard (0081 f_6332ac72 INSERT branch and the table CHECKs): status 1 revision 1, kind-dependent rules read from the kind table.</summary>
    public static string? ValidateProposal(FxRateRecord r)
    {
        if (r.Status != FxRateStatus.Proposed || r.Revision != 1 || r.DecidedBy is not null || r.DecidedAtUtc is not null || r.SupersededBy is not null || r.PostingRateLink is not null || r.DecisionNote is not null) return FxRateCodes.NotProposed;
        var kind = FxRateKindTable.Find(r.Kind);
        if (kind is null) return FxRateCodes.KindInvalid;
        if (r.CurrencyCode is null || r.CurrencyCode.Length != 3 || !r.CurrencyCode.All(c => c is >= 'A' and <= 'Z')) return FxRateCodes.CurrencyInvalid;
        if (r.Rate <= 0) return FxRateCodes.RateInvalid;
        if ((r.SourceReference is not null && !Trimmed(r.SourceReference, MaxReference)) || (r.EvidenceReference is not null && !Trimmed(r.EvidenceReference, MaxEvidence))
            || (r.EstimateNote is not null && (r.EstimateNote.Length < 1 || r.EstimateNote.Length > MaxEstimateNote))) return FxRateCodes.EvidenceInvalid;
        if (kind.IsEstimate) { if (r.EstimateNote is null || r.EvidenceReference is null) return FxRateCodes.EstimatedNeedsNoteAndEvidence; }
        else if (r.SourceId is null || r.EvidenceReference is null || r.EstimateNote is not null) return FxRateCodes.ObservedNeedsSourceAndEvidence;
        return null;
    }
}

/// <summary>One account classification (0081 classification table): 1 monetary, 2 non-monetary only; written once, a change is a new row with a later effective date. The approver differs from the proposer.</summary>
public enum FxClassificationValue { Monetary = 1, NonMonetary = 2 }

public sealed record FxClassificationRow(Guid AccountId, DateOnly EffectiveFrom, FxClassificationValue Class, string Basis, Guid ProposedBy, Guid ApprovedBy, DateTimeOffset CreatedAtUtc);

public static class FxClassificationRules
{
    /// <summary>CHECK k_a1840bd9: class 1 or 2, approver differs from proposer, basis trimmed 1..500.</summary>
    public static string? Validate(FxClassificationRow r)
    {
        if (!Enum.IsDefined(r.Class)) return FxRateCodes.ClassificationInvalid;
        if (r.ApprovedBy == r.ProposedBy || r.ApprovedBy == Guid.Empty) return FxRateCodes.ClassificationSelfApproval;
        return FxRateSourceRules.Trimmed(r.Basis, FxRateSourceRules.MaxClassificationBasis) ? null : FxRateCodes.ClassificationInvalid;
    }
}

/// <summary>Insert-only classification log (primary key (account, effective date); UPDATE and DELETE refused by the 0081 trigger). Reads only a row whose own approver is independent (never infers a class from an account type or name).</summary>
public sealed class InMemoryFxClassificationLog
{
    private readonly object _gate = new();
    private readonly Dictionary<(Guid, DateOnly), FxClassificationRow> _rows = new();
    public int Count { get { lock (_gate) return _rows.Count; } }

    /// <summary>False when (account, effective date) exists. Throws <see cref="FxRuleViolationException"/> for a row the CHECK refuses.</summary>
    public bool TryAdd(FxClassificationRow r)
    {
        if (Validate(r) is { } code) throw new FxRuleViolationException(code);
        lock (_gate) { if (_rows.ContainsKey((r.AccountId, r.EffectiveFrom))) return false; _rows[(r.AccountId, r.EffectiveFrom)] = r; return true; }
    }

    private static string? Validate(FxClassificationRow r) => FxClassificationRules.Validate(r);

    /// <summary>The classification of an account as of a date: the latest row effective on or before it; null = unclassified (the run refuses, fail closed).</summary>
    public FxClassificationRow? Effective(Guid accountId, DateOnly asOf)
    { lock (_gate) return _rows.Values.Where(x => x.AccountId == accountId && x.EffectiveFrom <= asOf).OrderByDescending(x => x.EffectiveFrom).FirstOrDefault(); }

    public void Update(Guid accountId, DateOnly from) => throw new FxRuleViolationException("classification_written_once");
    public void Delete(Guid accountId, DateOnly from) => throw new FxRuleViolationException("classification_written_once");
}
