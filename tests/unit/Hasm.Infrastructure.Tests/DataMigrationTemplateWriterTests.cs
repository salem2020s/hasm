using System.IO.Compression;
using System.Text;
using Hasm.Infrastructure.DataMigration;
using Hasm.Infrastructure.Imports;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 3.27 slice M3 (pure, unwired): canonical template files and neutralized exports; round trip through the bounded canonical reader.</summary>
public sealed class DataMigrationTemplateWriterTests
{
    private static readonly ImportOptions Limits = new();

    public static IEnumerable<object[]> Templates() => MigrationTemplates.All.Select(t => new object[] { t.Code });
    private static MigrationTemplate T(string code) => MigrationTemplates.All.Single(t => t.Code == code);

    [Theory, MemberData(nameof(Templates))]
    public void Csv_template_is_exactly_the_header_in_template_order(string code)
    {
        var t = T(code);
        var text = Encoding.UTF8.GetString(MigrationTemplateWriter.TemplateCsv(t));
        Assert.Equal(string.Join(',', t.Columns.Select(c => c.Name)) + "\n", text);
        Assert.False(MigrationTemplateWriter.TemplateCsv(t).Take(3).SequenceEqual(Encoding.UTF8.GetPreamble()));   // no BOM
    }

    [Theory, MemberData(nameof(Templates))]
    public void Header_only_files_are_refused_by_the_reader_as_empty_never_as_valid(string code)
    {
        var t = T(code);
        foreach (var (name, bytes) in new[] { ("t.csv", MigrationTemplateWriter.TemplateCsv(t)), ("t.xlsx", MigrationTemplateWriter.TemplateXlsx(t)) })
        {
            var r = ReadAny(t, name, bytes);
            Assert.Equal(["empty_file"], r);
        }
    }

    private static string[] ReadAny(MigrationTemplate t, string name, byte[] bytes) => t.Kind switch
    {
        MigrationTemplateKind.OpeningTrialBalance => [.. CanonicalMigrationReader.ReadTrialBalance(name, bytes, Limits).Issues.Select(i => i.Code)],
        MigrationTemplateKind.OpeningReceivables => [.. CanonicalMigrationReader.ReadReceivables(name, bytes, Limits).Issues.Select(i => i.Code)],
        MigrationTemplateKind.OpeningPayables => [.. CanonicalMigrationReader.ReadPayables(name, bytes, Limits).Issues.Select(i => i.Code)],
        _ => [.. CanonicalMigrationReader.ReadStock(name, bytes, Limits).Issues.Select(i => i.Code)],
    };

    private static readonly string[] TbRow = ["TB-1", "0011", "B1", "SYP", "debit", "100000000000000.001", "100000000000000.001"];

    [Fact]
    public void Csv_and_xlsx_round_trip_identically_keeping_leading_zeros_and_exact_decimals()
    {
        var t = MigrationTemplates.OpeningTrialBalanceV1;
        IReadOnlyList<IReadOnlyList<string>> rows = [TbRow, ["TB-2", "2100", "", "SYP", "credit", "1.0000000000000001", "1.0000000000000001"]];
        var csv = CanonicalMigrationReader.ReadTrialBalance("x.csv", MigrationTemplateWriter.Csv(t, rows), Limits);
        var xlsx = CanonicalMigrationReader.ReadTrialBalance("x.xlsx", MigrationTemplateWriter.Xlsx(t, rows), Limits);
        // 15+ significant digits and 7 decimals exceed the amount scale of the reader: both formats refuse identically (never silently altered)
        Assert.False(csv.IsOk); Assert.False(xlsx.IsOk);
        Assert.Equal(csv.Issues.Select(i => i.Code), xlsx.Issues.Select(i => i.Code));

        IReadOnlyList<IReadOnlyList<string>> ok = [["TB-1", "0011", "B1", "SYP", "debit", "100000000000000.001", "100000000000000.001"]];
        var a = CanonicalMigrationReader.ReadTrialBalance("x.csv", MigrationTemplateWriter.Csv(t, ok), Limits);
        var b = CanonicalMigrationReader.ReadTrialBalance("x.xlsx", MigrationTemplateWriter.Xlsx(t, ok), Limits);
        Assert.True(a.IsOk, string.Join(",", a.Issues.Select(i => i.Code))); Assert.True(b.IsOk, string.Join(",", b.Issues.Select(i => i.Code)));
        Assert.Equal(a.Lines, b.Lines);
        Assert.Equal("0011", b.Lines[0].AccountCode);                    // leading zeros survive the Text-formatted XLSX
        Assert.Equal(100000000000000.001m, b.Lines[0].AmountFc);          // exact, not through a double
    }

    [Fact]
    public void Xlsx_has_one_visible_sheet_and_every_column_formatted_as_text()
    {
        using var zip = new ZipArchive(new MemoryStream(MigrationTemplateWriter.TemplateXlsx(MigrationTemplates.OpeningStockV1)));
        string Part(string n) { using var s = new StreamReader(zip.GetEntry(n)!.Open()); return s.ReadToEnd(); }
        var wb = Part("xl/workbook.xml");
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(wb, @"<(\w+:)?sheet\s"));
        Assert.DoesNotContain("state=", wb);
        Assert.Contains("numFmtId=\"49\"", Part("xl/styles.xml"));
        var sheet = Part("xl/worksheets/sheet1.xml");
        Assert.Contains("style=\"1\"", sheet);
        Assert.DoesNotContain("<f>", sheet);                              // never a formula
    }

    [Fact]
    public void Exports_neutralize_formula_like_values_in_both_formats_and_headers_are_untouched()
    {
        var t = MigrationTemplates.OpeningTrialBalanceV1;
        IReadOnlyList<IReadOnlyList<string>> rows = [["=cmd|' /C calc'!A0", "+1", "-2", "SYP", "debit", "1", "1"], ["@x", "\tx", "\rx", "SYP", "debit", "1", "1"]];
        var csv = Encoding.UTF8.GetString(MigrationTemplateWriter.Csv(t, rows));
        Assert.Contains("'=cmd|' /C calc'!A0", csv); Assert.Contains("'+1", csv); Assert.Contains("'-2", csv); Assert.Contains("'@x", csv);
        Assert.StartsWith("source_ref,account_code,branch_code,currency,side,amount_fc,amount_base\n", csv);
        using var zip = new ZipArchive(new MemoryStream(MigrationTemplateWriter.Xlsx(t, rows)));
        using var sr = new StreamReader(zip.GetEntry("xl/worksheets/sheet1.xml")!.Open());
        var sheet = sr.ReadToEnd();
        Assert.Contains("'=cmd|", sheet); Assert.DoesNotContain(">=cmd", sheet); Assert.Contains(">'@x<", sheet);
    }

    [Fact]
    public void Csv_quotes_commas_quotes_and_newlines()
    {
        var t = MigrationTemplates.OpeningReceivablesV1;
        var row = t.Columns.Select(_ => "v").ToArray(); row[0] = "a,\"b\"\nc";
        var csv = Encoding.UTF8.GetString(MigrationTemplateWriter.Csv(t, [row]));
        Assert.Contains("\"a,\"\"b\"\"\nc\"", csv);
    }

    [Fact]
    public void Wrong_shaped_rows_are_rejected_not_padded()
    {
        var t = MigrationTemplates.OpeningTrialBalanceV1;
        Assert.Throws<ArgumentException>(() => MigrationTemplateWriter.Csv(t, [["a", "b"]]));
        Assert.Throws<ArgumentException>(() => MigrationTemplateWriter.Xlsx(t, [[.. TbRow, "extra"]]));
        Assert.Throws<ArgumentException>(() => MigrationTemplateWriter.Csv(t, [[null!, "b", "c", "d", "e", "f", "g"]]));
    }

    [Fact]
    public void Every_column_of_every_template_has_bilingual_help_and_the_headers_are_technical()
    {
        foreach (var t in MigrationTemplates.All)
        {
            var help = MigrationTemplateWriter.Help(t);
            Assert.Equal(t.Columns.Select(c => c.Name), help.Select(h => h.Column));
            Assert.All(help, h => { Assert.False(string.IsNullOrWhiteSpace(h.En)); Assert.Matches("[؀-ۿ]", h.Ar); });
        }
    }

    [Fact]
    public void Output_is_deterministic_for_csv()
    {
        var t = MigrationTemplates.OpeningStockV1;
        Assert.Equal(MigrationTemplateWriter.TemplateCsv(t), MigrationTemplateWriter.TemplateCsv(t));
    }

    [Theory]
    [InlineData("=1", true)] [InlineData("+1", true)] [InlineData("-1", true)] [InlineData("@a", true)] [InlineData("\tx", true)] [InlineData("\rx", true)]
    [InlineData("\uFF1D1", true)] [InlineData("\uFF0B1", true)] [InlineData("\uFF0D1", true)] [InlineData("\uFF20a", true)]
    [InlineData(" =1", true)] [InlineData("\u00A0=1", true)] [InlineData("\n=1", true)] [InlineData("  \u00A0\n@a", true)]
    [InlineData("a=1", false)] [InlineData("1100", false)] [InlineData("", false)] [InlineData("  ", false)] [InlineData("B-1", false)]
    public void Export_neutralization_covers_fullwidth_and_leading_blank_variants(string value, bool neutralized)
    {
        var result = MigrationTemplateWriter.NeutralizeExport(value);
        Assert.Equal(neutralized ? "'" + value : value, result);
    }

    [Fact]
    public void Xml_invalid_characters_are_refused_in_both_formats_alike()
    {
        var t = MigrationTemplates.OpeningTrialBalanceV1;
        var row = new[] { "x\u0001y", "1100", "", "SYP", "debit", "1", "1" };
        Assert.Throws<ArgumentException>(() => MigrationTemplateWriter.Csv(t, [row]));
        Assert.Throws<ArgumentException>(() => MigrationTemplateWriter.Xlsx(t, [row]));
    }

    [Fact]
    public void Arabic_help_uses_the_glossary_term_for_items_never_the_singular_variant()
    {
        foreach (var h in MigrationTemplates.All.SelectMany(MigrationTemplateWriter.Help)) Assert.DoesNotContain("الصنف", h.Ar);
        Assert.Contains("المادة", MigrationTemplateWriter.Help(MigrationTemplates.OpeningStockV1).Single(h => h.Column == "item_code").Ar);
    }
}
