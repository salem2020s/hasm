using System.Text;
using Hasm.Infrastructure.Reporting;
using Hasm.Infrastructure.Reporting.Designer;

namespace Hasm.Infrastructure.Tests.Reporting;

public class ReportExportModelTests
{
    private static readonly ReportColumn[] Cols = [new("t", "نص", "Text", ReportColumnType.Text), new("m", "مبلغ", "Money", ReportColumnType.Money), new("n", "عدد", "Count", ReportColumnType.Integer), new("d", "تاريخ", "Date", ReportColumnType.Date), new("b", "منطقي", "Flag", ReportColumnType.Boolean)];
    private static DesignResult R(params ReportRow[] rows) => new(Cols, rows, null, rows.Length);
    private static ReportRow Row(object? t, object? m = null, object? n = null, object? d = null, object? b = null, ReportRowKind k = ReportRowKind.Detail) => new(k, 0, [t, m, n, d, b]);

    [Fact] public void Titles_in_both_languages() { var g = ReportExportModel.Build(R()).Grid!; Assert.Equal("نص", g.Columns[0].TitleAr); Assert.Equal("Text", g.Columns[0].TitleEn); }
    [Fact] public void Typed_cells() { var g = ReportExportModel.Build(R(Row("x", 1.5m, 7L, new DateOnly(2026, 1, 2), true))).Grid!; var c = g.Rows[0].Cells; Assert.Equal(ExportCellKind.Text, c[0].Kind); Assert.Equal(ExportCellKind.Decimal, c[1].Kind); Assert.Equal(ExportCellKind.Integer, c[2].Kind); Assert.Equal(new DateOnly(2026, 1, 2), c[3].Date); Assert.True(c[4].Flag); }
    [Fact] public void Decimals_exact_no_double() { var v = 0.1234567890123456789012345678m; var c = ReportExportModel.Build(R(Row("x", v))).Grid!.Rows[0].Cells[1]; Assert.Equal(v, c.Number); Assert.Null(c.Text); }
    [Fact] public void Double_cell_refused_never_converted() { Assert.Equal("export_cell_type_unsupported", ReportExportModel.Build(R(Row("x", 1.5d))).Code); Assert.Equal("export_cell_type_unsupported", ReportExportModel.Build(R(Row("x", 1.5f))).Code); }
    [Theory] [InlineData("=1+1")] [InlineData("+1")] [InlineData("-1")] [InlineData("@SUM(A1)")] [InlineData("\tx")] [InlineData("\rx")] [InlineData("\n=1")] [InlineData(" =1")] [InlineData("\u00A0+1")] [InlineData("\u3000@x")] [InlineData("\u200E=1")] [InlineData("\u202B-1")] [InlineData("\uFEFF=1")] [InlineData("\u200B@x")] [InlineData("\u2067 +1")] [InlineData("\uFF1D1")] [InlineData("\uFF0B1")] [InlineData("\uFF0D1")] [InlineData("\uFF20x")]
    public void Injection_trigger_gets_single_quote(string text) { Assert.Equal("'" + text, ReportExportModel.Build(R(Row(text))).Grid!.Rows[0].Cells[0].Text); }
    [Theory] [InlineData("hello")] [InlineData("a=b")] [InlineData(" x=1")] [InlineData("\u200Ex")] [InlineData("  ")] [InlineData("")] [InlineData("1+1")]
    public void Safe_text_unchanged(string text) { Assert.Equal(text, ReportExportModel.Build(R(Row(text))).Grid!.Rows[0].Cells[0].Text); }
    [Fact] public void Arabic_preserved_byte_for_byte() { var s = "شركة الأمل للتجارة — ١٢٣"; var o = ReportExportModel.Build(R(Row(s))).Grid!.Rows[0].Cells[0].Text!; Assert.Equal(Encoding.UTF8.GetBytes(s), Encoding.UTF8.GetBytes(o)); }
    [Fact] public void Injection_in_titles_neutralised_too() { var r = new DesignResult([new("t", "=ar", "+en", ReportColumnType.Text)], [], null, 0); var g = ReportExportModel.Build(r).Grid!; Assert.Equal("'=ar", g.Columns[0].TitleAr); Assert.Equal("'+en", g.Columns[0].TitleEn); }
    [Fact] public void Subtotal_and_total_rows_flagged() { var g = ReportExportModel.Build(R(Row("a"), Row("s", k: ReportRowKind.Subtotal), Row("t", k: ReportRowKind.Total), Row("h", k: ReportRowKind.GroupHeader))).Grid!; Assert.Equal([false, true, true, false], g.Rows.Select(r => r.IsSubtotal)); }
    [Fact] public void Null_cell_is_empty() { Assert.Equal(ExportCellKind.Empty, ReportExportModel.Build(R(Row(null))).Grid!.Rows[0].Cells[0].Kind); }
    [Fact] public void Row_cap_exact_accepted_and_above_refused() { var one = Row("x"); var ok = new DesignResult(Cols, Enumerable.Repeat(one, ReportDesignEngine.DefaultMaxRows).ToList(), null, 0); Assert.NotNull(ReportExportModel.Build(ok).Grid); var over = new DesignResult(Cols, Enumerable.Repeat(one, ReportDesignEngine.DefaultMaxRows + 1).ToList(), null, 0); var r = ReportExportModel.Build(over); Assert.Equal("export_too_many_rows", r.Code); Assert.Null(r.Grid); }
    [Fact] public void Row_shape_mismatch_refused() { Assert.Equal("export_row_shape_invalid", ReportExportModel.Build(new DesignResult(Cols, [new ReportRow(ReportRowKind.Detail, 0, ["x"])], null, 1)).Code); }
    [Fact] public void Source_is_not_mutated() { var rows = new[] { Row("=x") }; ReportExportModel.Build(R(rows)); Assert.Equal("=x", rows[0].Cells[0]); }
}
