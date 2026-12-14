using Hasm.Infrastructure.Inventory;

namespace Hasm.Infrastructure.PrintTemplates.Barcode;

/// <summary>EAN-13 (GS1) bar pattern encoder. The input must be 13 digits with a valid GS1 check digit; it is validated through the existing <see cref="InventoryValidation.CheckDigitValid"/> (the shared rule). Quiet zones 11 and 7 modules, 95 modules of bars.</summary>
public static class Ean13
{
    private static readonly string[] L = ["0001101", "0011001", "0010011", "0111101", "0100011", "0110001", "0101111", "0111011", "0110111", "0001011"];
    private static readonly string[] G = ["0100111", "0110011", "0011011", "0100001", "0011101", "0111001", "0000101", "0010001", "0001001", "0010111"];
    private static readonly string[] Parity = ["LLLLLL", "LLGLGG", "LLGGLG", "LLGGGL", "LGLLGG", "LGGLLG", "LGGGLL", "LGLGLG", "LGLGGL", "LGGLGL"];

    private static string R(int d) => new(L[d].Select(c => c == '0' ? '1' : '0').ToArray());

    public static BarcodeResult Encode(string? digits)
    {
        if (string.IsNullOrEmpty(digits)) return BarcodeResult.Fail("barcode_empty");
        if (digits.Length != 13 || !digits.All(char.IsAsciiDigit)) return BarcodeResult.Fail("barcode_invalid_length_or_digits");
        if (!InventoryValidation.CheckDigitValid(digits)) return BarcodeResult.Fail("barcode_invalid_check_digit");
        return BarcodeResult.Ok(new BarcodeSymbol("ean13", ToWidths(Modules(digits)), 11, 7, digits));
    }

    /// <summary>The 95 modules (1 = bar) of a valid 13-digit code.</summary>
    public static string Modules(string digits)
    {
        var parity = Parity[digits[0] - '0'];
        var sb = new System.Text.StringBuilder("101");
        for (var i = 0; i < 6; i++) { var d = digits[1 + i] - '0'; sb.Append(parity[i] == 'L' ? L[d] : G[d]); }
        sb.Append("01010");
        for (var i = 0; i < 6; i++) sb.Append(R(digits[7 + i] - '0'));
        sb.Append("101");
        return sb.ToString();
    }

    internal static IReadOnlyList<int> ToWidths(string modules)
    {
        var widths = new List<int>();
        var run = 1;
        for (var i = 1; i < modules.Length; i++)
        {
            if (modules[i] == modules[i - 1]) run++; else { widths.Add(run); run = 1; }
        }
        widths.Add(run);
        return widths;   // modules always start with a bar
    }
}
