using System.Globalization;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.DocumentReports;
using Hasm.Infrastructure.Reporting;

namespace Hasm.Infrastructure.NumberingRegister;

/// <summary>Neutral report documents of the numbering register (the issue register and the continuity summary). Facts only; user columns are ids; exact integers.</summary>
public static class NumberingRegisterDocuments
{
    public const string RegisterId = "numbering-register", ContinuityId = "numbering-continuity";

    private static readonly LocalizedText Issued = new("صادر", "Issued"), Voided = new("ملغى", "Voided");

    public static readonly IReadOnlyList<ReportColumn> RegisterColumns =
    [
        new("docType", "نوع المستند", "Document type", ReportColumnType.Code, 18), new("number", "الرقم الرسمي", "Official number", ReportColumnType.Code, 20), new("value", "القيمة", "Value", ReportColumnType.Integer, 10),
        new("branchId", "الفرع", "Branch", ReportColumnType.Code, 38, false), new("fiscalYearId", "السنة المالية", "Fiscal year", ReportColumnType.Code, 38, false), new("documentId", "المستند", "Document", ReportColumnType.Code, 38),
        new("state", "الحالة", "State", ReportColumnType.Text, 10), new("issuedAt", "تاريخ الإصدار (UTC)", "Issued at (UTC)", ReportColumnType.Text, 22), new("issuedBy", "أصدره", "Issued by", ReportColumnType.Code, 38, false),
        new("voidedAt", "تاريخ الإلغاء (UTC)", "Voided at (UTC)", ReportColumnType.Text, 22, false), new("voidedBy", "ألغاه", "Voided by", ReportColumnType.Code, 38, false), new("voidReason", "سبب الإلغاء", "Void reason", ReportColumnType.Text, 30, false),
    ];

    public static readonly IReadOnlyList<ReportColumn> ContinuityColumns =
    [
        new("docType", "نوع المستند", "Document type", ReportColumnType.Code, 18), new("branchId", "الفرع", "Branch", ReportColumnType.Code, 38, false), new("fiscalYearId", "السنة المالية", "Fiscal year", ReportColumnType.Code, 38, false),
        new("issued", "الصادر", "Issued", ReportColumnType.Integer, 10), new("voided", "الملغى", "Voided", ReportColumnType.Integer, 10), new("minValue", "الأدنى", "Min", ReportColumnType.Integer, 10), new("maxValue", "الأعلى", "Max", ReportColumnType.Integer, 10),
        new("firstValueIsOne", "يبدأ من 1", "Starts at 1", ReportColumnType.Boolean, 10), new("missingCount", "عدد المفقود", "Missing count", ReportColumnType.Integer, 10), new("missingValues", "القيم المفقودة", "Missing values", ReportColumnType.Text, 40),
        new("missingTruncated", "القائمة مقطوعة", "List truncated", ReportColumnType.Boolean, 10),
    ];

    private static string Ts(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    public static ReportDocument Register(NumberIssuePage page, string filters)
    {
        var rows = page.Items.Select(r => new ReportRow(ReportRowKind.Detail, 0, [r.DocType, r.Number, r.Value, r.BranchId?.ToString(), r.FiscalYearId?.ToString(), r.DocumentId.ToString(), r.VoidedAtUtc is null ? Issued : Voided,
            Ts(r.IssuedAtUtc), r.IssuedBy.ToString(), r.VoidedAtUtc is { } v ? Ts(v) : null, r.VoidedBy?.ToString(), r.VoidReason])).ToList();
        return new ReportDocument { ReportId = RegisterId, TitleAr = "سجل أرقام المستندات", TitleEn = "Document numbering register", Header = [], Columns = RegisterColumns, RowCount = rows.Count, Rows = ct => DocumentMovementDocuments.ToAsync(rows, ct), FiltersSummary = filters };
    }

    public static ReportDocument Continuity(IReadOnlyList<NumberContinuity> groups, string filters)
    {
        var rows = groups.Select(g => new ReportRow(ReportRowKind.Detail, 0, [g.DocType, g.BranchId?.ToString(), g.FiscalYearId?.ToString(), g.Issued, g.Voided, g.MinValue, g.MaxValue, g.FirstValueIsOne, g.MissingCount,
            string.Join(' ', g.MissingValues.Select(v => v.ToString(CultureInfo.InvariantCulture))), g.MissingTruncated])).ToList();
        var notices = new List<ReportNotice> { new("facts_only", "حقائق فقط: القيم الأقل من الأدنى غير محسوبة مفقودة، والأرقام الملغاة تُعدّ موجودة.", "Facts only: values below the minimum are not counted as missing, and voided numbers count as present.") };
        return new ReportDocument { ReportId = ContinuityId, TitleAr = "استمرارية ترقيم المستندات", TitleEn = "Document numbering continuity", Header = [], Columns = ContinuityColumns, RowCount = rows.Count, Rows = ct => DocumentMovementDocuments.ToAsync(rows, ct), FiltersSummary = filters, Notices = notices };
    }
}

/// <summary>Definitions of the numbering reports (a separate list; <see cref="ReportDefinitions.All"/> is untouched). View and export = <c>company.numbering.view</c> (temporary fail-closed default; no export code exists).</summary>
public static class NumberingRegisterReportDefinitions
{
    private static readonly string[] Formats = ["csv", "xlsx", "pdf"];
    private static readonly ReportParameter[] Params = [new("docType", "text", false, "نوع المستند", "Document type"), new("branchId", "branch", false, "الفرع", "Branch"), new("fiscalYearId", "fiscal_year", false, "السنة المالية", "Fiscal year")];

    public static readonly ReportDefinition Register = new(NumberingRegisterDocuments.RegisterId, "سجل أرقام المستندات", "Document numbering register", PermissionCatalog.Codes.NumberingView, PermissionCatalog.Codes.NumberingView,
        [.. Params, new("state", "enum", false, "الحالة", "State")], NumberingRegisterDocuments.RegisterColumns, Formats, false, false);
    public static readonly ReportDefinition Continuity = new(NumberingRegisterDocuments.ContinuityId, "استمرارية ترقيم المستندات", "Document numbering continuity", PermissionCatalog.Codes.NumberingView, PermissionCatalog.Codes.NumberingView,
        Params, NumberingRegisterDocuments.ContinuityColumns, Formats, false, false);
    public static readonly IReadOnlyList<ReportDefinition> All = [Register, Continuity];
}
