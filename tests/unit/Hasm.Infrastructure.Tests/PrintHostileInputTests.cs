using System.Globalization;
using Hasm.Infrastructure.PrintTemplates;
using Hasm.Infrastructure.PrintTemplates.Layout;
using SkiaSharp;
using Xunit;
using static Hasm.Infrastructure.Tests.PrintLayoutEngineTests;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 3.26 P4: hostile templates and values, historic reproduction, Arabic shaping smoke and exact printed figures. No PostgreSQL.</summary>
public class PrintHostileInputTests
{
    private static string Codes(string body) => string.Join(",", PrintTemplateValidator.Validate(body, Dict).Select(i => i.Code));

    [Theory]
    [InlineData("script", "tag_not_allowed")]
    [InlineData("img", "tag_not_allowed")]
    [InlineData("a", "tag_not_allowed")]
    [InlineData("iframe", "tag_not_allowed")]
    [InlineData("style", "tag_not_allowed")]
    [InlineData("svg", "tag_not_allowed")]
    public void ScriptLinkAndResourceTagsNeverReachTheLayout(string tag, string code)
    {
        var body = Body(El(tag, Text("x")));
        Assert.Equal(code, Codes(body));
        Assert.StartsWith("template_invalid:", Layout(body, Data()).Error);
    }

    [Theory]
    [InlineData("href", "javascript:alert(1)")]
    [InlineData("src", "http://evil.example/x.png")]
    [InlineData("style", "background:url(http://evil)")]
    [InlineData("onclick", "x()")]
    public void UrlAndEventAttributesAreRefused(string attr, string value)
    {
        var body = Body(ElA("p", $"\"{attr}\":\"{value}\"", Text("x")));
        Assert.Equal("attribute_not_allowed", Codes(body));
        Assert.False(Layout(body, Data()).IsOk);
    }

    [Theory]
    [InlineData("{{../../etc/passwd}}")]
    [InlineData("{{doc.number|upper}}")]
    [InlineData("{{ doc.number + 1 }}")]
    [InlineData("{{{doc.number}}}")]
    [InlineData("{{file:///etc/passwd}}")]
    [InlineData("{{barcode_code128.secret}}")]
    public void PathsExpressionsAndUnknownFieldsAreRefused(string placeholder)
    {
        var r = Layout(Body(El("p", Text(placeholder))), Data());
        Assert.False(r.IsOk);
        Assert.StartsWith("template_invalid:placeholder_", r.Error);
    }

    [Fact]
    public void RecursionAndDeepNestingAreRefused()
    {
        var nested = Body(El("table", El("tbody", Each("lines", Each("lines", El("tr", El("td", Text("x"))))))));
        Assert.Equal("nested_each_not_supported", Codes(nested));
        var deep = "x";
        for (var i = 0; i < 40; i++) deep = El("div", deep == "x" ? Text("x") : deep);
        var r = Layout(Body(deep), Data());
        Assert.False(r.IsOk);
        Assert.Contains(r.Error, new[] { "template_invalid:depth_exceeded", "template_invalid:body_not_json" });
    }

    [Fact]
    public void UnicodeControlCharactersInTemplateTextAreRefusedAndInValuesStripped()
    {
        Assert.Equal("control_character", Codes(Body(El("p", Text("a\u0000b")))));
        Assert.Equal("control_character", Codes(Body(El("p", Text("a\u001Bb")))));
        var ok = Layout(Body(El("p", Text("{{doc.note}}"))), Data(note: "a\u0000b‮c⁦d⁩​"));
        Assert.True(ok.IsOk, ok.Error);
        var text = string.Concat(ok.Pages[0].Ops.OfType<PrintTextOp>().Select(o => o.Text));
        Assert.Contains("abc⁦d⁩", text);                 // isolates kept, override and NUL removed
        Assert.False(text.Contains('‮'));
    }

    [Fact]
    public void FormulaLikeCellsStayPlainText()
    {
        var rows = new[] { "=1+1", "+SUM(A1)", "-2+3", "@cmd|' /C calc'!A0", "=HYPERLINK(\"http://evil\")" };
        var r = Layout(TableTemplate(), Data(rows.Length, name: i => rows[i - 1]));
        Assert.True(r.IsOk, r.Error);
        var texts = r.Pages.SelectMany(p => p.Ops.OfType<PrintTextOp>()).Select(t => t.Text).ToList();
        foreach (var f in rows.Select(x => x.Split(' ')[0])) Assert.Contains(texts, t => t.Contains(f));
        Assert.DoesNotContain(r.Pages.SelectMany(p => p.Ops), o => o is not (PrintTextOp or PrintLineOp or PrintRectOp or PrintBarOp));
    }

    [Fact]
    public void HugeTablesAndTenThousandPagesAreStoppedByNamedLimits()
    {
        var tooMany = Layout(TableTemplate(), Data(2100));
        Assert.Equal("too_many_repeat_items", tooMany.Error);
        var pages = Layout(TableTemplate(), Data(1900, name: i => string.Join(" ", Enumerable.Repeat("long", 200))), PaperSize.A5, maxPages: 50);
        Assert.Equal("print_too_many_pages", pages.Error);
        var wide = Body(El("table", El("tr", Enumerable.Range(0, 30).Select(i => El("td", Text("c"))).ToArray())));
        Assert.Equal("print_table_too_wide", Layout(wide, Data()).Error);
        var huge = new string('x', 2_000_000);
        Assert.Equal("template_invalid:body_too_large", Layout(huge, Data()).Error);
        Assert.Equal("template_invalid:text_too_long", Layout(Body(El("p", Text(new string('a', 30_000)))), Data()).Error);
        // a huge value is refused up front (found by this very test: a 400 000 character word made wrapping quadratic); the largest allowed one is cut into lines in bounded time
        Assert.Equal("print_value_too_long", Layout(Body(El("p", Text("{{doc.note}}"))), Data(note: new string('Z', 400_000)), PaperSize.A4, maxPages: 5).Error);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var edge = Layout(Body(El("p", Text("{{doc.note}}"))), Data(note: new string('Z', PrintLayoutEngine.MaxValueChars)), PaperSize.Thermal, thermal: 58, maxPages: 5);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(20), $"wrapping took {sw.Elapsed}");
        Assert.True(edge.IsOk || edge.Error is "print_too_many_pages" or "print_too_many_lines", edge.Error);
    }

    [Fact]
    public void ArabicShapingSmokeDrawsInkAndMirrorsDirection()
    {
        var body = Body(El("p", Text("فاتورة مبيعات رقم {{doc.number}}")));
        var rtl = Layout(body, Data(number: "INV-77"), rtl: true);
        var ltr = Layout(body, Data(number: "INV-77"), rtl: false);
        Assert.True(rtl.IsOk && ltr.IsOk);
        using var bmp = PrintPdfRenderer.ToBitmap(rtl.Pages[0], 2f);
        var (minX, maxX, ink) = Ink(bmp);
        Assert.True(ink > 50, $"Arabic text drew no ink ({ink})");
        Assert.True(minX > 2 * 150, $"right-to-left text starts in the right part of the page ({minX})");
        using var bmp2 = PrintPdfRenderer.ToBitmap(ltr.Pages[0], 2f);
        var (minX2, _, ink2) = Ink(bmp2);
        Assert.True(ink2 > 50);
        Assert.True(minX2 < 2 * 100, $"left-to-right text starts at the left margin ({minX2})");
        Assert.True(maxX <= 2 * (595 - 30));
    }

    private static (int MinX, int MaxX, int Ink) Ink(SKBitmap b)
    {
        int minX = int.MaxValue, maxX = 0, n = 0;
        for (var y = 0; y < b.Height; y++)
            for (var x = 0; x < b.Width; x++)
                if (b.GetPixel(x, y).Red < 200) { n++; minX = Math.Min(minX, x); maxX = Math.Max(maxX, x); }
        return (minX, maxX, n);
    }

    [Fact]
    public void HistoricReproductionIsByteIdenticalForArabicAndAllPapersAndSurvivesLaterBodies()
    {
        foreach (var paper in new[] { PaperSize.A4, PaperSize.A5, PaperSize.Thermal })
            foreach (var rtl in new[] { true, false })
            {
                var o = new PrintLayoutOptions(paper, rtl);
                var original = PrintPdfRenderer.Render(TableTemplate(), Dict, Data(25, number: "عميل-1"), o);
                var later = PrintPdfRenderer.Render(Body(El("p", Text("a newer version"))), Dict, Data(25), o);   // a later version exists and changes nothing about the original
                var again = PrintPdfRenderer.Render(TableTemplate(), Dict, Data(25, number: "عميل-1"), o);
                Assert.True(original.IsOk, original.Error);
                Assert.Equal(original.Pdf, again.Pdf);
                Assert.NotEqual(original.Pdf, later.Pdf);
            }
    }

    [Fact]
    public void PrintedFiguresAreTheValueStringsUntouchedForRandomExactDecimals()
    {
        var rnd = new Random(2026);
        var amounts = Enumerable.Range(0, 60).Select(_ => Math.Round((decimal)rnd.NextDouble() * 9_999_999m, rnd.Next(0, 6)) * (rnd.Next(2) == 0 ? 1 : -1)).ToList();
        var formatted = amounts.Select(a => Hasm.Infrastructure.Reporting.PdfReportRenderer.FormatMoney(a, 2)).ToList();
        var r = Layout(TableTemplate(), Data(amounts.Count, name: i => "N" + i), PaperSize.A4);
        // use our own amounts in the amount column
        var lines = amounts.Select((a, i) => (IReadOnlyDictionary<string, string?>)new Dictionary<string, string?> { ["name"] = "N" + i, ["qty"] = "1", ["amount"] = formatted[i] }).ToList();
        var data = new PrintRenderData(new Dictionary<string, string?> { ["doc.number"] = "X", ["doc.customer"] = "c", ["company.name"] = "c", ["doc.note"] = "" }, new Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, string?>>> { ["lines"] = lines });
        r = Layout(TableTemplate(), data, PaperSize.A4);
        Assert.True(r.IsOk, r.Error);
        var texts = r.Pages.SelectMany(p => p.Ops.OfType<PrintTextOp>()).Select(t => t.Text).ToList();
        for (var i = 0; i < amounts.Count; i++)
        {
            Assert.Contains(formatted[i], texts);                                                       // the value reaches the page exactly as formatted
            Assert.Equal(amounts[i], decimal.Parse(formatted[i].Replace('−', '-').Replace(",", ""), CultureInfo.InvariantCulture));
        }
    }
}
