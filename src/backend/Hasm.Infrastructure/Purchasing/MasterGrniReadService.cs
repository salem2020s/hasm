using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Infrastructure.Purchasing;

/// <summary>What the (future SQL / ledger) adapter supplies for one company at ONE instant: the register receipt lines (authoritative rows), the base-currency GRNI ledger balance (credit-positive) and the count of pending purchase accounting entries.</summary>
public sealed record GrniReadFacts(IReadOnlyList<GrniReceiptLine> Lines, decimal LedgerBalanceCreditPositive, int PendingPurchaseAccountingEntries);

/// <summary>Read port. Company binding is the adapter's (company-scoped resolver); nothing in this port writes.</summary>
public interface IGrniReadSource
{
    Task<GrniReadFacts> ReadAsync(Guid companyId, CancellationToken ct = default);
}

/// <summary>Independent authority that decides whether an actor may read the GRNI register of ALL suppliers (F7). Cloud wiring supplies the adapter over the real permission contract; no permission code is invented here.</summary>
public interface IGrniAllSuppliersAuthority
{
    Task<bool> MayReadAllSuppliersAsync(Guid actor, Guid companyId, CancellationToken ct = default);
}

/// <summary>
/// The caller's read scope (F7). There is no "null means all suppliers": an absent scope denies, and the all-suppliers scope can only be obtained through <see cref="AllSuppliersAsync"/>, where an independent authority answers (a caller's own assertion of
/// unrestricted access is not accepted). Otherwise the scope is an explicit supplier set; an empty set reads nothing. Permission evaluation itself is Cloud's wiring.
/// </summary>
public sealed class GrniReadScope
{
    private GrniReadScope(bool permitted, IReadOnlySet<Guid>? suppliers, bool all) { Permitted = permitted; SupplierIds = suppliers; IsAllSuppliers = all; }
    public bool Permitted { get; }
    /// <summary>Null only for the authority-granted all-suppliers scope.</summary>
    public IReadOnlySet<Guid>? SupplierIds { get; }
    public bool IsAllSuppliers { get; }
    public static GrniReadScope None { get; } = new(false, new HashSet<Guid>(), false);
    public static GrniReadScope Only(IEnumerable<Guid> suppliers) { ArgumentNullException.ThrowIfNull(suppliers); return new(true, new HashSet<Guid>(suppliers), false); }
    public static async Task<GrniReadScope> AllSuppliersAsync(IGrniAllSuppliersAuthority authority, Guid actor, Guid companyId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(authority);
        if (actor == Guid.Empty || companyId == Guid.Empty) return None;
        return await authority.MayReadAllSuppliersAsync(actor, companyId, ct) ? new(true, null, true) : None;
    }
}

/// <summary>The company-wide <see cref="Close"/> verdict is present ONLY for an independently authorized all-suppliers caller. For a supplier-scoped caller it is null and <see cref="CloseDisclosed"/> is false: "not disclosed", never a fabricated zero or a partial verdict (review N4).</summary>
public sealed record GrniOpenItemsReport(GrniOpenItemPage Page, GrniCloseVerdict? Close, bool CloseDisclosed);

/// <summary>
/// M-PUR-04: application read service over the B2 <see cref="GrniOpenItemQuery"/> and <see cref="GrniCloseProbe"/>. The register is built ONCE from one fact read, then (1) the reconciliation identity and pending-entry probe run over the COMPANY register
/// (the identity is a company-level fact: it is never narrowed by a caller's supplier scope), and (2) the open items are scoped to the permitted suppliers BEFORE totals and paging.
/// The company-wide close verdict (identity, pending entries, "holds" and its codes) is returned ONLY to an independently authorized all-suppliers caller (review N4/R-N4): a supplier-scoped caller receives NO company verdict at all
/// (<see cref="GrniOpenItemsReport.Close"/> null, <see cref="GrniOpenItemsReport.CloseDisclosed"/> false), so a scoped user cannot see a "holds" that depends on other suppliers' data.
/// Broken identity and pending entries are reported with their stable codes, never hidden. It checks nothing for period close and activates nothing. Not permitted = Forbidden; a supplier outside the scope is indistinguishable from an empty result.
/// </summary>
public sealed class MasterGrniReadService(IGrniReadSource source, string baseCurrency)
{
    public const string ForbiddenCode = "grni_read_forbidden";

    public async Task<ConfigResult<GrniOpenItemsReport>> OpenItemsAsync(Guid companyId, GrniReadScope scope, Guid? supplierId, int offset, int limit, CancellationToken ct = default)
    {
        // F7: an absent scope denies
        if (scope is null || !scope.Permitted) return ConfigResult<GrniOpenItemsReport>.Fail(ConfigStatus.Forbidden, ForbiddenCode);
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
        // F8/N4: the close verdict (amounts, counts, Clear/Holds and its codes such as identity_broken / purchase_accounting_pending) is a COMPANY-WIDE fact. A supplier-scoped caller gets none of it, and no placeholder values
        if (scope.SupplierIds is not null) return ConfigResult<GrniOpenItemsReport>.Ok(new(page, null, false));
        return ConfigResult<GrniOpenItemsReport>.Ok(new(page, close, true));
    }
}
