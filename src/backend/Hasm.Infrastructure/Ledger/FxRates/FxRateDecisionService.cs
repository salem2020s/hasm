using Hasm.Infrastructure.Ledger.Fx;

namespace Hasm.Infrastructure.Ledger.FxRates;

/// <summary>
/// Propose / confirm / reject of sourced rates (0081, D-666). INERT: nothing here posts, revalues or remeasures; a confirmed rate is only a stored, sourced fact (the posting-rate link is a plain reference to an existing posting rate).
/// Every confirmation of a SPOT or ESTIMATED rate passes the FXQ-6 fail-closed seam FIRST (<see cref="FxQ6Refusal"/>): while the codes are unregistered it is refused before any read or write. A CLOSING confirmation needs the caller's existing closing permission (flag).
/// The decider is stamped with the store clock and must differ from the enterer (maker-checker, 0081 CHECK).
/// </summary>
public sealed class FxRateDecisionService(IFxRateRecordStore store, IFxQ6CodeRegistry? q6 = null)
{
    private readonly IFxQ6CodeRegistry _q6 = q6 ?? UnregisteredFxQ6CodeRegistry.Instance;

    public async Task<FxDecisionResult> ProposeAsync(Guid companyId, Guid enteredBy, string currency, FxRateKind kind, decimal rate, DateOnly asOf, Guid? sourceId, string? sourceReference, string? evidenceReference, string? estimateNote, CancellationToken ct)
    {
        var record = new FxRateRecord(Guid.NewGuid(), companyId, currency, kind, rate, asOf, sourceId, sourceReference, evidenceReference, estimateNote,
            enteredBy, store.NowUtc, FxRateStatus.Proposed, null, null, null, null, null, 1);
        if (enteredBy == Guid.Empty) return FxDecisionResult.Fail(FxRateCodes.NotPermitted);
        if (FxRateSourceRules.ValidateProposal(record) is { } bad) return FxDecisionResult.Fail(bad);
        if (sourceId is { } sid)
        {
            var src = await store.GetSourceAsync(sid, ct);
            if (src is null || !src.Active) return FxDecisionResult.Fail(FxRateCodes.SourceNotFound);
        }
        try { await store.AddAsync(record, ct); }
        catch (FxRuleViolationException e) { return FxDecisionResult.Fail(e.Rule); }
        return FxDecisionResult.Success(record);
    }

    public async Task<FxDecisionResult> ConfirmAsync(Guid companyId, Guid rateId, Guid decider, bool holdsConfirmPermission, long? postingRateLink, CancellationToken ct)
    {
        var rate = await store.GetAsync(companyId, rateId, ct);
        // The seam is evaluated before any state-dependent answer for a gated kind. A missing rate cannot reveal a kind, so it reports not found.
        if (rate is null) return FxDecisionResult.Fail(FxRateCodes.RateNotFound);
        if (FxQ6Refusal.ActionForConfirm(rate.Kind) is { } action)
        {
            if (FxQ6Refusal.Check(_q6, action, holdsConfirmPermission) is { } refused) return FxDecisionResult.Fail(refused);
        }
        else if (!holdsConfirmPermission) return FxDecisionResult.Fail(FxRateCodes.NotPermitted);
        if (rate.Status != FxRateStatus.Proposed) return FxDecisionResult.Fail(FxRateCodes.NotProposed);
        if (decider == Guid.Empty || decider == rate.EnteredBy) return FxDecisionResult.Fail(FxRateCodes.SelfDecision);
        var next = rate with { Status = FxRateStatus.Confirmed, DecidedBy = decider, DecidedAtUtc = store.NowUtc, PostingRateLink = postingRateLink, Revision = rate.Revision + 1 };
        try { await store.UpdateAsync(next, ct); }
        catch (FxRuleViolationException e) { return FxDecisionResult.Fail(e.Rule); }
        return FxDecisionResult.Success(next);
    }

    public async Task<FxDecisionResult> RejectAsync(Guid companyId, Guid rateId, Guid decider, bool holdsRejectPermission, string? note, CancellationToken ct)
    {
        var rate = await store.GetAsync(companyId, rateId, ct);
        if (rate is null) return FxDecisionResult.Fail(FxRateCodes.RateNotFound);
        if (!holdsRejectPermission) return FxDecisionResult.Fail(FxRateCodes.NotPermitted);
        if (rate.Status != FxRateStatus.Proposed) return FxDecisionResult.Fail(FxRateCodes.NotProposed);
        if (decider == Guid.Empty || decider == rate.EnteredBy) return FxDecisionResult.Fail(FxRateCodes.SelfDecision);
        if (note is null || note.Length < 1 || note.Length > FxRateSourceRules.MaxDecisionNote) return FxDecisionResult.Fail(FxRateCodes.DecisionNoteRequired);
        var next = rate with { Status = FxRateStatus.Rejected, DecidedBy = decider, DecidedAtUtc = store.NowUtc, DecisionNote = note, Revision = rate.Revision + 1 };
        try { await store.UpdateAsync(next, ct); }
        catch (FxRuleViolationException e) { return FxDecisionResult.Fail(e.Rule); }
        return FxDecisionResult.Success(next);
    }
}
