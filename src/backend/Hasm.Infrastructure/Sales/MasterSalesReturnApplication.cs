using Hasm.Infrastructure.Sales.Returns;

namespace Hasm.Infrastructure.Sales;

/// <summary>Authoritative return facts of ONE original sales line, read by the (future) company-scoped adapter from the approved, sealed document and the earlier returns. The caller never supplies amounts or delivered identities.</summary>
public interface ISalesReturnFactsSource
{
    SalesReturnOriginal? ReadOriginal(Guid companyId, Guid documentId, int lineNo);
    /// <summary>The original line's SEALED snapshot amounts (net, tax, discount in base currency); null when the approved snapshot cannot be read (cost provenance missing).</summary>
    SalesReturnAmounts? ReadOriginalSnapshot(Guid companyId, Guid documentId, int lineNo);
    SalesReturnAmounts ReadAlreadyReturned(Guid companyId, Guid documentId, int lineNo);
    Guid ReadItemId(Guid companyId, Guid documentId, int lineNo);
    IReadOnlyList<SalesDeliveredIdentity> ReadDeliveredIdentities(Guid companyId, Guid documentId, int lineNo);
    IReadOnlyList<SalesSerialFact> ReadSerials(Guid companyId, Guid itemId);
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
            // Whether expired stock may re-enter by return is undecided: a returned serial that carries an expiry date fails closed.
            var returned = movements.Where(m => m.Serial is not null).Select(m => m.Serial!).ToHashSet(StringComparer.Ordinal);
            if (returned.Count > 0 &&facts.ReadSerials(q.CompanyId, itemId).Any(s => s.ExpiresOn is not null && returned.Contains(s.Serial)))
                return SalesReturnApplicationResult.Refuse(ExpiryPolicyUndecided);
            amountsOriginal = original with { IsTracked = false };   // lineage has validated the identities; the proportional split is a quantity rule
        }
        else if (q.TrackingRows.Count > 0) return SalesReturnApplicationResult.Refuse(SalesReturnLineageRefusal.RowsOnUntrackedOriginal);

        var snapshot = facts.ReadOriginalSnapshot(q.CompanyId, q.OriginalDocumentId, q.OriginalLineNo);
        var plan = SalesReturnProportionalPlan.Plan(amountsOriginal, q.Return, snapshot ?? new SalesReturnAmounts(0m, 0m, 0m), facts.ReadAlreadyReturned(q.CompanyId, q.OriginalDocumentId, q.OriginalLineNo), facts.BaseMinorUnits, snapshot is not null);
        return plan.Accepted ? new(new SalesReturnApplicationPlan(plan.Amounts!, plan.IsFinalReturn, movements), null) : SalesReturnApplicationResult.Refuse(plan.RefusalCode!);
    }
}
