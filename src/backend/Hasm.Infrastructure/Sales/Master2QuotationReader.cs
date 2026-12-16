using Hasm.Infrastructure.Commercial;

namespace Hasm.Infrastructure.Sales;

/// <summary>Company-scoped read of one stored commercial document (wiring: <c>CommercialDocumentService.GetAsync(companyId, id, ct)</c>); null when it is unknown to the company.</summary>
public delegate Task<CommercialDocumentView?> Master2QuotationDocumentRead(Guid companyId, Guid documentId, CancellationToken ct);

/// <summary>
/// The branches the caller may read quotations of. There is no "null means all": an absent scope (<see cref="None"/>) reads nothing, and a wider scope must be built from an explicit branch set that the caller's authority has already decided (F7 pattern).
/// </summary>
public sealed class Master2QuotationBranchScope
{
    private readonly IReadOnlySet<Guid> _branches;
    private Master2QuotationBranchScope(IReadOnlySet<Guid> branches) => _branches = branches;
    public static Master2QuotationBranchScope None { get; } = new(new HashSet<Guid>());
    public static Master2QuotationBranchScope Only(IEnumerable<Guid> branches) { ArgumentNullException.ThrowIfNull(branches); return new(new HashSet<Guid>(branches)); }
    public bool IsEmpty => _branches.Count == 0;
    public bool Allows(Guid branchId) => _branches.Contains(branchId);
}

/// <summary>
/// M2-SAL-02: <see cref="IQuotationReader"/> over the STORED quotation. Number, status, customer, branch, currency and lines are read from the stored document; the caller never supplies an approval or status fact. An unknown quotation, another company's,
/// a document that is not a quotation, a quotation outside the caller's branch scope and an empty scope ALL answer null (no existence oracle; one indistinguishable answer, and the document read is not even attempted for an empty scope).
/// The stored line unit travels with the fact (N-26). A stored line without an item or a positive quantity makes the whole fact unusable (null, never a partial quotation). Read only, INERT.
/// </summary>
public sealed class Master2QuotationReader(Master2QuotationDocumentRead read, Master2QuotationBranchScope? scope) : IQuotationReader
{
    public async Task<QuotationFact?> ReadAsync(Guid companyId, Guid quotationId, CancellationToken ct = default)
    {
        if (scope is null || scope.IsEmpty || companyId == Guid.Empty || quotationId == Guid.Empty) return null;
        CommercialDocumentView? view;
        try { view = await read(companyId, quotationId, ct); }
        catch (OperationCanceledException) { throw; }
        catch { return null; }
        if (view is null || view.Id != quotationId || !string.Equals(view.DocType, SalesDocumentTypes.Quotation, StringComparison.Ordinal) || !scope.Allows(view.BranchId)) return null;
        if (view.Lines is null || view.Lines.Any(l => l.ItemId == Guid.Empty || l.Quantity <= 0m)) return null;
        return new QuotationFact(view.OfficialNumber, view.Status, view.PartyId, view.BranchId, view.Currency, [.. view.Lines.OrderBy(l => l.LineNo).Select(l => new QuotationLineFact(l.ItemId, l.Quantity, l.UnitId))]);
    }
}
