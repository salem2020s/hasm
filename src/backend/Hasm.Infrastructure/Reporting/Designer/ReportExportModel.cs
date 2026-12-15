namespace Hasm.Infrastructure.Reporting.Designer;

public enum ExportCellKind { Empty = 0, Text = 1, Integer = 2, Decimal = 3, Date = 4, Boolean = 5 }

/// <summary>A typed cell. Money, percent, rate and exact numbers are <see cref="Number"/> as exact decimals (never double, never locale text). Text cells are already spreadsheet-neutralised.</summary>
public sealed record ExportCell(ExportCellKind Kind, string? Text = null, decimal? Number = null, DateOnly? Date = null, bool? Flag = null);

public sealed record ExportColumn(string Key, string TitleAr, string TitleEn, ReportColumnType Type);

public sealed record ExportRow(ReportRowKind Kind, int Level, bool IsSubtotal, IReadOnlyList<ExportCell> Cells);

public sealed record ExportGrid(IReadOnlyList<ExportColumn> Columns, IReadOnlyList<ExportRow> Rows);

public sealed record ExportGridResult(ExportGrid? Grid, string? Code);

/// <summary>
/// B2-RPT-3 (SRS 13.3, ROADMAP 3.25): pure conversion of a <see cref="DesignResult"/> into a neutral typed grid for the PDF/XLSX renderers. Above <see cref="ReportDesignEngine.DefaultMaxRows"/> the export is refused, never truncated.
/// Spreadsheet-injection neutralisation applies to the export grid only: a text cell starting with = + - @ tab or CR gets a single leading quote. Everything else (including Arabic) is preserved exactly.
/// </summary>
public static class ReportExportModel
{
    public const string TooManyRows = "export_too_many_rows";
    public const string RowShapeInvalid = "export_row_shape_invalid";
    public const string CellTypeUnsupported = "export_cell_type_unsupported";

    public static string Neutralize(string text) => text.Length > 0 && text[0] is '=' or '+' or '-' or '@' or '\t' or '\r' ? "'" + text : text;

    public static ExportGridResult Build(DesignResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.Rows.Count > ReportDesignEngine.DefaultMaxRows) return new(null, TooManyRows);
        var cols = result.Columns.Select(c => new ExportColumn(c.Key, Neutralize(c.TitleAr), Neutralize(c.TitleEn), c.Type)).ToList();
        var rows = new List<ExportRow>(result.Rows.Count);
        foreach (var r in result.Rows)
        {
            if (r.Cells.Count != cols.Count) return new(null, RowShapeInvalid);
            var cells = new List<ExportCell>(cols.Count);
            foreach (var v in r.Cells)
            {
                switch (v)
                {
                    case null: cells.Add(new(ExportCellKind.Empty)); break;
                    case string s: cells.Add(new(ExportCellKind.Text, Text: Neutralize(s))); break;
                    case decimal d: cells.Add(new(ExportCellKind.Decimal, Number: d)); break;
                    case int i: cells.Add(new(ExportCellKind.Integer, Number: i)); break;
                    case long l: cells.Add(new(ExportCellKind.Integer, Number: l)); break;
                    case DateOnly dt: cells.Add(new(ExportCellKind.Date, Date: dt)); break;
                    case bool b: cells.Add(new(ExportCellKind.Boolean, Flag: b)); break;
                    default: return new(null, CellTypeUnsupported);   // binary floating point and anything else: never silently converted
                }
            }
            rows.Add(new ExportRow(r.Kind, r.Level, r.Kind is ReportRowKind.Subtotal or ReportRowKind.Total, cells));
        }
        return new(new ExportGrid(cols, rows), null);
    }
}
