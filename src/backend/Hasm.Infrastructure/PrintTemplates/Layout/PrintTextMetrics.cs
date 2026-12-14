using System.Text;
using Hasm.Infrastructure.Reporting;
using SkiaSharp;
using SkiaSharp.HarfBuzz;

namespace Hasm.Infrastructure.PrintTemplates.Layout;

/// <summary>Text shaping, measuring and drawing for the print engine. Calls <see cref="BidiRuns"/> and <see cref="PdfFonts"/> (embedded fonts, never a machine font). One instance per render (shapers are not thread-safe).</summary>
public sealed class PrintTextMetrics : IDisposable
{
    private readonly Dictionary<SKTypeface, SKShaper> shapers = [];
    private readonly Dictionary<(RunKind, bool, float), SKFont> fonts = [];

    private SKFont Font(RunKind kind, bool bold, float size)
    {
        if (!fonts.TryGetValue((kind, bold, size), out var f)) fonts[(kind, bold, size)] = f = new SKFont(PdfFonts.For(kind, bold), kind == RunKind.Ltr ? size : size * 1.12f) { Subpixel = true, LinearMetrics = true };
        return f;
    }

    private SKShaper Shaper(SKTypeface t) { if (!shapers.TryGetValue(t, out var s)) shapers[t] = s = new SKShaper(t); return s; }

    private static string ForShaping(TextRun r) => r.Kind == RunKind.ArabicDigits ? new string(r.Text.Reverse().ToArray()) : r.Text;

    private static IReadOnlyList<TextRun> Runs(string text, bool rtl, bool numeric) => numeric ? (text.Length == 0 ? [] : [new TextRun(text, RunKind.Ltr)]) : BidiRuns.Split(text, rtl);

    public float Measure(string text, bool bold, float size, bool rtl, bool numeric = false)
    {
        float total = 0;
        foreach (var run in Runs(text, rtl, numeric))
        {
            var font = Font(run.Kind, bold, size);
            total += Shaper(font.Typeface!).Shape(ForShaping(run), font).Width;
        }
        return total;
    }

    public void Draw(SKCanvas canvas, string text, float x, float baseline, bool bold, float size, bool rtl, bool numeric)
    {
        using var paint = new SKPaint { Color = SKColors.Black, IsAntialias = true };
        foreach (var run in Runs(text, rtl, numeric))
        {
            var font = Font(run.Kind, bold, size);
            var shaper = Shaper(font.Typeface!);
            var shaped = ForShaping(run);
            canvas.DrawShapedText(shaper, shaped, x, baseline, font, paint);
            x += shaper.Shape(shaped, font).Width;
        }
    }

    /// <summary>Greedy word wrap to <paramref name="width"/>; a word wider than the width is cut at the last fitting character (thermal rolls are narrow). A hard cap on lines bounds hostile input.</summary>
    public List<string> Wrap(string text, float width, bool bold, float size, bool rtl, bool numeric = false, int maxLines = 4000)
    {
        var lines = new List<string>();
        foreach (var para in text.Split('\n'))
        {
            if (para.Length == 0) { lines.Add(""); continue; }
            var line = new StringBuilder();
            foreach (var word in para.Split(' '))
            {
                var candidate = line.Length == 0 ? word : line + " " + word;
                if (Measure(candidate, bold, size, rtl, numeric) <= width) { line.Clear().Append(candidate); continue; }
                if (line.Length > 0) { lines.Add(line.ToString()); line.Clear(); }
                var rest = word;
                // no glyph of the embedded fonts is narrower than about 0.15 em, so a line never holds more than hi characters: every measurement is bounded by hi, not by the (hostile) word length
                var hi = Math.Max(2, (int)(width / (size * 0.15f)) + 2);
                while (rest.Length > 1 && (rest.Length > hi || Measure(rest, bold, size, rtl, numeric) > width))
                {
                    var lo = 1; var top = Math.Min(rest.Length - 1, hi);
                    while (lo < top) { var mid = (lo + top + 1) / 2; if (Measure(rest[..mid], bold, size, rtl, numeric) <= width) lo = mid; else top = mid - 1; }   // largest prefix that fits (at least one character)
                    var n = lo;
                    // never split a surrogate pair
                    if (n < rest.Length && char.IsLowSurrogate(rest[n])) n--;
                    if (n < 1) n = 1;
                    lines.Add(rest[..n]); rest = rest[n..];
                    if (lines.Count > maxLines) return lines;
                }
                line.Append(rest);
            }
            lines.Add(line.ToString());
            if (lines.Count > maxLines) return lines;
        }
        return lines;
    }

    public void Dispose()
    {
        foreach (var s in shapers.Values) s.Dispose();
        foreach (var f in fonts.Values) f.Dispose();
        shapers.Clear(); fonts.Clear();
    }
}
