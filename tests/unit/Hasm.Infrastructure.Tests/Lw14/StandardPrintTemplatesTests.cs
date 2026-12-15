using Hasm.Infrastructure.PrintTemplates;
using Hasm.Infrastructure.PrintTemplates.CommercialSources;
using Hasm.Infrastructure.PrintTemplates.Layout;

namespace Hasm.Infrastructure.Tests.Lw14;

public class StandardPrintTemplatesTests
{
    private static PrintRenderData Sample(PrintDataDictionary d, bool arabic)
    {
        var word = arabic ? "نص تجريبي ١٢٣ abc" : "Sample text";
        var scalars = d.Scalars.ToDictionary(s => s, s => (string?)(s == "barcode_code128.number" ? "DOC-2026-000001" : s.EndsWith("date", StringComparison.Ordinal) ? "2026-03-10" : word), StringComparer.Ordinal);
        var lists = d.Lists.ToDictionary(kv => kv.Key, kv => (IReadOnlyList<IReadOnlyDictionary<string, string?>>)
            Enumerable.Range(1, 40).Select(i => (IReadOnlyDictionary<string, string?>)kv.Value.ToDictionary(f => f, f => (string?)(f == "line_no" ? i.ToString() : f.Contains("quantity") || f is "debit" or "credit" or "amount" or "variance" or "line_net" ? "1,234.50" : word))).ToList(),
            StringComparer.Ordinal);
        return new PrintRenderData(scalars, lists);
    }

    public static IEnumerable<object[]> All() => StandardPrintTemplates.List().Select(t => new object[] { t.DocumentType, t.Paper, t.Language });

    [Fact]
    public void The_catalogue_lists_every_type_paper_and_language_once()
    {
        var list = StandardPrintTemplates.List();
        Assert.Equal(StandardPrintTemplates.Types.Count * 3 * 2, list.Count);
        Assert.Equal(list.Count, list.Select(t => (t.DocumentType, t.Paper, t.Language)).Distinct().Count());
        Assert.Equal(6, StandardPrintTemplates.Types.Count);
        Assert.All(list, t => Assert.Equal(1, t.Version));
    }

    [Theory]
    [MemberData(nameof(All))]
    public void Every_standard_template_validates_against_its_dictionary_and_renders_a_deterministic_non_empty_pdf(string type, string paper, string language)
    {
        var body = StandardPrintTemplates.Body(type, paper, language)!;
        var dict = StandardPrintTemplates.DictionaryFor(type)!;
        Assert.Empty(PrintTemplateValidator.Validate(body, dict));
        var arabic = language == "ar";
        var data = Sample(dict, arabic);
        var options = new PrintLayoutOptions(paper switch { "a4" => PaperSize.A4, "a5" => PaperSize.A5, _ => PaperSize.Thermal }, arabic);
        var layout = PrintLayoutEngine.Layout(body, dict, data, options);
        Assert.True(layout.IsOk, layout.Error);                     // the engine's own report: no overflow, no missing value
        Assert.NotEmpty(layout.Pages);
        var a = PrintPdfRenderer.Render(body, dict, data, options);
        var b = PrintPdfRenderer.Render(body, dict, data, options);
        Assert.True(a.IsOk, a.Error);
        Assert.True(a.Pdf!.Length > 500);
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(a.Pdf, 0, 4));
        Assert.Equal(a.Pdf, b.Pdf);
    }

    [Fact]
    public void Arabic_templates_are_right_to_left_and_use_arabic_labels_and_english_ones_do_not()
    {
        foreach (var t in StandardPrintTemplates.Types)
        {
            var ar = StandardPrintTemplates.Body(t, "a4", "ar")!;
            var en = StandardPrintTemplates.Body(t, "a4", "en")!;
            Assert.Contains("\"dir\":\"rtl\"", ar);
            Assert.Contains("\"dir\":\"ltr\"", en);
            Assert.Contains(ar, c => c is >= '؀' and <= 'ۿ');
            Assert.DoesNotContain(en, c => c is >= '؀' and <= 'ۿ');
        }
    }

    [Fact]
    public void Unknown_type_paper_or_language_gives_null()
    {
        Assert.Null(StandardPrintTemplates.Body("nope", "a4", "en"));
        Assert.Null(StandardPrintTemplates.Body("stocktake", "a3", "en"));
        Assert.Null(StandardPrintTemplates.Body("stocktake", "a4", "fr"));
        Assert.Null(StandardPrintTemplates.DictionaryFor("nope"));
    }

    [Fact]
    public void Thermal_layouts_carry_fewer_columns_than_a4()
    {
        foreach (var t in StandardPrintTemplates.Types)
            Assert.True(StandardPrintTemplates.Body(t, "thermal", "en")!.Length < StandardPrintTemplates.Body(t, "a4", "en")!.Length);
    }
}

public class StandardCommercialTemplateRealisticDataTests
{
    [Theory]
    [InlineData("a4", "en", false)]
    [InlineData("a4", "ar", true)]
    [InlineData("thermal", "en", false)]
    public void The_commercial_standard_body_renders_a_document_whose_optional_values_are_null(string paper, string language, bool arabic)
    {
        var body = StandardPrintTemplates.Body("commercial_document", paper, language)!;
        var dict = StandardPrintTemplates.DictionaryFor("commercial_document")!;
        var scalars = dict.Scalars.ToDictionary(s => s, _ => (string?)"x", StringComparer.Ordinal);
        foreach (var k in new[] { "doc.party", "doc.branch" }) scalars[k] = Guid.NewGuid().ToString("D");
        scalars["doc.note"] = ""; scalars["doc.status"] = null; scalars["doc.total_tax"] = null;
        var line = new Dictionary<string, string?> { ["line_no"] = "1", ["item"] = Guid.NewGuid().ToString("D"), ["unit"] = Guid.NewGuid().ToString("D"), ["quantity"] = "3.00", ["warehouse"] = "", ["line_net"] = "" };
        var data = new PrintRenderData(scalars, new Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, string?>>> { ["lines"] = [line] });
        var r = PrintPdfRenderer.Render(body, dict, data, new PrintLayoutOptions(paper == "a4" ? PaperSize.A4 : PaperSize.Thermal, arabic));
        Assert.True(r.IsOk, r.Error);
        var t = PrintTemplateRenderer.RenderText(body, dict, data);
        Assert.True(t.IsOk, t.Error);
    }
}
