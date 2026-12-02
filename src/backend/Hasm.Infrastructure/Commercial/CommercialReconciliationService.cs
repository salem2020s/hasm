using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CommercialAccounting;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory;
using Npgsql;

namespace Hasm.Infrastructure.Commercial;

/// <summary>One section of the reconciliation report. <see cref="Implemented"/> false means the check does not exist yet (it can neither pass nor fail): the report is then incomplete.</summary>
public sealed record ReconciliationSection(string Name, bool Implemented, IReadOnlyList<ReconciliationFinding> Findings, string? UnavailableReason = null)
{
    public bool IsEmpty => Implemented && Findings.All(f => f.Count == 0);
}

/// <summary>
/// The reconciliation report of a company (Phase 3.13 S4-R1, D-318). CONTRACT: <c>AsOf</c> dates ONLY the <c>stock_valuation</c> section (the close probe, up to that date); <c>physical_track</c> always reads the CURRENT state. The one finding of <c>stock_valuation</c> is a yes/no flag (count 1 = the probe reports a blocker, 0 = none), not a number of differences. <see cref="Complete"/> is true only when every section of the approved definition (<see cref="CommercialReconciliationSections.All"/>) is implemented;
/// <see cref="Clean"/> is true only when it is complete AND every finding is zero. A report that is not complete is never clean (fail-closed): G7 AG-5 ("empty reconciliation reports") cannot be evidenced until the S4
/// accounting track and its pending-accounting section exist (the section exists since S4b; a company with pending items is not clean, and AG-5 itself is S4c).
/// </summary>
public sealed record CommercialReconciliationReport(DateOnly AsOf, IReadOnlyList<ReconciliationSection> Sections)
{
    public bool Complete => CommercialReconciliationSections.All.All(n => Sections.Any(s => s.Name == n && s.Implemented));
    public bool Clean => Complete && Sections.All(s => s.IsEmpty);
}

/// <summary>Stable names of the report sections (data, not error codes).</summary>
public static class CommercialReconciliationSections
{
    /// <summary>The existing inventory close probe (costing ledger versus the inventory accounts, failed stock postings, the negative-stock obligation account) up to the date.</summary>
    public const string StockValuation = "stock_valuation";
    /// <summary>The physical track of commercial documents against the stock postings and their journals (I1, I2, I8 of the invariant design, D-216 journal states).</summary>
    public const string PhysicalTrack = "physical_track";
    /// <summary>The commercial accounting track (S4b, D-327): the DERIVED pending state of the revenue and receivable event (one finding per reason of <see cref="CommercialAccountingPendingReasons"/>), read from the same query as the period-close probe. It reads the CURRENT state (not dated). Dormant where no executing sales type is registered.</summary>
    public const string CommercialAccounting = "commercial_accounting";
    public const string ValuationDifferences = "inventory_valuation_differences";
    /// <summary>Retained as the reason a section carries when it cannot be built (no section uses it since S4b).</summary>
    public const string UnavailableReason = "commercial_accounting_track_not_built";
    public static IReadOnlyList<string> All { get; } = [StockValuation, PhysicalTrack, CommercialAccounting];
}

/// <summary>
/// The authorized, READ-ONLY reconciliation service (D-318). It needs <c>company.reconciliation.view</c> at COMPANY scope (a branch grant is never enough: the report spans every branch); permissions are re-read on every call. The whole
/// report runs in ONE repeatable-read, read-only transaction (a consistent snapshot; PostgreSQL itself refuses any write in it), is company-scoped by the connection it opens, writes nothing (no document, stock, ledger or audit
/// row), and is deterministic (ordered checks, ordered samples). Nothing here is wired to a route or activates a flow.
/// </summary>
public sealed class CommercialReconciliationService(AccessService access, CompanyDatabaseResolver resolver, ICommercialPhysicalEffectRegistry effects, ICommercialDocumentTypeRegistry types)
{
    public async Task<ConfigResult<CommercialReconciliationReport>> ReportAsync(Guid user, Guid company, DateOnly asOf, CancellationToken ct = default)
    {
        if (!await access.IsAllowedAsync(user, company, PermissionCatalog.Codes.ReconciliationView, ScopeTarget.Company, ct)) return ConfigResult<CommercialReconciliationReport>.Fail(ConfigStatus.Forbidden, "forbidden");
        await using var conn = await resolver.OpenAsync(company, ct);
        await using var tx = await conn.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        await using (var ro = new NpgsqlCommand("SET TRANSACTION READ ONLY", conn, tx)) await ro.ExecuteNonQueryAsync(ct);
        var sections = await SectionsAsync(company, asOf, conn, tx, effects, types, ct);
        await tx.RollbackAsync(ct);   // nothing was written; a rollback releases the snapshot
        return ConfigResult<CommercialReconciliationReport>.Ok(new CommercialReconciliationReport(asOf, sections));
    }

    /// <summary>
    /// The three sections on a caller-owned transaction (read statements only): the ONE definition behind the report and the AG-5 evidence provider (S4c, D-331), so they cannot disagree. The caller owns the transaction and its isolation.
    /// </summary>
    internal static async Task<IReadOnlyList<ReconciliationSection>> SectionsAsync(Guid company, DateOnly asOf, NpgsqlConnection conn, NpgsqlTransaction tx, ICommercialPhysicalEffectRegistry effects, ICommercialDocumentTypeRegistry types, CancellationToken ct)
    {
        // the existing close probe as of the date; SoftClosed is the stricter reading (open negative-stock obligations also count)
        var period = new FiscalPeriodView(Guid.Empty, Guid.Empty, 0, asOf, asOf, FiscalPeriodState.SoftClosed, null, 0);
        var valuation = await new InventoryValuationPeriodCloseProbe().HasBlockersAsync(company, period, conn, tx, ct);
        var physical = await PhysicalTrackReconciliation.RunAsync(conn, tx, effects.PhysicalTypes, ct);
        var accounting = await CommercialAccountingPending.ReportAsync(conn, tx, types, ct);
        return
        [
            new ReconciliationSection(CommercialReconciliationSections.StockValuation, true, [new ReconciliationFinding(CommercialReconciliationSections.ValuationDifferences, valuation ? 1 : 0, [])]),
            new ReconciliationSection(CommercialReconciliationSections.PhysicalTrack, true, physical),
            new ReconciliationSection(CommercialReconciliationSections.CommercialAccounting, true, accounting),
        ];
    }
}
