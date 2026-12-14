using Hasm.Infrastructure.PrintTemplates;

namespace Hasm.Infrastructure.PrintTemplates.Layout;

/// <summary>Page geometry in PDF points (1/72 inch). Thermal pages are a fixed-width continuous roll: the page height follows the content (capped, then a new page starts).</summary>
public sealed record PrintPageGeometry(float Width, float Height, float MarginX, float MarginTop, float MarginBottom, float BodySize, bool Continuous)
{
    public const float MaxContinuousHeight = 14400f;

    public static PrintPageGeometry For(PaperSize paper, int thermalWidthMm = 80) => paper switch
    {
        PaperSize.A4 => new(595f, 842f, 40f, 40f, 48f, 10f, false),
        PaperSize.A5 => new(420f, 595f, 30f, 30f, 40f, 9f, false),
        PaperSize.Thermal => new(thermalWidthMm == 58 ? 164f : 227f, MaxContinuousHeight, 6f, 8f, 8f, 8f, true),
        _ => throw new ArgumentOutOfRangeException(nameof(paper)),
    };
}

/// <summary>Layout input besides the template and data. <see cref="Rtl"/> is the default paragraph direction (a node <c>dir</c> attribute overrides it).</summary>
public sealed record PrintLayoutOptions(PaperSize Paper, bool Rtl, int ThermalWidthMm = 80, int MaxPages = 200, string? Title = null)
{
    public bool IsValid => Enum.IsDefined(Paper) && ThermalWidthMm is 58 or 80 && MaxPages is >= 1 and <= 1000;
}

/// <summary>Drawing operations: plain data, independent of Skia, so the layout is testable and deterministic.</summary>
public abstract record PrintOp;
public sealed record PrintTextOp(float X, float Baseline, string Text, bool Bold, float Size, bool Numeric, bool Rtl) : PrintOp;
public sealed record PrintLineOp(float X1, float Y1, float X2, float Y2, float Thickness) : PrintOp;
public sealed record PrintRectOp(float X, float Y, float W, float H, bool Fill) : PrintOp;

/// <summary>One solid bar of a barcode (vector, no image).</summary>
public sealed record PrintBarOp(float X, float Y, float W, float H) : PrintOp;

public sealed record PrintPage(float Width, float Height, IReadOnlyList<PrintOp> Ops);

public sealed record PrintLayoutResult(bool IsOk, IReadOnlyList<PrintPage> Pages, string? Error, float Margin = 0)
{
    public static PrintLayoutResult Fail(string code) => new(false, [], code);
}
