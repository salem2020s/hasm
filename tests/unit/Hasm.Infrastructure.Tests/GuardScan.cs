using System.Text.RegularExpressions;

namespace Hasm.Infrastructure.Tests;

/// <summary>N-6 (review M-1/M-2): shared helpers of the source-text guards. Text scans are evadable by case, SQL comments, string concatenation and alias redirects, so the guards normalise first and pin the exact shapes they accept.</summary>
internal static class GuardScan
{
    /// <summary>
    /// String-literal-aware removal of C# comments (line, block, doc), keeping every string, verbatim string, interpolated string and char literal byte for byte. A comment marker inside a string ("//", "/*", "--") is NOT a comment, so
    /// nothing real can be hidden behind one (review M-4). Line comments keep their newline; block comments become one space.
    /// </summary>
    public static string CodeOnly(string text)
    {
        var o = new System.Text.StringBuilder(text.Length);
        for (var i = 0; i < text.Length;)
        {
            var c = text[i];
            if (c == '/' && i + 1 < text.Length && text[i + 1] == '/') { while (i < text.Length && text[i] != '\n') i++; continue; }
            if (c == '/' && i + 1 < text.Length && text[i + 1] == '*') { var e = text.IndexOf("*/", i + 2, StringComparison.Ordinal); i = e < 0 ? text.Length : e + 2; o.Append(' '); continue; }
            if (c == '\'')   // char literal ('"', '\'', '\\')
            {
                var j = i + 1; if (j < text.Length && text[j] == '\\') j++; j++;
                while (j < text.Length && text[j] != '\'' && text[j] != '\n') j++;
                var end = Math.Min(j + 1, text.Length); o.Append(text, i, end - i); i = end; continue;
            }
            if (c == '"' || ((c == '$' || c == '@') && StartsString(text, i)))
            {
                var j = i; var verbatim = false; var raw = 0;
                while (j < text.Length && (text[j] == '$' || text[j] == '@')) { if (text[j] == '@') verbatim = true; j++; }
                while (j + raw < text.Length && text[j + raw] == '"') raw++;
                if (raw >= 3) { var close = new string('"', raw); var e = text.IndexOf(close, j + raw, StringComparison.Ordinal); var end = e < 0 ? text.Length : e + raw; o.Append(text, i, end - i); i = end; continue; }
                j++;   // opening quote
                while (j < text.Length)
                {
                    if (!verbatim && text[j] == '\\') { j += 2; continue; }
                    if (text[j] == '"') { if (verbatim && j + 1 < text.Length && text[j + 1] == '"') { j += 2; continue; } break; }
                    j++;
                }
                var stop = Math.Min(j + 1, text.Length); o.Append(text, i, stop - i); i = stop; continue;
            }
            o.Append(c); i++;
        }
        return o.ToString();
    }

    private static bool StartsString(string t, int i) { var j = i; while (j < t.Length && (t[j] == '$' || t[j] == '@')) j++; return j < t.Length && t[j] == '"'; }

    private static string Join(string t) => Regex.Replace(t, "\"\\s*\\+\\s*\\$?@?\"", "");

    /// <summary>SQL view: escapes of the C# literal turned into the real characters, then SQL block and line comments removed.</summary>
    private static string SqlView(string t)
    {
        t = t.Replace("\\r", "\r").Replace("\\n", "\n").Replace("\\t", "\t").Replace("\\\"", "\"");
        t = Regex.Replace(t, @"/\*.*?\*/", " ", RegexOptions.Singleline);
        return Regex.Replace(t, @"--[^\r\n]*", "");
    }

    /// <summary>
    /// Every view a scan must examine: the comment-free code (strings intact), the same with adjacent literals joined, and the SQL view of the joined text. Detections are UNIONED over the views, so normalisation can only ADD detections
    /// (a view that hides text can never hide it from the others).
    /// </summary>
    public static IReadOnlyList<string> Views(string text)
    {
        var code = CodeOnly(text); var joined = Join(code);
        return [code, joined, SqlView(joined)];
    }

    /// <summary>Kept for callers that want one comment-free, joined, SQL-normalised text.</summary>
    public static string NormalizeSql(string text) => SqlView(Join(CodeOnly(text)));

    private static readonly Regex Verb = new(@"(?<!KEY\s)(?<!FOR\s)(?<!SHARE\s)\b(INSERT\s+INTO|UPDATE|DELETE\s+FROM|MERGE\s+INTO|TRUNCATE(?:\s+TABLE)?|COPY)\s+(?:ONLY\s+)?(\{[^}]*\}|[\w.""\\]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>Binary/text import and raw copy writers of Npgsql: a COPY ... FROM STDIN needs no SQL write verb in the C# source (review L-5).</summary>
    public static readonly Regex CopyApi = new(@"\bBegin(Binary|Text|RawBinary)(Import|Copy)\b|\bFROM\s+STDIN\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>Every INSERT/UPDATE/DELETE/MERGE/TRUNCATE/COPY (any case, over every view) whose target is not exactly one of <paramref name="allowedTargets"/> (e.g. "INSERT INTO {SIC.Table}" or a bare "{R.Table}").</summary>
    public static IReadOnlyList<string> ForeignWrites(string text, IReadOnlyCollection<string> allowedTargets) =>
        Views(text).SelectMany(v => Verb.Matches(v).Select(m => $"{Regex.Replace(m.Groups[1].Value.ToUpperInvariant(), @"\s+", " ")} {m.Groups[2].Value}"))
            .Where(s => !allowedTargets.Any(a => s == a || s.EndsWith(" " + a, StringComparison.Ordinal))).Distinct().ToList();

    /// <summary>Literal physical names (t_xxxxxxxx) other than <paramref name="allowed"/>.</summary>
    public static IReadOnlyList<string> PhysicalNames(string text, IReadOnlyCollection<string> allowed) =>
        Views(text).SelectMany(v => Regex.Matches(v, @"(?i)(?<![\w])t_[0-9a-f]{6,}").Select(m => m.Value)).Where(v => !allowed.Contains(v)).Distinct().ToList();

    /// <summary>
    /// ALL using directives and aliases anywhere in the (comment-free) code: line-leading <c>using</c>/<c>global using</c> with any target syntax (including <c>global::</c>, generics, spaces) and every alias form <c>using X = ...;</c> even after the
    /// namespace line or on the same line (review M-5). An alias that shadows a pinned alias therefore shows up as an extra entry.
    /// </summary>
    public static IReadOnlyList<string> UsingLines(string text)
    {
        var code = CodeOnly(text);
        var all = new List<(int Pos, string Text)>();
        foreach (Match m in Regex.Matches(code, @"(?m)^[ \t]*(?:global\s+)?using\s+(?!var\b)(?:static\s+)?[A-Za-z_][^;=\r\n(]*;")) all.Add((m.Index, Regex.Replace(m.Value.Trim(), @"\s+", " ")));
        foreach (Match m in Regex.Matches(code, @"(?:\bglobal\s+)?\busing\s+(?:static\s+)?\w+\s*=\s*[^;]*;")) all.Add((m.Index, Regex.Replace(m.Value.Trim(), @"\s+", " ")));
        return all.OrderBy(a => a.Pos).Select(a => a.Text).Distinct().ToList();
    }

    private static readonly Regex Literal = new("\\$?@?\"(?:[^\"\\\\]|\\\\.|\"\")*\"", RegexOptions.Compiled);
    private static readonly Regex Fn = new(@"(\{[^}]+\}|""[^""\s]+""|\\""[^""\s\\]+\\""|[A-Za-z_][\w.]*)\s*\(", RegexOptions.Compiled);
    private static readonly Regex Hole = new(@"\{[^}]*\}", RegexOptions.Compiled);

    /// <summary>
    /// Function-like calls and interpolation holes inside EVERY string literal (a SQL function that writes may sit in a literal without a SQL keyword, or be interpolated from another literal). A call must be in <paramref name="allowedFunctions"/>
    /// (case-insensitive; a quoted name never is) and every <c>{hole}</c> must match <paramref name="allowedHoles"/>; <c>CALL</c>/<c>PERFORM</c> in any case is a violation.
    /// </summary>
    public static IReadOnlyList<string> UnlistedSqlCalls(string text, IReadOnlyCollection<string> allowedFunctions, Regex? allowedHoles = null)
    {
        var ok = new HashSet<string>(allowedFunctions, StringComparer.OrdinalIgnoreCase);
        var found = new List<string>();
        foreach (var view in Views(text).Take(2))
            foreach (Match lit in Literal.Matches(view))
            {
                foreach (Match f in Fn.Matches(lit.Value)) if (!ok.Contains(f.Groups[1].Value)) found.Add(f.Groups[1].Value);
                if (allowedHoles is not null) foreach (Match h in Hole.Matches(lit.Value)) if (!allowedHoles.IsMatch(h.Value)) found.Add("hole " + h.Value);
                if (Regex.IsMatch(lit.Value, @"(?i)\b(CALL|PERFORM)\b")) found.Add("CALL/PERFORM");
            }
        return found.Distinct().ToList();
    }

    /// <summary>The top-level arguments of every call of <paramref name="name"/> in <paramref name="code"/> (comments already removed); a reference that is not an immediate call (method group, delegate) yields null.</summary>
    public static IReadOnlyList<IReadOnlyList<string>?> Calls(string code, string name)
    {
        var res = new List<IReadOnlyList<string>?>();
        foreach (Match m in Regex.Matches(code, @"\b" + Regex.Escape(name) + @"\b"))
        {
            var i = m.Index + m.Length;
            while (i < code.Length && char.IsWhiteSpace(code[i])) i++;
            if (i >= code.Length || code[i] != '(') { res.Add(null); continue; }
            var args = new List<string>(); var depth = 0; var start = i + 1; var inStr = false;
            for (var j = i; j < code.Length; j++)
            {
                var c = code[j];
                if (inStr) { if (c == '\\') j++; else if (c == '"') inStr = false; continue; }
                if (c == '"') inStr = true;
                else if (c is '(' or '[' or '{') depth++;
                else if (c is ')' or ']' or '}') { depth--; if (depth == 0) { args.Add(code[start..j].Trim()); break; } }
                else if (c == ',' && depth == 1) { args.Add(code[start..j].Trim()); start = j + 1; }
            }
            res.Add(args);
        }
        return res;
    }
}
