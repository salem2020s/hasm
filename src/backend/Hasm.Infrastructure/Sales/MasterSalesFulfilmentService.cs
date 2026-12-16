using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Infrastructure.Sales;

/// <summary>Company-scoped reads over the existing commercial store (adapters delegate to <c>CommercialDocumentService.GetAsync</c> and <c>DocumentLinkService.ListAsync</c>; unknown or other-company ids answer null / empty).</summary>
public interface ISalesFulfilmentReader
{
    Task<CommercialDocumentView?> GetDocumentAsync(Guid companyId, Guid documentId, CancellationToken ct = default);
    Task<IReadOnlyList<DocumentLinkView>> ListLinksAsync(Guid companyId, Guid documentId, CancellationToken ct = default);
}

/// <summary>Independent authority that decides whether an actor may read ALL branches of a company (F7). Cloud wiring supplies the adapter over the real permission/data-scope contract; nothing here invents a permission.</summary>
public interface ISalesAllBranchesAuthority
{
    Task<bool> MayReadAllBranchesAsync(Guid actor, Guid companyId, CancellationToken ct = default);
}

/// <summary>
/// The branch scope of a sales read (F7). There is NO "null means everything": an absent scope denies. A scope is either an explicit branch set or the all-branches scope, which can only be obtained through
/// <see cref="AllBranchesAsync"/> (an independent authority answers; a caller's own assertion is not accepted). Anything else is the empty, denying scope.
/// </summary>
public sealed class SalesBranchScope
{
    private SalesBranchScope(IReadOnlySet<Guid>? branches, bool all) { Branches = branches; All = all; }
    public IReadOnlySet<Guid>? Branches { get; }
    public bool All { get; }
    public static SalesBranchScope None { get; } = new(new HashSet<Guid>(), false);
    public static SalesBranchScope Only(IEnumerable<Guid> branches) { ArgumentNullException.ThrowIfNull(branches); return new(new HashSet<Guid>(branches), false); }
    public static async Task<SalesBranchScope> AllBranchesAsync(ISalesAllBranchesAuthority authority, Guid actor, Guid companyId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(authority);
        if (actor == Guid.Empty || companyId == Guid.Empty) return None;
        return await authority.MayReadAllBranchesAsync(actor, companyId, ct) ? new(null, true) : None;
    }
    public bool Permits(Guid branchId) => All || (Branches is not null && Branches.Contains(branchId));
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

    public async Task<ConfigResult<SalesOrderFulfilment>> ProgressAsync(Guid companyId, Guid orderId, SalesBranchScope? scope, CancellationToken ct = default)
    {
        if (scope is null) return ConfigResult<SalesOrderFulfilment>.Fail(ConfigStatus.NotFound, NotFound);   // F7: an absent scope denies; it never means "all branches"
        var doc = companyId == Guid.Empty ? null : await reader.GetDocumentAsync(companyId, orderId, ct);
        if (doc is null || doc.Id != orderId || doc.DocType != SalesDocumentTypes.SalesOrder || !scope.Permits(doc.BranchId))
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
