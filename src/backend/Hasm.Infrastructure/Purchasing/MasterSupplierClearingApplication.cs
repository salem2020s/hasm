namespace Hasm.Infrastructure.Purchasing;

/// <summary>The clearing state each receipt line of an accepted plan WILL have once the plan is appended (projection only; nothing is written).</summary>
public sealed record ProjectedClearingLineState(Guid ReceiptDocumentId, int ReceiptLineNo, ReceiptLineClearingState State);

public sealed record ClearingApplicationResult(SupplierInvoiceClearingPlan? Plan, string? RefusalCode, int? RefusedLine, IReadOnlyList<ProjectedClearingLineState> ProjectedStates)
{
    public bool Accepted => Plan is not null;
    public static ClearingApplicationResult Refuse(string code, int? line = null) => new(null, code, line, []);
}

/// <summary>A facts reader that states whether its expected-tax facts are authoritative. A reader that cannot know them (no approved tax source exists) reports false, and its zero is then NOT a statement that no tax applies.</summary>
public interface IClearingTaxFactsStatus
{
    bool ExpectedTaxKnown { get; }
}

/// <summary>
/// The EXPLICIT establishment that the wrapped reader's expected-tax facts are authoritative (review N1). Expected tax is unknown unless a reader says so: a plain <see cref="IClearingFactsReader"/> (including a decorator around an
/// unknown-tax reader) is never treated as known. Compose this only around a reader whose receipt rows really carry the authoritative tax.
/// Review L3: wrapping a reader that itself reports <c>ExpectedTaxKnown == false</c> (such as the SQL reader today) is REFUSED at construction, so an unknown-tax reader can never be turned into an accepted zero-tax plan by wrapping it.
/// </summary>
public sealed class EstablishedTaxFacts : IClearingFactsReader, IClearingTaxFactsStatus
{
    private readonly IClearingFactsReader _inner;

    public EstablishedTaxFacts(IClearingFactsReader inner)
    {
        ArgumentNullException.ThrowIfNull(inner);
        if (inner is IClearingTaxFactsStatus { ExpectedTaxKnown: false })
            throw new ArgumentException("a facts reader that reports its expected tax as unknown cannot be established as authoritative", nameof(inner));
        _inner = inner;
    }

    /// <summary>True only while the wrapped reader does not report unknown tax (re-checked on every read of the status).</summary>
    public bool ExpectedTaxKnown => _inner is not IClearingTaxFactsStatus { ExpectedTaxKnown: false };
    public IReadOnlyList<ReceiptLineFacts> ReadReceiptFacts(IReadOnlyCollection<(Guid ReceiptDocumentId, int LineNo)> keys) => _inner.ReadReceiptFacts(keys);
    public IReadOnlyList<ReceiptRecognitionFact> ReadReceiptRecognition(IReadOnlyCollection<Guid> ids) => _inner.ReadReceiptRecognition(ids);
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
        // unknown tax must never become an accepted zero-tax transaction: when the facts reader cannot know the expected tax (the SQL reader: no approved source exists), EVERY line needs a resolved, evidenced source answer that equals the invoice tax,
        // even an invoice that declares no tax at all (the gate of the service skips lines that look untaxed, which is only sound when the receipt facts are authoritative)
        // review N1: DEFAULT DENY. Only a reader that explicitly reports ExpectedTaxKnown == true is authoritative; a reader without the status (e.g. a plain decorator) is unknown
        if (facts is not IClearingTaxFactsStatus { ExpectedTaxKnown: true })
            foreach (var l in request.Invoice.Lines)
            {
                ExpectedTaxResult? a;
                try { a = taxSource.Resolve(new(l.ReceiptDocumentId, l.ReceiptLineNo, null, l.BaseNet, l.BaseTax, request.TaxPoint)); }
                catch (Exception) { return ClearingApplicationResult.Refuse(ExpectedTaxRefusal.SourceAnswerUnusable); }
                if (a is null) return ClearingApplicationResult.Refuse(ExpectedTaxRefusal.SourceAnswerUnusable);
                if (!a.Resolved) return ClearingApplicationResult.Refuse(a.RefusalCode ?? ExpectedTaxRefusal.SourceNotConfigured, l.InvoiceLineNo);
                if (a.ExpectedTax < 0m || string.IsNullOrWhiteSpace(a.EvidenceRef)) return ClearingApplicationResult.Refuse(ExpectedTaxRefusal.SourceAnswerUnusable, l.InvoiceLineNo);
                if (a.ExpectedTax != l.BaseTax) return ClearingApplicationResult.Refuse(ExpectedTaxRefusal.DiffersFromExpectedSource, l.InvoiceLineNo);
            }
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

public enum PurchaseInvoiceMode { Direct = 1, Separate = 2 }

public static class PurchaseModeRefusal
{
    public const string ModeNotApproved = "purchase_invoice_mode_not_approved";
    public const string AdjustmentNotSupported = "purchase_invoice_adjustment_not_supported";
    public const string ReceiptIncompatible = "receipt_incompatible_with_separate_invoice";
}

public sealed record DirectInvoiceApplicationRequest(DirectInvoiceInput Invoice, IReadOnlyDictionary<Guid, TaxDeclaration> Taxes, ValidatedSupplierLiabilityAccount? SupplierControlAccount, string BaseCurrency, bool IsAdjustment = false);

/// <summary>
/// M-PUR-07: the direct / separate supplier-invoice boundary as one application gate. Which modes exist is the CALLER's configuration (default: none, fail closed; no production type registration is made here). Direct mode plans through the existing
/// <see cref="DirectSupplierInvoicePlanner"/>: its stock side belongs to the stock engine and is never posted by purchasing, and the invoice journal carries no inventory line, so exactly ONE stock effect results. Separate mode plans through
/// <see cref="MasterSupplierClearingApplication"/> against receipt lines and refuses a receipt that was created by a direct invoice (its stock is already valued: a second invoice would value it twice). Adjustments are refused in both modes; an
/// undeclared tax is refused by the planner. Plans only; nothing is posted or written.
/// </summary>
public sealed class MasterPurchaseModeApplication(IReadOnlySet<PurchaseInvoiceMode> approvedModes, Func<Guid, bool> isDirectInvoiceReceipt, MasterSupplierClearingApplication clearing)
{
    public DirectInvoicePlanResult PlanDirect(DirectInvoiceApplicationRequest q)
    {
        ArgumentNullException.ThrowIfNull(q);
        if (!approvedModes.Contains(PurchaseInvoiceMode.Direct)) return DirectInvoicePlanResult.Refuse(PurchaseModeRefusal.ModeNotApproved);
        if (q.IsAdjustment) return DirectInvoicePlanResult.Refuse(PurchaseModeRefusal.AdjustmentNotSupported);
        return DirectSupplierInvoicePlanner.Plan(q.Invoice, q.Taxes, q.SupplierControlAccount, q.BaseCurrency);
    }

    public ClearingApplicationResult PlanSeparate(SupplierInvoiceClearingRequest request, bool isAdjustment = false)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!approvedModes.Contains(PurchaseInvoiceMode.Separate)) return ClearingApplicationResult.Refuse(PurchaseModeRefusal.ModeNotApproved);
        if (isAdjustment) return ClearingApplicationResult.Refuse(PurchaseModeRefusal.AdjustmentNotSupported);
        foreach (var l in request.Invoice.Lines)
            if (isDirectInvoiceReceipt(l.ReceiptDocumentId)) return ClearingApplicationResult.Refuse(PurchaseModeRefusal.ReceiptIncompatible, l.InvoiceLineNo);
        return clearing.Plan(request);
    }
}
