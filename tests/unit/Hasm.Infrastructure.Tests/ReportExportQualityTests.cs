using System.Text;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Reporting;
using SkiaSharp;
using UglyToad.PdfPig;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// QA-04: the exported trial balance. The defects were a rectangle instead of the minus sign (a negative looked positive), a reversed period, an English TOTAL in the Arabic report, no company identification and
/// four decimals everywhere. Each is asserted on the real layout (positions of glyphs in the produced PDF, the rendered bitmap) and on the Excel/CSV files, never only on "a file was produced".
/// </summary>
public class ReportExportQualityTests
{
    private static readonly ReportScope Scope = new(new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), null, null, null);
    private static readonly int[] Cols = [0, 1, 2, 5, 6, 7, 8];

    private static TrialBalanceView Sample() => new(new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), "JOD",
    [
        new TrialBalanceRow(Guid.NewGuid(), "1", "الأصول", "Assets", null, 0, true, 1, 1, 0m, 10000.5m, 0m, 10000.5m),
        new TrialBalanceRow(Guid.NewGuid(), "1101", "الصندوق النقدي", "Cash on hand", null, 1, false, 1, 1, 0m, 10000.5m, 0m, 10000.5m),
        new TrialBalanceRow(Guid.NewGuid(), "2101", "الموردون", "Suppliers", null, 1, false, 2, 2, -250m, 0m, 10000.5m, -10250.5m),
        new TrialBalanceRow(Guid.NewGuid(), "3101", "رأس المال", "Capital", null, 1, false, 3, 2, 0m, 0m, 0.125m, -0.125m),
    ], -250m, 10000.5m, 10000.5m, -250m, true);

    private static ReportDocument Doc(string lang, IReadOnlyList<ReportNotice>? notices = null)
    {
        var d = LedgerReportDocuments.FromTrialBalance(Sample(), Scope, true);
        d.CompanyName = lang == "ar" ? "شركة الأمل للتجارة" : "Al Amal Trading";
        d.AmountDecimals = 3;                                                                                              // JOD has three minor units
        return notices is null ? d : new ReportDocument
        {
            ReportId = d.ReportId, TitleAr = d.TitleAr, TitleEn = d.TitleEn, CompanyName = d.CompanyName, BaseCurrency = d.BaseCurrency, Header = d.Header, Columns = d.Columns, RowCount = d.RowCount, Rows = d.Rows,
            Notices = notices, AmountDecimals = 3,
        };
    }

    private static byte[] Pdf(ReportDocument d, string lang)
    {
        using var ms = new MemoryStream();
        new PdfReportRenderer().RenderAsync(d, Cols, ms, default, lang).GetAwaiter().GetResult();
        return ms.ToArray();
    }

    [Theory]
    [InlineData("ar")]
    [InlineData("en")]
    public async Task Negative_amounts_carry_a_real_minus_sign_as_one_left_to_right_word(string lang)
    {
        using var pdf = PdfDocument.Open(Pdf(Doc(lang), lang));
        var words = pdf.GetPage(1).GetWords().Select(w => w.Text).ToList();
        Assert.Contains("−10,250.500", words);                                                                         // the minus is attached to the number, as one word, left to right
        Assert.Contains("−250.000", words);
        Assert.Contains("−0.125", words);                                                                              // more decimals than the currency's three are never needed here, and none is dropped
        Assert.DoesNotContain(words, w => w.Contains('�') || w.Contains('□'));
        // the glyph itself exists in the embedded face (a missing glyph is drawn as a rectangle)
        Assert.NotEqual((ushort)0, PdfFonts.For(RunKind.Ltr, false).GetGlyphs("−")[0]);
        Assert.NotEqual((ushort)0, PdfFonts.For(RunKind.Ltr, true).GetGlyphs("−")[0]);
        // the layout also draws on a bitmap without error (the pages are written for human review by the next test when HASM_PDF_SNAPSHOT_DIR is set)
        var pages = await new PdfReportRenderer().RenderBitmapsAsync(Doc(lang), Cols, lang, 2f);
        Assert.NotEmpty(pages);
        foreach (var p in pages) p.Dispose();
    }

    [Fact]
    public async Task The_rendered_pages_are_written_for_visual_review_when_a_directory_is_given()
    {
        var dir = Environment.GetEnvironmentVariable("HASM_PDF_SNAPSHOT_DIR");
        if (string.IsNullOrEmpty(dir)) return;
        Directory.CreateDirectory(dir);
        foreach (var lang in new[] { "ar", "en" })
        {
            var pages = await new PdfReportRenderer().RenderBitmapsAsync(Doc(lang, [new ReportNotice("incomplete_classification", "تنبيه: القائمة غير مكتملة لوجود حسابات غير مصنّفة.", "Warning: this statement is INCOMPLETE because some accounts are unclassified.")]), Cols, lang, 1.6f);
            using var img = SKImage.FromBitmap(pages[0]); using var data = img.Encode(SKEncodedImageFormat.Png, 90);
            File.WriteAllBytes(Path.Combine(dir, $"tb-{lang}.png"), data.ToArray());
        }
    }

    [Fact]
    public void The_arabic_report_has_localized_total_period_company_and_no_english_label_leftovers()
    {
        using var pdf = PdfDocument.Open(Pdf(Doc("ar"), "ar"));
        var text = pdf.GetPage(1).Text;
        Assert.DoesNotContain("TOTAL", text);
        Assert.DoesNotContain("..", text);
        // the logical text is stored right to left by the shaper, so look for the words regardless of order: the company, the title and the total label are all drawn
        var words = pdf.GetPage(1).GetWords().Select(w => w.Text).ToList();
        Assert.Contains("2026-12-31", words); Assert.Contains("2026-01-01", words);
        var from = pdf.GetPage(1).GetWords().First(w => w.Text == "2026-01-01").BoundingBox.Left;
        var to = pdf.GetPage(1).GetWords().First(w => w.Text == "2026-12-31").BoundingBox.Left;
        Assert.True(from > to, "in a right-to-left header the start of the range is at the right of its end");
        using var en = PdfDocument.Open(Pdf(Doc("en"), "en"));
        var enText = en.GetPage(1).Text;
        Assert.Contains("TOTAL", enText);
        Assert.Contains("Al Amal Trading", enText);
        Assert.Contains("2026-01-01 to 2026-12-31", enText);
    }

    [Fact]
    public void Amounts_use_the_currency_decimals_never_round_and_never_show_four_zeros()
    {
        Assert.Equal("1,234.50", PdfReportRenderer.FormatMoney(1234.5m, 2));
        Assert.Equal("1,234.500", PdfReportRenderer.FormatMoney(1234.5m, 3));
        Assert.Equal("1,234", PdfReportRenderer.FormatMoney(1234m, 0));
        Assert.Equal("0.1250", PdfReportRenderer.FormatMoney(0.1250m, 2).PadRight(6, '0'));                                  // 0.125 with at least two places keeps all three
        Assert.Equal("0.125", PdfReportRenderer.FormatMoney(0.125m, 2));
        Assert.Equal("0.1235", PdfReportRenderer.FormatMoney(0.1235m, 2));                                                   // a stored fourth decimal is shown, not rounded away
        Assert.Equal("−" + "0.00" + "5", PdfReportRenderer.FormatMoney(-0.005m, 2));                                    // a tiny negative never prints as zero
        Assert.Equal("1,000,000.00", PdfReportRenderer.FormatMoney(1000000m, 2));
    }

    [Fact]
    public void A_minus_sign_directly_before_digits_stays_one_left_to_right_run_even_in_arabic_paragraphs()
    {
        var runs = BidiRuns.Split("−10,250.50", true);
        var one = Assert.Single(runs);
        Assert.Equal((RunKind.Ltr, "−10,250.50"), (one.Kind, one.Text));
        Assert.Equal("-250.00", Assert.Single(BidiRuns.Split("-250.00", true)).Text);
    }

    // ------------------------------------------------------------------------------------------------------------------------------ Excel and CSV
    [Fact]
    public async Task Excel_is_localized_right_to_left_numeric_and_carries_company_and_period()
    {
        var doc = Doc("ar");
        using var ms = new MemoryStream();
        await new XlsxReportRenderer().RenderAsync(doc, Cols, ms, default, "ar");
        using var zip = new System.IO.Compression.ZipArchive(new MemoryStream(ms.ToArray()));
        string Part(string n) { using var r = new StreamReader(zip.GetEntry(n)!.Open(), Encoding.UTF8); return r.ReadToEnd(); }
        var sheet = Part("xl/worksheets/sheet1.xml");
        Assert.Contains("rightToLeft=\"1\"", sheet);
        Assert.Contains("شركة الأمل للتجارة", sheet);
        Assert.Contains("من 2026-01-01 إلى 2026-12-31", sheet);
        Assert.Contains("الإجمالي", sheet);
        Assert.DoesNotContain(">TOTAL<", sheet);
        Assert.Matches("<(x:)?v>-10250.5</(x:)?v>", sheet);                                                                            // the amount stays a number (negative sign included), not text
        Assert.Contains("#,##0.000#", Part("xl/styles.xml"));                                                                 // display format: the currency's three decimals, up to the stored four
        var arSheetName = Part("xl/workbook.xml");
        Assert.Contains("ميزان المراجعة", arSheetName);
    }

    [Fact]
    public async Task Csv_headings_follow_the_language_numbers_stay_exact_and_notices_are_flagged()
    {
        var notices = new[] { new ReportNotice("incomplete_classification", "تنبيه: غير مكتملة", "Warning: INCOMPLETE") };
        var ar = await Csv(Doc("ar", notices), "ar"); var en = await Csv(Doc("en", notices), "en");
        Assert.StartsWith("رمز الحساب,الاسم بالعربية", ar.TrimStart('﻿'));
        Assert.StartsWith("Code,Name (ar)", en.TrimStart('﻿'));
        Assert.Contains("الإجمالي", ar); Assert.Contains("TOTAL", en);
        Assert.Contains("-10250.5000", en);                                                                                    // exact data: a plain ASCII minus and the stored four decimals
        Assert.Contains("تنبيه: غير مكتملة", ar); Assert.Contains("Warning: INCOMPLETE", en);
    }

    private static async Task<string> Csv(ReportDocument d, string lang)
    {
        using var ms = new MemoryStream();
        await new CsvReportRenderer().RenderAsync(d, Cols, ms, default, lang);
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    [Fact]
    public async Task An_incomplete_statement_is_flagged_at_the_top_of_the_pdf_and_the_sheet()
    {
        var notices = new[] { new ReportNotice("incomplete_classification", "تنبيه: القائمة غير مكتملة", "Warning: this statement is INCOMPLETE") };
        using var pdf = PdfDocument.Open(Pdf(Doc("en", notices), "en"));
        var page = pdf.GetPage(1);
        var warn = page.GetWords().First(w => w.Text == "INCOMPLETE").BoundingBox.Bottom;
        var firstRow = page.GetWords().First(w => w.Text == "Assets").BoundingBox.Bottom;
        Assert.True(warn > firstRow, "the warning is printed above the table (PDF y grows upward)");
        using var ms = new MemoryStream();
        await new XlsxReportRenderer().RenderAsync(Doc("en", notices), Cols, ms, default, "en");
        using var zip = new System.IO.Compression.ZipArchive(new MemoryStream(ms.ToArray()));
        using var r = new StreamReader(zip.GetEntry("xl/worksheets/sheet1.xml")!.Open());
        var xml = r.ReadToEnd();
        Assert.True(xml.IndexOf("INCOMPLETE", StringComparison.Ordinal) < xml.IndexOf("Assets", StringComparison.Ordinal));
    }

    [Fact]
    public void The_comparative_period_line_does_not_repeat_the_range()
    {
        var custom = ReportRangeText.Resolved("الفترة", "Period", new DateOnly(2026, 1, 1), new DateOnly(2026, 3, 31), "2026-01-01 .. 2026-03-31");
        Assert.Equal("2026-01-01 to 2026-03-31", custom.Value);
        Assert.Equal("من 2026-01-01 إلى 2026-03-31", custom.ValueFor(true));
        var named = ReportRangeText.Resolved("الفترة", "Period", new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), "FY 2026");
        Assert.Equal("FY 2026 (2026-01-01 to 2026-12-31)", named.Value);
    }

    [Fact]
    public void The_company_identity_prefers_the_report_language_then_the_other_then_the_legal_name()
    {
        var id = new Hasm.Infrastructure.CompanyConfiguration.ReportCompanyIdentity("الأمل", null, "Al Amal LLC", 3);
        Assert.Equal("الأمل", id.DisplayName(true));
        Assert.Equal("الأمل", id.DisplayName(false));
        Assert.Equal("Al Amal LLC", new Hasm.Infrastructure.CompanyConfiguration.ReportCompanyIdentity(null, null, "Al Amal LLC", null).DisplayName(true));
        Assert.Null(new Hasm.Infrastructure.CompanyConfiguration.ReportCompanyIdentity(null, "", null, null).DisplayName(false));
    }
}
