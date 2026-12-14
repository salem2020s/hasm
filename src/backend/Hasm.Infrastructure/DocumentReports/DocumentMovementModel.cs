namespace Hasm.Infrastructure.DocumentReports;

/// <summary>The one dimension a movement report is grouped by (exactly one per request). <c>ItemGroup</c> is a LIVE classification (display only, never a sealed value).</summary>
public enum MovementGroupBy { None = 0, Party = 1, Item = 2, ItemGroup = 3, Warehouse = 4, Branch = 5 }

/// <summary>
/// Filters of the document movement report (REPORTING-REQUIREMENTS 3A item 5). <c>Family</c> is "sales" or "purchase" (never mixed on one view). The period is the DOCUMENT DATE, inclusive on both ends. Warehouses: empty = all.
/// <c>SalesBranches</c>/<c>PurchaseBranches</c>/<c>CommercialBranches</c> are the AUTHORIZATION restriction (null = every branch) applied inside the query before totals.
/// </summary>
public sealed record DocumentMovementQuery(string Family, string? DocType, Guid? PartyId, Guid? ItemId, Guid? ItemGroupId, IReadOnlyList<Guid> WarehouseIds, Guid? BranchId, DateOnly From, DateOnly To,
    IReadOnlyList<Guid>? CommercialBranches = null, IReadOnlyList<Guid>? PurchaseBranches = null, IReadOnlyList<Guid>? SalesBranches = null);

/// <summary>One detail row: a verified line of an approved document with its sealed values. <c>ItemGroupId</c> is the LIVE membership of the item (labelled live in every output).</summary>
public sealed record MovementLine(Guid DocumentId, string DocType, string OfficialNumber, DateOnly DocumentDate, Guid BranchId, Guid PartyId, string Currency, int LineNo, Guid ItemId, Guid UnitId, Guid? ItemGroupId, Guid? WarehouseId,
    decimal Quantity, decimal Net, decimal Tax, decimal Gross);

/// <summary>A subtotal of one dimension value inside one (document type, currency) block. <c>MixedUnits</c> is true when lines of more than one unit were added in the quantity.</summary>
public sealed record MovementGroup(string DocType, string Currency, string? Key, int Documents, int Lines, decimal Quantity, bool MixedUnits, decimal Net, decimal Tax, decimal Gross);

/// <summary>The total of one (document type, currency) block. Returns are never netted against invoices: each type is its own block.</summary>
public sealed record MovementTotal(string DocType, string Currency, int Documents, int Lines, decimal Quantity, bool MixedUnits, decimal Net, decimal Tax, decimal Gross);

/// <summary>The whole answer. <c>Complete</c> is false when at least one document was excluded because its sealed snapshot failed verification (listed in <c>UnverifiedDocumentIds</c>).</summary>
public sealed record DocumentMovementView(DocumentMovementQuery Query, IReadOnlyList<MovementLine> Lines, IReadOnlyList<MovementTotal> Totals, bool Complete, IReadOnlyList<Guid> UnverifiedDocumentIds, int IncludedDocuments);

/// <summary>Pure grouping and totals (no I/O). Ordering is total: (document type, currency, key) for groups and (date, official number, document id, line number) for lines.</summary>
public static class DocumentMovementCalculator
{
    public static IReadOnlyList<MovementLine> Order(IEnumerable<MovementLine> lines) =>
        [.. lines.OrderBy(l => l.DocumentDate).ThenBy(l => l.OfficialNumber, StringComparer.Ordinal).ThenBy(l => l.DocumentId).ThenBy(l => l.LineNo)];

    public static string? KeyOf(MovementLine l, MovementGroupBy by) => by switch
    {
        MovementGroupBy.Party => l.PartyId.ToString(),
        MovementGroupBy.Item => l.ItemId.ToString(),
        MovementGroupBy.ItemGroup => l.ItemGroupId?.ToString() ?? "",
        MovementGroupBy.Warehouse => l.WarehouseId?.ToString() ?? "",
        MovementGroupBy.Branch => l.BranchId.ToString(),
        _ => null,
    };

    public static IReadOnlyList<MovementTotal> Totals(IEnumerable<MovementLine> lines) =>
        [.. lines.GroupBy(l => (l.DocType, l.Currency)).OrderBy(g => g.Key.DocType, StringComparer.Ordinal).ThenBy(g => g.Key.Currency, StringComparer.Ordinal)
            .Select(g => new MovementTotal(g.Key.DocType, g.Key.Currency, g.Select(x => x.DocumentId).Distinct().Count(), g.Count(), g.Sum(x => x.Quantity), g.Select(x => x.UnitId).Distinct().Count() > 1, g.Sum(x => x.Net), g.Sum(x => x.Tax), g.Sum(x => x.Gross)))];

    public static IReadOnlyList<MovementGroup> Groups(IEnumerable<MovementLine> lines, MovementGroupBy by) =>
        [.. lines.GroupBy(l => (l.DocType, l.Currency, Key: KeyOf(l, by))).OrderBy(g => g.Key.DocType, StringComparer.Ordinal).ThenBy(g => g.Key.Currency, StringComparer.Ordinal).ThenBy(g => g.Key.Key, StringComparer.Ordinal)
            .Select(g => new MovementGroup(g.Key.DocType, g.Key.Currency, g.Key.Key, g.Select(x => x.DocumentId).Distinct().Count(), g.Count(), g.Sum(x => x.Quantity), g.Select(x => x.UnitId).Distinct().Count() > 1, g.Sum(x => x.Net), g.Sum(x => x.Tax), g.Sum(x => x.Gross)))];
}
