using SkiaSharp;

namespace Hasm.Infrastructure.PrintTemplates.Layout;

/// <summary>
/// Draws a <see cref="PrintLayoutResult"/> as a PDF through Skia (the same backend and embedded fonts as the report exports; <c>PdfReportRenderer</c> is not touched). DETERMINISTIC: the PDF metadata carries a fixed date and no host
/// data, there is no image and no external fetch, so the same template version plus the same data gives byte-identical output.
/// </summary>
public static class PrintPdfRenderer
{
    public static readonly DateTime FixedDate = new(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    public static PrintRenderResultBytes Render(string body, PrintDataDictionary dictionary, PrintRenderData data, PrintLayoutOptions options, PrintTemplateLimits? limits = null)
    {
        var layout = PrintLayoutEngine.Layout(body, dictionary, data, options, limits);
        return layout.IsOk ? new(true, Write(layout, options), null) : new(false, null, layout.Error);
    }

    public static byte[] Write(PrintLayoutResult layout, PrintLayoutOptions options)
    {
        using var ms = new MemoryStream();
        using (var stream = new SKManagedWStream(ms, false))
        using (var pdf = SKDocument.CreatePdf(stream, new SKDocumentPdfMetadata { Title = null, Creator = "HASM", Producer = "HASM", Author = null, Creation = FixedDate, Modified = FixedDate, RasterDpi = 72 }))
        using (var metrics = new PrintTextMetrics())
        {
            foreach (var page in layout.Pages)
            {
                var canvas = pdf.BeginPage(page.Width, page.Height);
                Draw(canvas, page, metrics);
                pdf.EndPage();
            }
            pdf.Close();
        }
        return ms.ToArray();
    }

    /// <summary>The same operations drawn onto a bitmap (tests and visual review).</summary>
    public static SKBitmap ToBitmap(PrintPage page, float scale = 2f)
    {
        var b = new SKBitmap((int)(page.Width * scale), (int)(page.Height * scale));
        using var canvas = new SKCanvas(b);
        canvas.Scale(scale); canvas.Clear(SKColors.White);
        using var metrics = new PrintTextMetrics();
        Draw(canvas, page, metrics);
        return b;
    }

    private static void Draw(SKCanvas canvas, PrintPage page, PrintTextMetrics metrics)
    {
        using var stroke = new SKPaint { Color = SKColors.Black, IsStroke = true, StrokeWidth = 0.5f, IsAntialias = false };
        using var fill = new SKPaint { Color = new SKColor(0xD9, 0xE1, 0xF2), IsStroke = false };
        using var solid = new SKPaint { Color = SKColors.Black, IsStroke = false, IsAntialias = false };
        foreach (var op in page.Ops)
        {
            switch (op)
            {
                case PrintTextOp t: metrics.Draw(canvas, t.Text, t.X, t.Baseline, t.Bold, t.Size, t.Rtl, t.Numeric); break;
                case PrintLineOp l: stroke.StrokeWidth = l.Thickness; canvas.DrawLine(l.X1, l.Y1, l.X2, l.Y2, stroke); stroke.StrokeWidth = 0.5f; break;
                case PrintRectOp r: canvas.DrawRect(r.X, r.Y, r.W, r.H, r.Fill ? fill : stroke); break;
                case PrintBarOp b: canvas.DrawRect(b.X, b.Y, b.W, b.H, solid); break;
            }
        }
    }
}

public sealed record PrintRenderResultBytes(bool IsOk, byte[]? Pdf, string? Error);
