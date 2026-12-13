using System.Globalization;

namespace Hasm.Infrastructure.BankReconciliation;

public sealed record CsvParseError(int RecordNo, string Code);
/// <summary>StatementNo: the statement number given BY THE SOURCE (optional column <c>statement_no</c>, one value for the whole file), else null. FileSha256: the hash of the exact bytes that were decoded (only from <see cref="CanonicalCsvParser.ParseBytes"/>).</summary>
public sealed record CsvParseResult(bool IsOk, IReadOnlyList<StatementLineInput> Lines, IReadOnlyList<CsvParseError> Errors, string? StatementNo = null, string? FileSha256 = null);

/// <summary>
/// The canonical CSV statement format (source format 1, version <see cref="Version"/>): UTF-8 text, comma separated, RFC 4180 quoting, ONE header row, then one record per line. Pure, no I/O, no database.
/// <para>Supported input matrix: REQUIRED columns <c>date</c> (yyyy-MM-dd), <c>amount</c> (signed, invariant decimal point, no thousands separator, at most 4 decimals, never zero: negative = money out) and <c>currency</c> (ISO 4217 upper case);
/// OPTIONAL columns <c>bank_txn_id</c>, <c>reference</c>, <c>sequence</c> (positive integer) and <c>running_balance</c>, preserved ONLY when the file gives them (a missing value stays null: ids, sequences and balances are NEVER invented or computed).
/// The original record text is kept as evidence (<see cref="StatementLineInput.RawRecord"/>). Anything unsupported or ambiguous is REFUSED as a whole (no partial import, no guessing): unknown or duplicate or missing required header, wrong field count,
/// unparsable or ambiguous date/amount (comma decimal, thousands separator, exponent, currency symbol), unterminated quote, empty file.</para>
/// <para>XLSX (format 2) uses the same column contract and is NOT implemented here; MT940 (3) and CAMT.053 (4) will be separate, independently reviewed, versioned adapters only where reliable specifications and fixtures exist.</para>
/// </summary>
public static class CanonicalCsvParser
{
    public const string Version = "canonical-csv-1";
    private static readonly string[] Known = ["date", "amount", "currency", "bank_txn_id", "reference", "sequence", "running_balance", "statement_no"];
    private static readonly System.Text.UTF8Encoding Strict = new(false, true);

    /// <summary>Strict entry point: the bytes must be valid UTF-8 (otherwise the whole file is refused: <c>encoding_invalid</c>); the returned hash is over exactly these bytes and is the value to pass as the import file hash.</summary>
    public static CsvParseResult ParseBytes(ReadOnlySpan<byte> file)
    {
        string text;
        try { text = Strict.GetString(file); }
        catch (System.Text.DecoderFallbackException) { return new CsvParseResult(false, [], [new CsvParseError(0, "encoding_invalid")]); }
        var r = Parse(text);
        return r with { FileSha256 = BankReconciliationService.FileHash(file) };
    }

    public static CsvParseResult Parse(string text)
    {
        var errors = new List<CsvParseError>();
        var rows = Split((text ?? "").TrimStart('\uFEFF'), errors);
        if (errors.Count > 0) return new CsvParseResult(false, [], errors);
        if (rows.Count < 2) return new CsvParseResult(false, [], [new CsvParseError(0, "empty_file")]);
        var header = rows[0].Fields.Select(h => h.Trim().ToLowerInvariant()).ToArray();
        if (header.Any(h => !Known.Contains(h))) errors.Add(new CsvParseError(1, "unknown_column"));
        if (header.Distinct().Count() != header.Length) errors.Add(new CsvParseError(1, "duplicate_column"));
        foreach (var req in new[] { "date", "amount", "currency" }) if (!header.Contains(req)) errors.Add(new CsvParseError(1, "missing_column_" + req));
        if (errors.Count > 0) return new CsvParseResult(false, [], errors);
        int Ix(string n) => Array.IndexOf(header, n);
        var lines = new List<StatementLineInput>();
        string? statementNo = null;
        for (var i = 1; i < rows.Count; i++)
        {
            var f = rows[i].Fields;
            if (f.Count == 1 && f[0].Length == 0) continue;                                   // a blank line is not a record
            if (f.Count != header.Length) { errors.Add(new CsvParseError(i + 1, "field_count")); continue; }
            string? Opt(string n) { var k = Ix(n); return k < 0 || string.IsNullOrWhiteSpace(f[k]) ? null : f[k].Trim(); }
            if (!DateOnly.TryParseExact(f[Ix("date")].Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) { errors.Add(new CsvParseError(i + 1, "date_invalid")); continue; }
            if (!TryDecimal(f[Ix("amount")], out var amount) || amount == 0) { errors.Add(new CsvParseError(i + 1, "amount_invalid")); continue; }
            var cur = f[Ix("currency")].Trim();
            if (cur.Length != 3 || !cur.All(ch => ch is >= 'A' and <= 'Z')) { errors.Add(new CsvParseError(i + 1, "currency_invalid")); continue; }
            int? seq = null; decimal? bal = null;
            if (Opt("sequence") is { } sq) { if (!int.TryParse(sq, NumberStyles.None, CultureInfo.InvariantCulture, out var sv) || sv < 1) { errors.Add(new CsvParseError(i + 1, "sequence_invalid")); continue; } seq = sv; }
            if (Opt("running_balance") is { } rb) { if (!TryDecimal(rb, out var bv)) { errors.Add(new CsvParseError(i + 1, "balance_invalid")); continue; } bal = bv; }
            if (Opt("statement_no") is { } sn) { if (sn.Length > 50) { errors.Add(new CsvParseError(i + 1, "statement_no_invalid")); continue; } if (statementNo is not null && statementNo != sn) { errors.Add(new CsvParseError(i + 1, "statement_no_inconsistent")); continue; } statementNo = sn; }
            if (rows[i].Raw.Length > 4000) { errors.Add(new CsvParseError(i + 1, "record_too_long")); continue; }   // the original record is mandatory evidence: refuse, never drop
            var raw = rows[i].Raw;
            lines.Add(new StatementLineInput(date, amount, cur, Opt("reference"), Opt("bank_txn_id"), seq, bal, raw));
        }
        if (Ix("statement_no") >= 0 && statementNo is not null && rows.Skip(1).Any(r => r.Fields.Count == header.Length && string.IsNullOrWhiteSpace(r.Fields[Ix("statement_no")])))
            errors.Add(new CsvParseError(0, "statement_no_inconsistent"));          // the statement number is ONE value for the whole file: a mix of filled and blank rows is ambiguous
        return errors.Count > 0 ? new CsvParseResult(false, [], errors) : lines.Count == 0 ? new CsvParseResult(false, [], [new CsvParseError(0, "empty_file")]) : new CsvParseResult(true, lines, [], statementNo);
    }

    private static bool TryDecimal(string s, out decimal v)
    {
        v = 0; s = s.Trim();
        if (s.Length == 0 || s.Any(ch => !(char.IsAsciiDigit(ch) || ch is '-' or '+' or '.'))) return false;       // no thousands separator, comma decimal, exponent or currency symbol
        if (!decimal.TryParse(s, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out v)) return false;
        return decimal.Round(v, 4) == v && Math.Abs(v) < 1e16m;
    }

    private sealed record Row(List<string> Fields, string Raw);

    private static List<Row> Split(string text, List<CsvParseError> errors)
    {
        var rows = new List<Row>(); var fields = new List<string>(); var sb = new System.Text.StringBuilder(); var raw = new System.Text.StringBuilder();
        var quoted = false; var afterQuote = false; var fieldStart = true; var recordNo = 1; var bad = false;
        void EndRecord() { fields.Add(sb.ToString()); sb.Clear(); rows.Add(new Row(fields, raw.ToString())); fields = []; raw.Clear(); recordNo++; fieldStart = true; afterQuote = false; }
        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (quoted)
            {
                raw.Append(ch);
                if (ch == '"') { if (i + 1 < text.Length && text[i + 1] == '"') { sb.Append('"'); raw.Append('"'); i++; } else { quoted = false; afterQuote = true; } }
                else sb.Append(ch);
            }
            else if (ch == '\r') { }
            else if (ch == '\n') EndRecord();
            else if (ch == ',') { fields.Add(sb.ToString()); sb.Clear(); raw.Append(ch); fieldStart = true; afterQuote = false; }
            else if (afterQuote) { bad = true; sb.Append(ch); raw.Append(ch); }                           // characters after a closing quote (\"ab\"cd)
            else if (ch == '"') { if (fieldStart) { quoted = true; raw.Append(ch); fieldStart = false; } else { bad = true; sb.Append(ch); raw.Append(ch); } }   // a quote opens a field only at its start; inside an unquoted field it is malformed
            else { sb.Append(ch); raw.Append(ch); fieldStart = false; }
            if (quoted) fieldStart = false;
        }
        if (bad) errors.Add(new CsvParseError(recordNo, "malformed_quote"));
        if (quoted) errors.Add(new CsvParseError(recordNo, "unterminated_quote"));
        else if (sb.Length > 0 || fields.Count > 0) EndRecord();
        return rows;
    }
}
