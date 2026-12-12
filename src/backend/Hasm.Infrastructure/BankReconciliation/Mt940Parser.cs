using System.Globalization;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.Imports;

namespace Hasm.Infrastructure.BankReconciliation;

/// <summary>Known limit: multi-page statements (intermediate :60M:/:62M: balances) are refused fail-closed (unexpected_opening_balance / duplicate_closing_balance). SWIFT MT940 customer statement adapter (tags :20: :25: :28C: :60F/M: :61: :86: :62F/M:). Pure; versioned by the tag subset it understands, anything else structural is refused.</summary>
public static class Mt940Parser
{
    private static readonly Regex Tag = new(@"^:([0-9]{2}[A-Z]?):(.*)$", RegexOptions.Compiled | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
    private static readonly Regex Balance = new(@"^([CD])([0-9]{6})([A-Z]{3})([0-9]{1,15},[0-9]{0,6})$", RegexOptions.Compiled | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
    private static readonly Regex Entry = new(@"^([0-9]{6})([0-9]{4})?(RC|RD|C|D)([A-Z])?([0-9]{1,15},[0-9]{0,6})(N[A-Z0-9]{3}|[A-Z][A-Z0-9]{3})([^/]{0,16})?(?://(.{0,16}))?$", RegexOptions.Compiled | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    public static IReadOnlyList<ImportedStatement> Parse(byte[] data, StatementImportLimits limits)
    {
        StatementImportCommon.CheckSize(data, limits);
        var text = StatementImportCommon.DecodeStrict(data);
        var lines = text.Split('\n');
        if (lines.Length > limits.MaxLines) throw new ImportRejectedException("too_many_rows");
        // Group physical lines into tags (a line not starting with ":nn:" continues the previous field; "-" and "-}" end a block).
        var fields = new List<(string Tag, string Value)>();
        foreach (var raw in lines)
        {
            var line = raw.TrimEnd('\r');
            if (line.Length > limits.MaxLineChars) throw new ImportRejectedException("line_too_long");
            if (line.Length == 0 || line.StartsWith("{", StringComparison.Ordinal) || line == "-" || line.StartsWith("-}", StringComparison.Ordinal)) continue;
            Match m;
            try { m = Tag.Match(line); } catch (RegexMatchTimeoutException) { throw new ImportRejectedException("processing_timeout"); }
            if (m.Success) fields.Add((m.Groups[1].Value, m.Groups[2].Value));
            else if (fields.Count > 0) fields[^1] = (fields[^1].Tag, fields[^1].Value + "\n" + line);
            else throw new ImportRejectedException("malformed_statement", "text_before_first_tag");
        }
        if (fields.Count == 0) throw new ImportRejectedException("malformed_statement", "no_tags");

        var result = new List<ImportedStatement>();
        State? cur = null;
        foreach (var (tag, value) in fields)
        {
            switch (tag)
            {
                case "20":
                    if (cur is not null) result.Add(cur.Finish());
                    cur = new State();
                    break;
                case "25": Need(cur).Account = StatementImportCommon.Clean(value); break;
                case "28C": Need(cur).Number = StatementImportCommon.Clean(value); break;
                case "60F" or "60M":
                    { var s = Need(cur); if (s.Opening is not null || s.Entries.Count > 0) throw new ImportRejectedException("malformed_statement", "unexpected_opening_balance"); (s.Opening, s.Currency) = ParseBalance(value, null); break; }
                case "61":
                    { var s = Need(cur); if (s.Currency is null) throw new ImportRejectedException("malformed_statement", "entry_before_opening_balance"); s.Entries.Add(ParseEntry(value)); break; }
                case "86":
                    { var s = Need(cur); if (s.Entries.Count == 0 || s.Entries[^1].Desc is not null) throw new ImportRejectedException("malformed_statement", "orphan_86"); s.Entries[^1] = s.Entries[^1] with { Desc = StatementImportCommon.Clean(value.Replace('\n', ' ')) }; break; }
                case "62F" or "62M":
                    { var s = Need(cur); if (s.Closing is not null) throw new ImportRejectedException("malformed_statement", "duplicate_closing_balance"); var (b, c) = ParseBalance(value, s.Currency); if (c != s.Currency) throw new ImportRejectedException("malformed_statement", "currency_mismatch"); s.Closing = b; break; }
                case "64" or "65" or "13D" or "34F" or "90D" or "90C" or "21" or "NS": break; // informational tags: ignored by design, never trusted
                default: throw new ImportRejectedException("malformed_statement", "unsupported_tag_" + tag);
            }
        }
        if (cur is null) throw new ImportRejectedException("malformed_statement", "no_statement");
        result.Add(cur.Finish());
        if (result.Sum(r => r.Lines.Count) > limits.MaxLines) throw new ImportRejectedException("too_many_rows");
        return result;
    }

    private static State Need(State? s) => s ?? throw new ImportRejectedException("malformed_statement", "tag_before_20");

    private sealed record Raw(DateOnly Date, DateOnly? Value, decimal Amount, string? Ref, string? Desc);

    private sealed class State
    {
        public string? Account, Number, Currency; public decimal? Opening, Closing; public List<Raw> Entries = [];
        public ImportedStatement Finish()
        {
            if (Currency is null) throw new ImportRejectedException("malformed_statement", "missing_opening_balance");
            StatementImportCommon.VerifyBalances(Opening, Closing, Entries.Select(e => e.Amount));
            var keyed = StatementImportCommon.WithKeys(Account ?? "", [.. Entries.Select(e => (e.Date, e.Value, e.Amount, Currency, e.Ref, e.Desc))]);
            return new ImportedStatement(Account, Number, Currency, Opening, Closing, keyed, 0);
        }
    }

    private static DateOnly Date6(string yymmdd)
    {
        var y = 2000 + int.Parse(yymmdd[..2], CultureInfo.InvariantCulture); // documented pivot: 20YY (bank statements are never pre-2000)
        return DateOnly.TryParseExact($"{y}{yymmdd[2..]}", "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : throw new ImportRejectedException("invalid_date");
    }

    private static decimal Amt(string s)
        => StatementImportCommon.TryParseAmount(s, ',', out var v) ? v : throw new ImportRejectedException("invalid_amount");

    private static (decimal, string) ParseBalance(string value, string? expectedCurrency)
    {
        Match m;
        try { m = Balance.Match(value.Trim()); } catch (RegexMatchTimeoutException) { throw new ImportRejectedException("processing_timeout"); }
        if (!m.Success) throw new ImportRejectedException("malformed_statement", "balance");
        Date6(m.Groups[2].Value);
        var a = Amt(m.Groups[4].Value);
        return (m.Groups[1].Value == "D" ? -a : a, m.Groups[3].Value);
    }

    private static Raw ParseEntry(string value)
    {
        var first = value.Split('\n')[0].Trim();
        Match m;
        try { m = Entry.Match(first); } catch (RegexMatchTimeoutException) { throw new ImportRejectedException("processing_timeout"); }
        if (!m.Success) throw new ImportRejectedException("malformed_statement", "entry_61");
        var valueDate = Date6(m.Groups[1].Value);
        DateOnly book = valueDate;
        if (m.Groups[2].Success)
        {
            // MMDD booking date: same year as value date, adjusted by +-1 year when it lies more than 6 months away (SWIFT convention).
            var mm = int.Parse(m.Groups[2].Value[..2], CultureInfo.InvariantCulture); var dd = int.Parse(m.Groups[2].Value[2..], CultureInfo.InvariantCulture);
            DateOnly? pick = null; var best = int.MaxValue;
            foreach (var y in new[] { valueDate.Year - 1, valueDate.Year, valueDate.Year + 1 })
            {
                if (mm is < 1 or > 12 || dd < 1 || dd > DateTime.DaysInMonth(y, mm)) continue;
                var d = new DateOnly(y, mm, dd); var dist = Math.Abs(d.DayNumber - valueDate.DayNumber);
                if (dist < best) { best = dist; pick = d; }
            }
            book = pick ?? throw new ImportRejectedException("invalid_date");
        }
        var amount = Amt(m.Groups[5].Value);
        // C credit, D debit, RC reversal of credit (money out), RD reversal of debit (money in).
        var sign = m.Groups[3].Value switch { "C" or "RD" => 1, _ => -1 };
        var refText = StatementImportCommon.Clean(m.Groups[7].Value);
        var bankRef = StatementImportCommon.Clean(m.Groups[8].Value);
        var reference = refText is null || refText == "NONREF" ? bankRef : refText;
        return new Raw(book, valueDate, sign * amount, reference, null);
    }
}
