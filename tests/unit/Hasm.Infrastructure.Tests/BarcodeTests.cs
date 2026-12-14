using Hasm.Infrastructure.PrintTemplates;
using Hasm.Infrastructure.PrintTemplates.Barcode;
using Hasm.Infrastructure.PrintTemplates.Layout;
using Xunit;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 3.26 P2: Code 128 and EAN-13 encoders (vectors, checksum, quiet zones, refusals) and their use by the layout.</summary>
public class BarcodeTests
{
    // ---- an independent reader of the symbol: pattern lookup, subset tracking, checksum

    private static (string Text, bool ChecksumOk) Decode(BarcodeSymbol s)
    {
        var index = new Dictionary<string, int>();
        for (var v = 0; v < Code128.Patterns.Length; v++) index[Code128.Patterns[v]] = v;
        var values = new List<int>();
        var pos = 0;
        while (pos < s.Widths.Count)
        {
            var take = pos + 7 <= s.Widths.Count && pos + 7 == s.Widths.Count ? 7 : 6;
            values.Add(index[string.Concat(s.Widths.Skip(pos).Take(take))]);
            pos += take;
        }
        Assert.Equal(Code128.Stop, values[^1]);
        var sum = values[0];
        for (var i = 1; i < values.Count - 2; i++) sum += i * values[i];
        var ok = sum % 103 == values[^2];
        var set = values[0] switch { 103 => 'A', 104 => 'B', 105 => 'C', _ => '?' };
        var sb = new System.Text.StringBuilder();
        for (var i = 1; i < values.Count - 2; i++)
        {
            var v = values[i];
            if (set == 'C' && v < 100) { sb.Append(v.ToString("00")); continue; }   // in subset C, 0..99 are digit pairs (99 is NOT a switch)
            if (v == Code128.CodeA) { set = 'A'; continue; }
            if (v == Code128.CodeB) { set = 'B'; continue; }
            if (v == Code128.CodeC) { set = 'C'; continue; }
            sb.Append((char)(v + 32));
        }
        return (sb.ToString(), ok);
    }

    [Fact]
    public void PatternTableIsComplete()
    {
        Assert.Equal(107, Code128.Patterns.Length);
        Assert.Equal(107, Code128.Patterns.Distinct().Count());
        for (var v = 0; v < 106; v++) { Assert.Equal(6, Code128.Patterns[v].Length); Assert.Equal(11, Code128.Patterns[v].Sum(c => c - '0')); }
        Assert.Equal(7, Code128.Patterns[106].Length); Assert.Equal(13, Code128.Patterns[106].Sum(c => c - '0'));
    }

    [Fact]
    public void PublishedVectorPjj123cStartACheckValueIs54()
    {
        // Wikipedia "Code 128" worked example: Start A, P J J 1 2 3 C, checksum 54, stop
        var values = new[] { 103, 48, 42, 42, 17, 18, 19, 35, 54, Code128.Stop };
        var symbol = Code128.Build(values, "PJJ123C");
        var (text, ok) = Decode(symbol);
        Assert.True(ok);
        Assert.Equal("PJJ123C", text);
        var sum = 103; for (var i = 1; i <= 7; i++) sum += i * values[i];
        Assert.Equal(54, sum % 103);
    }

    [Theory]
    [InlineData("HASM-2026-0001")]
    [InlineData("A")]
    [InlineData("1234")]
    [InlineData("1234567890")]
    [InlineData("12345")]
    [InlineData("INV12345678ABC")]
    [InlineData("AB123456CD")]
    [InlineData("12ab")]
    [InlineData(" ~ !")]
    public void Code128RoundTripsAndChecksumsMod103(string input)
    {
        var r = Code128.Encode(input);
        Assert.True(r.IsOk, r.Error);
        var (text, ok) = Decode(r.Symbol!);
        Assert.True(ok);
        Assert.Equal(input, text);
        Assert.Equal(10, r.Symbol!.QuietBefore); Assert.Equal(10, r.Symbol.QuietAfter);
    }

    [Fact]
    public void DigitRunsUseSubsetCAndAreShorter()
    {
        var digits = Code128.Encode("1234567890").Symbol!;
        var letters = Code128.Encode("ABCDEFGHIJ").Symbol!;
        Assert.True(digits.Modules < letters.Modules);
        Assert.Equal(11 * 8 + 2, digits.Modules);   // start + 5 pairs + checksum = 7 symbols of 11 modules, stop 13
    }

    [Fact]
    public void Code128RandomStringsRoundTrip()
    {
        var rnd = new Random(12345);
        for (var n = 0; n < 500; n++)
        {
            var len = rnd.Next(1, Code128.MaxLength + 1);
            var s = new string(Enumerable.Range(0, len).Select(_ => rnd.Next(4) == 0 ? (char)rnd.Next(32, 127) : (char)('0' + rnd.Next(10))).ToArray());
            var r = Code128.Encode(s);
            Assert.True(r.IsOk, r.Error);
            var (text, ok) = Decode(r.Symbol!);
            Assert.True(ok); Assert.Equal(s, text);
            Assert.Equal(1, r.Symbol!.Widths[0] > 0 ? 1 : 0);
        }
    }

    [Theory]
    [InlineData(null, "barcode_empty")]
    [InlineData("", "barcode_empty")]
    [InlineData("café", "barcode_char_unsupported")]
    [InlineData("a\tb", "barcode_char_unsupported")]
    [InlineData("اب", "barcode_char_unsupported")]
    public void Code128RefusesInvalidInput(string? input, string code) => Assert.Equal(code, Code128.Encode(input).Error);

    [Fact]
    public void Code128MaximumLength()
    {
        Assert.True(Code128.Encode(new string('A', Code128.MaxLength)).IsOk);
        Assert.Equal("barcode_too_long", Code128.Encode(new string('A', Code128.MaxLength + 1)).Error);
    }

    // ---- EAN-13

    [Theory]
    [InlineData("4006381333931")]
    [InlineData("5901234123457")]
    [InlineData("0012345678905")]
    public void Ean13EncodesValidCodes(string digits)
    {
        var r = Ean13.Encode(digits);
        Assert.True(r.IsOk, r.Error);
        var m = Ean13.Modules(digits);
        Assert.Equal(95, m.Length);
        Assert.StartsWith("101", m); Assert.EndsWith("101", m); Assert.Equal("01010", m.Substring(45, 5));
        Assert.Equal(95, r.Symbol!.Modules);
        Assert.Equal(11, r.Symbol.QuietBefore); Assert.Equal(7, r.Symbol.QuietAfter);
        Assert.Equal(95, r.Symbol.Widths.Sum());
        Assert.Equal(m, string.Concat(r.Symbol.Widths.Select((w, i) => new string(i % 2 == 0 ? '1' : '0', w))));
    }

    [Fact]
    public void Ean13PublishedPatternFor5901234123457()
    {
        // GS1 / Wikipedia example: first digit 5 selects parity LGGLLG for digits 901234; the right half is the complement of the L codes
        var expected = "101" + "0001011" + "0100111" + "0110011" + "0010011" + "0111101" + "0011101" + "01010" + "1100110" + "1101100" + "1000010" + "1011100" + "1001110" + "1000100" + "101";
        Assert.Equal(expected, Ean13.Modules("5901234123457"));
    }

    [Theory]
    [InlineData("4006381333932", "barcode_invalid_check_digit")]
    [InlineData("400638133393", "barcode_invalid_length_or_digits")]
    [InlineData("40063813339311", "barcode_invalid_length_or_digits")]
    [InlineData("40063813339a1", "barcode_invalid_length_or_digits")]
    [InlineData("", "barcode_empty")]
    public void Ean13RefusesInvalidCodes(string input, string code) => Assert.Equal(code, Ean13.Encode(input).Error);

    // ---- layout use (value-placeholder convention, N-326-8)

    private static readonly PrintDataDictionary Dict = new(["barcode_code128.number", "barcode_ean13.gtin", "doc.number"], new Dictionary<string, IReadOnlySet<string>>());

    private static PrintRenderData Data(string number, string gtin) => new(new Dictionary<string, string?> { ["barcode_code128.number"] = number, ["barcode_ean13.gtin"] = gtin, ["doc.number"] = number }, new Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, string?>>>());

    private static string Body(string placeholder) => PrintLayoutEngineTests.Body(PrintLayoutEngineTests.El("p", PrintLayoutEngineTests.Text("Doc {{doc.number}}")), PrintLayoutEngineTests.Text(placeholder));

    [Fact]
    public void LayoutDrawsBarsWithQuietZoneInsideMargins()
    {
        var r = PrintLayoutEngine.Layout(Body("{{barcode_code128.number}}"), Dict, Data("JV-0001", "4006381333931"), new PrintLayoutOptions(PaperSize.A4, false));
        Assert.True(r.IsOk, r.Error);
        var bars = r.Pages[0].Ops.OfType<PrintBarOp>().ToList();
        var symbol = Code128.Encode("JV-0001").Symbol!;
        Assert.Equal((symbol.Widths.Count + 1) / 2, bars.Count);
        Assert.True(bars.Min(b => b.X) >= 40f + 10 * 1.4f - 0.01f, "the quiet zone before the first bar is kept");
        Assert.True(bars.Max(b => b.X + b.W) <= 595f - 40f - 10 * 1.4f + 0.01f);
        Assert.Contains(r.Pages[0].Ops.OfType<PrintTextOp>(), t => t.Text == "JV-0001" && t.Numeric);
    }

    [Fact]
    public void LayoutDrawsEan13AndRefusesBadCodes()
    {
        var ok = PrintLayoutEngine.Layout(Body("{{barcode_ean13.gtin}}"), Dict, Data("x", "4006381333931"), new PrintLayoutOptions(PaperSize.A5, true));
        Assert.True(ok.IsOk, ok.Error);
        Assert.Equal(Ean13.Encode("4006381333931").Symbol!.Widths.Count / 2 + 1, ok.Pages[0].Ops.OfType<PrintBarOp>().Count());
        Assert.Equal("barcode_invalid_check_digit", PrintLayoutEngine.Layout(Body("{{barcode_ean13.gtin}}"), Dict, Data("x", "4006381333932"), new PrintLayoutOptions(PaperSize.A4, false)).Error);
        Assert.Equal("barcode_char_unsupported", PrintLayoutEngine.Layout(Body("{{barcode_code128.number}}"), Dict, Data("ا", "4006381333931"), new PrintLayoutOptions(PaperSize.A4, false)).Error);
    }

    [Fact]
    public void BarcodeTooWideForThermalRollIsRefused()
    {
        var r = PrintLayoutEngine.Layout(Body("{{barcode_code128.number}}"), Dict, Data(new string('A', 48), "4006381333931"), new PrintLayoutOptions(PaperSize.Thermal, false, 58));
        Assert.Equal("barcode_too_wide", r.Error);
        Assert.True(PrintLayoutEngine.Layout(Body("{{barcode_code128.number}}"), Dict, Data("ABC123", "4006381333931"), new PrintLayoutOptions(PaperSize.Thermal, false, 58)).IsOk);
    }

    [Fact]
    public void BarcodePlaceholderMixedWithTextIsPlainText()
    {
        var r = PrintLayoutEngine.Layout(Body("Code {{barcode_code128.number}}"), Dict, Data("ABC", "4006381333931"), new PrintLayoutOptions(PaperSize.A4, false));
        Assert.True(r.IsOk, r.Error);
        Assert.Empty(r.Pages[0].Ops.OfType<PrintBarOp>());
    }
}
