using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Infrastructure.Sales;

/// <summary>The boundary of the existing server draft creation (a fake in unit tests; the real one delegates to <c>CommercialDocumentService.CreateAsync</c>).</summary>
public interface IMaster2SalesDraftService
{
    Task<ConfigResult<CommercialDocumentView>> CreateAsync(Guid actor, Guid companyId, CommercialDocumentInput input, CancellationToken ct);
}

/// <summary>Delegation to <c>CommercialDocumentService.CreateAsync</c> (server pricing happens at submit, not here).</summary>
public sealed class Master2CommercialDocumentDraftService(CommercialDocumentService service) : IMaster2SalesDraftService
{
    public Task<ConfigResult<CommercialDocumentView>> CreateAsync(Guid actor, Guid companyId, CommercialDocumentInput input, CancellationToken ct) => service.CreateAsync(actor, companyId, input, ct);
}

/// <summary>
/// M2-SAL-01: <see cref="ISalesDraftPort"/> over the existing server draft creation. DRAFT ONLY: the one call it ever makes is create, so there is no submit, approval, posting or effect activation here, and the input type carries no price, so no quotation price can be copied.
/// An unregistered or unsupported document type, a duplicate idempotency key with another payload and every validation failure are the SERVICE result, returned unchanged (same status, code, fields and view). Only an empty actor or company is refused locally, before any call. INERT: unregistered.
/// </summary>
public sealed class Master2SalesDraftAdapter(IMaster2SalesDraftService service) : ISalesDraftPort
{
    public const string ScopeInvalid = "sales_draft_scope_invalid";

    public Task<ConfigResult<CommercialDocumentView>> CreateDraftAsync(Guid actor, Guid companyId, CommercialDocumentInput input, CancellationToken ct = default)
    {
        if (actor == Guid.Empty || companyId == Guid.Empty) return Task.FromResult(ConfigResult<CommercialDocumentView>.Fail(ConfigStatus.Invalid, ScopeInvalid));
        return service.CreateAsync(actor, companyId, input, ct);
    }
}
