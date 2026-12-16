using System.Text;
using Hasm.Infrastructure.PrintTemplates;
using Hasm.Infrastructure.PrintTemplates.CommercialSources;
using Hasm.Infrastructure.PrintTemplates.Preview;
using UglyToad.PdfPig;

namespace Hasm.Infrastructure.Tests;

/// <summary>B-3: the synthetic, non-sealing print preview (pure service: no store, no document, no endpoint).</summary>
public sealed class PrintPreviewServiceTests
{
    private static readonly PrintDataDictionary Dict = CommercialDocumentPrintSource.Layout;
    private static readonly PrintPreviewService Svc = new();

    private const string Simple =
        "{\"v\":1,\"nodes\":[{\"t\":\"el\",\"tag\":\"h1\",\"nodes\":[{\"t\":\"text\",\"text\":\"{{doc.type}} {{doc.number}}\"}]}," +
        "{\"t\":\"el\",\"tag\":\"p\",\"nodes\":[{\"t\":\"text\",\"text\":\"{{doc.party}} {{doc.date}} {{doc.total_gross}} {{doc.currency}}\"}]}," +
        "{\"t\":\"el\",\"tag\":\"table\",\"nodes\":[{\"t\":\"each\",\"over\":\"lines\",\"nodes\":[{\"t\":\"el\",\"tag\":\"tr\",\"nodes\":[" +
        "{\"t\":\"el\",\"tag\":\"td\",\"nodes\":[{\"t\":\"text\",\"text\":\"{{item.line_no}} {{item.item}} {{item.quantity}} {{item.line_net}}\"}]}]}]}]}," +
        "{\"t\":\"el\",\"tag\":\"p\",\"attrs\":{\"align\":\"center\"},\"nodes\":[{\"t\":\"text\",\"text\":\"{{barcode_code128.number}}\"}]}]}";

    private static string Many(int paragraphs)
    {
        var sb = new StringBuilder("{\"v\":1,\"nodes\":[");
        for (var i = 0; i < paragraphs; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append("{\"t\":\"el\",\"tag\":\"p\",\"nodes\":[{\"t\":\"text\",\"text\":\"{{doc.note}} {{doc.party}}\"}]}");
        }
        return sb.Append("]}").ToString();
    }

    private static PrintPreviewResult Run(string body, bool ar = false, PaperSize paper = PaperSize.A4, int thermal = 80) => Svc.Render(new PrintPreviewRequest(body, Dict, paper, ar, thermal));

    /// <summary>Arabic block 0x0600-0x06FF plus the presentation forms 0xFB50-0xFEFF (a shaped font may extract either).</summary>
    private static bool IsArabicLetter(char c) => (c >= 0x0600 && c <= 0x06FF) || (c >= 0xFB50 && c <= 0xFEFF);

    private static List<string> PageTexts(byte[] pdf)
    {
        using var doc = PdfDocument.Open(pdf);
        return [.. doc.GetPages().Select(p => p.Text)];
    }

    [Fact]
    public void English_preview_renders_and_every_page_carries_the_visible_mark()
    {
        var r = Run(Simple);
        Assert.True(r.IsOk, r.Error);
        Assert.Equal("%PDF", Encoding.ASCII.GetString(r.Pdf!, 0, 4));
        var pages = PageTexts(r.Pdf!);
        Assert.Equal(r.Pages, pages.Count);
        Assert.All(pages, t => Assert.Contains("PREVIEW", t, StringComparison.Ordinal));
        Assert.All(pages, t => Assert.Contains("SAMPLE", t, StringComparison.Ordinal));
        Assert.Contains("SAMPLE-0001", pages[0], StringComparison.Ordinal);   // synthetic data only
    }

    [Fact]
    public void Arabic_preview_renders_with_the_arabic_mark_and_differs_from_english()
    {
        var ar = Run(Simple, ar: true);
        var en = Run(Simple);
        Assert.True(ar.IsOk, ar.Error);
        Assert.NotEqual(en.Pdf, ar.Pdf);
        var pages = PageTexts(ar.Pdf!);
        Assert.All(pages, t => Assert.True(t.Any(IsArabicLetter)));   // Arabic letters are on every page
        Assert.DoesNotContain(pages, t => t.Contains("PREVIEW", StringComparison.Ordinal));
    }

    [Fact]
    public void A_multi_page_preview_marks_every_page()
    {
        var r = Run(Many(120));
        Assert.True(r.IsOk, r.Error);
        Assert.True(r.Pages > 1);
        var pages = PageTexts(r.Pdf!);
        Assert.Equal(r.Pages, pages.Count);
        Assert.All(pages, t => Assert.Contains("PREVIEW", t, StringComparison.Ordinal));
    }

    [Fact]
    public void Every_paper_size_is_supported_including_the_narrow_thermal_roll()
    {
        foreach (var (paper, width) in new[] { (PaperSize.A4, 80), (PaperSize.A5, 80), (PaperSize.Thermal, 80), (PaperSize.Thermal, 58) })
            foreach (var ar in new[] { false, true })
            {
                var r = Run(Many(3), ar, paper, width);
                Assert.True(r.IsOk, $"{paper}/{width}/{ar}: {r.Error}");
                Assert.All(PageTexts(r.Pdf!), t => Assert.True(ar ? t.Any(IsArabicLetter) : t.Contains("PREVIEW", StringComparison.Ordinal)));
            }
    }

    [Fact]
    public void Output_is_deterministic()
    {
        Assert.Equal(Run(Simple).Pdf, Run(Simple).Pdf);
        Assert.Equal(Run(Simple, true).Pdf, Run(Simple, true).Pdf);
    }

    [Fact]
    public void Too_many_pages_are_refused_not_truncated()
    {
        var compact = "{\"v\":1,\"nodes\":[" + string.Join(',', Enumerable.Repeat("{\"t\":\"el\",\"tag\":\"p\",\"nodes\":[{\"t\":\"text\",\"text\":\"x\"}]}", 850)) + "]}";
        Assert.True(compact.Length < PrintPreviewService.MaxBodyChars);
        var r = Run(compact);
        Assert.False(r.IsOk);
        Assert.Null(r.Pdf);
        Assert.StartsWith("preview_layout_refused:", r.Error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{\"v\":2,\"nodes\":[]}")]
    [InlineData("{\"v\":1,\"nodes\":[{\"t\":\"text\",\"text\":\"{{doc.secret}}\"}]}")]
    [InlineData("{\"v\":1,\"nodes\":[{\"t\":\"el\",\"tag\":\"script\",\"nodes\":[]}]}")]
    [InlineData("{\"v\":1,\"nodes\":[{\"t\":\"text\",\"text\":\"{{doc.number\"}]}")]
    public void Hostile_or_invalid_templates_are_refused_with_codes_only(string body)
    {
        var r = Run(body);
        Assert.False(r.IsOk);
        Assert.Null(r.Pdf);
        Assert.Equal("preview_template_invalid", r.Error);
        Assert.NotEmpty(r.Issues);
        Assert.DoesNotContain(r.Issues, i => i.Contains("secret", StringComparison.Ordinal) || i.Contains("script", StringComparison.Ordinal));   // never echoes the hostile text
    }

    [Fact]
    public void A_thermal_roll_at_the_maximum_continuous_height_is_refused_and_never_exceeds_the_cap()
    {
        // ten maximum-length paragraphs on the narrow 58 mm roll are taller than the 14400 pt cap: the layout engine caps the page, the two mark strips would exceed it
        var text = string.Concat(Enumerable.Repeat("WWWWWWWWWW ", 450));
        var body = "{\"v\":1,\"nodes\":[" + string.Join(",", Enumerable.Repeat("{\"t\":\"el\",\"tag\":\"p\",\"nodes\":[{\"t\":\"text\",\"text\":\"" + text + "\"}]}", 9)) + "]}";
        var r = Run(body, false, PaperSize.Thermal, 58);
        Assert.False(r.IsOk, "pages=" + r.Pages + " issues=" + string.Join(",", r.Issues));
        Assert.Equal("preview_roll_too_long", r.Error);
        Assert.Null(r.Pdf);
    }

    [Fact]
    public void Oversized_bodies_dictionaries_and_inputs_are_refused_before_any_work()
    {
        Assert.Equal("preview_template_invalid", Run(new string('x', PrintPreviewService.MaxBodyChars + 1)).Error);
        Assert.Equal("preview_input_invalid", Svc.Render(null).Error);
        Assert.Equal("preview_input_invalid", Svc.Render(new PrintPreviewRequest(Simple, null, PaperSize.A4, false)).Error);
        Assert.Equal("preview_options_invalid", Run(Many(1), false, (PaperSize)99).Error);
        Assert.Equal("preview_options_invalid", Run(Many(1), false, PaperSize.Thermal, 70).Error);
        var wide = new PrintDataDictionary(Enumerable.Range(0, PrintPreviewService.MaxScalars + 1).Select(i => $"doc.f{i}"), new Dictionary<string, IReadOnlySet<string>>());
        Assert.Equal("preview_dictionary_too_large", Svc.Render(new PrintPreviewRequest(Simple, wide, PaperSize.A4, false)).Error);
        var lists = Enumerable.Range(0, PrintPreviewService.MaxLists + 1).ToDictionary(i => $"l{i}", _ => (IReadOnlySet<string>)new HashSet<string> { "a" });
        Assert.Equal("preview_dictionary_too_large", Svc.Render(new PrintPreviewRequest(Simple, new PrintDataDictionary([], lists), PaperSize.A4, false)).Error);
    }

    [Fact]
    public void Sample_data_is_synthetic_deterministic_and_covers_the_whole_dictionary()
    {
        var en = PrintSampleData.For(Dict, false);
        Assert.Equal(Dict.Scalars.OrderBy(x => x, StringComparer.Ordinal), en.Scalars.Keys.OrderBy(x => x, StringComparer.Ordinal));
        Assert.Equal(PrintSampleData.SampleRows, en.Lists["lines"].Count);
        Assert.All(en.Lists["lines"], row => Assert.Equal(Dict.Lists["lines"].OrderBy(x => x, StringComparer.Ordinal), row.Keys.OrderBy(x => x, StringComparer.Ordinal)));
        Assert.Equal(en.Scalars.OrderBy(kv => kv.Key).ToArray(), PrintSampleData.For(Dict, false).Scalars.OrderBy(kv => kv.Key).ToArray());
        Assert.Equal("1,234.50", en.Scalars["doc.total_gross"]);
        Assert.Equal("2000-01-01", en.Scalars["doc.date"]);
        Assert.Equal("SAMPLE0001", en.Scalars["barcode_code128.number"]);
        Assert.Equal(["1", "2", "3"], en.Lists["lines"].Select(r => r["line_no"]));
        var ar = PrintSampleData.For(Dict, true);
        Assert.NotEqual(en.Scalars["doc.note"], ar.Scalars["doc.note"]);
        Assert.Equal("5901234123457", PrintSampleData.Value("barcode_ean13.code", false));
        Assert.Throws<ArgumentNullException>(() => PrintSampleData.For(null!, false));
    }

    [Fact]
    public void The_cheque_dictionary_previews_too_and_nothing_is_persisted_or_sealed()
    {
        var body = "{\"v\":1,\"nodes\":[{\"t\":\"el\",\"tag\":\"p\",\"nodes\":[{\"t\":\"text\",\"text\":\"{{doc.number}} {{doc.bank}} {{doc.amount}} {{doc.status}}\"}]}]}";
        var r = Svc.Render(new PrintPreviewRequest(body, ChequePrintSource.Layout, PaperSize.A5, false));
        Assert.True(r.IsOk, r.Error);
        Assert.Contains("SAMPLE-0001", PageTexts(r.Pdf!)[0], StringComparison.Ordinal);
        // the service type has no dependency at all: a parameterless constructor and no member that stores anything
        Assert.Empty(typeof(PrintPreviewService).GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public));
        Assert.Single(typeof(PrintPreviewService).GetConstructors());
        Assert.Empty(typeof(PrintPreviewService).GetConstructors()[0].GetParameters());
    }
}
