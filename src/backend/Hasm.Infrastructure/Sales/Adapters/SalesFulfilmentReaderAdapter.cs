using Hasm.Infrastructure.Commercial;

namespace Hasm.Infrastructure.Sales;

/// <summary>Production adapter of <see cref="ISalesFulfilmentReader"/>: pure delegation to the company-scoped reads <see cref="CommercialDocumentService.GetAsync"/> and <see cref="DocumentLinkService.ListAsync"/>. No authorization here by design: the branch scope and the actor are enforced by <c>MasterSalesFulfilmentService</c> (F4/F7).</summary>
public sealed class SalesFulfilmentReaderAdapter(CommercialDocumentService documents, DocumentLinkService links) : ISalesFulfilmentReader
{
    public Task<CommercialDocumentView?> GetDocumentAsync(Guid companyId, Guid documentId, CancellationToken ct = default) => documents.GetAsync(companyId, documentId, ct);

    public Task<IReadOnlyList<DocumentLinkView>> ListLinksAsync(Guid companyId, Guid documentId, CancellationToken ct = default) => links.ListAsync(companyId, documentId, ct);
}
