using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Hasm.Infrastructure.Imports;
using Xunit;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// QA-029: the blank import template of every supported import type comes from the real adapter definition and round-trips through the real reader, mapping and normalizer. The adapters are the production
/// classes (their services are not needed to read <c>Fields</c>); nothing here knows a column by name.
/// </summary>
public class ImportTemplateWorkbookTests
{
    private static readonly ImportOptions Limits = new();

    public static IEnumerable<object[]> Cases() =>
        from a in Adapters() from lang in new[] { "ar", "en" } select new object[] { a.Code, lang };

    private static IReadOnlyList<IImportAdapter> Adapters() =>
    [
        new ChartOfAccountsImportAdapter(null!), new InventoryUnitsImportAdapter(null!), new InventoryGroupsImportAdapter(null!), new InventoryItemsImportAdapter(null!), new PartyImportAdapter(null!),
    ];

    private static IImportAdapter Adapter(string code) => Adapters().Single(a => a.Code == code);

    private static ParsedSheet Read(byte[] data, int sheet = 0) => ImportFileReader.Read("t.xlsx", data, Limits, new ReadOptions(SheetIndex: sheet));

    /// <summary>A type-correct value derived from the field definition only.</summary>
    private static string Valid(ImportField f) => f.Type switch
    {
        ImportFieldType.Integer => "5", ImportFieldType.Decimal => "12.5", ImportFieldType.Date => "2026-02-03", ImportFieldType.Boolean => "yes",
        ImportFieldType.Enum => f.EnumValues!.Keys.First(), ImportFieldType.Code => "AB-1"[..Math.Min(4, f.MaxLength)], _ => "Sample"[..Math.Min(6, f.MaxLength)],
    };

    /// <summary>Appends one data row to sheet 1 of a template (what a user does in Excel).</summary>
    private static byte[] Fill(byte[] template, IReadOnlyList<string> values)
    {
        using var ms = new MemoryStream();
        ms.Write(template);
        using (var doc = SpreadsheetDocument.Open(ms, true))
        {
            var part = doc.WorkbookPart!.WorksheetParts.First();                 // sheet 1 is written first
            var data = part.Worksheet.GetFirstChild<SheetData>()!;
            var row = new Row { RowIndex = 2 };
            for (var i = 0; i < values.Count; i++)
                row.Append(new Cell { CellReference = $"{(char)('A' + i)}2", DataType = CellValues.InlineString, InlineString = new InlineString(new Text(values[i])) });
            data.Append(row);
            part.Worksheet.Save();
        }
        return ms.ToArray();
    }

    private static (ImportMapping? Mapping, List<Hasm.Infrastructure.CompanyConfiguration.FieldError> Errors) Map(ParsedSheet sheet, IImportAdapter a) =>
        ImportMapping.Parse(ImportMapping.Suggest(sheet.Headers, a.Fields), a.Fields, sheet.Headers.Count);

    [Theory]
    [MemberData(nameof(Cases))]
    public void The_data_sheet_has_exactly_the_adapter_fields_as_headers_and_no_rows_and_maps_completely(string code, string lang)
    {
        var a = Adapter(code);
        var sheet = Read(ImportTemplateWorkbook.Build(a, lang));
        Assert.Equal(a.Fields.Select(f => lang == "ar" ? f.NameAr : f.NameEn), sheet.Headers);
        Assert.Empty(sheet.Rows);
        var (mapping, errors) = Map(sheet, a);
        Assert.Empty(errors);                                                       // every required field is mapped by the template alone
        Assert.Equal(a.Fields.Count, mapping!.Fields.Count(kv => kv.Value.Column is not null));
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void A_filled_valid_row_round_trips_through_the_real_reader_mapping_and_normalizer(string code, string lang)
    {
        var a = Adapter(code);
        var filled = Fill(ImportTemplateWorkbook.Build(a, lang), a.Fields.Select(Valid).ToList());
        var sheet = Read(filled);
        var row = Assert.Single(sheet.Rows);
        var (mapping, errors) = Map(sheet, a);
        Assert.Empty(errors);
        var (values, issues) = ImportNormalizer.NormalizeRow(a.Fields, mapping!, row.Cells);
        Assert.Empty(issues);
        foreach (var f in a.Fields.Where(f => f.Required)) Assert.False(string.IsNullOrEmpty(values[f.Key]));
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void A_missing_required_header_is_refused_with_required_field_unmapped(string code, string lang)
    {
        var a = Adapter(code);
        var required = a.Fields.First(f => f.Required);
        var kept = a.Fields.Where(f => f != required).ToList();
        var bytes = ImportTemplateWorkbook.Build(new Subset(a, kept), lang);       // the same writer with one required column removed
        var (mapping, errors) = Map(Read(bytes), a);
        Assert.Null(mapping);
        Assert.Contains(errors, e => e.Field == $"mapping.fields.{required.Key}" && e.Code == "required_field_unmapped");
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void An_invalid_value_is_refused_with_a_stable_code_for_every_typed_field(string code, string lang)
    {
        var a = Adapter(code);
        var typed = a.Fields.Where(f => f.Type is ImportFieldType.Integer or ImportFieldType.Decimal or ImportFieldType.Date or ImportFieldType.Boolean or ImportFieldType.Enum).ToList();
        var long1 = a.Fields.Where(f => f.Type is ImportFieldType.Text or ImportFieldType.Code && f.MaxLength > 0).ToList();
        Assert.True(typed.Count + long1.Count > 0, "every adapter has at least one field with a refusable value");
        var sheet = Read(Fill(ImportTemplateWorkbook.Build(a, lang), a.Fields.Select(Valid).ToList()));
        var (mapping, _) = Map(sheet, a);
        foreach (var f in typed)
        {
            var cells = sheet.Rows[0].Cells.ToArray();
            cells[a.Fields.ToList().IndexOf(f)] = "not-a-valid-value";
            var (_, issues) = ImportNormalizer.NormalizeRow(a.Fields, mapping!, cells);
            Assert.Contains(issues, i => i.Field == f.Key && i.Code.StartsWith("invalid", StringComparison.Ordinal));
        }
        foreach (var f in long1)
        {
            var cells = sheet.Rows[0].Cells.ToArray();
            cells[a.Fields.ToList().IndexOf(f)] = new string('x', f.MaxLength + 1);
            var (_, issues) = ImportNormalizer.NormalizeRow(a.Fields, mapping!, cells);
            Assert.Contains(issues, i => i.Field == f.Key && i.Code == "too_long");
        }
        var empty = sheet.Rows[0].Cells.ToArray();
        var req = a.Fields.First(f => f.Required);
        empty[a.Fields.ToList().IndexOf(req)] = "";
        Assert.Contains(ImportNormalizer.NormalizeRow(a.Fields, mapping!, empty).Issues, i => i.Field == req.Key && i.Code == "required");
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void The_instructions_and_example_sheets_follow_the_language_list_every_column_and_are_not_the_imported_sheet(string code, string lang)
    {
        var a = Adapter(code);
        var bytes = ImportTemplateWorkbook.Build(a, lang);
        var instructions = Read(bytes, 1);
        var text = string.Join('\n', instructions.Headers.Concat(instructions.Rows.SelectMany(r => r.Cells.Select(c => c ?? ""))));
        foreach (var f in a.Fields) Assert.Contains(lang == "ar" ? f.NameAr : f.NameEn, text);
        Assert.Contains(lang == "ar" ? "مطلوب" : "Required", text);
        Assert.Contains(lang == "ar" ? "نعم" : "Yes", text);
        var rtl = lang == "ar";
        Assert.Equal(rtl, instructions.Headers[0].Any(ch => ch is >= '\u0600' and <= '\u06FF'));
        var example = Read(bytes, 2);
        Assert.Equal(a.Fields.Count, example.Headers.Count);
        Assert.Single(example.Rows);
        Assert.NotEqual(Read(bytes, 0).Rows.Count, example.Rows.Count);            // the example is not on the imported sheet
        // the example values themselves satisfy the real normalizer
        var (mapping, errors) = Map(example, a);
        Assert.Empty(errors);
        Assert.Empty(ImportNormalizer.NormalizeRow(a.Fields, mapping!, example.Rows[0].Cells).Issues);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void The_template_carries_no_company_data_and_is_deterministic_in_content(string code, string lang)
    {
        var a = Adapter(code);
        string Dump(byte[] b) => string.Join('\n', Enumerable.Range(0, 3).SelectMany(i => { var s = Read(b, i); return s.Headers.Concat(s.Rows.SelectMany(r => r.Cells.Select(c => c ?? ""))); }));
        var one = Dump(ImportTemplateWorkbook.Build(a, lang));
        Assert.Equal(one, Dump(ImportTemplateWorkbook.Build(a, lang)));
        Assert.DoesNotMatch(@"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}", one);   // no id of any record
        Assert.Equal("hasm-import-" + code + "-" + lang + ".xlsx", ImportTemplateWorkbook.FileName(a, lang));
    }

    [Fact]
    public void Only_ar_and_en_are_supported_and_an_adapter_without_fields_is_refused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ImportTemplateWorkbook.Build(Adapters()[0], "fr"));
        Assert.Throws<InvalidOperationException>(() => ImportTemplateWorkbook.Build(new Subset(Adapters()[0], []), "en"));
    }

    private sealed class Subset(IImportAdapter inner, IReadOnlyList<ImportField> fields) : IImportAdapter
    {
        public string Code => inner.Code; public int Version => inner.Version; public string NameAr => inner.NameAr; public string NameEn => inner.NameEn;
        public string UploadPermission => inner.UploadPermission; public string ViewPermission => inner.ViewPermission;
        public IReadOnlyList<ImportField> Fields => fields;
    }
}
