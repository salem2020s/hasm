using System.Globalization;
using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Hasm.Infrastructure.Imports;
using Hasm.Infrastructure.Reporting;

namespace Hasm.Infrastructure.DataMigration;

/// <summary>Bilingual help for one canonical column (design section 9, slice M3). Pure data; nothing here is wired to an endpoint.</summary>
public sealed record MigrationColumnHelp(string Column, string En, string Ar);

/// <summary>
/// Phase 3.27 slice M3 (pure, unwired): writes the canonical v1 templates (header only) and neutralized exports of parsed lines as CSV or XLSX. The CSV is UTF-8 without BOM, comma delimited, CRLF-free (LF), RFC 4180
/// quoting. The XLSX has exactly one visible worksheet, header in row 1, every column formatted as Text and every value written as an inline TEXT cell (so amounts and codes never pass through a binary double,
/// leading zeros survive) and is read back by <see cref="CanonicalMigrationReader"/> unchanged. Every value of an EXPORT passes <see cref="SpreadsheetSafe.Neutralize"/> (design section 3, formula-like text):
/// an exported value that starts with =, +, -, @, tab or CR therefore carries a leading apostrophe and is NOT guaranteed to re-import identically; the header-only template has no values.
/// </summary>
public static class MigrationTemplateWriter
{
    public static byte[] TemplateCsv(MigrationTemplate template) => Csv(template, []);

    public static byte[] TemplateXlsx(MigrationTemplate template) => Xlsx(template, []);

    /// <summary>Header plus rows; each row has exactly one cell per template column (a missing optional value is the empty string). Values are neutralized.</summary>
    public static byte[] Csv(MigrationTemplate template, IReadOnlyList<IReadOnlyList<string>> rows)
    {
        ArgumentNullException.ThrowIfNull(template); ArgumentNullException.ThrowIfNull(rows);
        CheckRows(template, rows);
        var sb = new StringBuilder();
        sb.Append(string.Join(',', template.Columns.Select(c => c.Name))).Append('\n');
        foreach (var row in rows) sb.Append(string.Join(',', row.Select(v => Quote(NeutralizeExport(v))))).Append('\n');
        return new UTF8Encoding(false).GetBytes(sb.ToString());
    }

    public static byte[] Xlsx(MigrationTemplate template, IReadOnlyList<IReadOnlyList<string>> rows)
    {
        ArgumentNullException.ThrowIfNull(template); ArgumentNullException.ThrowIfNull(rows);
        CheckRows(template, rows);
        using var ms = new MemoryStream();
        using (var doc = SpreadsheetDocument.Create(ms, SpreadsheetDocumentType.Workbook))
        {
            var wb = doc.AddWorkbookPart();
            wb.Workbook = new Workbook();
            var styles = wb.AddNewPart<WorkbookStylesPart>();
            // style index 1 = built-in number format 49 ("@", Text)
            styles.Stylesheet = new Stylesheet(
                new Fonts(new Font()) { Count = 1 }, new Fills(new Fill(new PatternFill { PatternType = PatternValues.None }), new Fill(new PatternFill { PatternType = PatternValues.Gray125 })) { Count = 2 },
                new Borders(new Border()) { Count = 1 }, new CellStyleFormats(new CellFormat()) { Count = 1 },
                new CellFormats(new CellFormat(), new CellFormat { NumberFormatId = 49, ApplyNumberFormat = true }) { Count = 2 });
            var ws = wb.AddNewPart<WorksheetPart>();
            var cols = new Columns();
            for (uint i = 1; i <= template.Columns.Count; i++) cols.Append(new Column { Min = i, Max = i, Width = 22, CustomWidth = true, Style = 1 });
            var data = new SheetData();
            data.Append(MakeRow(1, template.Columns.Select(c => c.Name).ToList(), neutralize: false));
            for (var r = 0; r < rows.Count; r++) data.Append(MakeRow((uint)(r + 2), rows[r], neutralize: true));
            ws.Worksheet = new Worksheet(cols, data);
            wb.Workbook.AppendChild(new Sheets(new Sheet { Id = wb.GetIdOfPart(ws), SheetId = 1, Name = template.Code }));
            wb.Workbook.Save();
        }
        return ms.ToArray();
    }

    private static Row MakeRow(uint rowNo, IReadOnlyList<string> values, bool neutralize)
    {
        var row = new Row { RowIndex = rowNo };
        for (var i = 0; i < values.Count; i++)
        {
            var text = (neutralize ? NeutralizeExport(values[i]) : values[i]);
            row.Append(new Cell { CellReference = ColumnName(i) + rowNo.ToString(CultureInfo.InvariantCulture), StyleIndex = 1, DataType = CellValues.InlineString,
                InlineString = new InlineString(new Text(text) { Space = SpaceProcessingModeValues.Preserve }) });
        }
        return row;
    }

    private static string ColumnName(int index)
    {
        var s = "";
        for (var n = index + 1; n > 0; n = (n - 1) / 26) s = (char)('A' + ((n - 1) % 26)) + s;
        return s;
    }

    /// <summary>
    /// Export neutralization: <see cref="SpreadsheetSafe.Neutralize"/> (= + - @ tab CR) PLUS the variants a reader could still treat as a formula start: the full-width forms of = + - @ and the same
    /// triggers after leading space, no-break space or line feed. Such a value gets a leading apostrophe. NOT VERIFIED how Excel or LibreOffice treat the extra variants (conservative, never relaxed).
    /// </summary>
    public static string NeutralizeExport(string value)
    {
        var basic = SpreadsheetSafe.Neutralize(value);
        if (!ReferenceEquals(basic, value) && basic != value) return basic;
        var i = 0;
        while (i < value.Length && (value[i] is ' ' or '\u00A0' or '\n')) i++;
        return i < value.Length && "=+-@\uFF1D\uFF0B\uFF0D\uFF20\t\r".Contains(value[i]) ? "'" + value : value;
    }

    private static void CheckRows(MigrationTemplate template, IReadOnlyList<IReadOnlyList<string>> rows)
    {
        for (var i = 0; i < rows.Count; i++)
            if (rows[i] is null || rows[i].Count != template.Columns.Count || rows[i].Any(v => v is null))
                throw new ArgumentException($"row {i + 1} must carry exactly {template.Columns.Count} non-null cells", nameof(rows));
        // both formats refuse XML-invalid characters alike (never dropped silently in one format and kept in the other)
        for (var i = 0; i < rows.Count; i++)
            if (rows[i].Any(v => ReportText.XmlSafe(v) != v)) throw new ArgumentException($"row {i + 1} contains a character that cannot be exported", nameof(rows));
    }

    private static string Quote(string v) => v.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? "\"" + v.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : v;

    /// <summary>Bilingual help for every column of every v1 template (Arabic and English; column names themselves stay the exact lower-case technical headers).</summary>
    public static IReadOnlyList<MigrationColumnHelp> Help(MigrationTemplate template) => [.. template.Columns.Select(c => HelpFor(c.Name))];

    private static MigrationColumnHelp HelpFor(string name) => name switch
    {
        "source_ref" => new(name, "Required. Your own unique reference for this row in the source system (unique within the file).", "مطلوب. مرجعك الفريد لهذا السطر في النظام المصدر (فريد داخل الملف)."),
        "account_code" => new(name, "Required. Account code exactly as in the chart of accounts of this company.", "مطلوب. رمز الحساب كما هو تماما في دليل حسابات هذه الشركة."),
        "control_account_code" => new(name, "Required. The receivable, payable control account the item belongs to.", "مطلوب. حساب المراقبة (ذمم مدينة أو دائنة) الذي يتبع له البند."),
        "branch_code" => new(name, "Optional. Branch code; leave empty when balances are not kept by branch.", "اختياري. رمز الفرع؛ اتركه فارغا إذا لم تحفظ الأرصدة حسب الفرع."),
        "currency" => new(name, "Required. ISO 4217 code in upper case, for example USD.", "مطلوب. رمز العملة وفق ISO 4217 بأحرف كبيرة، مثل USD."),
        "side" => new(name, "Required. debit or credit.", "مطلوب. debit أو credit."),
        "amount_fc" => new(name, "Required. Amount in the transaction currency: plain decimal, digits and one point, greater than zero, no sign or thousands separator.", "مطلوب. المبلغ بعملة المعاملة: رقم عشري عادي، أرقام ونقطة واحدة، أكبر من صفر، دون إشارة أو فاصل آلاف."),
        "amount_base" => new(name, "Required. Carrying value in the base currency as in the source system (never converted here).", "مطلوب. القيمة الدفترية بالعملة الأساسية كما في النظام المصدر (لا يجري تحويلها هنا)."),
        "party_code" => new(name, "Required. Customer or supplier code as in this company.", "مطلوب. رمز العميل أو المورد كما في هذه الشركة."),
        "document_date" => new(name, "Required. yyyy-MM-dd, before the cutover date.", "مطلوب. yyyy-MM-dd، قبل تاريخ الانتقال."),
        "due_date" => new(name, "Optional. yyyy-MM-dd, not before the document date.", "اختياري. yyyy-MM-dd، لا يسبق تاريخ المستند."),
        "document_ref" => new(name, "Optional. Original document number.", "اختياري. رقم المستند الأصلي."),
        "item_code" => new(name, "Required. Item code as in this company.", "مطلوب. رمز المادة كما في هذه الشركة."),
        "warehouse_code" => new(name, "Required. Warehouse code as in this company.", "مطلوب. رمز المستودع كما في هذه الشركة."),
        "unit_code" => new(name, "Required. Unit of measure code of the quantity.", "مطلوب. رمز وحدة القياس للكمية."),
        "inventory_account_code" => new(name, "Required. The inventory account this item uses.", "مطلوب. حساب المخزون الذي تستخدمه هذه المادة."),
        "layer_date" => new(name, "Required. yyyy-MM-dd, before the cutover date; orders the cost layers.", "مطلوب. yyyy-MM-dd، قبل تاريخ الانتقال؛ يحدد ترتيب طبقات التكلفة."),
        "quantity" => new(name, "Required. Plain decimal greater than zero, at most 10 decimals.", "مطلوب. رقم عشري عادي أكبر من صفر، حتى 10 خانات عشرية."),
        "value_base" => new(name, "Required. Total carrying value of the layer in the base currency.", "مطلوب. إجمالي القيمة الدفترية للطبقة بالعملة الأساسية."),
        _ => throw new ArgumentOutOfRangeException(nameof(name), name, "no help text for this column"),
    };
}
