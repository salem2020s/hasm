using System.Text;
using System.Text.RegularExpressions;

namespace Hasm.Infrastructure.Tests;

/// <summary>One string literal found by the lexer (also those nested in interpolation holes).</summary>
internal sealed record Lit(string Text, IReadOnlyList<string> Holes, bool Verbatim, bool Interpolated, bool RawString, bool InHole, int Start, int End);

/// <summary>Result of <see cref="GuardScan.Lex"/>: comment-free code, a parallel in-literal mask, the code with literal text blanked (holes kept), and every literal.</summary>
internal sealed class Lexed
{
    public string Code = "";
    public bool[] InText = [];
    public string Bare = "";
    public List<Lit> Literals = [];
    /// <summary>Preprocessor directive lines (opaque to the lexer; free text such as <c>#region "</c> must not open a string).</summary>
    public List<string> Directives = [];
    /// <summary>Identifier unicode escapes decoded in code and invisible format characters (category Cf) dropped from code: both are refused in the guarded files (the compiler ignores Cf characters inside identifiers).</summary>
    public int IdentifierEscapes, FormatChars;
}

/// <summary>
/// N-6 shared lexical helpers of the source-text guards (reviews M-1 to M-11). ONE small C# lexer (regular, verbatim, interpolated with nested holes and nested literals in holes, raw strings, char literals including '"', line and block comments,
/// @identifiers, unicode escapes in literals) feeds every guard. SQL text is analysed SEPARATELY from C# syntax: SQL comments are removed only inside the text of a literal (never across C# code), adjacent literals joined by + are one SQL text, and
/// every detection is the UNION over several views, so a normalisation can only ADD detections. HONEST LIMIT: lexical scanning is a defence in depth against accidents and obvious evasion; it does NOT prove accounting isolation (database triggers,
/// runtime grants, independent review and the PostgreSQL tests do). Limits are listed in docs/evidence/lbm-n6/N6-REPORT.md.
/// </summary>
internal static class GuardScan
{
    // ------------------------------------------------------------------------------------------------------------------ lexer

    private sealed class Ctx(string t)
    {
        public readonly string T = t; public int I;
        public readonly StringBuilder Code = new(), Bare = new();
        public readonly List<bool> Mask = [];
        public readonly List<Lit> Lits = [];
        public readonly List<string> Directives = [];
        public int IdentifierEscapes, FormatChars;
        public void Emit(char c, bool text, bool bare = true) { Code.Append(c); Mask.Add(text); if (bare) Bare.Append(c); }
    }

    public static Lexed Lex(string text)
    {
        var c = new Ctx(text);
        ScanCode(c, inHole: false, nested: false);
        return new Lexed { Code = c.Code.ToString(), InText = [.. c.Mask], Bare = c.Bare.ToString(), Literals = c.Lits, Directives = c.Directives, IdentifierEscapes = c.IdentifierEscapes, FormatChars = c.FormatChars };
    }

    /// <summary>Comment-free code; every string, verbatim, interpolated, raw and char literal is kept byte for byte (a comment marker inside a literal is not a comment).</summary>
    public static string CodeOnly(string text) => Lex(text).Code;

    /// <summary>Comment-free code with the TEXT of every literal blanked ("" and ''), while interpolation holes (code) are kept.</summary>
    public static string CodeNoStrings(string text) => Lex(text).Bare;

    private static void ScanCode(Ctx c, bool inHole, bool nested)
    {
        var t = c.T; var depth = 0; var paren = 0;
        while (c.I < t.Length)
        {
            var ch = t[c.I];
            if (ch == '/' && c.I + 1 < t.Length && t[c.I + 1] == '/') { while (c.I < t.Length && !IsNl(t[c.I])) c.I++; continue; }
            if (ch == '/' && c.I + 1 < t.Length && t[c.I + 1] == '*') { var e = t.IndexOf("*/", c.I + 2, StringComparison.Ordinal); c.I = e < 0 ? t.Length : e + 2; c.Emit(' ', false); continue; }
            if (ch == '#' && !inHole && AtLineStart(t, c.I))
            {
                var e = c.I; while (e < t.Length && !IsNl(t[e])) e++;
                c.Directives.Add(t[c.I..e].TrimEnd('\r'));
                c.Emit(' ', false);                                      // N-6 (M-24): the directive TEXT never reaches the scanned code (it stays in Directives); both branches of #if/#else remain code, and tokens on either side become adjacent
                c.I = e; continue;
            }
            if (ch == '\'')
            {
                var j = c.I + 1; if (j < t.Length && t[j] == '\\') j++; j++;
                while (j < t.Length && t[j] != '\'' && !IsNl(t[j])) j++;
                var end = Math.Min(j + 1, t.Length);
                for (var k = c.I; k < end; k++) c.Emit(t[k], true, bare: false);
                c.Bare.Append("''"); c.I = end; continue;
            }
            if ((ch == '"' || ch == '$' || ch == '@') && StartsString(t, c.I) && TryString(c, inHole || nested)) continue;
            if (inHole)
            {
                if (ch == '{') depth++;
                else if (ch == '}') { if (depth == 0) return; depth--; }
                else if (ch is '(' or '[') paren++;
                else if (ch is ')' or ']') paren--;
                else if (ch == ':' && depth == 0 && paren <= 0 && c.I + 1 < t.Length && t[c.I + 1] != ':' && (c.I == 0 || t[c.I - 1] != ':'))
                { while (c.I < t.Length && t[c.I] != '}') { c.Emit(t[c.I], true, bare: false); c.I++; } return; }   // format specifier text
            }
            if (ch == '\\' && c.I + 1 < t.Length && (t[c.I + 1] == 'u' || t[c.I + 1] == 'U') && TryDecodeIdentifierEscape(t, c.I, out var decoded, out var len))
            { c.IdentifierEscapes++; foreach (var d in decoded) { if (IsFormat(d)) c.FormatChars++; else c.Emit(d, false); } c.I += len; continue; }   // a unicode escape in an identifier is the identifier: every view sees the decoded name (review M-15)
            if (IsFormat(ch)) { c.FormatChars++; c.I++; continue; }          // the compiler ignores Cf characters (soft hyphen, ZWJ, word joiner, ...) inside identifiers: drop them so every view sees the clean name (review M-18)
            c.Emit(ch, false); c.I++;
        }
    }

    private static bool IsFormat(char ch) => char.GetUnicodeCategory(ch) == System.Globalization.UnicodeCategory.Format;

    private static bool TryDecodeIdentifierEscape(string t, int i, out string decoded, out int length)
    {
        decoded = ""; length = 0;
        var digits = t[i + 1] == 'u' ? 4 : 8;
        if (i + 2 + digits > t.Length) return false;
        var hex = t.Substring(i + 2, digits);
        if (!hex.All(Uri.IsHexDigit)) return false;
        var v = Convert.ToInt64(hex, 16);
        if (v is < 0 or > 0x10FFFF || (v is >= 0xD800 and <= 0xDFFF)) return false;
        decoded = char.ConvertFromUtf32((int)v); length = 2 + digits; return true;
    }

    /// <summary>N-6 (review M-26): the C# line terminators are LF, CR, U+0085, U+2028 and U+2029; any of them ends a // comment, a directive line and a char literal.</summary>
    private static bool IsNl(char ch) => ch is '\n' or '\r' or '\u0085' or '\u2028' or '\u2029';

    /// <summary>A directive may be preceded by any whitespace (form feed, vertical tab, no-break and other Zs spaces included) since the previous line terminator.</summary>
    private static bool AtLineStart(string t, int i) { for (var k = i - 1; k >= 0; k--) { if (IsNl(t[k])) return true; if (!(char.IsWhiteSpace(t[k]) || t[k] == '\u001A' || t[k] == '\uFEFF')) return false; } return true; }

    private static bool StartsString(string t, int i) { var j = i; while (j < t.Length && (t[j] == '$' || t[j] == '@')) j++; return j < t.Length && t[j] == '"'; }

    private static bool TryString(Ctx c, bool inHole)
    {
        var t = c.T; var start = c.Code.Length;
        var j = c.I; var dollars = 0; var verbatim = false;
        while (j < t.Length && (t[j] == '$' || t[j] == '@')) { if (t[j] == '$') dollars++; else verbatim = true; j++; }
        if (j >= t.Length || t[j] != '"') return false;
        var quotes = 0; while (j + quotes < t.Length && t[j + quotes] == '"') quotes++;
        var raw = quotes >= 3 && !verbatim;   // an @ before the quotes is a verbatim string whose first characters are escaped quotes, never a raw string
        var holes = new List<string>();
        for (var k = c.I; k < j; k++) c.Emit(t[k], true, bare: false);
        c.Bare.Append("\"\"");
        int contentStart, contentEnd;
        if (raw)
        {
            for (var k = 0; k < quotes; k++) c.Emit('"', true, bare: false);
            j += quotes; contentStart = c.Code.Length; c.I = j; contentEnd = -1;
            while (c.I < t.Length && contentEnd < 0)
            {
                if (t[c.I] == '"')
                {
                    var run = 0; while (c.I + run < t.Length && t[c.I + run] == '"') run++;
                    if (run >= quotes) { contentEnd = c.Code.Length; for (var k = 0; k < quotes; k++) { c.Emit('"', true, bare: false); c.I++; } }
                    else for (var k = 0; k < run; k++) { c.Emit('"', true, bare: false); c.I++; }
                    continue;
                }
                if (dollars > 0 && t[c.I] == '{')
                {
                    var run = 0; while (c.I + run < t.Length && t[c.I + run] == '{') run++;
                    if (run >= dollars) { for (var k = 0; k < run - dollars; k++) { c.Emit('{', true, bare: false); c.I++; } Hole(c, dollars, holes); }
                    else for (var k = 0; k < run; k++) { c.Emit('{', true, bare: false); c.I++; }
                    continue;
                }
                c.Emit(t[c.I], true, bare: false); c.I++;
            }
            if (contentEnd < 0) contentEnd = c.Code.Length;
        }
        else
        {
            c.Emit('"', true, bare: false); j++; c.I = j; contentStart = c.Code.Length;
            while (c.I < t.Length)
            {
                var ch = t[c.I];
                if (!verbatim && ch == '\\' && c.I + 1 < t.Length) { c.Emit(ch, true, bare: false); c.Emit(t[c.I + 1], true, bare: false); c.I += 2; continue; }
                if (ch == '"') { if (verbatim && c.I + 1 < t.Length && t[c.I + 1] == '"') { c.Emit('"', true, bare: false); c.Emit('"', true, bare: false); c.I += 2; continue; } break; }
                if (dollars > 0 && ch == '{') { if (c.I + 1 < t.Length && t[c.I + 1] == '{') { c.Emit('{', true, bare: false); c.Emit('{', true, bare: false); c.I += 2; continue; } Hole(c, 1, holes); continue; }
                c.Emit(ch, true, bare: false); c.I++;
            }
            contentEnd = c.Code.Length;
            if (c.I < t.Length) { c.Emit('"', true, bare: false); c.I++; }
        }
        var content = c.Code.ToString(contentStart, contentEnd - contentStart);
        c.Lits.Add(new Lit(Unescape(content, verbatim || raw), holes, verbatim, dollars > 0, raw, inHole, start, c.Code.Length));
        return true;
    }

    /// <summary>Scans one interpolation hole (code) and returns after its closing braces; nested literals are lexed recursively.</summary>
    private static void Hole(Ctx c, int braces, List<string> holes)
    {
        for (var k = 0; k < braces; k++) { c.Emit('{', true, bare: false); c.I++; }
        var s = c.Code.Length; c.Bare.Append(' ');
        ScanCode(c, inHole: true, nested: true);
        var e = c.Code.Length; c.Bare.Append(' ');
        holes.Add("{" + c.Code.ToString(s, e - s) + "}");
        for (var k = 0; k < braces && c.I < c.T.Length && c.T[c.I] == '}'; k++) { c.Emit('}', true, bare: false); c.I++; }
    }

    private static string Unescape(string s, bool verbatim)
    {
        if (verbatim) return s.Replace("\"\"", "\"");
        var o = new StringBuilder();
        for (var i = 0; i < s.Length; i++)
        {
            if (s[i] != '\\' || i + 1 >= s.Length) { o.Append(s[i]); continue; }
            var n = s[++i];
            switch (n)
            {
                case 'n': o.Append('\n'); break;
                case 'r': o.Append('\r'); break;
                case 't': o.Append('\t'); break;
                case '0': o.Append('\0'); break;
                case 'f': o.Append('\f'); break;
                case 'v': o.Append('\v'); break;
                case 'a': o.Append('\a'); break;
                case 'b': o.Append('\b'); break;
                case 'u' when i + 4 < s.Length && int.TryParse(s.AsSpan(i + 1, 4), System.Globalization.NumberStyles.HexNumber, null, out var u): o.Append((char)u); i += 4; break;
                case 'U' when i + 8 < s.Length && int.TryParse(s.AsSpan(i + 1, 8), System.Globalization.NumberStyles.HexNumber, null, out var big) && big is >= 0 and <= 0x10FFFF: o.Append(char.ConvertFromUtf32(big)); i += 8; break;
                case 'x':
                {
                    var n2 = 0; while (n2 < 4 && i + 1 + n2 < s.Length && Uri.IsHexDigit(s[i + 1 + n2])) n2++;     // \x takes 1 to 4 hex digits
                    if (n2 > 0) { o.Append((char)Convert.ToInt32(s.Substring(i + 1, n2), 16)); i += n2; } else o.Append('x');
                    break;
                }
                default: o.Append(n); break;
            }
        }
        return o.ToString();
    }

    // ------------------------------------------------------------------------------------------------------------------ SQL text (per literal, never across C# code)

    /// <summary>Removes PostgreSQL block comments (they NEST) and line comments from the text of ONE literal.</summary>
    private static string StripSql(string s)
    {
        var o = new StringBuilder(); var depth = 0;
        for (var i = 0; i < s.Length; i++)
        {
            if (i + 1 < s.Length && s[i] == '/' && s[i + 1] == '*') { depth++; i++; if (depth == 1) o.Append(' '); continue; }
            if (depth > 0) { if (i + 1 < s.Length && s[i] == '*' && s[i + 1] == '/') { depth--; i++; } continue; }
            if (i + 1 < s.Length && s[i] == '-' && s[i + 1] == '-') { while (i < s.Length && s[i] != '\n') i++; if (i < s.Length) o.Append('\n'); continue; }
            o.Append(s[i]);
        }
        return o.ToString();
    }

    /// <summary>Top-level literals joined where only <c>+</c> separates them: one SQL text each (unescaped; holes kept as written).</summary>
    public static IReadOnlyList<string> SqlTexts(Lexed x)
    {
        var res = new List<string>(); StringBuilder? cur = null; var lastEnd = -1;
        foreach (var l in x.Literals.Where(l => !l.InHole).OrderBy(l => l.Start))
        {
            if (cur is not null && Regex.IsMatch(x.Code[lastEnd..l.Start], @"^\s*\+\s*$")) cur.Append(l.Text);
            else { if (cur is not null) res.Add(cur.ToString()); cur = new StringBuilder(l.Text); }
            lastEnd = l.End;
        }
        if (cur is not null) res.Add(cur.ToString());
        return res;
    }

    private static string Join(string t) => Regex.Replace(t, "\"\\s*\\+\\s*\\$?@?\"", "");

    /// <summary>
    /// Every view a scan must examine: the comment-free code, the same with adjacent literals joined, and for each SQL text (a literal or a + chain) the unescaped text and the same with SQL comments removed INSIDE the literal text only.
    /// Detections are unioned over the views.
    /// </summary>
    public static IReadOnlyList<string> Views(string text)
    {
        var x = Lex(text);
        var v = new List<string> { x.Code, Join(x.Code) };
        foreach (var s in SqlTexts(x)) { v.Add(s); v.Add(StripSql(s)); }
        return v;
    }

    /// <summary>All views of the source as one text (every SQL text with comments removed inside literals only).</summary>
    public static string NormalizeSql(string text) => string.Join("\n", Views(text));

    private static readonly Regex Verb = new(@"(?<!KEY\s)(?<!FOR\s)(?<!SHARE\s)\b(INSERT\s+INTO|UPDATE|DELETE\s+FROM|MERGE\s+INTO|TRUNCATE(?:\s+TABLE)?|COPY|ALTER\s+(?:TABLE|FUNCTION|SCHEMA|INDEX|VIEW|ROLE)|DROP\s+(?:TABLE|TRIGGER|FUNCTION|SCHEMA|INDEX|VIEW)|CREATE\s+(?:OR\s+REPLACE\s+)?(?:TABLE|TRIGGER|FUNCTION|VIEW|INDEX|SCHEMA))\s+(?:ONLY\s+|IF\s+(?:NOT\s+)?EXISTS\s+)?(\{[^}]*\}|""?\{[^}]*\}""?|[\w.""\\]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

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
    /// ALL using directives and aliases anywhere in the code (literal text blanked, comments removed): <c>using</c>/<c>global using</c> with any target syntax (global::, generics, spaces), every alias form including the verbatim identifier
    /// <c>using @SIC = ...;</c> and aliases after the namespace line (reviews M-5, M-10). The pins are exact, so a shadowing alias is an extra or different entry.
    /// </summary>
    public static IReadOnlyList<string> UsingLines(string text)
    {
        var code = CodeNoStrings(text);
        var all = new List<(int Pos, string Text)>();
        foreach (Match m in Regex.Matches(code, @"(?m)^[ \t]*(?:global\s+)?using\s+(?!var\b)(?:static\s+)?@?[A-Za-z_][^;=\r\n(]*;")) all.Add((m.Index, Regex.Replace(m.Value.Trim(), @"\s+", " ")));
        foreach (Match m in Regex.Matches(code, @"(?:\bglobal\s+)?\busing\s+(?:static\s+)?@?\w+\s*=\s*[^;]*;")) all.Add((m.Index, Regex.Replace(m.Value.Trim(), @"\s+", " ")));
        return all.OrderBy(a => a.Pos).Select(a => a.Text).Distinct().ToList();
    }

    private static readonly Regex Fn = new(@"(\{[^}]+\}|""[^""\s]+""|\\""[^""\s\\]+\\""|[A-Za-z_][\w.]*)\s*\(", RegexOptions.Compiled);

    /// <summary>
    /// Function-like calls, interpolation holes and transaction/procedure words in EVERY SQL text (a SQL function that writes may sit in a literal without a SQL keyword, be interpolated from another literal, or be split from its parenthesis by a SQL
    /// comment). A call must be in <paramref name="allowedFunctions"/> (case-insensitive; a quoted name never is); every hole of a top-level literal must match <paramref name="allowedHoles"/>; a string literal INSIDE a hole fails closed;
    /// <c>CALL</c>/<c>PERFORM</c>/<c>COMMIT</c> in any case is a violation.
    /// </summary>
    public static IReadOnlyList<string> UnlistedSqlCalls(string text, IReadOnlyCollection<string> allowedFunctions, Regex? allowedHoles = null)
    {
        var ok = new HashSet<string>(allowedFunctions, StringComparer.OrdinalIgnoreCase);
        var found = new List<string>(); var x = Lex(text);
        foreach (var s in SqlTexts(x))
            foreach (var view in new[] { s, StripSql(s) })
            {
                foreach (Match f in Fn.Matches(view)) if (!ok.Contains(f.Groups[1].Value)) found.Add(f.Groups[1].Value);
                if (Regex.IsMatch(view, @"(?i)\b(CALL|PERFORM|COMMIT|ROLLBACK|START\s+TRANSACTION)\b")) found.Add("CALL/PERFORM/COMMIT");
            }
        if (allowedHoles is not null)
            foreach (var l in x.Literals)
            {
                if (l.InHole) found.Add("string literal inside an interpolation hole");
                else foreach (var h in l.Holes) if (!allowedHoles.IsMatch(h)) found.Add("hole " + h);
                if (l.RawString) found.Add("raw string literal");
            }
        return found.Distinct().ToList();
    }

    // ------------------------------------------------------------------------------------------------------------------ calls

    /// <summary>One occurrence of a method name in code: its position, top-level arguments (null for a method group or delegate use) and whether it is a declaration (a type token precedes the name).</summary>
    public sealed record CallSite(int Index, IReadOnlyList<string>? Args, bool IsDeclaration);

    public static IReadOnlyList<CallSite> CallSites(string source, string name)
    {
        var x = Lex(source); var code = x.Code; var res = new List<CallSite>();
        foreach (Match m in Regex.Matches(code, @"(?<![\w])@?" + Regex.Escape(name) + @"\b"))
        {
            if (x.InText[m.Index]) continue;                        // inside a literal: not code
            var typeBefore = TypeTokenBefore(code, m.Index);
            var i = m.Index + m.Length;
            while (i < code.Length && char.IsWhiteSpace(code[i])) i++;
            if (i < code.Length && code[i] == '<')                       // explicit generic arguments: Name<T>(...)
            {
                var gd = 0; var g = i;
                for (; g < code.Length; g++) { if (code[g] == '<') gd++; else if (code[g] == '>') { gd--; if (gd == 0) break; } else if (code[g] is ';' or '{' or '}' or '(') { g = code.Length; break; } }
                if (g < code.Length) { i = g + 1; while (i < code.Length && char.IsWhiteSpace(code[i])) i++; }
            }
            if (i >= code.Length || code[i] != '(') { res.Add(new CallSite(m.Index, null, false)); continue; }
            var args = new List<string>(); var depth = 0; var start = i + 1; var close = -1;
            for (var j = i; j < code.Length; j++)
            {
                if (x.InText[j]) continue;
                var c = code[j];
                if (c is '(' or '[' or '{') depth++;
                else if (c is ')' or ']' or '}') { depth--; if (depth == 0) { args.Add(code[start..j].Trim()); close = j; break; } }
                else if (c == ',' && depth == 1) { args.Add(code[start..j].Trim()); start = j + 1; }
            }
            // a DECLARATION only by its full shape: a type token before the name AND a body or constraint after the parameter list; every other occurrence is a CALL (fail closed)
            var k = close + 1; while (close >= 0 && k < code.Length && char.IsWhiteSpace(code[k])) k++;
            var bodyAfter = close >= 0 && k < code.Length && (code[k] == '{' || (code[k] == '=' && k + 1 < code.Length && code[k + 1] == '>') || string.CompareOrdinal(code, k, "where", 0, 5) == 0);
            res.Add(new CallSite(m.Index, args, typeBefore && bodyAfter));
        }
        return res;
    }

    private static readonly HashSet<string> NotATypeWord = ["await", "return", "new", "is", "as", "in", "not", "and", "or", "yield", "throw", "case", "when", "ref", "out", "else", "do", "var", "select", "group", "by", "from", "into", "let", "where", "orderby", "join", "on", "equals", "if", "while", "switch", "using", "lock"];

    private static bool TypeTokenBefore(string code, int idx)
    {
        var i = idx - 1; while (i >= 0 && char.IsWhiteSpace(code[i])) i--;
        if (i < 0) return false;
        var p = code[i];
        if (p == '.') return false;
        if (p == '>') return i > 0 && (char.IsLetterOrDigit(code[i - 1]) || code[i - 1] is '>' or ']' or '?' or '_');
        if (p == ']') return true;
        if (p == '?') return i > 0 && (char.IsLetterOrDigit(code[i - 1]) || code[i - 1] is '>' or ']' or '_');
        if (char.IsLetterOrDigit(p) || p == '_')
        {
            var e = i; while (i >= 0 && (char.IsLetterOrDigit(code[i]) || code[i] == '_')) i--;
            return !NotATypeWord.Contains(code[(i + 1)..(e + 1)]);
        }
        return false;
    }

    /// <summary>The top-level arguments of every call of <paramref name="name"/> in the source; a reference that is not an immediate call (method group, delegate) yields null.</summary>
    public static IReadOnlyList<IReadOnlyList<string>?> Calls(string code, string name) => CallSites(code, name).Select(c => c.Args).ToList();
}
