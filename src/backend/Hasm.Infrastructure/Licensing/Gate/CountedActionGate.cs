using Hasm.Infrastructure.Licensing.State;

namespace Hasm.Infrastructure.Licensing.Gate;

// Phase 4.2 L4c call-site abstraction (docs/PHASE-4.2-LICENSING-ARCHITECTURE.md 7.6, L4a notes L6/L9). INERT and UNWIRED: no posting service calls it, nothing registers it, nothing is enforced in production; activation stays blocked under D-569.
// One seam, one CATALOGUED action per counted call site of the 7.6 table. The call site names its action and the PERSISTED document id and posting occurrence; the gate derives the event key server-side (never from a request, a file or a client),
// builds the posting fact, consults the licence enforcement and the over-limit selection (D-595 option A) and returns the fact for the counter. The counting itself stays in the counter (company database, a migration request).

/// <summary>The closed set of counted call sites (7.6). A new posting path is a new member and a code review here and at its call site.</summary>
public enum CountedAction
{
    JournalManualPost, StockDocumentPost, StockAdjustmentPost,
    /// <summary>Stocktake approval: one count per stocktake, keyed by its adjustment source id (7.6 table), kind stock_adjustment.</summary>
    StocktakeApprove,
    CashVoucherApprove, CashTransferApprove, CommercialDocumentApprove,
    JournalReverse, StockReverse, StockAdjustmentReverse, CashVoucherReverse, CashTransferReverse, CommercialReverse,
}

public sealed record CountedActionSpec(TrialEventKind Kind, PostingNature Nature, LicensedOperation Operation);

public static class CountedActionCatalogue
{
    public static CountedActionSpec? SpecOf(CountedAction a) => a switch
    {
        CountedAction.JournalManualPost => new(TrialEventKind.JournalManual, PostingNature.BusinessTransaction, LicensedOperation.CountedPosting),
        CountedAction.StockDocumentPost => new(TrialEventKind.StockDocument, PostingNature.BusinessTransaction, LicensedOperation.CountedPosting),
        CountedAction.StockAdjustmentPost => new(TrialEventKind.StockAdjustment, PostingNature.BusinessTransaction, LicensedOperation.CountedPosting),
        CountedAction.StocktakeApprove => new(TrialEventKind.StockAdjustment, PostingNature.BusinessTransaction, LicensedOperation.CountedPosting),
        CountedAction.CashVoucherApprove => new(TrialEventKind.CashVoucher, PostingNature.BusinessTransaction, LicensedOperation.CountedPosting),
        CountedAction.CashTransferApprove => new(TrialEventKind.CashTransfer, PostingNature.BusinessTransaction, LicensedOperation.CountedPosting),
        CountedAction.CommercialDocumentApprove => new(TrialEventKind.CommercialDocument, PostingNature.BusinessTransaction, LicensedOperation.CountedPosting),
        CountedAction.JournalReverse => new(TrialEventKind.JournalReversal, PostingNature.Correction, LicensedOperation.CorrectionPosting),
        CountedAction.StockReverse => new(TrialEventKind.StockReversal, PostingNature.Correction, LicensedOperation.CorrectionPosting),
        CountedAction.StockAdjustmentReverse => new(TrialEventKind.StockAdjustmentReversal, PostingNature.Correction, LicensedOperation.CorrectionPosting),
        CountedAction.CashVoucherReverse => new(TrialEventKind.CashVoucherReversal, PostingNature.Correction, LicensedOperation.CorrectionPosting),
        CountedAction.CashTransferReverse => new(TrialEventKind.CashTransferReversal, PostingNature.Correction, LicensedOperation.CorrectionPosting),
        CountedAction.CommercialReverse => new(TrialEventKind.CommercialReversal, PostingNature.Correction, LicensedOperation.CorrectionPosting),
        _ => null,
    };

    /// <summary>The base kind a reversal action corrects (L9 coherence): null for a non-reversal action.</summary>
    public static TrialEventKind? CorrectedKind(CountedAction a) => a switch
    {
        CountedAction.JournalReverse => TrialEventKind.JournalManual,
        CountedAction.StockReverse => TrialEventKind.StockDocument,
        CountedAction.StockAdjustmentReverse => TrialEventKind.StockAdjustment,
        CountedAction.CashVoucherReverse => TrialEventKind.CashVoucher,
        CountedAction.CashTransferReverse => TrialEventKind.CashTransfer,
        CountedAction.CommercialReverse => TrialEventKind.CommercialDocument,
        _ => null,
    };
}

/// <summary>
/// What a call site reports, all taken from PERSISTED data of the posting being made: the company, the document id and its posting occurrence, the acting user, the channel and, for a reversal, the persisted original (id and occurrence).
/// A free-form adjustment "linked to X" is NOT a reversal (L6): the call site may use a reversal action only when the content is derived from the linked original.
/// </summary>
public sealed record CountedActionRequest(CountedAction Action, Guid CompanyId, Guid DocumentId, int PostingOccurrence, Guid ActorUserId, PostingChannel Channel, Guid? CorrectsDocumentId = null, int CorrectsOccurrence = 0);

/// <summary>The answer. <see cref="Fact"/> is the posting fact the call site must hand to the counter (null when refused). <see cref="TrialLimit"/> is the counter's <c>limit</c> argument taken from the SAME snapshot the gate decided on (review L3): the Trial limit under Trial rules, null when a licence lifts it; a call site never supplies its own limit.</summary>
public sealed record CountedActionDecision(bool Allowed, string Code, PostingFact? Fact, long? TrialLimit = null)
{
    public static CountedActionDecision Refuse(string code) => new(false, code, null);
}

/// <summary>The seam a posting service would call, inside its posting transaction, BEFORE counting. Never throws.</summary>
public interface ICountedActionGate
{
    CountedActionDecision Admit(CountedActionRequest request);
}

/// <summary>The registered default of a later wiring slice: allows and produces NO fact (so nothing is counted either). It is what "not enforced" means.</summary>
public sealed class NoOpCountedActionGate : ICountedActionGate
{
    public static NoOpCountedActionGate Instance { get; } = new();
    public CountedActionDecision Admit(CountedActionRequest request) => new(true, "not_enforced", null);
}

public static class CountedActionFacts
{
    /// <summary>Builds the posting fact SERVER-SIDE from persisted ids, or null (with a code) when the request is malformed or incoherent.</summary>
    public static (PostingFact? Fact, string Code) Build(CountedActionRequest? r)
    {
        if (r is null || !Enum.IsDefined(r.Action) || CountedActionCatalogue.SpecOf(r.Action) is not { } spec) return (null, "license_operation_unknown");
        if (r.CompanyId == Guid.Empty || r.DocumentId == Guid.Empty || r.ActorUserId == Guid.Empty || r.PostingOccurrence is < 1 or > TrialEventKeys.MaxOccurrence || !Enum.IsDefined(r.Channel)) return (null, "trial_event_invalid");
        TrialEventKey key;
        TrialEventKey? corrects = null;
        try
        {
            key = TrialEventKeys.ForPostedDocument(spec.Kind, r.DocumentId, r.PostingOccurrence);
            if (spec.Nature == PostingNature.Correction)
            {
                if (CountedActionCatalogue.CorrectedKind(r.Action) is not { } baseKind || r.CorrectsDocumentId is not { } target || target == Guid.Empty) return (null, "trial_event_invalid");   // a "correction" naming no original is not a correction (D-577 Q-7): it would count, so the call site must use a counted action
                corrects = TrialEventKeys.ForPostedDocument(baseKind, target, r.CorrectsOccurrence);
            }
            else if (r.CorrectsDocumentId is not null) return (null, "trial_event_nature_mismatch");
        }
        catch (ArgumentException) { return (null, "trial_event_invalid"); }
        var fact = new PostingFact(key, spec.Nature, r.Channel, corrects);
        return TrialEventKeys.IsCoherent(fact) ? (fact, "ok") : (null, "trial_event_nature_mismatch");
    }
}

/// <summary>
/// The enforcing implementation (NOT registered anywhere). Order, fail closed: malformed request, licence enforcement (read-only / Trial limit: the pure policy), then, for a licensed Full state, the D-595 option A rules: the company must be in the
/// customer's writable selection when companies exceed maxCompanies, and the actor must hold a seat when named seats are exceeded. A Trial or read-only state never reaches the selection rules. Any failure of a collaborator is a refusal.
/// </summary>
public sealed class LicenceCountedActionGate(ILicenceEnforcementGate enforcement, Func<LicenceSnapshot?> snapshot, IOverLimitSelectionSource selection) : ICountedActionGate
{
    public CountedActionDecision Admit(CountedActionRequest request)
    {
        try
        {
            var (fact, code) = CountedActionFacts.Build(request);
            if (fact is null) return CountedActionDecision.Refuse(code);
            var spec = CountedActionCatalogue.SpecOf(request.Action)!;
            var decision = enforcement.Check(new EnforcementRequest(spec.Operation));
            if (!decision.Allowed) return CountedActionDecision.Refuse(decision.Code);
            var state = snapshot();
            if (state is null) return CountedActionDecision.Refuse("license_read_only");
            if (state.Capability == Capability.ReadOnly) return CountedActionDecision.Refuse("license_read_only");   // the state changed between the two reads: never admit
            var scope = WriteScope.Check(state, selection, spec.Operation, request.CompanyId, request.ActorUserId);
            if (!scope.Writable) return CountedActionDecision.Refuse(scope.Code);
            long? limit = state.Basis == EntitlementBasis.Trial ? (state.Limits.TrialTransactions ?? 0) : null;
            return new(true, "allowed", fact, limit);
        }
        catch (Exception) { return CountedActionDecision.Refuse("license_read_only"); }
    }
}
