using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Hasm.Infrastructure.Imports;

namespace Hasm.Infrastructure.BankReconciliation;

/// <summary>
/// Phase 3.20(c): pure, unwired bank-statement import adapters (XLSX/CSV mapping, MT940, CAMT.053). No persistence, no posting, no I/O, no clock.
/// Every input byte is untrusted. Amounts are exact <see cref="decimal"/> (never a binary double); a signed amount is positive for money in.
/// Failures throw <see cref="ImportRejectedException"/> with a stable code; nothing is guessed, repaired or silently skipped.
/// </summary>
public sealed record ImportedStatementLine(int SeqNo, DateOnly Date, DateOnly? ValueDate, decimal Amount, string Currency, string? Reference, string? Description, string DedupeKey);

/// <summary>One statement. <see cref="OpeningBalance"/>/<see cref="ClosingBalance"/> are signed and null when the source has none; when both exist the adapter has verified opening + lines = closing.</summary>
public sealed record ImportedStatement(string? AccountIdentifier, string? StatementNumber, string Currency, decimal? OpeningBalance, decimal? ClosingBalance, IReadOnlyList<ImportedStatementLine> Lines, int SkippedNonBookedEntries);

public sealed record StatementImportLimits(long MaxBytes = 10L * 1024 * 1024, int MaxLines = 50_000, int MaxLineChars = 4_000, int MaxXmlDepth = 32, long MaxXmlNodes = 2_000_000)
{
    public static StatementImportLimits From(ImportOptions o) => new(o.MaxFileBytes, o.MaxRows, o.MaxCellChars);
}

internal static class StatementImportCommon
{
    public const int MaxFieldChars = 500;

    public static void CheckSize(byte[]? data, StatementImportLimits l)
    {
        if (data is null || data.Length == 0) throw new ImportRejectedException("empty_file");
        if (data.Length > l.MaxBytes) throw new ImportRejectedException("file_too_large", l.MaxBytes.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>Strict UTF-8 (BOM allowed and dropped); invalid bytes and NUL/control characters other than CR, LF, TAB are refused; NFC.</summary>
    public static string DecodeStrict(byte[] data)
    {
        string text;
        try { text = new UTF8Encoding(false, true).GetString(data); }
        catch (ArgumentException) { throw new ImportRejectedException("invalid_encoding"); }
        if (text.Length > 0 && text[0] == '﻿') text = text[1..];
        foreach (var c in text)
            if (char.IsControl(c) && c is not ('\r' or '\n' or '\t')) throw new ImportRejectedException("control_character");
        return text.Normalize(NormalizationForm.FormC);
    }

    public static string? Clean(string? s)
    {
        if (s is null) return null;
        var t = s.Trim();
        if (t.Length == 0) return null;
        return t.Length > MaxFieldChars ? t[..MaxFieldChars] : t;
    }

    public static bool ValidCurrency(string? c) => c is { Length: 3 } && c.All(ch => ch is >= 'A' and <= 'Z');

    /// <summary>Exact decimal from plain text with <paramref name="decimalSep"/>; no exponent, no thousands separator, at most 6 fraction digits, magnitude below 10^15.</summary>
    public static bool TryParseAmount(string? raw, char decimalSep, out decimal value)
    {
        value = 0;
        if (raw is null) return false;
        var s = raw.Trim();
        if (s.Length == 0 || s.Length > 40) return false;
        var i = 0;
        var neg = false;
        if (s[0] is '+' or '-') { neg = s[0] == '-'; i = 1; }
        var intDigits = 0; var fracDigits = 0; var seenSep = false;
        var sb = new StringBuilder();
        for (; i < s.Length; i++)
        {
            var c = s[i];
            if (c is >= '0' and <= '9') { sb.Append(c); if (seenSep) fracDigits++; else intDigits++; }
            else if (c == decimalSep && !seenSep) { seenSep = true; sb.Append('.'); }
            else return false;
        }
        if (intDigits == 0 && fracDigits == 0) return false;
        if (intDigits > 15 || fracDigits > 6) return false;
        var text = sb.ToString();
        if (text.StartsWith('.')) text = "0" + text;
        if (text.EndsWith('.')) text += "0";
        if (!decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value)) return false;
        if (neg) value = -value;
        return true;
    }

    /// <summary>Stable duplicate key: SHA-256 over the canonical line fields plus the ordinal among identical lines of the same file, so a re-import yields the same keys and two genuinely identical lines stay distinct.</summary>
    public static IReadOnlyList<ImportedStatementLine> WithKeys(string accountScope, IReadOnlyList<(DateOnly Date, DateOnly? Value, decimal Amount, string Currency, string? Ref, string? Desc)> raw)
    {
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        var result = new List<ImportedStatementLine>(raw.Count);
        for (var i = 0; i < raw.Count; i++)
        {
            var r = raw[i];
            // Each field is length-prefixed (null distinct from empty) so no field content can shift a boundary; value date is part of the key.
            static string F(string? v) => v is null ? "~" : v.Length.ToString(CultureInfo.InvariantCulture) + ":" + v;
            var canon = string.Concat(F(accountScope), F(r.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), F(r.Value?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), F(r.Amount.ToString("0.######", CultureInfo.InvariantCulture)), F(r.Currency), F(r.Ref), F(r.Desc));
            seen[canon] = seen.TryGetValue(canon, out var n) ? n + 1 : 1;
            var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canon + "|" + seen[canon].ToString(CultureInfo.InvariantCulture)))).ToLowerInvariant();
            result.Add(new ImportedStatementLine(i + 1, r.Date, r.Value, r.Amount, r.Currency, r.Ref, r.Desc, key));
        }
        return result;
    }

    /// <summary>Date text for a yyyy-MM-dd parse: exactly 10 characters, or 10 followed by a time part (T or space, then only digits and : . Z + -). Anything else is returned unchanged so the strict parse rejects it (no trailing garbage).</summary>
    public static string DateOnlyText(string v)
    {
        if (v.Length > 10 && (v[10] is 'T' or ' ') && v.Skip(11).All(c => c is (>= '0' and <= '9') or ':' or '.' or 'Z' or '+' or '-')) return v[..10];
        return v;
    }

    public static void VerifyBalances(decimal? opening, decimal? closing, IEnumerable<decimal> amounts)
    {
        if (opening is null || closing is null) return;
        if (opening.Value + amounts.Sum() != closing.Value) throw new ImportRejectedException("balance_mismatch");
    }
}
