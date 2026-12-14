using System.Globalization;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.DocumentReports;
using Hasm.Infrastructure.Reporting;

namespace Hasm.Infrastructure.Inventory.TrackingReports;

/// <summary>
/// Neutral <see cref="ReportDocument"/>s of the tracking reports: the lot/serial balances, the expiry register (the SAME rows filtered and ordered by expiry; state, days to expiry and the expiry date are exactly what the balance rows carry, nothing is recomputed) and the trace of a lot or serial.
/// Exact decimals, bilingual headings, a notice when the export scope excluded warehouses.
/// </summary>
public static class TrackingReportDocuments
{
    public const string BalancesId = "tracking-balances", RegisterId = "tracking-expiry-register", TraceId = "tracking-trace";

    private static readonly Dictionary<string, LocalizedText> StateText = new()
    {
        [TrackingExpiryStates.Valid] = new("صالح", "Valid"), [TrackingExpiryStates.ExpiringSoon] = new("قريب الانتهاء", "Expiring soon"), [TrackingExpiryStates.Expired] = new("منتهي", "Expired"),
    };
    private static readonly Dictionary<string, LocalizedText> KindText = new() { ["lot"] = new("دفعة", "Lot"), ["serial"] = new("رقم تسلسلي", "Serial") };
    private static readonly Dictionary<string, LocalizedText> DirectionText = new() { ["in"] = new("إدخال", "In"), ["out"] = new("إخراج", "Out") };

    public static readonly IReadOnlyList<ReportColumn> BalanceColumns =
    [
        new("kind", "النوع", "Kind", ReportColumnType.Text, 10), new("itemCode", "رمز الصنف", "Item code", ReportColumnType.Code, 16), new("warehouseCode", "رمز المستودع", "Warehouse code", ReportColumnType.Code, 14),
        new("lotCode", "رمز الدفعة", "Lot code", ReportColumnType.Code, 16), new("serial", "الرقم التسلسلي", "Serial", ReportColumnType.Code, 18), new("quantity", "الكمية", "Quantity", ReportColumnType.Exact, 14),
        new("manufacturedOn", "تاريخ الإنتاج", "Manufactured on", ReportColumnType.Date, 12, false), new("expiresOn", "تاريخ الانتهاء", "Expires on", ReportColumnType.Date, 12),
        new("registeredExpiresOn", "تاريخ الانتهاء المسجّل", "Registered expiry", ReportColumnType.Date, 12, false), new("expiryCorrected", "تاريخ مصحّح", "Expiry corrected", ReportColumnType.Boolean, 10, false),
        new("state", "الحالة", "State", ReportColumnType.Text, 14), new("daysToExpiry", "الأيام حتى الانتهاء", "Days to expiry", ReportColumnType.Integer, 10),
    ];

    public static readonly IReadOnlyList<ReportColumn> TraceColumns =
    [
        new("entryId", "رقم القيد", "Entry", ReportColumnType.Integer, 10), new("sourceKind", "نوع المصدر", "Source kind", ReportColumnType.Code, 16), new("sourceNumber", "رقم المصدر", "Source number", ReportColumnType.Code, 16),
        new("docType", "نوع المستند", "Document type", ReportColumnType.Integer, 8), new("lineNo", "السطر", "Line", ReportColumnType.Integer, 6), new("warehouseCode", "رمز المستودع", "Warehouse code", ReportColumnType.Code, 14),
        new("direction", "الاتجاه", "Direction", ReportColumnType.Text, 8), new("quantity", "الكمية", "Quantity", ReportColumnType.Exact, 14), new("effectiveDate", "تاريخ السريان", "Effective date", ReportColumnType.Date, 12),
        new("recordedAtUtc", "وقت التسجيل (UTC)", "Recorded at (UTC)", ReportColumnType.Text, 22, false), new("isReversal", "عكس", "Reversal", ReportColumnType.Boolean, 8), new("sourceReversed", "المصدر معكوس", "Source reversed", ReportColumnType.Boolean, 10),
    ];

    private static string D(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static ReportNotice? Partial(bool partial) => partial
        ? new ReportNotice("partial_scope", "هذا التقرير يستثني المستودعات التي لا تملك صلاحية تصديرها.", "This report excludes the warehouses the caller may not export.")
        : null;

    /// <summary>The balances or, when <paramref name="register"/> is true, the expiry register.</summary>
    public static ReportDocument Balances(TrackingBalanceReport report, bool register)
    {
        var d = report.Data;
        var rows = d.Rows.Select(r => new ReportRow(ReportRowKind.Detail, 0, [KindText[r.Kind], r.ItemCode, r.WarehouseCode, r.LotCode, r.Serial, r.Quantity,
            r.ManufacturedOn, r.ExpiresOn, r.RegisteredExpiresOn, r.ExpiryCorrected, StateText[r.State], r.DaysToExpiry is { } n ? (long)n : null])).ToList();
        var header = new List<ReportHeaderLine> { new("تاريخ التشغيل", "Operative date", D(d.OperativeDate)), new("نافذة قريب الانتهاء (أيام)", "Expiring-soon window (days)", d.ExpiringSoonDays.ToString(CultureInfo.InvariantCulture)) };
        var notices = new List<ReportNotice>();
        if (Partial(report.PartialScope) is { } p) notices.Add(p);
        return new ReportDocument
        {
            ReportId = register ? RegisterId : BalancesId, TitleAr = register ? "سجل الصلاحية" : "أرصدة الدفعات والأرقام التسلسلية", TitleEn = register ? "Expiry register" : "Lot and serial balances", Header = header, Columns = BalanceColumns,
            RowCount = rows.Count, Rows = ct => DocumentMovementDocuments.ToAsync(rows, ct), FiltersSummary = $"rows={rows.Count};operative={D(d.OperativeDate)};partialScope={report.PartialScope.ToString().ToLowerInvariant()}", Notices = notices,
        };
    }

    public static ReportDocument Trace(TrackingTraceReport report)
    {
        var s = report.Subject;
        var rows = report.Rows.Select(m => new ReportRow(ReportRowKind.Detail, 0, [m.EntryId, m.SourceKind, m.SourceNumber, m.DocType is { } t ? (long)t : null, m.LineNo is { } l ? (long)l : null, m.WarehouseCode, DirectionText[m.Direction], m.Quantity,
            m.EffectiveDate, m.RecordedAtUtc.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture), m.IsReversal, m.SourceReversed])).ToList();
        var header = new List<ReportHeaderLine> { new("النوع", "Kind", s.Kind), new("رمز الصنف", "Item code", s.ItemCode), new(s.Kind == "lot" ? "رمز الدفعة" : "الرقم التسلسلي", s.Kind == "lot" ? "Lot code" : "Serial", (s.Kind == "lot" ? s.LotCode : s.Serial) ?? "") };
        if (s.ExpiresOn is { } e) header.Add(new("تاريخ الانتهاء", "Expires on", D(e)));
        var notices = new List<ReportNotice>();
        if (Partial(report.PartialScope) is { } p) notices.Add(p);
        return new ReportDocument
        {
            ReportId = TraceId, TitleAr = "أثر حركة دفعة أو رقم تسلسلي", TitleEn = "Lot or serial trace", Header = header, Columns = TraceColumns, RowCount = rows.Count, Rows = ct => DocumentMovementDocuments.ToAsync(rows, ct),
            FiltersSummary = $"subject={s.Kind}:{s.Id};rows={rows.Count};partialScope={report.PartialScope.ToString().ToLowerInvariant()}", Notices = notices,
        };
    }
}

/// <summary>Definitions of the tracking reports (a separate list; <see cref="ReportDefinitions.All"/> is untouched). View = <c>company.stocktracking.view</c>; export = <c>company.stockbalance.export</c> (warehouse scope; temporary fail-closed default, no tracking export code exists).</summary>
public static class TrackingReportDefinitions
{
    private static readonly string[] Formats = ["csv", "xlsx", "pdf"];

    public static readonly ReportDefinition Balances = new(TrackingReportDocuments.BalancesId, "أرصدة الدفعات والأرقام التسلسلية", "Lot and serial balances", PermissionCatalog.Codes.StockTrackingView, PermissionCatalog.Codes.StockBalanceExport,
        [new("itemId", "item", false, "الصنف", "Item"), new("warehouseId", "warehouse", false, "المستودع", "Warehouse"), new("kind", "enum", false, "النوع", "Kind"), new("state", "enum", false, "الحالة", "State"), new("asOf", "date", false, "كما في", "As of")],
        TrackingReportDocuments.BalanceColumns, Formats, false, false);

    public static readonly ReportDefinition ExpiryRegister = new(TrackingReportDocuments.RegisterId, "سجل الصلاحية", "Expiry register", PermissionCatalog.Codes.StockTrackingView, PermissionCatalog.Codes.StockBalanceExport,
        [new("itemId", "item", false, "الصنف", "Item"), new("warehouseId", "warehouse", false, "المستودع", "Warehouse"), new("state", "enum", false, "الحالة", "State"), new("asOf", "date", false, "كما في", "As of")],
        TrackingReportDocuments.BalanceColumns, Formats, false, false);

    public static readonly ReportDefinition Trace = new(TrackingReportDocuments.TraceId, "أثر حركة دفعة أو رقم تسلسلي", "Lot or serial trace", PermissionCatalog.Codes.StockTrackingView, PermissionCatalog.Codes.StockBalanceExport,
        [new("itemId", "item", true, "الصنف", "Item"), new("lotCode", "text", false, "الدفعة", "Lot"), new("serial", "text", false, "الرقم التسلسلي", "Serial")],
        TrackingReportDocuments.TraceColumns, Formats, false, false);

    public static readonly IReadOnlyList<ReportDefinition> All = [Balances, ExpiryRegister, Trace];
}
