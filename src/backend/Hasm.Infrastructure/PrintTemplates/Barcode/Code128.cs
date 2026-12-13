namespace Hasm.Infrastructure.PrintTemplates.Barcode;

/// <summary>A linear barcode as alternating bar/space module widths (the first element is a bar). <see cref="QuietBefore"/> and <see cref="QuietAfter"/> are the required quiet zones in modules.</summary>
public sealed record BarcodeSymbol(string Kind, IReadOnlyList<int> Widths, int QuietBefore, int QuietAfter, string HumanText)
{
    public int Modules => Widths.Sum();
    public int TotalModules => QuietBefore + Modules + QuietAfter;
}

public sealed record BarcodeResult(bool IsOk, BarcodeSymbol? Symbol, string? Error)
{
    public static BarcodeResult Ok(BarcodeSymbol s) => new(true, s, null);
    public static BarcodeResult Fail(string code) => new(false, null, code);
}

/// <summary>
/// Hand-written Code 128 (ISO/IEC 15417) encoder with the modulo-103 checksum. Input is printable ASCII (32..126; control characters, FNC and shift are not offered). Quiet zone 10 modules.
/// Subset choice: Code C for runs of at least 4 digits (6 inside the data, 4 at the start or end, even count), otherwise B. Subset A (control characters 0..31) is never needed for printable ASCII, so the encoder does not emit it; its patterns
/// and start/switch values are in the table and a symbol decoder in the tests reads all three subsets.
/// </summary>
public static class Code128
{
    public const int MaxLength = 48;
    public const int StartA = 103, StartB = 104, StartC = 105, Stop = 106, CodeA = 101, CodeB = 100, CodeC = 99;

    /// <summary>Bar/space widths of symbol values 0..105 and the stop pattern (106, seven elements).</summary>
    internal static readonly string[] Patterns =
    [
        "212222", "222122", "222221", "121223", "121322", "131222", "122213", "122312", "132212", "221213",
        "221312", "231212", "112232", "122132", "122231", "113222", "123122", "123221", "223211", "221132",
        "221231", "213212", "223112", "312131", "311222", "321122", "321221", "312212", "322112", "322211",
        "212123", "212321", "232121", "111323", "131123", "131321", "112313", "132113", "132311", "211313",
        "231113", "231311", "112133", "112331", "132131", "113123", "113321", "133121", "313121", "211331",
        "231131", "213113", "213311", "213131", "311123", "311321", "331121", "312113", "312311", "332111",
        "314111", "221411", "431111", "111224", "111422", "121124", "121421", "141122", "141221", "112214",
        "112412", "122114", "122411", "142112", "142211", "241211", "221114", "413111", "241112", "134111",
        "111242", "121142", "121241", "114212", "124112", "124211", "411212", "421112", "421211", "212141",
        "214121", "412121", "111143", "111341", "131141", "114113", "114311", "411113", "411311", "113141",
        "114131", "311141", "411131", "211412", "211214", "211232", "2331112",
    ];

    public static BarcodeResult Encode(string? text)
    {
        if (string.IsNullOrEmpty(text)) return BarcodeResult.Fail("barcode_empty");
        if (text.Length > MaxLength) return BarcodeResult.Fail("barcode_too_long");
        foreach (var c in text) if (c < 32 || c > 126) return BarcodeResult.Fail("barcode_char_unsupported");
        return BarcodeResult.Ok(Build(EncodeValues(text), text));
    }

    /// <summary>The symbol values (start, data, checksum, stop) of a printable-ASCII string.</summary>
    public static IReadOnlyList<int> EncodeValues(string text)
    {
        var values = new List<int>();
        var i = 0;
        var subset = 'B';
        var digits = DigitRun(text, 0);
        if (digits >= 4 || (digits == text.Length && digits >= 2 && digits % 2 == 0)) { subset = 'C'; values.Add(StartC); } else values.Add(StartB);
        while (i < text.Length)
        {
            var run = DigitRun(text, i);
            if (subset == 'C')
            {
                if (run >= 2) { values.Add((text[i] - '0') * 10 + (text[i + 1] - '0')); i += 2; continue; }
                values.Add(CodeB); subset = 'B';
                continue;
            }
            // subset B: switch to C for a long digit run (6 inside the data, 4 when it reaches the end); an odd run starts with one digit in B
            if (run >= 6 || (run >= 4 && i + run == text.Length))
            {
                if (run % 2 == 1) { values.Add(text[i] - 32); i++; }
                values.Add(CodeC); subset = 'C';
                continue;
            }
            values.Add(text[i] - 32); i++;
        }
        var sum = values[0];
        for (var k = 1; k < values.Count; k++) sum += k * values[k];
        values.Add(sum % 103);
        values.Add(Stop);
        return values;
    }

    private static int DigitRun(string s, int from)
    {
        var n = 0;
        while (from + n < s.Length && s[from + n] is >= '0' and <= '9') n++;
        return n;
    }

    internal static BarcodeSymbol Build(IReadOnlyList<int> values, string human)
    {
        var widths = new List<int>();
        foreach (var v in values) foreach (var ch in Patterns[v]) widths.Add(ch - '0');
        return new BarcodeSymbol("code128", widths, 10, 10, human);
    }
}
