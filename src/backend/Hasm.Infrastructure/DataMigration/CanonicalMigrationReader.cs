using System.Globalization;
using System.Security.Cryptography;
using Hasm.Infrastructure.Imports;

namespace Hasm.Infrastructure.DataMigration;

/// <summary>
/// Reads the canonical opening templates of Phase 3.27 (CSV and XLSX) into typed lines. Pure: no I/O, no database, no posting.
/// <para>The bytes are read ONLY through the existing bounded <see cref="ImportFileReader"/> (size, rows, columns, worksheets, cell length, expanded size, zip entries and time limits; macros, external links,
/// embedded objects and formula cells refused). On top of it: CSV is strict UTF-8 with a comma delimiter (no detection), XLSX must have exactly one visible worksheet, the header must match the named template
/// version exactly, every cell is type-checked, and ANY issue refuses the file as a whole (no partial result). Ids and references are never invented, trimmed or renumbered.</para>
/// <para>The SHA-256 of the exact bytes (BOM included) is returned even on refusal, for the audit event; the content is never returned on refusal.</para>
/// </summary>
public static class CanonicalMigrationReader
{
    public const int MaxCodeLength = 100;
    public const int MaxReferenceLength = 200;
    public const int MaxAmountScale = 6;
    public const int MaxQuantityScale = 10;
    public const int MaxIntegerDigits = 18;

    public static string Sha256Hex(ReadOnlySpan<byte> data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    public static MigrationFileResult<TrialBalanceLine> ReadTrialBalance(string fileName, byte[] data, ImportOptions limits, int version = MigrationTemplates.CurrentVersion) =>
        Read(fileName, data, limits, MigrationTemplateKind.OpeningTrialBalance, version, r => new TrialBalanceLine(r.RowNo, r.Text("source_ref")!, r.Text("account_code")!, r.Text("branch_code"),
            r.Text("currency")!, r.Side("side"), r.Number("amount_fc"), r.Number("amount_base")));

    public static MigrationFileResult<OpenItemLine> ReadReceivables(string fileName, byte[] data, ImportOptions limits, int version = MigrationTemplates.CurrentVersion) =>
        Read(fileName, data, limits, MigrationTemplateKind.OpeningReceivables, version, OpenItem);

    public static MigrationFileResult<OpenItemLine> ReadPayables(string fileName, byte[] data, ImportOptions limits, int version = MigrationTemplates.CurrentVersion) =>
        Read(fileName, data, limits, MigrationTemplateKind.OpeningPayables, version, OpenItem);

    public static MigrationFileResult<StockLayerLine> ReadStock(string fileName, byte[] data, ImportOptions limits, int version = MigrationTemplates.CurrentVersion) =>
        Read(fileName, data, limits, MigrationTemplateKind.OpeningStock, version, r => new StockLayerLine(r.RowNo, r.Text("source_ref")!, r.Text("item_code")!, r.Text("warehouse_code")!,
            r.Text("unit_code")!, r.Text("inventory_account_code")!, r.Text("branch_code"), r.Date("layer_date")!.Value, r.Number("quantity"), r.Number("value_base")));

    private static OpenItemLine OpenItem(TypedRow r) => new(r.RowNo, r.Text("source_ref")!, r.Text("party_code")!, r.Text("control_account_code")!, r.Text("branch_code"),
        r.Date("document_date")!.Value, r.Date("due_date"), r.Text("document_ref"), r.Text("currency")!, r.Number("amount_fc"), r.Number("amount_base"));

    /// <summary>A row whose cells have all passed their type check; values are already parsed.</summary>
    private sealed class TypedRow(int rowNo)
    {
        public int RowNo { get; } = rowNo;
        public readonly Dictionary<string, object?> Values = new(StringComparer.Ordinal);
        public string? Text(string c) => Values.TryGetValue(c, out var v) ? (string?)v : null;
        public decimal Number(string c) => (decimal)Values[c]!;
        public DateOnly? Date(string c) => Values.TryGetValue(c, out var v) ? (DateOnly?)v : null;
        public BalanceSide Side(string c) => (BalanceSide)Values[c]!;
    }

    private static MigrationFileResult<T> Read<T>(string fileName, byte[] data, ImportOptions limits, MigrationTemplateKind kind, int version, Func<TypedRow, T> map)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(limits);
        var hash = Sha256Hex(data);
        var template = MigrationTemplates.Find(kind, version, out var templateIssue);
        if (template is null) return Refused<T>(null, hash, [templateIssue!]);

        ParsedSheet sheet;
        ImportFileKind fileKind;
        try
        {
            fileKind = ImportFileReader.DetectKind(fileName, data, limits);
            if (fileKind == ImportFileKind.Xlsx)
            {
                var inspection = ImportFileReader.Inspect(fileName, data, limits);
                if (inspection.Sheets.Any(s => s.Hidden)) return Refused<T>(template, hash, [new MigrationIssue("xlsx_hidden_worksheet")]);
                if (inspection.Sheets.Count != 1) return Refused<T>(template, hash, [new MigrationIssue("xlsx_multiple_worksheets")]);
                sheet = ImportFileReader.Read(fileName, data, limits, new ReadOptions(SheetIndex: 0, HeaderRow: 1));
            }
            else
            {
                sheet = ImportFileReader.Read(fileName, data, limits, new ReadOptions(SheetIndex: 0, HeaderRow: 1, Encoding: "utf-8", Delimiter: ','));
            }
        }
        catch (ImportRejectedException ex)
        {
            return Refused<T>(template, hash, [new MigrationIssue("file." + ex.Code, Detail: ex.Detail)]);
        }

        var issues = new List<MigrationIssue>();
        // ---- header: exact names of this template version
        var headers = sheet.Headers;
        for (var i = 0; i < sheet.RawHeaders.Count; i++)
            if (!string.Equals(sheet.RawHeaders[i], headers[i], StringComparison.Ordinal)) issues.Add(new MigrationIssue("whitespace_ambiguous", 1, headers[i]));      // exact header, never trimmed
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < headers.Count; i++)
        {
            var h = headers[i];
            if (template.Column(h) is null) issues.Add(new MigrationIssue("unknown_column", 1, h.Length == 0 ? null : h, (i + 1).ToString(CultureInfo.InvariantCulture)));
            else if (!seen.Add(h)) issues.Add(new MigrationIssue("duplicate_column", 1, h));
        }
        foreach (var c in template.Columns.Where(c => c.Required && !seen.Contains(c.Name))) issues.Add(new MigrationIssue("missing_column", 1, c.Name));
        if (issues.Count > 0) return Refused<T>(template, hash, issues);
        if (sheet.Rows.Count == 0) return Refused<T>(template, hash, [new MigrationIssue("empty_file")]);

        // ---- rows
        var rows = new List<TypedRow>(sheet.Rows.Count);
        var sourceRefs = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var raw in sheet.Rows)
        {
            if (raw.Cells.Length > headers.Count) { issues.Add(new MigrationIssue("extra_cell", raw.RowNo)); continue; }
            var row = new TypedRow(raw.RowNo);
            var rowOk = true;
            for (var i = 0; i < headers.Count; i++)
            {
                var column = template.Column(headers[i])!;
                var cell = i < raw.Cells.Length ? raw.Cells[i] : null;
                if (cell is null)
                {
                    if (column.Required) { issues.Add(new MigrationIssue("value_required", raw.RowNo, column.Name)); rowOk = false; }
                    continue;
                }
                // XLSX: only TEXT cells (and date cells in date columns) are exact; a number came through a binary double and may have been changed silently, a boolean is never a value here
                // a missing cell type on an XLSX row is a refusal, never assumed to be Text (review L-9); CSV has no cell types
                var cellKind = fileKind != ImportFileKind.Xlsx ? CellSourceKind.Text : XlsxCellKindOrRefusal(raw.Kinds, i);
                if (fileKind == ImportFileKind.Xlsx && !(cellKind == CellSourceKind.Text || (cellKind == CellSourceKind.Date && column.Type == MigrationColumnType.Date)))
                { issues.Add(new MigrationIssue("xlsx_cell_not_text", raw.RowNo, column.Name, cellKind.ToString())); rowOk = false; continue; }
                var code = ParseCell(column.Type, cell, out var value);
                if (code is not null) { issues.Add(new MigrationIssue(code, raw.RowNo, column.Name)); rowOk = false; continue; }
                row.Values[column.Name] = value;
            }
            if (!rowOk) continue;
            var sourceRef = row.Text("source_ref")!;
            if (sourceRefs.TryGetValue(sourceRef, out var first)) { issues.Add(new MigrationIssue("duplicate_source_ref", raw.RowNo, "source_ref", first.ToString(CultureInfo.InvariantCulture))); continue; }
            sourceRefs[sourceRef] = raw.RowNo;
            rows.Add(row);
        }
        if (issues.Count > 0) return Refused<T>(template, hash, issues);
        return new MigrationFileResult<T>(true, template, hash, [.. rows.Select(map)], []);
    }

    private static MigrationFileResult<T> Refused<T>(MigrationTemplate? template, string hash, IReadOnlyList<MigrationIssue> issues) => new(false, template, hash, [], issues);

    /// <summary>Type-checks one non-empty cell; returns a refusal code or null with the parsed value.</summary>
    internal static string? ParseCell(MigrationColumnType type, string cell, out object? value)
    {
        value = null;
        if (cell.Length > 0 && (char.IsWhiteSpace(cell[0]) || char.IsWhiteSpace(cell[^1]))) return "whitespace_ambiguous";
        if (HasInvisibleOrAmbiguous(cell)) return "text_invalid_character";     // two identities must not look alike
        switch (type)
        {
            case MigrationColumnType.Code or MigrationColumnType.Text:
                if (cell.Length > MaxCodeLength) return "text_too_long";
                value = cell; return null;
            case MigrationColumnType.Reference:
                if (cell.Length > MaxReferenceLength) return "text_too_long";
                value = cell; return null;
            case MigrationColumnType.Currency:
                if (cell.Length != 3 || !cell.All(ch => ch is >= 'A' and <= 'Z')) return "currency_invalid";
                value = cell; return null;
            case MigrationColumnType.Side:
                value = cell switch { "debit" => BalanceSide.Debit, "credit" => BalanceSide.Credit, _ => null };
                return value is null ? "side_invalid" : null;
            case MigrationColumnType.Date:
                if (!DateOnly.TryParseExact(cell, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) return "date_invalid";
                value = d; return null;
            case MigrationColumnType.Amount or MigrationColumnType.Quantity:
                var amount = type == MigrationColumnType.Amount;
                if (!TryPlainDecimal(cell, out var v, out var scale, out var intDigits)) return amount ? "amount_invalid" : "quantity_invalid";
                if (intDigits > MaxIntegerDigits) return amount ? "amount_invalid" : "quantity_invalid";
                if (scale > (amount ? MaxAmountScale : MaxQuantityScale)) return amount ? "amount_scale_exceeded" : "quantity_scale_exceeded";
                if (v <= 0) return amount ? "amount_not_positive" : "quantity_not_positive";
                value = v; return null;
            default:
                return "column_type_unsupported";
        }
    }

    /// <summary>Control and format characters (zero-width, soft hyphen, BOM, bidi marks, overrides and isolates, word joiner, invisible operators, tag characters), line and paragraph separators,
    /// private-use and unassigned code points, and every space other than U+0020. Evaluated per Unicode scalar value, so supplementary-plane characters are classified too.</summary>
    /// <summary>The source type of XLSX cell <paramref name="index"/>; a missing type array or entry yields <see cref="CellSourceKind.Other"/>, which the caller refuses.</summary>
    internal static CellSourceKind XlsxCellKindOrRefusal(CellSourceKind[]? kinds, int index) => kinds is not null && index >= 0 && index < kinds.Length ? kinds[index] : CellSourceKind.Other;

    /// <summary>Unicode Default_Ignorable_Code_Point (DerivedCoreProperties; several are combining marks or letters, so the category test alone misses them: U+034F, variation selectors,
    /// Hangul fillers, Khmer inherent vowels, Mongolian selectors, U+FFA0, the musical formatting controls and the tag/variation-selector supplement block) plus U+2800 (Braille blank, renders empty).</summary>
    internal static bool IsDefaultIgnorableOrBlank(int cp) => cp switch
    {
        0x00AD or 0x034F or 0x061C or 0x115F or 0x1160 or 0x17B4 or 0x17B5 or 0x3164 or 0xFEFF or 0xFFA0 or 0x2800 => true,
        >= 0x180B and <= 0x180F => true,
        >= 0x200B and <= 0x200F => true,
        >= 0x202A and <= 0x202E => true,
        >= 0x2060 and <= 0x206F => true,
        >= 0xFE00 and <= 0xFE0F => true,
        >= 0xFFF0 and <= 0xFFF8 => true,
        >= 0x1BCA0 and <= 0x1BCA3 => true,
        >= 0x1D173 and <= 0x1D17A => true,
        >= 0xE0000 and <= 0xE0FFF => true,
        _ => false,
    };

    internal static bool HasInvisibleOrAmbiguous(string cell)
    {
        foreach (var rune in cell.EnumerateRunes())
        {
            var bad = System.Text.Rune.GetUnicodeCategory(rune) switch
            {
                UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator
                    or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned or UnicodeCategory.Surrogate => true,
                UnicodeCategory.SpaceSeparator => rune.Value != ' ',
                _ => false,
            };
            if (bad || rune == System.Text.Rune.ReplacementChar || IsDefaultIgnorableOrBlank(rune.Value)) return true;
        }
        return false;
    }

    /// <summary>Plain non-negative decimal text: digits with at most one point between digits. No sign, separator, exponent or symbol. Scale and digit counts ignore trailing fractional zeros.</summary>
    internal static bool TryPlainDecimal(string s, out decimal value, out int scale, out int integerDigits)
    {
        value = 0; scale = 0; integerDigits = 0;
        if (s.Length == 0) return false;
        var point = s.IndexOf('.');
        var intPart = point < 0 ? s : s[..point];
        var frac = point < 0 ? "" : s[(point + 1)..];
        if (intPart.Length == 0 || (point >= 0 && frac.Length == 0)) return false;
        if (!intPart.All(char.IsAsciiDigit) || !frac.All(char.IsAsciiDigit)) return false;
        var intTrim = intPart.TrimStart('0');
        var fracTrim = frac.TrimEnd('0');
        integerDigits = intTrim.Length;
        scale = fracTrim.Length;
        // out of the technical bounds: report the counts only (the caller refuses on them before reading the value); never parse a value that decimal could round
        if (integerDigits > MaxIntegerDigits || scale > MaxQuantityScale) return true;
        var text = (intTrim.Length == 0 ? "0" : intTrim) + (fracTrim.Length == 0 ? "" : "." + fracTrim);
        return decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value);
    }
}
