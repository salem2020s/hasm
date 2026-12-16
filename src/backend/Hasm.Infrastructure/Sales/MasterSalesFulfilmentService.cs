using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Infrastructure.Sales;

/// <summary>Company-scoped reads over the existing commercial store (adapters delegate to <c>CommercialDocumentService.GetAsync</c> and <c>DocumentLinkService.ListAsync</c>; unknown or other-company ids answer null / empty).</summary>
public interface ISalesFulfilmentReader
{
    Task<CommercialDocumentView?> GetDocumentAsync(Guid companyId, Guid documentId, CancellationToken ct = default);
    Task<IReadOnlyList<DocumentLinkView>> ListLinksAsync(Guid companyId, Guid documentId, CancellationToken ct = default);
}

public sealed record SalesOrderFulfilment(Guid OrderId, CommercialMode Mode, IReadOnlyList<OrderLineProgress> Lines);

/// <summary>
/// M-SAL-02: scoped sales read service. The delivered and invoiced quantities come from the order's ACTUAL Fulfils / Invoices links (links FROM that order only; no new link kind is read or written), the ordered quantity from the order itself; the B2
/// <see cref="SalesFulfilmentProgress"/> does the arithmetic (tolerance 0). The company binds every read; a document outside the caller's branch scope, of another type or of another company is indistinguishable from an unknown id. Any inconsistency
/// (a link to a line the order does not have, over-delivery, over-invoicing, invoiced above delivered in separate mode) refuses with its code instead of clamping. Read-only: nothing is posted or activated.
/// </summary>
public sealed class MasterSalesFulfilmentService(ISalesFulfilmentReader reader)
{
    public const string NotFound = "sales_document_not_found";
    public const string LinkLineUnknown = "sales_link_line_unknown";

    public async Task<ConfigResult<SalesOrderFulfilment>> ProgressAsync(Guid companyId, Guid orderId, IReadOnlySet<Guid>? permittedBranches, CancellationToken ct = default)
    {
        var doc = companyId == Guid.Empty ? null : await reader.GetDocumentAsync(companyId, orderId, ct);
        if (doc is null || doc.Id != orderId || doc.DocType != SalesDocumentTypes.SalesOrder || (permittedBranches is not null && !permittedBranches.Contains(doc.BranchId)))
            return ConfigResult<SalesOrderFulfilment>.Fail(ConfigStatus.NotFound, NotFound);
        var links = (await reader.ListLinksAsync(companyId, orderId, ct)).Where(l => l.FromDocumentId == orderId).ToList();
        var known = doc.Lines.Select(l => l.LineNo).ToHashSet();
        if (links.Any(l => !known.Contains(l.FromLineNo))) return ConfigResult<SalesOrderFulfilment>.Fail(ConfigStatus.Conflict, LinkLineUnknown);
        var inputs = doc.Lines.OrderBy(l => l.LineNo).Select(l => new OrderLineFulfilmentInput(l.LineNo, l.Quantity,
            [.. links.Where(k => k.FromLineNo == l.LineNo && k.Kind == CommercialLinkKind.Fulfils).Select(k => k.Quantity)],
            [.. links.Where(k => k.FromLineNo == l.LineNo && k.Kind == CommercialLinkKind.Invoices).Select(k => k.Quantity)])).ToList();
        var results = SalesFulfilmentProgress.Calculate(inputs, doc.Mode);
        var bad = results.FirstOrDefault(r => !r.Accepted);
        if (bad is not null) return ConfigResult<SalesOrderFulfilment>.Fail(ConfigStatus.Conflict, bad.RefusalCode!);
        return ConfigResult<SalesOrderFulfilment>.Ok(new(orderId, doc.Mode, [.. results.Select(r => r.Progress!)]));
    }
}
