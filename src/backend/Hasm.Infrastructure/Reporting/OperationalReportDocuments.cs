using System.Globalization;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.Ledger;

namespace Hasm.Infrastructure.Reporting;

/// <summary>
/// Phase 3.23 (LW-M1/P2): neutral <see cref="ReportDocument"/>s for the operational reports whose engines are merged and do NOT depend on receivables/payables (3.17): the branch summary, the cost-centre summary and the tax report.
/// Pure functions over the authorized view each engine returns, so a document holds exactly what the caller was allowed to see (the authorization is inside the engines). No accounting rule is added: figures are the engine's figures, never recomputed.
/// </summary>
public static class OperationalReportDocuments
{
    public const string BranchSummaryId = "branch-summary";
    public const string CostCenterSummaryId = "cost-center-summary";
    public const string TaxReportId = "tax-report";

    private static string D(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static readonly LocalizedText Total = new("الإجمالي", "TOTAL");

    public static readonly IReadOnlyList<ReportColumn> DimensionColumns =
    [
        new("code", "الرمز", "Code", ReportColumnType.Code, 14), new("nameAr", "الاسم بالعربية", "Name (ar)", ReportColumnType.Text, 30), new("nameEn", "الاسم بالإنجليزية", "Name (en)", ReportColumnType.Text, 30),
        new("opening", "الرصيد الافتتاحي", "Opening", ReportColumnType.Money), new("debit", "مدين", "Debit", ReportColumnType.Money), new("credit", "دائن", "Credit", ReportColumnType.Money),
        new("closing", "الرصيد الختامي", "Closing", ReportColumnType.Money),
    ];

    public static readonly IReadOnlyList<ReportColumn> TaxColumns =
    [
        new("docType", "نوع المستند", "Document type", ReportColumnType.Code, 16), new("currency", "العملة", "Currency", ReportColumnType.Code, 9), new("taxCode", "رمز الضريبة", "Tax code", ReportColumnType.Code, 14),
        new("treatment", "المعاملة الضريبية", "Treatment", ReportColumnType.Text, 16), new("rate", "النسبة %", "Rate %", ReportColumnType.Percent, 10),
        new("documents", "المستندات", "Documents", ReportColumnType.Integer, 10), new("base", "الأساس", "Base", ReportColumnType.Money), new("amount", "الضريبة", "Tax", ReportColumnType.Money),
    ];

    private static ReportDocument Fixed(string id, string titleAr, string titleEn, IReadOnlyList<ReportColumn> columns, IReadOnlyList<ReportRow> rows, IReadOnlyList<ReportHeaderLine> header, string filters, IReadOnlyList<ReportNotice>? notices = null) =>
        new()
        {
            ReportId = id, TitleAr = titleAr, TitleEn = titleEn, Header = header, Columns = columns, RowCount = rows.Count, Rows = ct => ToAsync(rows, ct), FiltersSummary = filters, Notices = notices ?? [],
        };

    private static async IAsyncEnumerable<ReportRow> ToAsync(IReadOnlyList<ReportRow> rows, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        foreach (var r in rows) { ct.ThrowIfCancellationRequested(); yield return r; }
        await Task.CompletedTask;
    }

    /// <summary>Rows count = one per dimension row plus the grand total. The total row carries the view's own totals (which equal the sum of the rows).</summary>
    public static ReportDocument Dimension(DimensionSummaryView v, Guid? branchId = null, Guid? costCenterId = null)
    {
        var isBranch = string.Equals(v.Dimension, "branch", StringComparison.OrdinalIgnoreCase);
        var rows = new List<ReportRow>(v.Rows.Count + 1);
        foreach (var r in v.Rows) rows.Add(new ReportRow(ReportRowKind.Detail, 0, [r.Code, r.NameAr, r.NameEn, r.OpeningBalance, r.PeriodDebit, r.PeriodCredit, r.ClosingBalance]));
        rows.Add(new ReportRow(ReportRowKind.Total, 0, [null, Total, null, v.TotalOpening, v.TotalDebit, v.TotalCredit, v.TotalClosing]));
        var doc = Fixed(isBranch ? BranchSummaryId : CostCenterSummaryId, isBranch ? "ملخص الفروع" : "ملخص مراكز التكلفة", isBranch ? "Branch summary" : "Cost-centre summary", DimensionColumns, rows,
            [ReportRangeText.Line("الفترة", "Period", v.From, v.To), new("العملة الأساسية", "Base currency", v.BaseCurrency)],
            $"from={D(v.From)};to={D(v.To)};branch={branchId?.ToString() ?? "-"};costCenter={costCenterId?.ToString() ?? "-"}");
        return new ReportDocument
        {
            ReportId = doc.ReportId, TitleAr = doc.TitleAr, TitleEn = doc.TitleEn, BaseCurrency = v.BaseCurrency, Header = doc.Header, Columns = doc.Columns, RowCount = doc.RowCount, Rows = doc.Rows, FiltersSummary = doc.FiltersSummary,
        };
    }

    /// <summary>
    /// The tax report: one detail row per (type, currency, tax, treatment, rate) group, then one total row per document type and currency (the snapshot net/tax/gross are NOT mixed into the tax-row columns: they are printed in the
    /// base and amount columns as net and tax with the documents count; gross is not a column to avoid a figure that is not a sum of the rows). Currencies are never added. Excluded (unverifiable) snapshots are announced by a notice with the COUNT only.
    /// </summary>
    public static ReportDocument Tax(TaxReportView v, string? docType = null, Guid? branchId = null)
    {
        var rows = new List<ReportRow>(v.Rows.Count + v.Totals.Count);
        foreach (var r in v.Rows) rows.Add(new ReportRow(ReportRowKind.Detail, 0, [r.DocType, r.Currency, r.TaxCode, r.Treatment.ToString(), r.RatePercent, (long)r.Documents, r.Base, r.Amount]));
        foreach (var t in v.Totals) rows.Add(new ReportRow(ReportRowKind.Subtotal, 0, [t.DocType, t.Currency, null, Total, null, (long)t.Documents, t.Net, t.Tax]));
        var notices = v.ExcludedDocumentIds.Count == 0 ? null : new List<ReportNotice>
        {
            new("tax_snapshot_excluded", $"استُبعد {v.ExcludedDocumentIds.Count} مستندًا لأن لقطته الضريبية لم تجتز التحقق ولم تدخل في الأرقام.", $"{v.ExcludedDocumentIds.Count} document(s) were excluded because their tax snapshot failed verification; they are not in the figures."),
        };
        return Fixed(TaxReportId, "تقرير الضريبة", "Tax report", TaxColumns, rows,
            [ReportRangeText.Line("الفترة", "Period", v.From, v.To), new("المستندات المشمولة", "Included documents", v.IncludedDocuments.ToString(CultureInfo.InvariantCulture))],
            $"from={D(v.From)};to={D(v.To)};docType={docType ?? "-"};branch={branchId?.ToString() ?? "-"};excluded={v.ExcludedDocumentIds.Count}", notices);
    }
}
