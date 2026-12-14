using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.PrintTemplates.CommercialSources;
using Hasm.Infrastructure.Reporting;
using Xunit;

namespace Hasm.Infrastructure.Tests.Lw14;

/// <summary>Review M-1 of LW-M14: every fixed text of a standard template (headings, labels) must be drawable with the face the print engine chooses for it, so no heading renders as a missing-glyph box. Uses the engine's own run splitting (BidiRuns) and face choice (PdfFonts.For), and the typeface's glyph coverage.</summary>
public class StandardPrintTemplateGlyphTests
{
    public static IEnumerable<object[]> All() => StandardPrintTemplates.List().Select(t => new object[] { t.DocumentType, t.Paper, t.Language });

    private static IEnumerable<JsonObject> Elements(JsonNode? n)
    {
        if (n is JsonObject o)
        {
            if (o["t"]?.GetValue<string>() == "el") yield return o;
            foreach (var c in Elements(o["nodes"])) yield return c;
        }
        else if (n is JsonArray a) foreach (var x in a) foreach (var c in Elements(x)) yield return c;
    }

    private static IEnumerable<(string Tag, string Text, bool Num)> Texts(JsonNode? n, string tag = "", bool num = false)
    {
        if (n is JsonObject o)
        {
            var t = o["t"]?.GetValue<string>();
            if (t == "text") { yield return (tag, o["text"]!.GetValue<string>(), num); yield break; }
            var childTag = t == "el" ? o["tag"]!.GetValue<string>() : tag;
            var childNum = num || (o["attrs"]?["class"]?.GetValue<string>()?.Split(' ').Contains("num") ?? false);
            foreach (var c in Texts(o["nodes"], childTag, childNum)) yield return c;
        }
        else if (n is JsonArray a) foreach (var x in a) foreach (var c in Texts(x, tag, num)) yield return c;
    }

    [Theory]
    [MemberData(nameof(All))]
    public void Fixed_text_of_a_standard_template_has_a_glyph_in_the_face_the_engine_draws_it_with(string type, string paper, string language)
    {
        var root = JsonNode.Parse(StandardPrintTemplates.Body(type, paper, language)!)!;
        var rtl = language == "ar";
        var checkedAny = 0;
        foreach (var (tag, raw, num) in Texts(root))
        {
            var text = Regex.Replace(raw, @"\{\{[^}]*\}\}", "");
            if (text.Trim().Length == 0) continue;
            // th and strong are bold in the engine; check both weights to be safe.
            foreach (var bold in new[] { false, true })
                foreach (var run in num ? [new TextRun(text, RunKind.Ltr)] : BidiRuns.Split(text, rtl))
                {
                    var face = PdfFonts.For(run.Kind, bold);
                    foreach (var rune in run.Text.EnumerateRunes())
                    {
                        if (rune.Value == ' ') continue;
                        Assert.True(new SkiaSharp.SKFont(face).GetGlyph(rune.Value) != 0, $"'{run.Text}' ({tag}, {type}/{paper}/{language}, bold={bold}, run={run.Kind}): U+{rune.Value:X4} has no glyph in the engine face and would render as a box");
                        checkedAny++;
                    }
                }
        }
        Assert.True(checkedAny > 20);
    }

    [Theory]
    [MemberData(nameof(All))]
    public void Heading_cells_never_carry_the_numeric_class(string type, string paper, string language)
    {
        var root = JsonNode.Parse(StandardPrintTemplates.Body(type, paper, language)!)!;
        var ths = Elements(root).Where(e => e["tag"]!.GetValue<string>() == "th").ToList();
        Assert.NotEmpty(ths);
        Assert.All(ths, th => Assert.NotEqual("num", th["attrs"]?["class"]?.GetValue<string>()));
        var tds = Elements(root).Where(e => e["tag"]!.GetValue<string>() == "td" && e["attrs"]?["class"]?.GetValue<string>() == "num").ToList();
        Assert.NotEmpty(tds);   // numeric data cells keep the numeric face
    }
}
