using System.Security.Cryptography;
using System.Text;

namespace Hasm.Licensing.Service.Core;

/// <summary>
/// Activation codes (architecture 6.1): 128 CSPRNG bits + 2 check characters, Crockford base32, grouped. The code is shown once and only an HMAC-SHA256 under a vaulted pepper is stored.
/// Engineering note (docs/PHASE-4.2-L3A-NOTES.md): 128 bits need 26 characters, so the display form is HASM-XXXX x7 (28 characters) instead of the 5x5 sketch of the design.
/// </summary>
public static class Codes
{
    private const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
    public const int DataChars = 26;
    public const int TotalChars = 28;

    public static string Generate()
    {
        var raw = RandomNumberGenerator.GetBytes(16);
        var sb = new StringBuilder();
        var bits = 0; var acc = 0;
        foreach (var b in raw)
        {
            acc = (acc << 8) | b; bits += 8;
            while (bits >= 5) { sb.Append(Alphabet[(acc >> (bits - 5)) & 31]); bits -= 5; }
        }
        if (bits > 0) sb.Append(Alphabet[(acc << (5 - bits)) & 31]);
        var data = sb.ToString();
        var full = data + Check(data);
        return "HASM-" + string.Join('-', Enumerable.Range(0, 7).Select(i => full.Substring(i * 4, 4)));
    }

    private static string Check(string data)
    {
        var h = SHA256.HashData(Encoding.ASCII.GetBytes("HASM-CODE-CHECK\0" + data));
        var v = (h[0] << 8 | h[1]) & 0x3FF;
        return new string([Alphabet[v >> 5], Alphabet[v & 31]]);
    }

    /// <summary>Normalises user input (case, separators, Crockford look-alikes) and validates length, alphabet and check characters. Null when invalid.</summary>
    public static string? Normalize(string? input)
    {
        if (string.IsNullOrEmpty(input) || input.Length > 64) return null;
        var s = new StringBuilder();
        foreach (var ch in input.ToUpperInvariant())
        {
            if (ch is '-' or ' ') continue;
            s.Append(ch switch { 'O' => '0', 'I' or 'L' => '1', _ => ch });
        }
        var t = s.ToString();
        if (!t.StartsWith("HASM", StringComparison.Ordinal)) return null;
        t = t[4..];
        if (t.Length != TotalChars || t.Any(c => !Alphabet.Contains(c))) return null;
        return Check(t[..DataChars]) == t[DataChars..] ? t : null;
    }

    public static byte[] Hash(byte[] pepper, string normalized) => HMACSHA256.HashData(pepper, Encoding.ASCII.GetBytes("HASM-ACT-CODE-v1\0" + normalized));
}
