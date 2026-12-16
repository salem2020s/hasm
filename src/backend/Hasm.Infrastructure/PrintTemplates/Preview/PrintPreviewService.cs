using Hasm.Infrastructure.PrintTemplates.Layout;

namespace Hasm.Infrastructure.PrintTemplates.Preview;

/// <summary>A preview request: a template body, the allow-listed dictionary of ONE document type, paper and language. Nothing refers to a document, a company or a user.</summary>
public sealed record PrintPreviewRequest(string? Body, PrintDataDictionary? Dictionary, PaperSize Paper, bool Arabic, int ThermalWidthMm = 80);

/// <summary>The outcome. On success <see cref="Pdf"/> holds a PDF in which EVERY page carries the preview mark; otherwise only stable codes (never text of the template or of the data) are returned.</summary>
public sealed record PrintPreviewResult(bool IsOk, byte[]? Pdf, int Pages, string? Error, IReadOnlyList<string> Issues)
{
    public static PrintPreviewResult Fail(string error, IReadOnlyList<string>? issues = null) => new(false, null, 0, error, issues ?? []);
}

/// <summary>
/// B-3: a SYNTHETIC, NON-SEALING print preview. PURE service (no I/O, no clock, no database, no endpoint, no registration, no persistence): the template body is validated against the dictionary by the existing validator, filled with
/// <see cref="PrintSampleData"/> only (never a real document), laid out by the existing layout engine and written by the existing deterministic PDF writer. Every page then carries a visible preview mark in its top and bottom margin
/// (Arabic or English by the request language). The preview REFUSES, with a named code, whenever the mark cannot be guaranteed: content reaching into a marked band, a mark wider than the page, a template or dictionary above the bounds, or any layout refusal.
/// A preview is never a printed document: it is not recorded, not sealed, has no document id and cannot be mistaken for one because of the mark.
/// </summary>
public sealed class PrintPreviewService
{
    public const int MaxPages = 10;
    public const int MaxBodyChars = 50_000;
    public const int MaxScalars = 100, MaxLists = 4, MaxListFields = 30;
    public const string MarkEn = "PREVIEW - SAMPLE DATA - NOT A DOCUMENT";
    public const string MarkAr = "معاينة - بيانات تجريبية - ليست مستندًا";

    private static readonly PrintTemplateLimits Limits = new(MaxBodyChars: MaxBodyChars, MaxDepth: 16, MaxNodes: 2000, MaxTextChars: 5000, MaxEachDepth: 2, MaxRepeatItems: 200, MaxOutputChars: 500_000);

    public PrintPreviewResult Render(PrintPreviewRequest? request)
    {
        if (request is null || request.Dictionary is null) return PrintPreviewResult.Fail("preview_input_invalid");
        if (string.IsNullOrEmpty(request.Body)) return PrintPreviewResult.Fail("preview_template_invalid", ["body_empty"]);
        if (request.Body.Length > MaxBodyChars) return PrintPreviewResult.Fail("preview_template_invalid", ["body_too_large"]);
        var dict = request.Dictionary;
        if (dict.Scalars.Count > MaxScalars || dict.Lists.Count > MaxLists || dict.Lists.Values.Any(f => f.Count > MaxListFields)) return PrintPreviewResult.Fail("preview_dictionary_too_large");
        var options = new PrintLayoutOptions(request.Paper, request.Arabic, request.ThermalWidthMm, MaxPages);
        if (!options.IsValid) return PrintPreviewResult.Fail("preview_options_invalid");

        // existing dictionary validation first: every placeholder must be in the allow-list; only stable codes are reported
        var issues = PrintTemplateValidator.Validate(request.Body, dict, Limits);
        if (issues.Count > 0) return PrintPreviewResult.Fail("preview_template_invalid", [.. issues.Select(i => i.Code).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Take(20)]);

        var data = PrintSampleData.For(dict, request.Arabic);
        PrintLayoutResult layout;
        try { layout = PrintLayoutEngine.Layout(request.Body, dict, data, options, Limits); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return PrintPreviewResult.Fail("preview_layout_failed"); }
        if (!layout.IsOk) return PrintPreviewResult.Fail("preview_layout_refused:" + layout.Error);
        if (layout.Pages.Count == 0 || layout.Pages.Count > MaxPages) return PrintPreviewResult.Fail("preview_page_count_invalid");

        var marked = Mark(layout, options);
        if (marked.Error is not null) return PrintPreviewResult.Fail(marked.Error);
        try { return new PrintPreviewResult(true, PrintPdfRenderer.Write(marked.Layout!, options), marked.Layout!.Pages.Count, null, []); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return PrintPreviewResult.Fail("preview_write_failed"); }
    }

    private const float MarkSize = 7f, ContinuousStrip = 14f, Ascent = 0.95f, Descent = 0.3f;

    /// <summary>The vertical extent an operation occupies (text: a conservative ink ascent of 0.95 of the size and a descent of 0.3 around the baseline; the Arabic font is already about 1.12 of the size in the drawing).</summary>
    private static (float Y0, float Y1)? Extent(PrintOp op) => op switch
    {
        PrintTextOp t => (t.Baseline - t.Size * Ascent, t.Baseline + t.Size * Descent),
        PrintLineOp l => (Math.Min(l.Y1, l.Y2) - l.Thickness, Math.Max(l.Y1, l.Y2) + l.Thickness),
        PrintRectOp r => (r.Y, r.Y + r.H),
        PrintBarOp b => (b.Y, b.Y + b.H),
        _ => null,   // an unknown operation: the mark cannot be guaranteed
    };

    private static PrintOp Shift(PrintOp op, float dy) => op switch
    {
        PrintTextOp t => t with { Baseline = t.Baseline + dy },
        PrintLineOp l => l with { Y1 = l.Y1 + dy, Y2 = l.Y2 + dy },
        PrintRectOp r => r with { Y = r.Y + dy },
        PrintBarOp b => b with { Y = b.Y + dy },
        _ => op,
    };

    /// <summary>
    /// Adds the mark to the top and the bottom of EVERY page. Fixed paper (A4, A5): the marks sit in the margins (the baselines are 2 points inside the page edge zone) and the content must not overlap them. The continuous thermal roll has
    /// margins of only 8 points, so the content is moved down by a fixed strip and the page grows by two strips that hold the marks. Anything that cannot be guaranteed (mark wider than the page, overlap, unknown operation, a roll whose page plus the two strips would exceed the maximum continuous height: <c>preview_roll_too_long</c>) is refused.
    /// </summary>
    private static (PrintLayoutResult? Layout, string? Error) Mark(PrintLayoutResult layout, PrintLayoutOptions options)
    {
        var geo = PrintPageGeometry.For(options.Paper, options.ThermalWidthMm);
        var text = options.Rtl ? MarkAr : MarkEn;
        float width;
        using (var metrics = new PrintTextMetrics()) width = metrics.Measure(text, true, MarkSize, options.Rtl);
        if (width <= 0 || width > geo.Width - 4f) return (null, "preview_mark_too_wide");
        var strip = geo.Continuous ? ContinuousStrip : 0f;
        var pages = new List<PrintPage>(layout.Pages.Count);
        foreach (var p in layout.Pages)
        {
            var height = p.Height + 2 * strip;
            if (geo.Continuous && height > PrintPageGeometry.MaxContinuousHeight) return (null, "preview_roll_too_long");   // L-4: the two mark strips would push a full-length roll above the engine's own maximum
            var topBase = geo.Continuous ? strip - 3f : geo.MarginTop - 2f;
            var bottomBase = height - 3f;
            var topBand = (Y0: topBase - MarkSize * Ascent, Y1: topBase + MarkSize * Descent);
            var bottomBand = (Y0: bottomBase - MarkSize * Ascent, Y1: bottomBase + MarkSize * Descent);
            if (topBand.Y0 < 0f || bottomBand.Y1 > height) return (null, "preview_mark_no_room");
            var shifted = new List<PrintOp>(p.Ops.Count);
            foreach (var op in p.Ops)
            {
                var moved = Shift(op, strip);
                if (Extent(moved) is not { } e) return (null, "preview_mark_unsafe");
                if ((e.Y0 < topBand.Y1 && e.Y1 > topBand.Y0) || (e.Y0 < bottomBand.Y1 && e.Y1 > bottomBand.Y0)) return (null, "preview_mark_unsafe");
                shifted.Add(moved);
            }
            var x = (p.Width - width) / 2f;
            var ops = new List<PrintOp>(shifted.Count + 2) { new PrintTextOp(x, topBase, text, true, MarkSize, false, options.Rtl) };
            ops.AddRange(shifted);
            ops.Add(new PrintTextOp(x, bottomBase, text, true, MarkSize, false, options.Rtl));
            pages.Add(new PrintPage(p.Width, height, ops));
        }
        return (layout with { Pages = pages }, null);
    }
}
