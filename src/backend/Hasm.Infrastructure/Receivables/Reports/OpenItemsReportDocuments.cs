using System.Globalization;
using Hasm.Infrastructure.Reporting;

namespace Hasm.Infrastructure.Receivables.Reports;

/// <summary>
/// LW-M17 M-B (T-AR-004): the neutral export document of the OPEN ITEMS list (the remainder named "open-items export" in docs/api-contracts/receivables-statement.md, "Blocked / not delivered"). Pure function over the rows the audited
/// <see cref="OpenItemReader"/> already returns: nothing is recomputed, nothing is posted, currencies are never added (one Total row per currency), items with a zero or negative open amount are not listed (same rule as the on-screen list).
/// Inert: no endpoint is mapped here (see <c>Hasm.Api/LocalWork</c>) and no permission code is added; the caller must authorize with the receivables view code (branch scoped) before it builds the document.
/// </summary>
public static class OpenItemsReportDocuments
{
    public const string ReceivablesOpenItemsId = "receivables-open-items", PayablesOpenItemsId = "payables-open-items";
    private static readonly LocalizedText Total = new("الإجمالي", "TOTAL");

    private static string D(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static async IAsyncEnumerable<ReportRow> ToAsync(IReadOnlyList<ReportRow> rows, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        foreach (var r in rows) { ct.ThrowIfCancellationRequested(); yield return r; }
        await Task.CompletedTask;
    }

    public static readonly IReadOnlyList<ReportColumn> Columns =
    [
        new("partyId", "الطرف", "Party", ReportColumnType.Code, 38),
        new("number", "رقم المستند", "Document number", ReportColumnType.Text, 22),
        new("docType", "نوع المستند", "Document type", ReportColumnType.Code, 22),
        new("documentDate", "تاريخ المستند", "Document date", ReportColumnType.Date, 12),
        new("dueDate", "تاريخ الاستحقاق", "Due date", ReportColumnType.Date, 12),
        new("currency", "العملة", "Currency", ReportColumnType.Code, 9),
        new("amount", "المبلغ", "Amount", ReportColumnType.Money),
        new("allocated", "المخصّص", "Allocated", ReportColumnType.Money),
        new("openAmount", "المتبقي", "Open amount", ReportColumnType.Money),
        new("documentId", "معرّف المستند", "Document id", ReportColumnType.Code, 38, false),
    ];

    /// <summary>
    /// Order: party, currency, due date (none last), number, document id: fully deterministic. A fail-closed rule applies: an item that breaks an open-item rule (<see cref="OpenItemRules.Check"/>) throws
    /// <see cref="InvalidOperationException"/> whose message is the stable rule code; the document is never built from it.
    /// </summary>
    public static ReportDocument Build(string kind, DateOnly asOf, IReadOnlyList<OpenItem> items, Guid? partyId = null, Guid? branchId = null)
    {
        var receivable = string.Equals(kind, ReceivablesReadService.Receivable, StringComparison.Ordinal);
        if (!receivable && !string.Equals(kind, ReceivablesReadService.Payable, StringComparison.Ordinal)) throw new ArgumentException("kind must be receivable or payable", nameof(kind));
        foreach (var i in items) if (OpenItemRules.Check(i) is { } bad) throw new InvalidOperationException(bad);

        var open = items.Where(i => i.OpenAmount > 0m)
            .OrderBy(i => i.PartyId).ThenBy(i => i.Currency, StringComparer.Ordinal)
            .ThenBy(i => i.DueDate is null).ThenBy(i => i.DueDate).ThenBy(i => i.OfficialNumber, StringComparer.Ordinal).ThenBy(i => i.DocumentId).ToList();

        var rows = new List<ReportRow>(open.Count + 2);
        foreach (var i in open)
            rows.Add(new ReportRow(ReportRowKind.Detail, 0, [i.PartyId.ToString(), i.OfficialNumber, i.DocType, i.DocumentDate, i.DueDate, i.Currency, i.Amount, i.Allocated, i.OpenAmount, i.DocumentId.ToString()]));
        foreach (var g in open.GroupBy(i => i.Currency, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal))
            rows.Add(new ReportRow(ReportRowKind.Total, 0, [Total, null, null, null, null, g.Key, g.Sum(x => x.Amount), g.Sum(x => x.Allocated), g.Sum(x => x.OpenAmount), null]));

        return new ReportDocument
        {
            ReportId = receivable ? ReceivablesOpenItemsId : PayablesOpenItemsId,
            TitleAr = receivable ? "البنود المفتوحة للذمم المدينة" : "البنود المفتوحة للذمم الدائنة", TitleEn = receivable ? "Receivables open items" : "Payables open items",
            Header = [new("الوضع الحالي بتاريخ", "Current at", D(asOf))],
            Columns = Columns, RowCount = rows.Count, Rows = ct => ToAsync(rows, ct),
            FiltersSummary = $"kind={kind};asOf={D(asOf)};party={partyId?.ToString() ?? "-"};branch={branchId?.ToString() ?? "-"}",
        };
    }
}
