namespace Hasm.Infrastructure.Purchasing;

public sealed record GrniOpenItemPage(IReadOnlyList<GrniOpenItem> Items, int Total, IReadOnlyList<GrniSupplierTotal> SupplierTotals);

/// <summary>B2-PUR-6 (PHASE-3.15 S9): pure filter, order and paging of GRNI open items. Order = receipt document id, then line number. Supplier totals are computed over ALL filtered items, never the page. No aging buckets (not approved).</summary>
public static class GrniOpenItemQuery
{
    public const int MaxLimit = 200;
    public const string InvalidPaging = "grni_query_invalid_paging";

    public static GrniOpenItemPage Run(IEnumerable<GrniOpenItem> items, Guid? supplierId, string? currencyCode, int offset, int limit)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (offset < 0 || limit < 1 || limit > MaxLimit) throw new ArgumentOutOfRangeException(nameof(limit), InvalidPaging);
        var f = items.Where(i => (supplierId is null || i.SupplierId == supplierId) && (currencyCode is null || string.Equals(i.CurrencyCode, currencyCode, StringComparison.Ordinal)))
            .OrderBy(i => i.ReceiptDocumentId).ThenBy(i => i.LineNo).ToList();
        var totals = f.GroupBy(o => (o.SupplierId, o.CurrencyCode)).OrderBy(g => g.Key.SupplierId).ThenBy(g => g.Key.CurrencyCode, StringComparer.Ordinal)
            .Select(g => new GrniSupplierTotal(g.Key.SupplierId, g.Key.CurrencyCode, g.Sum(x => x.OpenValue), g.Count())).ToList();
        return new(f.Skip(offset).Take(limit).ToList(), f.Count, totals);
    }
}
