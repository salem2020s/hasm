using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Infrastructure.Purchasing;

/// <summary>What the (future SQL / ledger) adapter supplies for one company at ONE instant: the register receipt lines (authoritative rows), the base-currency GRNI ledger balance (credit-positive) and the count of pending purchase accounting entries.</summary>
public sealed record GrniReadFacts(IReadOnlyList<GrniReceiptLine> Lines, decimal LedgerBalanceCreditPositive, int PendingPurchaseAccountingEntries);

/// <summary>Read port. Company binding is the adapter's (company-scoped resolver); nothing in this port writes.</summary>
public interface IGrniReadSource
{
    Task<GrniReadFacts> ReadAsync(Guid companyId, CancellationToken ct = default);
}

/// <summary>The caller's authorized read scope: <c>SupplierIds</c> null = every supplier of the company; an empty set = nothing. Permission evaluation is the caller's/Cloud's wiring (no permission code is invented here).</summary>
public sealed record GrniReadScope(bool Permitted, IReadOnlySet<Guid>? SupplierIds);

public sealed record GrniOpenItemsReport(GrniOpenItemPage Page, GrniCloseVerdict Close);

/// <summary>
/// M-PUR-04: application read service over the B2 <see cref="GrniOpenItemQuery"/> and <see cref="GrniCloseProbe"/>. The register is built ONCE from one fact read, then (1) the reconciliation identity and pending-entry probe run over the COMPANY register
/// (the identity is a company-level fact: it is never narrowed by a caller's supplier scope, so a scoped user cannot see a "holds" that the whole ledger would refuse), and (2) the open items are scoped to the permitted suppliers BEFORE totals and paging.
/// Broken identity and pending entries are reported with their stable codes, never hidden. It checks nothing for period close and activates nothing. Not permitted = Forbidden; a supplier outside the scope is indistinguishable from an empty result.
/// </summary>
public sealed class MasterGrniReadService(IGrniReadSource source, string baseCurrency)
{
    public const string ForbiddenCode = "grni_read_forbidden";

    public async Task<ConfigResult<GrniOpenItemsReport>> OpenItemsAsync(Guid companyId, GrniReadScope scope, Guid? supplierId, int offset, int limit, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(scope);
        if (!scope.Permitted) return ConfigResult<GrniOpenItemsReport>.Fail(ConfigStatus.Forbidden, ForbiddenCode);
        if (companyId == Guid.Empty) return ConfigResult<GrniOpenItemsReport>.Fail(ConfigStatus.NotFound, ForbiddenCode);
        if (offset < 0 || limit < 1 || limit > GrniOpenItemQuery.MaxLimit) return ConfigResult<GrniOpenItemsReport>.Fail(ConfigStatus.Invalid, GrniOpenItemQuery.InvalidPaging);
        var facts = await source.ReadAsync(companyId, ct);
        var report = GrniRegister.Build(facts.Lines, baseCurrency);
        var close = GrniCloseProbe.Probe(facts.LedgerBalanceCreditPositive, report, facts.PendingPurchaseAccountingEntries);

        IEnumerable<GrniOpenItem> items = report.OpenItems;
        if (scope.SupplierIds is not null) items = items.Where(i => scope.SupplierIds.Contains(i.SupplierId));
        Guid? effective = supplierId;
        if (supplierId is Guid s && scope.SupplierIds is not null && !scope.SupplierIds.Contains(s)) items = [];
        var page = GrniOpenItemQuery.Run(items, effective, null, offset, limit);
        // F8: a supplier-scoped caller learns only whether the company identity holds and which stable codes apply; the company-wide ledger balance, register total, difference and pending count are never disclosed to it
        if (scope.SupplierIds is not null) close = close with { Reconciliation = new GrniReconciliation(0m, 0m, 0m, close.Reconciliation.Holds), PendingEntries = 0 };
        return ConfigResult<GrniOpenItemsReport>.Ok(new(page, close));
    }
}
