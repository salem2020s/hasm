using Hasm.Infrastructure.PrintTemplates;
using Hasm.Infrastructure.PrintTemplates.Layout;
using SkiaSharp;
using Xunit;
using static Hasm.Infrastructure.Tests.PrintLayoutEngineTests;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// Renders sample pages (A4, A5, thermal; Arabic and English) to PNG files for a HUMAN to look at. The visual quality is NOT VERIFIED by this code: the test only checks that every page has ink and writes the files next to the test binaries
/// (<c>print-evidence/</c>); the files committed under docs/evidence/lw-m12/M-A/P4 were copied from there and have NOT been reviewed by a human.
/// </summary>
public class PrintRenderedPagesTests
{
    private static readonly PrintDataDictionary Doc = new(["doc.number", "doc.customer", "company.name", "doc.note", "barcode_code128.number", "barcode_ean13.gtin"], new Dictionary<string, IReadOnlySet<string>> { ["lines"] = new HashSet<string> { "name", "qty", "amount" } });

    private static string Sample(bool ar) => Body(
        El("h1", Text(ar ? "فاتورة رقم {{doc.number}}" : "Document {{doc.number}}")),
        El("p", Text(ar ? "العميل: {{doc.customer}}" : "Customer: {{doc.customer}}")),
        Text("{{barcode_code128.number}}"),
        El("table", El("thead", El("tr", El("th", Text(ar ? "الصنف" : "Item")), El("th", Text(ar ? "الكمية" : "Qty")), El("th", Text(ar ? "المبلغ" : "Amount")))),
            El("tbody", Each("lines", El("tr", El("td", Text("{{item.name}}")), ElA("td", "\"class\":\"num\"", Text("{{item.qty}}")), ElA("td", "\"class\":\"num\"", Text("{{item.amount}}")))))),
        El("hr"),
        El("p", Text(ar ? "شكراً لتعاملكم معنا. ملاحظة: {{doc.note}}" : "Thank you. Note: {{doc.note}}")));

    private static PrintRenderData Data(bool ar, int rows) => new(
        new Dictionary<string, string?> { ["doc.number"] = "JV-2026-0042", ["doc.customer"] = ar ? "شركة النور للتجارة" : "Al Nour Trading", ["company.name"] = "HASM", ["doc.note"] = ar ? "دفعة أولى" : "first payment", ["barcode_code128.number"] = "JV-2026-0042", ["barcode_ean13.gtin"] = "4006381333931" },
        new Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, string?>>> { ["lines"] = Enumerable.Range(1, rows).Select(i => (IReadOnlyDictionary<string, string?>)new Dictionary<string, string?> { ["name"] = (ar ? "صنف " : "Item ") + i, ["qty"] = i.ToString(), ["amount"] = Hasm.Infrastructure.Reporting.PdfReportRenderer.FormatMoney(i * 1234.567m, 3) }).ToList() });

    [Theory]
    [InlineData(PaperSize.A4, true, 12)]
    [InlineData(PaperSize.A4, false, 12)]
    [InlineData(PaperSize.A5, true, 8)]
    [InlineData(PaperSize.A5, false, 8)]
    [InlineData(PaperSize.Thermal, true, 4)]
    [InlineData(PaperSize.Thermal, false, 4)]
    public void SamplePagesHaveInkAndAreWrittenForHumanReview(PaperSize paper, bool ar, int rows)
    {
        var r = PrintLayoutEngine.Layout(Sample(ar), Doc, Data(ar, rows), new PrintLayoutOptions(paper, ar, 80));
        Assert.True(r.IsOk, r.Error);
        var dir = Path.Combine(AppContext.BaseDirectory, "print-evidence");
        Directory.CreateDirectory(dir);
        for (var i = 0; i < r.Pages.Count; i++)
        {
            using var bmp = PrintPdfRenderer.ToBitmap(r.Pages[i], 2f);
            var ink = 0;
            for (var y = 0; y < bmp.Height; y += 2) for (var x = 0; x < bmp.Width; x += 2) if (bmp.GetPixel(x, y).Red < 128) ink++;
            Assert.True(ink > 300, "the page is blank");
            using var image = SKImage.FromBitmap(bmp);
            using var data = image.Encode(SKEncodedImageFormat.Png, 90);
            File.WriteAllBytes(Path.Combine(dir, $"{paper.ToString().ToLowerInvariant()}-{(ar ? "ar" : "en")}-p{i + 1}.png"), data.ToArray());
        }
    }
}
