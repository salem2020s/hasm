using System.Text.RegularExpressions;

namespace Hasm.Infrastructure.Tests;

/// <summary>N-6 (review M-1/M-2): shared helpers of the source-text guards. Text scans are evadable by case, SQL comments, string concatenation and alias redirects, so the guards normalise first and pin the exact shapes they accept.</summary>
internal static class GuardScan
{
    /// <summary>Joins adjacent string literals (<c>"INSERT " + "INTO"</c>), turns SQL block comments into a space and removes SQL line comments and whole-line C# comments (verb scan only; the raw token scans still see everything).</summary>
    public static string NormalizeSql(string text)
    {
        var t = Regex.Replace(text, "\"\\s*\\+\\s*\\$?@?\"", "");
        t = Regex.Replace(t, @"/\*.*?\*/", " ", RegexOptions.Singleline);
        t = Regex.Replace(t, @"(?m)^\s*//[^\r\n]*", "");
        t = Regex.Replace(t, "--[^\\r\\n\"]*", "");
        return t;
    }

    /// <summary>C# code without comments (block comments and line comments; no file scanned by the guards has "//" inside a string).</summary>
    public static string CodeOnly(string text) => Regex.Replace(Regex.Replace(text, @"/\*.*?\*/", " ", RegexOptions.Singleline), @"//[^\r\n]*", "");

    private static readonly Regex Verb = new(@"(?<!KEY\s)(?<!FOR\s)(?<!SHARE\s)\b(INSERT\s+INTO|UPDATE|DELETE\s+FROM|MERGE\s+INTO|TRUNCATE(?:\s+TABLE)?)\s+(?:ONLY\s+)?(\{[^}]*\}|[\w.""]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>Every INSERT/UPDATE/DELETE/MERGE/TRUNCATE (any case, comments and concatenation normalised) whose target is not exactly one of <paramref name="allowedTargets"/> (e.g. "{SIC.Table}").</summary>
    public static IReadOnlyList<string> ForeignWrites(string text, IReadOnlyCollection<string> allowedTargets) =>
        Verb.Matches(NormalizeSql(text)).Select(m => $"{Regex.Replace(m.Groups[1].Value.ToUpperInvariant(), @"\s+", " ")} {m.Groups[2].Value}").Where(s => !allowedTargets.Any(a => s == a || s.EndsWith(" " + a, StringComparison.Ordinal))).Distinct().ToList();

    /// <summary>Literal physical names (t_xxxxxxxx) other than <paramref name="allowed"/>.</summary>
    public static IReadOnlyList<string> PhysicalNames(string text, IReadOnlyCollection<string> allowed) =>
        Regex.Matches(NormalizeSql(text), @"(?i)(?<![\w])t_[0-9a-f]{6,}").Select(m => m.Value).Where(v => !allowed.Contains(v)).Distinct().ToList();

    public static IReadOnlyList<string> UsingLines(string text) => Regex.Matches(text, @"(?m)^\s*(?:global\s+)?using\s+(?:static\s+)?(?:\w+\s*=\s*)?[\w.]+\s*;").Select(m => m.Value.Trim()).ToList();

    private static readonly Regex Literal = new("\\$?@?\"(?:[^\"\\\\]|\\\\.|\"\")*\"", RegexOptions.Compiled);
    private static readonly Regex SqlWord = new(@"\b(SELECT|INSERT|UPDATE|DELETE|MERGE|CALL|PERFORM)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex Fn = new(@"(\{[^}]+\}|[A-Za-z_][\w.]*)\s*\(", RegexOptions.Compiled);

    /// <summary>Function-like calls inside SQL string literals that are not in <paramref name="allowedFunctions"/> (a SQL function that writes would otherwise be invisible to a verb scan). Matching is case-insensitive.</summary>
    public static IReadOnlyList<string> UnlistedSqlCalls(string text, IReadOnlyCollection<string> allowedFunctions)
    {
        var ok = new HashSet<string>(allowedFunctions, StringComparer.OrdinalIgnoreCase);
        var found = new List<string>();
        foreach (Match lit in Literal.Matches(NormalizeSql(text)))
            if (SqlWord.IsMatch(lit.Value))
                foreach (Match f in Fn.Matches(lit.Value)) if (!ok.Contains(f.Groups[1].Value)) found.Add(f.Groups[1].Value);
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
