using System.Globalization;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace Hasm.Infrastructure.Imports;

/// <summary>
/// QA-029 (Preview 17): the downloadable BLANK workbook for one import type. Everything comes from the real adapter definition (<see cref="IImportAdapter.Fields"/>: key, bilingual names, type, required,
/// maximum length, enum values), never from a hand-written copy, so the template cannot drift from what the importer accepts. Layout:
/// <list type="number">
/// <item>Sheet 1 (the only sheet the importer reads, sheet index 0, header row 1): one header per adapter field, in the language requested (the importer maps a header that equals the field key or its Arabic or
/// English name, see <see cref="ImportMapping.Suggest"/>); no data rows; every column is text-formatted so codes keep their leading zeros.</item>
/// <item>Sheet 2: instructions (AR or EN): general rules plus one row per column with required marker, type, maximum length, accepted values and the format. The importer ignores it.</item>
/// <item>Sheet 3: one example row of obviously fictitious values per column. The importer ignores it; it is never placed on sheet 1.</item>
/// </list>
/// No company data is read or written here: the method is pure and static. Every cell is an inline text cell (never a formula).
/// </summary>
public static class ImportTemplateWorkbook
{
    public const string XlsxContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public static bool IsSupportedLanguage(string? lang) => lang is "ar" or "en";

    /// <summary>The header of one field in the template language (what the file must carry in row 1).</summary>
    public static string Header(ImportField field, string lang) => lang == "ar" ? field.NameAr : field.NameEn;

    /// <summary>The fixed ASCII file name built only from the adapter code (never from the request) and the language.</summary>
    public static string FileName(IImportAdapter adapter, string lang) => $"hasm-import-{adapter.Code}-{lang}.xlsx";

    public static byte[] Build(IImportAdapter adapter, string lang)
    {
        ArgumentNullException.ThrowIfNull(adapter);
        if (!IsSupportedLanguage(lang)) throw new ArgumentOutOfRangeException(nameof(lang), lang, "ar or en");
        var ar = lang == "ar";
        var fields = adapter.Fields;
        if (fields.Count == 0) throw new InvalidOperationException($"adapter {adapter.Code} declares no fields");
        var headers = fields.Select(f => Header(f, lang)).ToList();
        if (headers.Select(h => h.Trim().ToLowerInvariant()).Distinct().Count() != headers.Count) throw new InvalidOperationException($"adapter {adapter.Code} has duplicate {lang} column names");

        var instructions = new List<IReadOnlyList<string>>
        {
            new[] { ar ? $"قالب استيراد: {adapter.NameAr}" : $"Import template: {adapter.NameEn}" },
            new[] { ar ? "الورقة الأولى (البيانات) هي الوحيدة التي يقرؤها الاستيراد. هذه الورقة وورقة المثال لا تُستورد." : "Only the first sheet (Data) is imported. This sheet and the Example sheet are ignored." },
            new[] { ar ? "لا تغيّر أسماء الأعمدة في الصف الأول ولا ترتيبها، وأضف بياناتك ابتداءً من الصف الثاني." : "Do not rename or reorder the column headers in row 1; add your data from row 2." },
            new[] { ar ? "الصيغ (المعادلات) غير مسموحة؛ اكتب القيم فقط. التواريخ yyyy-MM-dd، والأرقام بنقطة عشرية وبلا فاصل آلاف." : "Formulas are not allowed; type values only. Dates are yyyy-MM-dd; numbers use a decimal point and no thousands separator." },
            new[] { ar ? "الأعمدة المعلّمة بـ «نعم» في عمود «مطلوب» لا يجوز تركها فارغة." : "Columns marked Yes under Required must not be left empty." },
            Array.Empty<string>(),
            ar ? new[] { "العمود", "مطلوب", "النوع", "الحد الأقصى للطول", "القيم أو الصيغة المقبولة" } : new[] { "Column", "Required", "Type", "Maximum length", "Accepted values or format" },
        };
        foreach (var f in fields) instructions.Add([Header(f, lang), f.Required ? (ar ? "نعم" : "Yes") : (ar ? "لا" : "No"), TypeName(f.Type, ar), Max(f), Accepted(f, ar)]);

        var example = fields.Select(Example).ToList();
        var names = ar ? new[] { "البيانات", "التعليمات", "مثال" } : new[] { "Data", "Instructions", "Example" };
        return Workbook([(names[0], [headers]), (names[1], instructions), (names[2], [headers, example])], rtl: ar);
    }

    private static string Max(ImportField f) => f.Type is ImportFieldType.Text or ImportFieldType.Code && f.MaxLength > 0 ? f.MaxLength.ToString(CultureInfo.InvariantCulture) : "";

    private static string TypeName(ImportFieldType t, bool ar) => t switch
    {
        ImportFieldType.Text => ar ? "نص" : "Text",
        ImportFieldType.Code => ar ? "رمز" : "Code",
        ImportFieldType.Integer => ar ? "عدد صحيح" : "Integer",
        ImportFieldType.Decimal => ar ? "رقم عشري" : "Decimal",
        ImportFieldType.Date => ar ? "تاريخ" : "Date",
        ImportFieldType.Boolean => ar ? "نعم/لا" : "Yes/No",
        ImportFieldType.Enum => ar ? "قيمة من قائمة" : "One of a list",
        _ => t.ToString(),
    };

    private static string Accepted(ImportField f, bool ar) => f.Type switch
    {
        ImportFieldType.Enum => string.Join(" | ", (f.EnumValues ?? new Dictionary<string, string[]>()).Keys),
        ImportFieldType.Date => "yyyy-MM-dd",
        ImportFieldType.Integer => ar ? "رقم صحيح بلا فواصل" : "Whole number, no separators",
        ImportFieldType.Decimal => ar ? "رقم بنقطة عشرية، مثل 1250.50" : "Number with a decimal point, for example 1250.50",
        ImportFieldType.Boolean => ar ? "نعم أو لا (yes / no)" : "yes or no (نعم / لا)",
        ImportFieldType.Code => f.UpperCase ? (ar ? "تُحوَّل إلى أحرف كبيرة" : "Converted to upper case") : "",
        _ => "",
    };

    private static string Fit(string sample, ImportField f) => f.MaxLength > 0 && sample.Length > f.MaxLength ? sample[..f.MaxLength] : sample;

    /// <summary>One fictitious, type-correct sample value (the example sheet is never imported).</summary>
    private static string Example(ImportField f) => f.Type switch
    {
        ImportFieldType.Text => Fit("Example", f),
        ImportFieldType.Code => Fit("EX-001", f),
        ImportFieldType.Integer => "1",
        ImportFieldType.Decimal => "1250.50",
        ImportFieldType.Date => "2026-01-31",
        ImportFieldType.Boolean => "yes",
        ImportFieldType.Enum => (f.EnumValues ?? new Dictionary<string, string[]>()).Keys.FirstOrDefault() ?? "",
        _ => "",
    };

    private static byte[] Workbook(IReadOnlyList<(string Name, IReadOnlyList<IReadOnlyList<string>> Rows)> sheets, bool rtl)
    {
        using var ms = new MemoryStream();
        using (var doc = SpreadsheetDocument.Create(ms, SpreadsheetDocumentType.Workbook))
        {
            var wb = doc.AddWorkbookPart();
            wb.Workbook = new Workbook();
            var styles = wb.AddNewPart<WorkbookStylesPart>();
            // style 1 = Text ("@"); style 2 = bold text (headers)
            styles.Stylesheet = new Stylesheet(
                new Fonts(new Font(), new Font(new Bold())) { Count = 2 },
                new Fills(new Fill(new PatternFill { PatternType = PatternValues.None }), new Fill(new PatternFill { PatternType = PatternValues.Gray125 })) { Count = 2 },
                new Borders(new Border()) { Count = 1 }, new CellStyleFormats(new CellFormat()) { Count = 1 },
                new CellFormats(new CellFormat(), new CellFormat { NumberFormatId = 49, ApplyNumberFormat = true }, new CellFormat { NumberFormatId = 49, ApplyNumberFormat = true, FontId = 1, ApplyFont = true }) { Count = 3 });
            var sheetList = new Sheets();
            uint sheetId = 1;
            foreach (var (name, rows) in sheets)
            {
                var part = wb.AddNewPart<WorksheetPart>();
                var width = rows.Max(r => r.Count);
                var cols = new Columns();
                for (uint i = 1; i <= width; i++) cols.Append(new Column { Min = i, Max = i, Width = 26, CustomWidth = true, Style = 1 });
                var data = new SheetData();
                for (var r = 0; r < rows.Count; r++)
                {
                    var row = new Row { RowIndex = (uint)(r + 1) };
                    for (var c = 0; c < rows[r].Count; c++)
                        row.Append(new Cell
                        {
                            CellReference = ColumnName(c) + (r + 1).ToString(CultureInfo.InvariantCulture), StyleIndex = r == 0 || (name == sheets[1].Name && r == 6) ? 2u : 1u, DataType = CellValues.InlineString,
                            InlineString = new InlineString(new Text(rows[r][c]) { Space = SpaceProcessingModeValues.Preserve }),
                        });
                    data.Append(row);
                }
                var ws = new Worksheet();
                ws.Append(new SheetViews(new SheetView { WorkbookViewId = 0, RightToLeft = rtl, TabSelected = sheetId == 1 }));
                ws.Append(cols);
                ws.Append(data);
                part.Worksheet = ws;
                sheetList.Append(new Sheet { Id = wb.GetIdOfPart(part), SheetId = sheetId++, Name = name });
            }
            wb.Workbook.AppendChild(sheetList);
            wb.Workbook.Save();
        }
        return ms.ToArray();
    }

    private static string ColumnName(int index)
    {
        var s = "";
        for (var n = index + 1; n > 0; n = (n - 1) / 26) s = (char)('A' + ((n - 1) % 26)) + s;
        return s;
    }
}
