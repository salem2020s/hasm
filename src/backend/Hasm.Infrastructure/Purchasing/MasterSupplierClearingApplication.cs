namespace Hasm.Infrastructure.Purchasing;

/// <summary>The clearing state each receipt line of an accepted plan WILL have once the plan is appended (projection only; nothing is written).</summary>
public sealed record ProjectedClearingLineState(Guid ReceiptDocumentId, int ReceiptLineNo, ReceiptLineClearingState State);

public sealed record ClearingApplicationResult(SupplierInvoiceClearingPlan? Plan, string? RefusalCode, int? RefusedLine, IReadOnlyList<ProjectedClearingLineState> ProjectedStates)
{
    public bool Accepted => Plan is not null;
    public static ClearingApplicationResult Refuse(string code, int? line = null) => new(null, code, line, []);
}

/// <summary>
/// M-PUR-03: the application-level supplier-invoice clearing PLAN. It composes the existing <see cref="SupplierInvoiceClearingService"/> (receipt facts read through <see cref="IClearingFactsReader"/>, never request totals; the expected-tax seam
/// <see cref="IExpectedTaxSource"/> and the fail-closed partial-invoice policy E-7 untouched) with the B2 <see cref="SupplierInvoiceClearingState"/> model: for the accepted plan it derives the state every touched receipt line will have after the append
/// (Uncleared / PartiallyCleared / Cleared / FinalResidualCleared) and refuses when the projected register would be inconsistent. Exactly ONE accounting-only plan comes out per eligible invoice (one journal, one set of register rows). It creates no stock,
/// posts nothing and writes nothing; the caller posts the journal and appends the rows (S6 SQL, N-1). INERT, unregistered.
/// </summary>
public sealed class MasterSupplierClearingApplication(IClearingFactsReader facts, IExpectedTaxSource taxSource)
{
    public const string ProjectionInconsistent = "clearing_projection_inconsistent";
    private readonly SupplierInvoiceClearingService _service = new(facts, taxSource);

    public ClearingApplicationResult Plan(SupplierInvoiceClearingRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var plan = _service.Plan(request);
        if (!plan.Accepted) return ClearingApplicationResult.Refuse(plan.RefusalCode!, plan.RefusedLine);
        var p = plan.Plan!;
        var states = new List<ProjectedClearingLineState>();
        foreach (var s in p.Snapshots)
        {
            var cleared = p.Clearing.Lines.Where(l => l.ReceiptDocumentId == s.ReceiptDocumentId && l.ReceiptLineNo == s.ReceiptLineNo).ToList();
            var qty = s.QuantityConsumed + cleared.Sum(l => l.Quantity);
            var amount = s.AmountConsumed + cleared.Sum(l => l.GrniDebit);
            var line = new GrniReceiptLine(s.ReceiptDocumentId, s.ReceiptLineNo, request.Invoice.SupplierId, request.BaseCurrency, s.QuantityReceived, s.RetainedValuationRounded, qty, amount);
            var st = SupplierInvoiceClearingState.Derive(line, request.BaseCurrency, cleared.Any(l => l.IsFinalResidual));
            if (st.State is null) return ClearingApplicationResult.Refuse(st.InconsistencyCode ?? ProjectionInconsistent);
            states.Add(new ProjectedClearingLineState(s.ReceiptDocumentId, s.ReceiptLineNo, st.State.Value));
        }
        return new ClearingApplicationResult(p, null, null, states);
    }
}
