using Hasm.Infrastructure.Sales.Returns;

namespace Hasm.Infrastructure.Sales;

/// <summary>Authoritative return facts of ONE original sales line, read by the (future) company-scoped adapter from the approved, sealed document and the earlier returns. The caller never supplies amounts or delivered identities.</summary>
public interface ISalesReturnFactsSource
{
    SalesReturnOriginal? ReadOriginal(Guid companyId, Guid documentId, int lineNo);
    /// <summary>The original line's SEALED snapshot amounts (net, tax, discount in base currency); null when the approved snapshot cannot be read (cost provenance missing).</summary>
    SalesReturnAmounts? ReadOriginalSnapshot(Guid companyId, Guid documentId, int lineNo);
    /// <summary>The cumulative amounts of EARLIER returns of the line; null when they cannot be read or derived (NEVER "nothing returned yet": an unknown cumulative is refused by the application with <c>sales_return_cost_not_provable</c>, it is never read as zero). A zero-valued answer is allowed only from a PROVEN fact that no earlier return exists.</summary>
    SalesReturnAmounts? ReadAlreadyReturned(Guid companyId, Guid documentId, int lineNo);
    Guid ReadItemId(Guid companyId, Guid documentId, int lineNo);
    IReadOnlyList<SalesDeliveredIdentity> ReadDeliveredIdentities(Guid companyId, Guid documentId, int lineNo);
    IReadOnlyList<SalesSerialFact> ReadSerials(Guid companyId, Guid itemId);
    /// <summary>Lot facts (with the effective expiry date) of the item; null when they cannot be read, which refuses a tracked return naming a lot (no expiry is assumed).</summary>
    IReadOnlyList<SalesLotFact>? ReadLots(Guid companyId, Guid itemId);
    int BaseMinorUnits { get; }
}

public sealed record SalesReturnApplicationRequest(Guid CompanyId, Guid OriginalDocumentId, int OriginalLineNo, SalesReturnRequest Return, IReadOnlyList<SalesTrackingRow> TrackingRows);

public sealed record SalesReturnApplicationPlan(SalesReturnAmounts Amounts, bool IsFinalReturn, IReadOnlyList<SalesTrackingMovement> TrackingMovements);

public sealed record SalesReturnApplicationResult(SalesReturnApplicationPlan? Plan, string? RefusalCode)
{
    public bool Accepted => Plan is not null;
    public static SalesReturnApplicationResult Refuse(string code) => new(null, code);
}

/// <summary>
/// M-SAL-04: NON-POSTING return application plan. Original quantity, sealed snapshot amounts and cumulative returned facts come from <see cref="ISalesReturnFactsSource"/>. A tracked original goes through the B1 lineage planner (lots/serials the original delivered,
/// minus earlier returns), then the SAME quantity plan runs the B2 proportional split (one rounding, exact residual on the final return, so all returns sum to the original). A missing original, a fact row of another document or line (cross-document lineage) or an
/// unreadable snapshot refuses. No journal, stock, revenue or cost effect; whether expired stock may re-enter by a return is NOT decided here (the planners do not decide it either; recorded as an open question, not invented). INERT, unregistered.
/// </summary>
public sealed class MasterSalesReturnApplication(ISalesReturnFactsSource facts)
{
    public const string LineageMismatch = "sales_return_original_lineage_mismatch";
    public const string ExpiryPolicyUndecided = "sales_return_expiry_policy_undecided";
    public const string TrackedFactsUnavailable = "sales_return_tracked_facts_unavailable";
    public const string TrackedFactsAmbiguous = "sales_return_tracked_facts_ambiguous";

    public SalesReturnApplicationResult Plan(SalesReturnApplicationRequest q)
    {
        ArgumentNullException.ThrowIfNull(q);
        var original = facts.ReadOriginal(q.CompanyId, q.OriginalDocumentId, q.OriginalLineNo);
        if (original is null) return SalesReturnApplicationResult.Refuse(SalesReturnRefusal.OriginalRequired);
        if (original.DocumentId != q.OriginalDocumentId || original.LineNo != q.OriginalLineNo) return SalesReturnApplicationResult.Refuse(LineageMismatch);

        IReadOnlyList<SalesTrackingMovement> movements = [];
        var amountsOriginal = original;
        if (original.IsTracked)
        {
            var itemId = facts.ReadItemId(q.CompanyId, q.OriginalDocumentId, q.OriginalLineNo);
            var lineage = SalesReturnLineagePlanner.Plan(original, q.Return, itemId, facts.ReadDeliveredIdentities(q.CompanyId, q.OriginalDocumentId, q.OriginalLineNo), q.TrackingRows, facts.ReadSerials(q.CompanyId, itemId));
            if (!lineage.Accepted) return SalesReturnApplicationResult.Refuse(lineage.RefusalCode!);
            movements = lineage.Plan!.Movements;
            // Whether expired stock may re-enter by return is undecided, and the lineage check is about identity only. Every returned identity needs an AUTHORITATIVE fact: an identity without one (or a lot whose facts cannot be read)
            // refuses, and an identity that carries an expiry date fails closed (no policy is invented). Only identities with a verified "no expiry" fact are accepted.
            var serialFacts = facts.ReadSerials(q.CompanyId, itemId);
            var lotFacts = movements.Any(m => m.Lot is not null) ? facts.ReadLots(q.CompanyId, itemId) : [];
            foreach (var m in movements)
            {
                if (m.Serial is not null)
                {
                    // review N2: ALL matching facts are considered, never the first one; any expiry date refuses, and more than one matching fact is ambiguous
                    var s = serialFacts.Where(x => x.ItemId == itemId && string.Equals(x.Serial, m.Serial, StringComparison.Ordinal)).ToList();
                    if (s.Count == 0) return SalesReturnApplicationResult.Refuse(TrackedFactsUnavailable);
                    if (s.Any(x => x.ExpiresOn is not null)) return SalesReturnApplicationResult.Refuse(ExpiryPolicyUndecided);
                    if (s.Count > 1) return SalesReturnApplicationResult.Refuse(TrackedFactsAmbiguous);
                }
                else if (m.Lot is not null)
                {
                    var l = lotFacts is null ? [] : lotFacts.Where(x => x.ItemId == itemId && string.Equals(x.LotCode, m.Lot, StringComparison.Ordinal)).ToList();
                    if (l.Count == 0) return SalesReturnApplicationResult.Refuse(TrackedFactsUnavailable);
                    if (l.Any(x => x.ExpiresOn is not null)) return SalesReturnApplicationResult.Refuse(ExpiryPolicyUndecided);
                    if (l.Count > 1) return SalesReturnApplicationResult.Refuse(TrackedFactsAmbiguous);
                }
            }
            amountsOriginal = original with { IsTracked = false };   // lineage has validated the identities; the proportional split is a quantity rule
        }
        else if (q.TrackingRows.Count > 0) return SalesReturnApplicationResult.Refuse(SalesReturnLineageRefusal.RowsOnUntrackedOriginal);

        var snapshot = facts.ReadOriginalSnapshot(q.CompanyId, q.OriginalDocumentId, q.OriginalLineNo);
        var alreadyReturned = facts.ReadAlreadyReturned(q.CompanyId, q.OriginalDocumentId, q.OriginalLineNo);
        if (snapshot is null || alreadyReturned is null)
        {
            // Unknown sealed amounts or unknown cumulative returns are NEVER replaced by zero and never reach the plan. The quantity rules keep their precedence (the same eligibility check the plan runs first).
            var elig = SalesReturnEligibilityCheck.Check(amountsOriginal, q.Return);
            return SalesReturnApplicationResult.Refuse(elig.Eligible ? SalesReturnProportionalPlan.CostNotProvable : elig.RefusalCode!);
        }
        var plan = SalesReturnProportionalPlan.Plan(amountsOriginal, q.Return, snapshot, alreadyReturned, facts.BaseMinorUnits, true);
        return plan.Accepted ? new(new SalesReturnApplicationPlan(plan.Amounts!, plan.IsFinalReturn, movements), null) : SalesReturnApplicationResult.Refuse(plan.RefusalCode!);
    }
}
