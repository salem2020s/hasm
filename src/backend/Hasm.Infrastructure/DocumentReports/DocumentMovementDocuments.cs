using System.Globalization;
using Hasm.Infrastructure.Reporting;

namespace Hasm.Infrastructure.DocumentReports;

/// <summary>
/// Phase 3.13 (LW-M14/M-A): the neutral <see cref="ReportDocument"/> of the document movement report. A pure function over the authorized, verified <see cref="DocumentMovementView"/>: it carries the COMPLETE filtered result (never the page on screen).
/// Figures are exact decimals from the sealed snapshots; currencies are never added (a block per document type and currency); returns are never netted. The item-group column and grouping are LIVE classifications and labelled so.
/// </summary>
public static class DocumentMovementDocuments
{
    public const string ReportId = "document-movement";
    private static readonly LocalizedText Total = new("الإجمالي", "TOTAL");
    private static readonly LocalizedText Subtotal = new("المجموع الفرعي", "SUBTOTAL");

    public static readonly IReadOnlyList<ReportColumn> Columns =
    [
        new("docType", "نوع المستند", "Document type", ReportColumnType.Code, 16), new("currency", "العملة", "Currency", ReportColumnType.Code, 9), new("groupKey", "مفتاح التجميع", "Group key", ReportColumnType.Code, 38),
        new("number", "الرقم الرسمي", "Official number", ReportColumnType.Code, 16), new("date", "تاريخ المستند", "Document date", ReportColumnType.Date, 12), new("documentId", "معرّف المستند", "Document id", ReportColumnType.Code, 38),
        new("branchId", "معرّف الفرع", "Branch id", ReportColumnType.Code, 38), new("partyId", "معرّف الطرف", "Party id", ReportColumnType.Code, 38), new("lineNo", "رقم السطر", "Line", ReportColumnType.Integer, 8),
        new("itemId", "معرّف الصنف", "Item id", ReportColumnType.Code, 38), new("itemGroupId", "مجموعة الصنف (حالية)", "Item group (live)", ReportColumnType.Code, 38), new("warehouseId", "معرّف المستودع", "Warehouse id", ReportColumnType.Code, 38),
        new("documents", "المستندات", "Documents", ReportColumnType.Integer, 10), new("lines", "الأسطر", "Lines", ReportColumnType.Integer, 8), new("quantity", "الكمية", "Quantity", ReportColumnType.Exact, 14),
        new("mixedUnits", "وحدات مختلفة", "Mixed units", ReportColumnType.Boolean, 8, false), new("net", "الصافي", "Net", ReportColumnType.Money), new("tax", "الضريبة", "Tax", ReportColumnType.Money), new("gross", "الإجمالي", "Gross", ReportColumnType.Money),
    ];

    private static string D(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static string G(Guid? g) => g?.ToString() ?? "";

    private static object?[] Cells(string? docType, string? currency, string? key, string? number, DateOnly? date, Guid? doc, Guid? branch, Guid? party, int? lineNo, Guid? item, Guid? group, Guid? wh, long? docs, long? lines, decimal? qty, bool? mixed, decimal? net, decimal? tax, decimal? gross) =>
        [docType, currency, key, number, date, doc is null ? null : G(doc), branch is null ? null : G(branch), party is null ? null : G(party), lineNo is null ? null : (long)lineNo, item is null ? null : G(item), group is null ? null : G(group), wh is null ? null : G(wh), docs, lines, qty, mixed, net, tax, gross];

    public static IReadOnlyList<string> GroupName() => ["none", "party", "item", "itemGroup", "warehouse", "branch"];

    public static ReportDocument Create(DocumentMovementView v, MovementGroupBy by, bool detail)
    {
        var rows = new List<ReportRow>();
        if (detail)
            foreach (var l in v.Lines) rows.Add(new ReportRow(ReportRowKind.Detail, 0, Cells(l.DocType, l.Currency, null, l.OfficialNumber, l.DocumentDate, l.DocumentId, l.BranchId, l.PartyId, l.LineNo, l.ItemId, l.ItemGroupId, l.WarehouseId, null, null, l.Quantity, null, l.Net, l.Tax, l.Gross)));
        if (by != MovementGroupBy.None)
            foreach (var g in DocumentMovementCalculator.Groups(v.Lines, by)) rows.Add(new ReportRow(detail ? ReportRowKind.Subtotal : ReportRowKind.Detail, 0, Cells(g.DocType, g.Currency, g.Key, null, null, null, null, null, null, null, null, null, g.Documents, g.Lines, g.Quantity, g.MixedUnits, g.Net, g.Tax, g.Gross)));
        foreach (var t in v.Totals) rows.Add(new ReportRow(ReportRowKind.Total, 0, Cells(t.DocType, t.Currency, null, null, null, null, null, null, null, null, null, null, t.Documents, t.Lines, t.Quantity, t.MixedUnits, t.Net, t.Tax, t.Gross)));
        var notices = new List<ReportNotice>();
        if (!v.Complete)
            notices.Add(new("snapshot_unverified", $"استُبعد {v.UnverifiedDocumentIds.Count} مستندًا لأن لقطاته المختومة لم تجتز التحقق؛ التقرير غير مكتمل.", $"{v.UnverifiedDocumentIds.Count} document(s) were excluded because their sealed snapshots failed verification; the report is INCOMPLETE."));
        if (by == MovementGroupBy.ItemGroup || v.Lines.Any(l => l.ItemGroupId is not null))
            notices.Add(new("item_group_live", "مجموعة الصنف تصنيف حالي للعرض وليست قيمة مختومة.", "The item group is the LIVE classification of the item (display only), not a sealed value."));
        var q = v.Query;
        var header = new List<ReportHeaderLine>
        {
            ReportRangeText.Line("الفترة (تاريخ المستند)", "Period (document date)", q.From, q.To),
            new("العائلة", "Family", q.Family),
            new("التجميع", "Grouping", by.ToString()),
            new("المستندات المشمولة", "Included documents", v.IncludedDocuments.ToString(CultureInfo.InvariantCulture)),
            new("مكتمل", "Complete", v.Complete ? "yes" : "no"),
        };
        var filters = $"family={q.Family};docType={q.DocType ?? "-"};party={q.PartyId?.ToString() ?? "-"};item={q.ItemId?.ToString() ?? "-"};group={q.ItemGroupId?.ToString() ?? "-"};wh={q.WarehouseIds.Count};branch={q.BranchId?.ToString() ?? "-"};from={D(q.From)};to={D(q.To)};by={by};view={(detail ? "detail" : "summary")};unverified={v.UnverifiedDocumentIds.Count}";
        return new ReportDocument
        {
            ReportId = ReportId, TitleAr = "حركة مستندات العملاء والموردين", TitleEn = "Customer and supplier document movement", Header = header, Columns = Columns, RowCount = rows.Count,
            Rows = ct => ToAsync(rows, ct), FiltersSummary = filters, Notices = notices,
        };
    }

    internal static async IAsyncEnumerable<ReportRow> ToAsync(IReadOnlyList<ReportRow> rows, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        foreach (var r in rows) { ct.ThrowIfCancellationRequested(); yield return r; }
        await Task.CompletedTask;
    }
}
