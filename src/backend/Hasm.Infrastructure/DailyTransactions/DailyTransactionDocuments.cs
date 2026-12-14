using System.Globalization;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Reporting;

namespace Hasm.Infrastructure.DailyTransactions;

/// <summary>
/// Phase 3.13 (LW-M14/M-B): the neutral <see cref="ReportDocument"/> of the daily transaction report: the chronological list of the (authorized, verified) documents and the period summary of the APPROVED ones. A provisional (non-approved) row carries empty totals and
/// the status label; the summary rows never include it. Exact decimals; currencies are never added.
/// </summary>
public static class DailyTransactionDocuments
{
    public const string ReportId = "daily-transactions";
    private static readonly LocalizedText Total = new("ملخص الفترة", "PERIOD SUMMARY");

    public static readonly IReadOnlyList<ReportColumn> Columns =
    [
        new("date", "تاريخ المستند", "Document date", ReportColumnType.Date, 12), new("number", "الرقم الرسمي", "Official number", ReportColumnType.Code, 16), new("docType", "نوع المستند", "Document type", ReportColumnType.Code, 16),
        new("family", "العائلة", "Family", ReportColumnType.Code, 9), new("currency", "العملة", "Currency", ReportColumnType.Code, 9), new("status", "الحالة", "Status", ReportColumnType.Code, 12), new("provisional", "مبدئي", "Provisional", ReportColumnType.Boolean, 10),
        new("documentId", "معرّف المستند", "Document id", ReportColumnType.Code, 38), new("branchId", "معرّف الفرع", "Branch id", ReportColumnType.Code, 38), new("partyId", "معرّف الطرف", "Party id", ReportColumnType.Code, 38),
        new("documents", "المستندات", "Documents", ReportColumnType.Integer, 10), new("net", "الصافي", "Net", ReportColumnType.Money), new("tax", "الضريبة", "Tax", ReportColumnType.Money), new("gross", "الإجمالي", "Gross", ReportColumnType.Money),
    ];

    private static string D(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static ReportDocument Create(DailyTransactionView v)
    {
        var rows = new List<ReportRow>();
        foreach (var d in v.Documents)
            rows.Add(new ReportRow(ReportRowKind.Detail, 0, [d.DocumentDate, d.OfficialNumber, d.DocType, d.Family, d.Currency, d.StatusLabel, d.Provisional, d.DocumentId.ToString(), d.BranchId.ToString(), d.PartyId.ToString(), null, d.Net, d.Tax, d.Gross]));
        foreach (var s in v.Summary)
            rows.Add(new ReportRow(ReportRowKind.Total, 0, [null, null, s.DocType, s.Family, s.Currency, Total, null, null, null, null, (long)s.Documents, s.Net, s.Tax, s.Gross]));
        var notices = new List<ReportNotice>();
        if (!v.Complete) notices.Add(new("snapshot_unverified", $"استُبعد {v.UnverifiedDocumentIds.Count} مستندًا لأن لقطاته المختومة لم تجتز التحقق؛ التقرير غير مكتمل.", $"{v.UnverifiedDocumentIds.Count} document(s) were excluded because their sealed snapshots failed verification; the report is INCOMPLETE."));
        if (v.ProvisionalDocuments > 0) notices.Add(new("provisional_documents", $"{v.ProvisionalDocuments} مستندًا غير معتمد معروض بصفة مبدئية دون مجاميع ولا يدخل في ملخص الفترة.", $"{v.ProvisionalDocuments} non-approved document(s) are listed as provisional with no totals and are not part of the period summary."));
        var q = v.Query;
        var header = new List<ReportHeaderLine>
        {
            ReportRangeText.Line("الفترة (تاريخ المستند)", "Period (document date)", q.From, q.To), new("الحالة", "Status", q.Status.ToString().ToLowerInvariant()), new("مكتمل", "Complete", v.Complete ? "yes" : "no"),
        };
        var filters = $"docType={q.DocType ?? "-"};party={q.PartyId?.ToString() ?? "-"};rep={q.RepresentativeId?.ToString() ?? "-"};wh={q.WarehouseIds.Count};branch={q.BranchId?.ToString() ?? "-"};from={D(q.From)};to={D(q.To)};status={q.Status};unverified={v.UnverifiedDocumentIds.Count}";
        return new ReportDocument
        {
            ReportId = ReportId, TitleAr = "تقرير الحركة اليومية", TitleEn = "Daily transaction report", Header = header, Columns = Columns, RowCount = rows.Count, Rows = ct => DocumentReports.DocumentMovementDocuments.ToAsync(rows, ct), FiltersSummary = filters, Notices = notices,
        };
    }
}

/// <summary>The definition of the daily transaction report (a separate list; <see cref="ReportDefinitions.All"/> is untouched). Export permission = the view permissions (temporary fail-closed default; no export code exists).</summary>
public static class DailyTransactionReportDefinitions
{
    public static readonly ReportDefinition Daily = new(DailyTransactionDocuments.ReportId, "تقرير الحركة اليومية", "Daily transaction report", PermissionCatalog.Codes.CommercialView, PermissionCatalog.Codes.CommercialView,
        [new("from", "date", true, "من تاريخ", "From"), new("to", "date", true, "إلى تاريخ", "To"), new("partyId", "party", false, "الطرف", "Party"), new("representativeId", "representative", false, "المندوب", "Sales representative"),
         new("warehouseId", "warehouse", false, "المستودع", "Warehouse"), new("branchId", "branch", false, "الفرع", "Branch"), new("docType", "text", false, "نوع المستند", "Document type"), new("status", "text", false, "الحالة", "Status")],
        DailyTransactionDocuments.Columns, ["csv", "xlsx", "pdf"], false, false, AlsoRequiresView: PermissionCatalog.Codes.PurchasingView + "|" + PermissionCatalog.Codes.SalesView);

    public static readonly IReadOnlyList<ReportDefinition> All = [Daily];
}
