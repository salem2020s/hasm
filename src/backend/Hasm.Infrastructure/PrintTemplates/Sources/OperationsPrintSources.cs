using System.Globalization;
using Hasm.Infrastructure.Cash;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.PrintTemplates.Documents;
using Hasm.Infrastructure.Reporting;

namespace Hasm.Infrastructure.PrintTemplates.Sources;

internal static class PrintFormat
{
    internal static string Num(decimal d) => PdfReportRenderer.FormatMoney(d, 2);
    internal static string Int(int i) => i.ToString(CultureInfo.InvariantCulture);
    internal static PrintDataDictionary Dictionary(string[] scalars, string[] lineFields) =>
        new(scalars, new Dictionary<string, IReadOnlySet<string>> { ["lines"] = new HashSet<string>(lineFields, StringComparer.Ordinal) });
    internal static PrintRenderData Data(Dictionary<string, string?> scalars, List<IReadOnlyDictionary<string, string?>> lines) =>
        new(scalars, new Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, string?>>> { ["lines"] = lines });
}

/// <summary>Approved stock documents (receipt, issue, transfer). The figures are those of <see cref="StockDocumentView"/> (quantities exact, formatted; the view holds no cost, so none is printed).</summary>
public sealed class StockDocumentPrintSource(StockDocumentManagementService documents, IPrintLabelResolver? labels = null) : IExtendedPrintSource
{
    private readonly IPrintLabelResolver _labels = labels ?? new NullPrintLabelResolver();

    public static readonly PrintDataDictionary Layout = PrintFormat.Dictionary(
        ["doc.number", "doc.kind", "doc.date", "doc.branch", "doc.source_warehouse", "doc.target_warehouse", "doc.reference", "doc.note", "doc.status", "barcode_code128.number"],
        ["line_no", "item", "unit", "quantity", "base_quantity", "base_unit", "notes"]);

    public string DocumentType => ExtendedPrintDocumentTypes.StockDocument;
    public PrintDataDictionary Dictionary => Layout;

    internal static string Kind(int docType, bool arabic) => docType switch
    {
        (int)StockDocType.Receipt => arabic ? "سند إدخال مخزني" : "Stock receipt",
        (int)StockDocType.Issue => arabic ? "سند إخراج مخزني" : "Stock issue",
        (int)StockDocType.Transfer => arabic ? "سند تحويل مخزني" : "Stock transfer",
        _ => "",
    };

    public async Task<PrintDocumentData?> LoadAsync(Guid companyId, Guid userId, Guid documentId, bool arabic, CancellationToken ct)
    {
        var r = await documents.GetAsync(userId, companyId, documentId, ct);
        if (!r.IsOk || r.Value is not { } v) return null;
        var final = v.Status == (int)StockDocStatus.Approved && v.Number is not null;
        var status = v.Status switch
        {
            (int)StockDocStatus.Approved => arabic ? "معتمد" : "Approved",
            (int)StockDocStatus.Cancelled => arabic ? "ملغى" : "CANCELLED",
            _ => null,
        };
        var lines = v.Lines.OrderBy(l => l.LineNo).Select(l => (IReadOnlyDictionary<string, string?>)new Dictionary<string, string?>
        {
            ["line_no"] = PrintFormat.Int(l.LineNo), ["item"] = l.ItemCode, ["unit"] = l.UnitCode, ["quantity"] = PrintFormat.Num(l.Quantity), ["base_quantity"] = PrintFormat.Num(l.BaseQuantity),
            ["base_unit"] = l.BaseUnitCode, ["notes"] = l.Notes,
        }).ToList();
        var scalars = new Dictionary<string, string?>
        {
            ["doc.number"] = v.Number, ["doc.kind"] = Kind(v.DocType, arabic), ["doc.date"] = v.DocumentDate, ["doc.branch"] = await _labels.LabelAsync(companyId, userId, PrintEntityKind.Branch, v.BranchId, arabic, ct),
            ["doc.source_warehouse"] = v.SourceWarehouseId is { } s ? await _labels.LabelAsync(companyId, userId, PrintEntityKind.Warehouse, s, arabic, ct) : null,
            ["doc.target_warehouse"] = v.TargetWarehouseId is { } t ? await _labels.LabelAsync(companyId, userId, PrintEntityKind.Warehouse, t, arabic, ct) : null,
            ["doc.reference"] = v.Reference, ["doc.note"] = v.Notes, ["doc.status"] = status, ["barcode_code128.number"] = v.Number,
        };
        return new(DocumentType, v.Id, v.Number, final, PrintFormat.Data(scalars, lines), status);
    }
}

/// <summary>Approved stocktakes: the sheet lines and their variances exactly as <see cref="StocktakeView"/> holds them.</summary>
public sealed class StocktakePrintSource(StocktakeManagementService stocktakes, IPrintLabelResolver? labels = null) : IExtendedPrintSource
{
    private readonly IPrintLabelResolver _labels = labels ?? new NullPrintLabelResolver();

    public static readonly PrintDataDictionary Layout = PrintFormat.Dictionary(
        ["doc.number", "doc.date", "doc.branch", "doc.warehouse", "doc.reference", "doc.note", "doc.status", "barcode_code128.number"],
        ["line_no", "item", "unit", "counted_quantity", "book_quantity", "variance", "base_unit", "reason"]);

    public string DocumentType => ExtendedPrintDocumentTypes.Stocktake;
    public PrintDataDictionary Dictionary => Layout;

    public async Task<PrintDocumentData?> LoadAsync(Guid companyId, Guid userId, Guid documentId, bool arabic, CancellationToken ct)
    {
        var r = await stocktakes.GetAsync(userId, companyId, documentId, ct);
        if (!r.IsOk || r.Value is not { } v) return null;
        var final = v.Status == (int)StocktakeStatus.Approved && v.Number is not null;
        var status = v.Status switch
        {
            (int)StocktakeStatus.Approved => arabic ? "معتمد" : "Approved",
            (int)StocktakeStatus.Cancelled => arabic ? "ملغى" : "CANCELLED",
            _ => null,
        };
        var lines = v.Lines.OrderBy(l => l.LineNo).Select(l => (IReadOnlyDictionary<string, string?>)new Dictionary<string, string?>
        {
            ["line_no"] = PrintFormat.Int(l.LineNo), ["item"] = l.ItemCode, ["unit"] = l.UnitCode, ["counted_quantity"] = l.CountedQuantity is { } c ? PrintFormat.Num(c) : null,
            ["book_quantity"] = PrintFormat.Num(l.BookQuantity), ["variance"] = l.Variance is { } d ? PrintFormat.Num(d) : null, ["base_unit"] = l.BaseUnitCode, ["reason"] = l.Reason,
        }).ToList();
        var scalars = new Dictionary<string, string?>
        {
            ["doc.number"] = v.Number, ["doc.date"] = v.CountDate, ["doc.branch"] = await _labels.LabelAsync(companyId, userId, PrintEntityKind.Branch, v.BranchId, arabic, ct),
            ["doc.warehouse"] = await _labels.LabelAsync(companyId, userId, PrintEntityKind.Warehouse, v.WarehouseId, arabic, ct),
            ["doc.reference"] = v.Reference, ["doc.note"] = v.Notes, ["doc.status"] = status, ["barcode_code128.number"] = v.Number,
        };
        return new(DocumentType, v.Id, v.Number, final, PrintFormat.Data(scalars, lines), status);
    }
}

/// <summary>Approved cash transfers (accounts, amount, currency, status). A transfer without an approval (every transfer while posting stays closed, D-214) is not final and is refused by the print service.</summary>
public sealed class CashTransferPrintSource(CashTransferManagementService transfers, IPrintLabelResolver? labels = null) : IExtendedPrintSource
{
    private readonly IPrintLabelResolver _labels = labels ?? new NullPrintLabelResolver();

    public static readonly PrintDataDictionary Layout = PrintFormat.Dictionary(
        ["doc.number", "doc.date", "doc.branch", "doc.from_account", "doc.to_account", "doc.currency", "doc.amount", "doc.reference", "doc.note", "doc.status", "barcode_code128.number"],
        ["line_no", "account", "debit", "credit"]);

    public string DocumentType => ExtendedPrintDocumentTypes.CashTransfer;
    public PrintDataDictionary Dictionary => Layout;

    internal static string? Status(CashTransferApprovalView? a, bool arabic) => a is null ? null
        : a.Void is { } v ? (v.Kind == 1 ? (arabic ? "ملغى" : "VOID") : (arabic ? "معكوس" : "REVERSED"))
        : arabic ? "معتمد" : "Approved";

    public async Task<PrintDocumentData?> LoadAsync(Guid companyId, Guid userId, Guid documentId, bool arabic, CancellationToken ct)
    {
        var r = await transfers.GetAsync(userId, companyId, documentId, ct);
        if (!r.IsOk || r.Value is not { } v) return null;
        var number = v.Approval?.OfficialNumber;
        var from = await _labels.LabelAsync(companyId, userId, PrintEntityKind.Account, v.FromAccountId, arabic, ct);
        var to = await _labels.LabelAsync(companyId, userId, PrintEntityKind.Account, v.ToAccountId, arabic, ct);
        var status = Status(v.Approval, arabic);
        var lines = new List<IReadOnlyDictionary<string, string?>>
        {
            new Dictionary<string, string?> { ["line_no"] = "1", ["account"] = to, ["debit"] = PrintFormat.Num(v.Amount), ["credit"] = null },
            new Dictionary<string, string?> { ["line_no"] = "2", ["account"] = from, ["debit"] = null, ["credit"] = PrintFormat.Num(v.Amount) },
        };
        var scalars = new Dictionary<string, string?>
        {
            ["doc.number"] = number, ["doc.date"] = v.TransferDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["doc.branch"] = await _labels.LabelAsync(companyId, userId, PrintEntityKind.Branch, v.BranchId, arabic, ct), ["doc.from_account"] = from, ["doc.to_account"] = to,
            ["doc.currency"] = v.Currency, ["doc.amount"] = PrintFormat.Num(v.Amount), ["doc.reference"] = v.Reference, ["doc.note"] = v.Note, ["doc.status"] = status, ["barcode_code128.number"] = number,
        };
        return new(DocumentType, v.Id, number, number is not null, PrintFormat.Data(scalars, lines), status);
    }
}
