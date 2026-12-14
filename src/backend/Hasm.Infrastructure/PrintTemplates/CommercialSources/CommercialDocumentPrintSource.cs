using System.Globalization;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.PrintTemplates.Documents;
using Hasm.Infrastructure.PrintTemplates.Sources;
using Hasm.Infrastructure.Reporting;

namespace Hasm.Infrastructure.PrintTemplates.CommercialSources;

/// <summary>
/// LW-M14 M-D: APPROVED commercial documents of any registered type (production: purchase_order). Loaded through <see cref="CommercialDocumentManagementService"/> AS THE USER (type and branch gates apply).
/// Totals and line nets are the sealed values of the view (never recomputed). Names come only from the label resolver (ids unless the caller may view the master data).
/// </summary>
public sealed class CommercialDocumentPrintSource(CommercialDocumentManagementService documents, IPrintLabelResolver? labels = null) : IExtendedPrintSource
{
    private readonly IPrintLabelResolver _labels = labels ?? new NullPrintLabelResolver();

    public static readonly PrintDataDictionary Layout = new(
        ["doc.number", "doc.type", "doc.date", "doc.party", "doc.branch", "doc.currency", "doc.status", "doc.note", "doc.total_net", "doc.total_tax", "doc.total_gross", "barcode_code128.number"],
        new Dictionary<string, IReadOnlySet<string>> { ["lines"] = new HashSet<string>(["line_no", "item", "unit", "quantity", "warehouse", "line_net"], StringComparer.Ordinal) });

    public string DocumentType => ExtendedPrintDocumentTypes.CommercialDocument;
    public PrintDataDictionary Dictionary => Layout;

    internal static string TypeLabel(string docType, bool arabic) => docType switch
    {
        "purchase_order" => arabic ? "أمر شراء" : "Purchase order",
        "supplier_invoice" => arabic ? "فاتورة مورد" : "Supplier invoice",
        "purchase_return" => arabic ? "مرتجع مشتريات" : "Purchase return",
        "sales_invoice" => arabic ? "فاتورة مبيعات" : "Sales invoice",
        "sales_return" => arabic ? "مرتجع مبيعات" : "Sales return",
        _ => docType,
    };

    private static string Num(decimal d) => PdfReportRenderer.FormatMoney(d, 2);

    public async Task<PrintDocumentData?> LoadAsync(Guid companyId, Guid userId, Guid documentId, bool arabic, CancellationToken ct)
    {
        var r = await documents.GetAsync(userId, companyId, documentId, ct);
        if (!r.IsOk || r.Value is not { } v) return null;
        var final = v.Status == CommercialStatus.Approved && v.OfficialNumber is not null;
        var status = v.Status == CommercialStatus.Approved ? (arabic ? "معتمد" : "Approved") : v.Status == CommercialStatus.Cancelled ? (arabic ? "ملغى" : "CANCELLED") : null;
        var lines = new List<IReadOnlyDictionary<string, string?>>();
        foreach (var l in v.Lines.OrderBy(x => x.LineNo))
            lines.Add(new Dictionary<string, string?>
            {
                ["line_no"] = l.LineNo.ToString(CultureInfo.InvariantCulture),
                ["item"] = await _labels.LabelAsync(companyId, userId, PrintEntityKind.Item, l.ItemId, arabic, ct),
                ["unit"] = await _labels.LabelAsync(companyId, userId, PrintEntityKind.Unit, l.UnitId, arabic, ct),
                ["quantity"] = Num(l.Quantity),
                ["warehouse"] = l.WarehouseId is { } w ? await _labels.LabelAsync(companyId, userId, PrintEntityKind.Warehouse, w, arabic, ct) : null,
                ["line_net"] = l.LineNet is { } n ? Num(n) : null,
            });
        var scalars = new Dictionary<string, string?>
        {
            ["doc.number"] = v.OfficialNumber, ["doc.type"] = TypeLabel(v.DocType, arabic), ["doc.date"] = v.DocumentDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["doc.party"] = await _labels.LabelAsync(companyId, userId, PrintEntityKind.Party, v.PartyId, arabic, ct),
            ["doc.branch"] = await _labels.LabelAsync(companyId, userId, PrintEntityKind.Branch, v.BranchId, arabic, ct),
            ["doc.currency"] = v.Currency, ["doc.status"] = status, ["doc.note"] = v.Note,
            ["doc.total_net"] = v.TotalNet is { } a ? Num(a) : null, ["doc.total_tax"] = v.TotalTax is { } t ? Num(t) : null, ["doc.total_gross"] = v.TotalGross is { } g ? Num(g) : null,
            ["barcode_code128.number"] = v.OfficialNumber,
        };
        return new(DocumentType, v.Id, v.OfficialNumber, final, PrintFormat.Data(scalars, lines), status);
    }
}
