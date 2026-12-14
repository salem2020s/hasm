using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.Purchasing;
using Hasm.Infrastructure.Sales;

namespace Hasm.Infrastructure.DailyTransactions;

/// <summary>The document types of the daily transaction report (REPORTING-REQUIREMENTS item 6): sales invoices, purchase (supplier) invoices, sales returns and purchase returns.</summary>
public static class DailyTransactionTypes
{
    public static IReadOnlyList<string> All { get; } = [SalesDocumentTypes.SalesInvoice, SalesDocumentTypes.SalesReturn, PurchaseDocumentTypes.SupplierInvoice, PurchaseDocumentTypes.PurchaseReturn];
    public static IReadOnlyList<string> Sales { get; } = [SalesDocumentTypes.SalesInvoice, SalesDocumentTypes.SalesReturn];
    public static string FamilyOf(string docType) => SalesDocumentTypes.IsSalesType(docType) ? "sales" : "purchase";
}

/// <summary>The status filter: <c>Approved</c> is the default; <c>All</c> lists every status (the non-approved ones marked provisional).</summary>
public enum DailyStatusFilter { Approved = 0, Draft = 1, Submitted = 2, Rejected = 3, Cancelled = 4, All = 5 }

/// <summary>
/// Filters. The period is the DOCUMENT DATE (inclusive). <c>RepresentativeId</c> filters sales documents only (via <c>SalesDocumentHeader.RepresentativeId</c>). <c>CommercialBranches</c>, <c>PurchaseBranches</c> and <c>SalesBranches</c> are the AUTHORIZATION restriction
/// (null = every branch) applied inside the query before totals.
/// </summary>
public sealed record DailyTransactionQuery(DateOnly From, DateOnly To, Guid? PartyId, Guid? RepresentativeId, IReadOnlyList<Guid> WarehouseIds, Guid? BranchId, string? DocType, DailyStatusFilter Status,
    IReadOnlyList<Guid>? CommercialBranches = null, IReadOnlyList<Guid>? PurchaseBranches = null, IReadOnlyList<Guid>? SalesBranches = null);

/// <summary>One listed document. A non-approved document is <c>Provisional</c> and carries NO totals (a draft has no sealed snapshot: the totals are null, never computed).</summary>
public sealed record DailyDocument(Guid DocumentId, string DocType, string Family, string? OfficialNumber, DateOnly DocumentDate, Guid BranchId, Guid PartyId, string Currency, string StatusLabel, bool Provisional, decimal? Net, decimal? Tax, decimal? Gross);

/// <summary>Period summary of APPROVED, verified documents only: per (family, document type, currency). Never across currencies, never including a provisional document.</summary>
public sealed record DailySummaryRow(string Family, string DocType, string Currency, int Documents, decimal Net, decimal Tax, decimal Gross);

public sealed record DailyTransactionView(DailyTransactionQuery Query, IReadOnlyList<DailyDocument> Documents, IReadOnlyList<DailySummaryRow> Summary, bool Complete, IReadOnlyList<Guid> UnverifiedDocumentIds, int ProvisionalDocuments);

public static class DailyTransactionCalculator
{
    public static string StatusLabel(CommercialStatus s) => s switch { CommercialStatus.Draft => "draft", CommercialStatus.Submitted => "submitted", CommercialStatus.Approved => "approved", CommercialStatus.Rejected => "rejected", _ => "cancelled" };

    /// <summary>Chronological: document date, then official number (documents without one last), then id.</summary>
    public static IReadOnlyList<DailyDocument> Order(IEnumerable<DailyDocument> documents) =>
        [.. documents.OrderBy(d => d.DocumentDate).ThenBy(d => d.OfficialNumber is null).ThenBy(d => d.OfficialNumber, StringComparer.Ordinal).ThenBy(d => d.DocumentId)];

    /// <summary>The summary of the non-provisional documents only.</summary>
    public static IReadOnlyList<DailySummaryRow> Summarize(IEnumerable<DailyDocument> documents)
    {
        var acc = new Dictionary<(string, string, string), (int N, decimal Net, decimal Tax, decimal Gross)>();
        foreach (var d in documents)
        {
            if (d.Provisional || d.Net is null || d.Tax is null || d.Gross is null) continue;
            var k = (d.Family, d.DocType, d.Currency);
            var o = acc.GetValueOrDefault(k);
            acc[k] = (o.N + 1, o.Net + d.Net.Value, o.Tax + d.Tax.Value, o.Gross + d.Gross.Value);
        }
        return [.. acc.OrderBy(x => x.Key.Item1, StringComparer.Ordinal).ThenBy(x => x.Key.Item2, StringComparer.Ordinal).ThenBy(x => x.Key.Item3, StringComparer.Ordinal)
            .Select(x => new DailySummaryRow(x.Key.Item1, x.Key.Item2, x.Key.Item3, x.Value.N, x.Value.Net, x.Value.Tax, x.Value.Gross))];
    }
}
