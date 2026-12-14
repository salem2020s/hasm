using System.IO.Compression;
using System.Text;
using Hasm.Infrastructure.DataMigration;
using Hasm.Infrastructure.Imports;

namespace Hasm.Infrastructure.Tests.Lw13;

/// <summary>LW-M13 M-B: the static artefacts the download endpoint serves (the endpoint itself is tested in Hasm.Database.IntegrationTests). Complements DataMigrationTemplateWriterTests with the properties the download route relies on.</summary>
public sealed class MigrationTemplateDownloadTests
{
    private static readonly ImportOptions Limits = new();

    public static IEnumerable<object[]> Codes() => MigrationTemplates.All.Select(t => new object[] { t.Code });
    private static MigrationTemplate T(string code) => MigrationTemplates.All.Single(t => t.Code == code);

    [Fact]
    public void There_are_exactly_four_distinct_v1_templates_with_unique_ascii_codes()
    {
        Assert.Equal(4, MigrationTemplates.All.Count);
        Assert.Equal(4, MigrationTemplates.All.Select(t => t.Code).Distinct(StringComparer.Ordinal).Count());
        Assert.All(MigrationTemplates.All, t => { Assert.Equal(1, t.Version); Assert.Matches("^[a-z_]+$", t.Code); });
    }

    [Theory, MemberData(nameof(Codes))]
    public void Every_column_has_nonblank_english_and_arabic_help_in_template_order(string code)
    {
        var t = T(code);
        var help = MigrationTemplateWriter.Help(t);
        Assert.Equal(t.Columns.Select(c => c.Name), help.Select(h => h.Column));
        Assert.All(help, h => { Assert.False(string.IsNullOrWhiteSpace(h.En)); Assert.False(string.IsNullOrWhiteSpace(h.Ar)); Assert.Contains(h.Ar, c => c >= '؀' && c <= 'ۿ'); });
        Assert.All(t.Columns, c => Assert.Equal(c.Required, help.Single(h => h.Column == c.Name).En.StartsWith("Required", StringComparison.Ordinal)));   // the help agrees with the contract flag
    }

    [Theory, MemberData(nameof(Codes))]
    public void The_csv_is_utf8_without_bom_one_header_line_lf_only_and_the_xlsx_is_one_text_formatted_sheet(string code)
    {
        var t = T(code);
        var csv = MigrationTemplateWriter.TemplateCsv(t);
        Assert.False(csv.Take(3).SequenceEqual(new byte[] { 0xEF, 0xBB, 0xBF }));
        var text = new UTF8Encoding(false, true).GetString(csv);
        Assert.Equal(1, text.Count(c => c == '\n')); Assert.EndsWith("\n", text); Assert.DoesNotContain('\r', text);
        Assert.Equal(t.Columns.Select(c => c.Name), text.TrimEnd('\n').Split(','));

        using var zip = new ZipArchive(new MemoryStream(MigrationTemplateWriter.TemplateXlsx(t)));
        string Part(string n) { using var s = new StreamReader(zip.GetEntry(n)!.Open()); return s.ReadToEnd(); }
        Assert.Single(zip.Entries, e => e.FullName.StartsWith("xl/worksheets/sheet", StringComparison.Ordinal) && e.FullName.EndsWith(".xml", StringComparison.Ordinal));
        var sheet = Part("xl/worksheets/sheet1.xml");
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(sheet, "<x:row |<row "));                      // the header row only
        Assert.Contains("numFmtId=\"49\"", Part("xl/styles.xml"));                                               // Text
        Assert.Equal(t.Columns.Count, System.Text.RegularExpressions.Regex.Matches(sheet, "t=\"inlineStr\"").Count);
    }

    [Theory, MemberData(nameof(Codes))]
    public void The_downloaded_template_is_accepted_by_the_reader_as_a_correct_but_empty_file_and_never_as_data(string code)
    {
        var t = T(code);
        foreach (var (name, bytes) in new[] { ("t.csv", MigrationTemplateWriter.TemplateCsv(t)), ("t.xlsx", MigrationTemplateWriter.TemplateXlsx(t)) })
        {
            var issues = t.Kind switch
            {
                MigrationTemplateKind.OpeningTrialBalance => CanonicalMigrationReader.ReadTrialBalance(name, bytes, Limits).Issues,
                MigrationTemplateKind.OpeningReceivables => CanonicalMigrationReader.ReadReceivables(name, bytes, Limits).Issues,
                MigrationTemplateKind.OpeningPayables => CanonicalMigrationReader.ReadPayables(name, bytes, Limits).Issues,
                _ => CanonicalMigrationReader.ReadStock(name, bytes, Limits).Issues,
            };
            Assert.Equal(["empty_file"], issues.Select(i => i.Code));                                            // the header is recognized (no header issue); only "no rows" remains
        }
    }

    [Fact]
    public void The_template_is_deterministic_two_calls_give_identical_csv_bytes()
    {
        foreach (var t in MigrationTemplates.All) Assert.Equal(MigrationTemplateWriter.TemplateCsv(t), MigrationTemplateWriter.TemplateCsv(t));
    }
}
