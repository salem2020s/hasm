using System.Text;
using System.Text.Json;
using Hasm.Infrastructure.PrintTemplates;
using Hasm.Infrastructure.PrintTemplates.Layout;
using Xunit;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 3.26 P1: page layout and PDF output of validated templates (no PostgreSQL).</summary>
public class PrintLayoutEngineTests
{
    internal static readonly PrintDataDictionary Dict = new(["doc.number", "doc.customer", "company.name", "doc.note"], new Dictionary<string, IReadOnlySet<string>> { ["lines"] = new HashSet<string> { "name", "qty", "amount" } });

    internal static string Body(params string[] nodes) => "{\"v\":1,\"nodes\":[" + string.Join(",", nodes) + "]}";
    internal static string Text(string s) => "{\"t\":\"text\",\"text\":" + JsonSerializer.Serialize(s) + "}";
    internal static string El(string tag, params string[] kids) => ElA(tag, "", kids);
    internal static string ElA(string tag, string attrs, params string[] kids) => "{\"t\":\"el\",\"tag\":\"" + tag + "\"" + (attrs.Length > 0 ? ",\"attrs\":{" + attrs + "}" : "") + (kids.Length > 0 || tag is not ("br" or "hr") ? ",\"nodes\":[" + string.Join(",", kids) + "]" : "") + "}";
    internal static string Each(string over, params string[] kids) => "{\"t\":\"each\",\"over\":\"" + over + "\",\"nodes\":[" + string.Join(",", kids) + "]}";

    internal static string TableTemplate() =>
        Body(El("h1", Text("Invoice {{doc.number}}")), El("table", El("thead", El("tr", El("th", Text("Item")), El("th", Text("Qty")), El("th", Text("Amount")))),
            El("tbody", Each("lines", El("tr", El("td", Text("{{item.name}}")), ElA("td", "\"class\":\"num\"", Text("{{item.qty}}")), ElA("td", "\"class\":\"num\"", Text("{{item.amount}}")))))));

    internal static PrintRenderData Data(int rows = 0, string number = "INV-1", string note = "", Func<int, string>? name = null)
    {
        var lines = Enumerable.Range(1, rows).Select(i => (IReadOnlyDictionary<string, string?>)new Dictionary<string, string?> { ["name"] = name?.Invoke(i) ?? "Item " + i, ["qty"] = i.ToString(), ["amount"] = (i * 1234.5m).ToString("#,##0.00") }).ToList();
        return new(new Dictionary<string, string?> { ["doc.number"] = number, ["doc.customer"] = "Acme", ["company.name"] = "Co", ["doc.note"] = note },
            new Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, string?>>> { ["lines"] = lines });
    }

    internal static PrintLayoutResult Layout(string body, PrintRenderData data, PaperSize paper = PaperSize.A4, bool rtl = false, int thermal = 80, int maxPages = 200) => PrintLayoutEngine.Layout(body, Dict, data, new PrintLayoutOptions(paper, rtl, thermal, maxPages));

    private static IEnumerable<string> Texts(PrintPage p) => p.Ops.OfType<PrintTextOp>().Select(o => o.Text);

    [Theory]
    [InlineData(PaperSize.A4, 595f, 842f)]
    [InlineData(PaperSize.A5, 420f, 595f)]
    public void FixedPapersHaveTheirGeometry(PaperSize paper, float w, float h)
    {
        var r = Layout(TableTemplate(), Data(3), paper);
        Assert.True(r.IsOk, r.Error);
        var page = Assert.Single(r.Pages);
        Assert.Equal(w, page.Width); Assert.Equal(h, page.Height);
    }

    [Theory]
    [InlineData(58, 164f)]
    [InlineData(80, 227f)]
    public void ThermalIsAContinuousRollOfTheChosenWidth(int mm, float width)
    {
        var r = Layout(TableTemplate(), Data(3), PaperSize.Thermal, thermal: mm);
        Assert.True(r.IsOk, r.Error);
        var page = Assert.Single(r.Pages);
        Assert.Equal(width, page.Width);
        Assert.True(page.Height < 600f, "a short receipt must not be a full-height page");
        Assert.DoesNotContain(Texts(page), t => t.StartsWith("Page "));
    }

    [Fact]
    public void LongTablePaginatesRepeatsHeaderAndNumbersPages()
    {
        var r = Layout(TableTemplate(), Data(160), PaperSize.A4);
        Assert.True(r.IsOk, r.Error);
        Assert.True(r.Pages.Count >= 3);
        for (var i = 0; i < r.Pages.Count; i++)
        {
            var t = Texts(r.Pages[i]).ToList();
            Assert.Contains("Amount", t);                                   // header repeated on every page
            Assert.Contains($"Page {i + 1} of {r.Pages.Count}", t);
        }
    }

    [Fact]
    public void NoRowIsSplitAndNoRowLeavesThePage()
    {
        var r = Layout(TableTemplate(), Data(160, name: i => i % 7 == 0 ? string.Join(" ", Enumerable.Repeat("long name", 30)) : "N" + i), PaperSize.A5);
        Assert.True(r.IsOk, r.Error);
        var bottom = 595f - 40f;
        foreach (var p in r.Pages)
            foreach (var rect in p.Ops.OfType<PrintRectOp>()) Assert.True(rect.Y + rect.H <= bottom + 0.01f, "a cell crosses the bottom margin");
        // every item name appears exactly once across all pages (rows neither lost nor duplicated)
        var all = r.Pages.SelectMany(Texts).ToList();
        for (var i = 1; i <= 160; i++) if (i % 7 != 0) Assert.Equal(1, all.Count(t => t == "N" + i));
    }

    [Fact]
    public void SameInputGivesByteIdenticalPdf()
    {
        var o = new PrintLayoutOptions(PaperSize.A4, false);
        var a = PrintPdfRenderer.Render(TableTemplate(), Dict, Data(40), o);
        var b = PrintPdfRenderer.Render(TableTemplate(), Dict, Data(40), o);
        Assert.True(a.IsOk, a.Error);
        Assert.StartsWith("%PDF", Encoding.ASCII.GetString(a.Pdf!, 0, 4));
        Assert.Equal(a.Pdf, b.Pdf);
        var c = PrintPdfRenderer.Render(TableTemplate(), Dict, Data(40, number: "INV-2"), o);
        Assert.NotEqual(a.Pdf, c.Pdf);
    }

    [Fact]
    public void ArabicAndLatinRenderInBothDirections()
    {
        var body = Body(El("p", Text("فاتورة رقم {{doc.number}} للعميل {{doc.customer}}")), ElA("p", "\"dir\":\"rtl\"", Text("Mixed نص عربي and Latin 123")));
        foreach (var rtl in new[] { true, false })
        {
            var o = new PrintLayoutOptions(PaperSize.A4, rtl);
            var r = PrintPdfRenderer.Render(body, Dict, Data(), o);
            Assert.True(r.IsOk, r.Error);
            Assert.True(r.Pdf!.Length > 1000);
        }
        var layout = Layout(body, Data(), rtl: true);
        var first = layout.Pages[0].Ops.OfType<PrintTextOp>().First(t => t.Text.Contains("فاتورة") || t.Text.Contains("INV"));
        Assert.True(first.Rtl);
        Assert.True(first.X + 1 > 595f / 2, "an RTL paragraph is aligned to the right edge");
    }

    [Fact]
    public void ThermalNarrowRollWrapsLongTextAndBreaksLongWords()
    {
        var body = Body(El("p", Text(string.Join(" ", Enumerable.Repeat("word", 60)) + " " + new string('W', 200))));
        var r = Layout(body, Data(), PaperSize.Thermal, thermal: 58);
        Assert.True(r.IsOk, r.Error);
        var page = r.Pages[0];
        var lines = page.Ops.OfType<PrintTextOp>().Count();
        Assert.True(lines > 10);
        Assert.All(page.Ops.OfType<PrintTextOp>(), t => Assert.True(t.X >= 0f && t.X < 164f));
    }

    [Fact]
    public void HostileValuesAreCleanedAndFormulaTextIsPlain()
    {
        var body = Body(El("p", Text("{{doc.note}}")));
        var r = Layout(body, Data(note: "=SUM(A1:A9)‮evil\u0007‪"), PaperSize.A4);
        Assert.True(r.IsOk, r.Error);
        var t = string.Concat(Texts(r.Pages[0]).Where(s => !s.StartsWith("Page ")));
        Assert.Contains("=SUM(A1:A9)", t);
        Assert.False(t.Contains('‮')); Assert.False(t.Contains('‪')); Assert.False(t.Contains('\u0007'));
    }

    [Fact]
    public void MissingValueAndInvalidTemplateAreRefusedWithNamedCodes()
    {
        var missing = PrintLayoutEngine.Layout(Body(El("p", Text("{{doc.number}}"))), Dict, new PrintRenderData(new Dictionary<string, string?>(), new Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, string?>>>()), new PrintLayoutOptions(PaperSize.A4, false));
        Assert.Equal("placeholder_value_missing", missing.Error);
        Assert.Equal("template_invalid:tag_not_allowed", Layout(Body(El("script", Text("x"))), Data()).Error);
        Assert.Equal("template_invalid:placeholder_not_allowed", Layout(Body(El("p", Text("{{doc.secret}}"))), Data()).Error);
        Assert.Equal("layout_input_invalid", PrintLayoutEngine.Layout(TableTemplate(), Dict, Data(), new PrintLayoutOptions(PaperSize.Thermal, false, 70)).Error);
    }

    [Fact]
    public void PageLimitStopsHugeDocuments()
    {
        var r = Layout(TableTemplate(), Data(1900, name: i => string.Join(" ", Enumerable.Repeat("w", 150))), PaperSize.A5, maxPages: 5);
        Assert.False(r.IsOk);
        Assert.Equal("print_too_many_pages", r.Error);
    }

    [Fact]
    public void RowTallerThanAPageIsRefused()
    {
        var r = Layout(TableTemplate(), Data(1, name: _ => string.Join(" ", Enumerable.Repeat("blah", 4000))), PaperSize.A5);
        Assert.Equal("print_row_too_tall", r.Error);
    }

    [Fact]
    public void ListsRulesAndInlineBoldLayOut()
    {
        var body = Body(El("ul", El("li", Text("one")), El("li", El("strong", Text("two")), Text(" and more"))), El("hr"), El("ol", El("li", Text("first")), El("li", Text("second"))));
        var r = Layout(body, Data());
        Assert.True(r.IsOk, r.Error);
        var ops = r.Pages[0].Ops;
        Assert.Contains(ops, o => o is PrintLineOp);
        Assert.Contains(ops.OfType<PrintTextOp>(), t => t.Text.StartsWith("•"));
        Assert.Contains(ops.OfType<PrintTextOp>(), t => t.Bold && t.Text.Contains("two"));
        Assert.Contains(ops.OfType<PrintTextOp>(), t => t.Text.StartsWith("2."));
    }
}
