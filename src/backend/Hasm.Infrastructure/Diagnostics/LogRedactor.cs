using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Hasm.Infrastructure.Diagnostics;

/// <summary>
/// Phase 4.6 slice S1 (docs/PHASE-4.6.md, D-568): the ONE central redaction component for logs, health output and the support bundle. PURE (no I/O, no state, no logger dependency), so it can be used by every sink.
/// Two layers, both fail closed: (1) structured fields go through an ALLOW-LIST (unknown fields are dropped, never logged raw); (2) every free text value goes through a DENY-PATTERN scanner (credentials in key=value or JSON form,
/// connection strings, bearer/basic tokens, JWTs, cookies and auth headers, URL user-info and sensitive query parameters, PEM blocks, TOTP URIs, HASM licence and DR tokens, long token-like blobs) plus log-forging neutralisation (CR/LF and control characters).
/// A regex timeout or any internal error yields <see cref="Unsafe"/>, never the raw text. LIMIT (documented): a secret typed as free prose with no key name, pattern or structured field cannot be recognised by any scanner; the allow-list for structured fields is the protection for those.
/// INERT until slice S2 adopts it: nothing registers or calls it yet.
/// </summary>
public static class LogRedactor
{
    public const string Redacted = "[REDACTED]";
    public const string Unsafe = "[REDACTED-UNSAFE]";
    public const int MaxTextLength = 4 * 1024;
    public const int MaxFieldValueLength = 2000;
    public const int MaxJsonDepth = 16;
    public const int MaxJsonLength = 64 * 1024;
    private static readonly TimeSpan Timeout = TimeSpan.FromMilliseconds(250);
    /// <summary>One total time budget per RedactText call across all pattern stages (review M4); exceeding it yields Unsafe, never raw text.</summary>
    public static readonly TimeSpan TotalBudget = TimeSpan.FromMilliseconds(400);
    private const RegexOptions O = RegexOptions.Compiled | RegexOptions.CultureInvariant;

    // Words that mark a NAME (key, header, field, query parameter) as sensitive. Deliberately broad: over-redaction is the safe failure.
    private const string SensitiveWords = @"pass(?:word|wd|phrase)?|pwd|secret|token|api[-_ ]?key|account[-_ ]?key|shared[-_ ]?access[-_ ]?key|private[-_ ]?key|signing[-_ ]?key|encryption[-_ ]?key|authori[sz]ation|auth|cookie|credential|connection[-_ ]?string|licen[cs]e|totp|otp|signature|session|csrf|xsrf|bearer|salt|recovery|mnemonic|seed|user[-_ ]?id|user[-_ ]?name|login|uid|sas|sig|key";
    private static readonly Regex SensitiveName = new(@"(?:" + SensitiveWords + ")", O | RegexOptions.IgnoreCase, Timeout);

    private static readonly Regex Pem = new(@"-----BEGIN [A-Z0-9 ]+-----[\s\S]*?(?:-----END [A-Z0-9 ]+-----|$)", O, Timeout);
    private static readonly Regex UrlUserInfo = new(@"(?<=://)[^/\s:@]*:[^/\s@]*@", O, Timeout);
    private static readonly Regex OtpAuth = new(@"otpauth(?:-migration)?://\S*", O | RegexOptions.IgnoreCase, Timeout);
    private static readonly Regex HasmTokens = new(@"\bH(?:LIC|DR)\d\.[A-Za-z0-9._:\-]*", O, Timeout);
    private static readonly Regex Jwt = new(@"\beyJ[A-Za-z0-9_\-]{4,}\.[A-Za-z0-9_\-]{4,}(?:\.[A-Za-z0-9_\-]*)?", O, Timeout);
    private static readonly Regex AuthScheme = new(@"\b(?:Bearer|Basic|Negotiate|Digest)\s+[A-Za-z0-9._~+/=\-]+", O | RegexOptions.IgnoreCase, Timeout);
    private static readonly Regex HeaderLine = new(@"\b(?:Authorization|Proxy-Authorization|Cookie|Set-Cookie|X-Api-Key|X-Auth-Token|X-Csrf-Token|X-Xsrf-Token)\s*:[^\r\n]*", O | RegexOptions.IgnoreCase, Timeout);
    // name (optionally quoted) then = or : then a quoted value, or an unquoted value running to ; & or end of line (connection strings, query strings, config dumps).
    private static readonly Regex KeyValue = new(@"(?<q>[""']?)(?<name>[\w.\-]{0,40}(?:" + SensitiveWords + @")[\w.\-]{0,40})\k<q>\s*(?::|=|=>)\s*(?<v>""(?:[^""\\]|\\.|"""")*""|'(?:[^'\\]|\\.|'')*'|[^;&\r\n]*)", O | RegexOptions.IgnoreCase, Timeout);
    // pgpass line "host:port:database:user:password" (review L-5): the whole password field (to the end of the line) is replaced; the port must be digits or "*" and the line must start with the host, so timestamps and prose are not touched.
    private static readonly Regex PgPass = new(@"^(?<pre>[ \t]*[^\s:]{1,255}:(?:\d{1,5}|\*):[^:\s]*:[^:\s]*:)[^\r\n]+$", O | RegexOptions.Multiline, Timeout);
    private static readonly Regex TokenBlob = new(@"(?<![A-Za-z0-9+/_\-])[A-Za-z0-9+/_\-]{32,}={0,2}(?![A-Za-z0-9+/_\-])", O, Timeout);
    private static readonly Regex HexBlob = new(@"(?<![A-Za-z0-9])(?:[0-9a-fA-F]{2}){20,}(?![A-Za-z0-9])", O, Timeout);
    // "Login failed for user 'x'" style messages: the quoted principal after user/login/username.
    private static readonly Regex QuotedPrincipal = new(@"\b(?:user(?:name)?|login)\s+(?:""[^""]*""|'[^']*')", O | RegexOptions.IgnoreCase, Timeout);
    private static readonly Regex SqlLiteral = new(@"'(?:[^']|'')*'", O, Timeout);
    private static readonly Regex DoubleQuoted = new(@"""[^""\r\n]*""", O, Timeout);
    private static readonly Regex PercentEscape = new(@"%[0-9A-Fa-f]{2}", O, Timeout);

    /// <summary>Scrubs one free text value. Never throws; never returns the input unchanged when it matches a deny pattern; never returns text containing CR, LF or other control characters.</summary>
    public static string RedactText(string? text) => RedactText(text, TimeProvider.System);

    /// <summary>PR 783 review Low (1): one redacted line for a startup failure (exception type plus the redacted message, never the stack trace or inner exceptions), for a top-level catch that must not let the runtime print the raw exception.</summary>
    public static string DescribeFailure(Exception ex)
    {
        string message;
        try { message = RedactText(ex.Message); } catch (Exception) { message = Unsafe; }
        return "Startup failed: " + ex.GetType().Name + ": " + message;
    }

    /// <summary>As <see cref="RedactText(string?)"/> with an injectable clock for the total budget (tests).</summary>
    public static string RedactText(string? text, TimeProvider clock)
    {
        if (string.IsNullOrEmpty(text)) return "";
        try
        {
            var started = clock.GetTimestamp();
            void Budget() { if (clock.GetElapsedTime(started) > TotalBudget) throw new RegexMatchTimeoutException(); }
            var s = text.Length > MaxTextLength ? text[..MaxTextLength] + "...[TRUNCATED]" : text;
            s = StripFormatChars(s);
            s = Decode(s);
            s = FoldSeparators(s);   // after Decode, so percent-encoded look-alikes are folded too (review L-2)
            Budget();
            s = Harden(s, Budget);   // S1 revision (TR-4.6-REDACTOR-LIMITS): split, look-alike, JSON-escaped and base64-wrapped key names
            Budget();
            s = Pem.Replace(s, Redacted);
            s = OtpAuth.Replace(s, Redacted);
            Budget();
            s = UrlUserInfo.Replace(s, Redacted + "@");
            s = HasmTokens.Replace(s, Redacted);
            Budget();
            s = Jwt.Replace(s, Redacted);
            s = HeaderLine.Replace(s, m => m.Value[..m.Value.IndexOf(':')] + ": " + Redacted);
            Budget();
            s = AuthScheme.Replace(s, m => m.Value.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries)[0] + " " + Redacted);
            s = QuotedPrincipal.Replace(s, m => m.Value.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries)[0] + " " + Redacted);
            Budget();
            s = PgPass.Replace(s, m => m.Groups["pre"].Value + Redacted);
            s = KeyValue.Replace(s, m => m.Groups["q"].Value + m.Groups["name"].Value + m.Groups["q"].Value + "=" + Redacted);
            s = PgKeyDetail.Replace(s, m => "Key (" + m.Groups["c"].Value + ")=(" + Redacted + ")");   // PostgreSQL "DETAIL: Key (email)=(value) already exists": the value is row data
            Budget();
            s = TokenBlob.Replace(s, m => LooksLikeSecret(m.Value) && !Guid.TryParseExact(m.Value, "D", out _) ? Redacted : m.Value);
            Budget();
            s = HexBlob.Replace(s, Redacted);
            return Neutralise(s);
        }
        catch (RegexMatchTimeoutException) { return Unsafe; }
        catch (Exception) { return Unsafe; }
    }

    private static readonly Regex PgKeyDetail = new(@"\bKey \((?<c>[^)\r\n]{0,200})\)=\((?<v>[^)\r\n]{0,500})\)", O, Timeout);
    // A run of line breaks (CR, LF, VT, FF, NEL, LS, PS, and the JSON/C escapes \n and \r written as text) with the spaces and tabs around them; whitespace-only lines inside
    // the run belong to it (review N-1 of LW-47), so a blank line between two fragments of a split name does not hide it. Used only to find split key names.
    private static readonly Regex LineBreakRun = new(@"[ \t]*(?:(?:[\r\n\v\f\u0085\u2028\u2029]|\\+[nr])[ \t]*)+", O, Timeout);
    private static readonly char[] BreakChars = ['\r', '\n', '\v', '\f', '\u0085', '\u2028', '\u2029'];
    private static readonly Regex UnicodeEscape = new(@"\\+u([0-9a-fA-F]{4})|\\+x([0-9a-fA-F]{2})", O, Timeout);
    private static readonly Regex Base64Run = new(@"(?<![A-Za-z0-9+/_\-])[A-Za-z0-9+/_\-]{16,}={0,2}(?![A-Za-z0-9+/_\-])", O, Timeout);

    // Look-alike letters (Cyrillic and Greek) that render like Latin letters; NFKC already folds fullwidth and mathematical alphanumerics.
    private static readonly Dictionary<char, char> LookAlikes = BuildLookAlikes();
    private static Dictionary<char, char> BuildLookAlikes()
    {
        const string from = "асеорхуіјѕԁһԛԝкАВЕКМНОРСТХІЈЅΑΒΕΖΗΙΚΜΝΟΡΤΥΧαεικνορτυχıѕ";
        const string to   = "aceopxyijsdhqwkABEKMHOPCTXIJSABEZHIKMNOPTYXaeiknoptyxis";
        var d = new Dictionary<char, char>();
        for (var i = 0; i < from.Length && i < to.Length; i++) d[from[i]] = to[i];
        return d;
    }

    private static int Count(Regex r, string s) { var n = 0; for (var m = r.Match(s); m.Success; m = m.NextMatch()) n++; return n; }

    /// <summary>
    /// Detection-driven hardening. The escape and look-alike steps build an alternative VIEW of the text (JSON/hex escapes decoded, look-alikes folded; line breaks KEPT) and adopt it only when it exposes MORE
    /// sensitive name/value pairs than the text as given (an unquoted value runs to the end of its line, so within one line an earlier pair cannot hide a later one). Key names split over line breaks are found
    /// per line break, independent of any earlier value (review M-1 of LW-47): a break is removed only when a sensitive name starts before it and that pair's separator lies after it. Text without
    /// such a break is not altered; a break IS removed (safe-direction over-redaction, documented in docs/PHASE-4.6.md) when an ordinary word before it and a name/value after it happen to form a sensitive name,
    /// e.g. "user logged in\nkey: rotated" ("inkey: rotated" is redacted). Base64 runs that decode to a credential pair are replaced whole.
    /// </summary>
    private static string Harden(string s, Action budget)
    {
        var baseCount = -1;
        int Base() => baseCount < 0 ? baseCount = Count(KeyValue, s) : baseCount;
        void Adopt(string variant)
        {
            if (variant == s) return;
            budget();
            var c = Count(KeyValue, variant);
            if (c > Base()) { s = variant; baseCount = c; }
        }
        // The views are CUMULATIVE (a name made of escaped look-alikes needs both steps), each tried for adoption; a split over line breaks is then searched in the most decoded view as well.
        var w = s;
        if (w.Contains("\\u", StringComparison.Ordinal) || w.Contains("\\x", StringComparison.Ordinal))
        {
            for (var i = 0; i < 2 && UnicodeEscape.IsMatch(w); i++)   // one level of escaping, plus one for double-escaped text
                w = UnicodeEscape.Replace(w, m => ((char)Convert.ToInt32(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value, 16)).ToString());
            Adopt(w);
        }
        var nonAscii = false;
        foreach (var c in w) if (c > 127) { nonAscii = true; break; }
        if (nonAscii)
        {
            string f;
            try { f = w.Normalize(NormalizationForm.FormKC); } catch (ArgumentException) { f = w; }
            var sb = new StringBuilder(f.Length);
            foreach (var c in f) sb.Append(LookAlikes.TryGetValue(c, out var l) ? l : c);
            w = sb.ToString();
            Adopt(w);
        }
        if (s.IndexOfAny(BreakChars) >= 0 || s.Contains('\\') || w.IndexOfAny(BreakChars) >= 0 || w.Contains('\\'))
        {
            budget();
            var joinedView = w == s ? s : JoinSplitNames(w, budget);
            s = joinedView != w ? joinedView : JoinSplitNames(s, budget);
        }
        budget();
        s = Base64Run.Replace(s, m => DecodesToCredential(m.Value) ? Redacted : m.Value);
        return s;
    }

    // Characters a key name (optionally quoted) can consist of; a fragment made only of these can be part of a name split over several lines.
    private static readonly Regex TrailingNameRun = new(@"[\w.\-""']{1,128}$", O, Timeout);
    private static readonly Regex WholeNameRun = new(@"^[\w.\-""']+$", O, Timeout);
    private const int MaxSplitCarry = 128;   // a sensitive name is at most 40 + longest word + 40 characters plus quotes
    private const int MaxSplitHead = 256;    // enough of the next line for the rest of a name and its separator

    /// <summary>
    /// True when a sensitive pair whose NAME starts in <paramref name="tail"/> (the name characters just before a line break) has its separator in <paramref name="head"/> (the text after the break):
    /// the break splits a key name. <paramref name="nameStart"/> is the position of that name in <paramref name="tail"/>. Earlier values cannot hide the name because <paramref name="tail"/> holds name characters only.
    /// </summary>
    private static bool CrossesBreak(string tail, string head, out int nameStart) => CrossesBreak(tail, head, out nameStart, out _);

    private static bool CrossesBreak(string tail, string head, out int nameStart, out bool quoted)
    {
        nameStart = -1; quoted = false;
        if (tail.Length == 0 || head.Length == 0) return false;
        if (head.Length > MaxSplitHead) head = head[..MaxSplitHead];
        if (head.IndexOfAny([':', '=']) < 0) return false;   // no separator after the break: nothing to join
        var window = tail + head;
        for (var m = KeyValue.Match(window); m.Success && m.Index < tail.Length; m = m.NextMatch())
        {
            var name = m.Groups["name"];
            if (name.Index < tail.Length && m.Groups["v"].Index > tail.Length) { nameStart = name.Index; quoted = m.Groups["q"].Length > 0; return true; }
        }
        return false;
    }

    private static readonly Regex AlnumRun = new(@"[A-Za-z0-9]{16,}", O, Timeout);

    /// <summary>
    /// Review P-1: names are short word fragments, so a carried tail never includes a token-like run (16+ letters/digits that are all hex or mix letters and digits, or 24+ with
    /// upper and lower case, as hex digests, JWT parts and base64 are). Returns the start of the plausible name part of <paramref name="carry"/> (after the last such run).
    /// Without this, "id &lt;40 hex&gt;\ntoken: 1" would fold the hex value INTO the name "&lt;hex&gt;token" and print it.
    /// </summary>
    private static int PlausibleNameStart(string carry)
    {
        var start = 0;
        for (var m = AlnumRun.Match(carry); m.Success; m = m.NextMatch())
        {
            var r = m.Value;
            bool hex = true, digit = false, letter = false, upper = false, lower = false;
            foreach (var c in r)
            {
                if (!char.IsAsciiHexDigit(c)) hex = false;
                if (char.IsAsciiDigit(c)) digit = true; else letter = true;
                if (char.IsAsciiLetterUpper(c)) upper = true; else if (char.IsAsciiLetterLower(c)) lower = true;
            }
            if (!(hex || (digit && letter) || (r.Length >= 24 && upper && lower))) continue;
            // LW-47 Q-1: a run that itself spells a sensitive word is a real name fragment ("oauth2clientpass", "PrimaryDatabase1Pass"), not a token: keep it so its split is found (hex runs cannot spell one).
            if (SensitiveName.IsMatch(r)) continue;
            start = m.Index + m.Length;
        }
        return start;
    }

    /// <summary>Removes exactly the line breaks that split a sensitive key name (see <see cref="CrossesBreak"/>), including every break inside a name split over more than two lines; other breaks stay.</summary>
    private static string JoinSplitNames(string s, Action budget)
    {
        var breaks = LineBreakRun.Matches(s);
        if (breaks.Count == 0) return s;
        var marked = new bool[breaks.Count];
        var any = false;
        var carry = "";
        var carryBreaks = new List<(int Break, int Position)>();
        var segStart = 0;
        for (var i = 0; i < breaks.Count; i++)
        {
            if ((i & 63) == 63) budget();
            var seg = s[segStart..breaks[i].Index];
            if (string.IsNullOrWhiteSpace(seg)) { }                           // nothing between two breaks: the name (if any) continues (N-1)
            else if (WholeNameRun.IsMatch(seg)) carry += seg;                  // a pure name fragment continues the name of the previous line
            else { var t = TrailingNameRun.Match(seg); carry = t.Success ? t.Value : ""; carryBreaks.Clear(); }
            var cut = Math.Max(carry.Length - MaxSplitCarry, PlausibleNameStart(carry));
            if (cut > 0)
            {
                carry = carry[cut..];
                carryBreaks = carryBreaks.Where(b => b.Position - cut > 0).Select(b => (b.Break, b.Position - cut)).ToList();
            }
            var nextStart = breaks[i].Index + breaks[i].Length;
            var nextEnd = i + 1 < breaks.Count ? breaks[i + 1].Index : s.Length;
            if (CrossesBreak(carry, s[nextStart..nextEnd], out var nameStart, out var quoted))
            {
                var join = carryBreaks.Where(b => b.Position > nameStart).Select(b => b.Break).Append(i).ToList();
                // Review P-2: a written \n or \r (no real line break) splits a name only inside a quoted (JSON-like) key; elsewhere it is far more likely a path (C:\data\new_file).
                if (quoted || join.All(b => breaks[b].Value.IndexOfAny(BreakChars) >= 0))
                {
                    foreach (var b in join) marked[b] = true;
                    any = true;
                }
            }
            carryBreaks.Add((i, carry.Length));
            segStart = nextStart;
        }
        if (!any) return s;
        var sb = new StringBuilder(s.Length);
        var at = 0;
        for (var i = 0; i < breaks.Count; i++)
        {
            if (!marked[i]) continue;
            sb.Append(s, at, breaks[i].Index - at);
            at = breaks[i].Index + breaks[i].Length;
        }
        sb.Append(s, at, s.Length - at);
        return sb.ToString();
    }

    /// <summary>True when two CONSECUTIVE lines joined (as a split key name would be) expose a sensitive pair that neither line shows alone. Used by the bundle writer, which scans line by line. Never throws (a timeout counts as "yes": the caller then redacts the joined text).</summary>
    internal static bool JoinedLinesExposePair(string first, string second)
    {
        if (first.Length == 0 || second.Length == 0 || first.Length + second.Length > 8192) return false;
        try
        {
            // M-1: the name is searched in the trailing name characters of the first line only, so an earlier value on that line cannot swallow it.
            var tail = TrailingNameRun.Match(first);
            var t = tail.Success ? tail.Value[PlausibleNameStart(tail.Value)..] : "";
            return (t.Length > 0 && CrossesBreak(t, second, out _))
                || Count(KeyValue, first + second) > Count(KeyValue, first) + Count(KeyValue, second);
        }
        catch (RegexMatchTimeoutException) { return true; }
        catch (Exception) { return true; }
    }

    private static bool DecodesToCredential(string run)
    {
        try
        {
            var b = run.TrimEnd('=').Replace('-', '+').Replace('_', '/');
            b = b.PadRight((b.Length + 3) / 4 * 4, '=');
            var buf = new byte[b.Length / 4 * 3];
            if (!Convert.TryFromBase64String(b, buf, out var n) || n < 8) return false;
            var text = new UTF8Encoding(false, true).GetString(buf, 0, n);
            foreach (var ch in text) if (char.IsControl(ch) && ch is not ('\t' or '\r' or '\n')) return false;
            return KeyValue.IsMatch(text);
        }
        catch (Exception ex) when (ex is not RegexMatchTimeoutException) { return false; }
    }

    /// <summary>Percent-encoded text is decoded once (so an encoded secret is matched by the same patterns) and the decoded form is what is scanned and kept; invalid sequences keep the original.</summary>
    private static string FoldSeparators(string s) =>
        s.Replace('\uFF1A', ':').Replace('\uFE55', ':').Replace('\u2236', ':').Replace('\uA789', ':').Replace('\uFE13', ':').Replace('\u02D0', ':')
         .Replace('\uFF1D', '=').Replace('\uFE66', '=');   // fullwidth/small/ratio colon look-alikes and equals signs must not hide a separator

    private static string Decode(string s)
    {
        // Up to five rounds, so multiple percent-encoding is matched by the same patterns.
        for (var i = 0; i < 5 && PercentEscape.IsMatch(s); i++)
        {
            try { var d = Uri.UnescapeDataString(s); if (d == s) break; s = d; } catch (Exception) { break; }
        }
        return s;
    }

    /// <summary>Removes Unicode format characters (zero-width space/joiner, BOM, soft hyphen, bidi marks) so they cannot split a key name and defeat a pattern.</summary>
    internal static string StripFormatChars(string s)
    {
        var any = false;
        foreach (var c in s) if (char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format) { any = true; break; }
        return any ? new string(s.Where(c => char.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.Format).ToArray()) : s;
    }

    private static bool LooksLikeSecret(string v)
    {
        var digit = false; var letter = false;
        foreach (var c in v) { if (char.IsAsciiDigit(c)) digit = true; else if (char.IsAsciiLetter(c)) letter = true; }
        return digit && letter;
    }

    /// <summary>Log forging defence: CR and LF become the visible escapes, every other control or line-separator character becomes '?'.</summary>
    public static string Neutralise(string s)
    {
        StringBuilder? sb = null;
        for (var i = 0; i < s.Length; i++)
        {
            var c = s[i];
            string? rep = c switch { '\r' => "\\r", '\n' => "\\n", (char)0x85 or (char)0x2028 or (char)0x2029 => "?", _ when char.IsControl(c) => "?", _ => null };
            if (rep is not null) { sb ??= new StringBuilder(s, 0, i, s.Length + 16); sb.Append(rep); }
            else sb?.Append(c);
        }
        return sb?.ToString() ?? s;
    }

    /// <summary>Text that may carry SQL or model-validation echoes: string literals and double-quoted values are removed first (they hold attempted values), then the normal scan applies.</summary>
    public static string RedactSqlOrValidationText(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        try
        {
            var s = text.Length > MaxTextLength ? text[..MaxTextLength] : text;
            s = SqlLiteral.Replace(s, "'" + Redacted + "'");
            s = DoubleQuoted.Replace(s, "\"" + Redacted + "\"");
            return RedactText(s);
        }
        catch (Exception) { return Unsafe; }
    }

    /// <summary>Exception rendering: type name plus redacted message; SQL-looking messages and database exceptions also lose their literals. The stack trace is never included here (callers needing it pass it through <see cref="RedactText"/>).</summary>
    public static string RedactException(Exception? ex)
    {
        if (ex is null) return "";
        try
        {
            var msg = ex.Message ?? "";
            var body = RedactSqlOrValidationText(msg); // quoted attempted values are removed for every exception (validation and driver errors echo them)
            return Neutralise(ex.GetType().Name) + ": " + body;
        }
        catch (Exception) { return Unsafe; }
    }

    public static bool IsSensitiveName(string? name)
    {
        if (string.IsNullOrEmpty(name)) return true; // an unnamed value is treated as sensitive
        try { return SensitiveName.IsMatch(StripFormatChars(name)); } catch (Exception) { return true; }
    }

    /// <summary>Headers: a sensitive header name hides the whole value; other values are scanned. Result keys are neutralised names.</summary>
    public static IReadOnlyDictionary<string, string> RedactHeaders(IEnumerable<KeyValuePair<string, IEnumerable<string>>>? headers)
    {
        var r = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (headers is null) return r;
        foreach (var h in headers) r[Neutralise(h.Key ?? "")] = IsSensitiveName(h.Key) ? Redacted : RedactText(string.Join(",", h.Value ?? []));
        return r;
    }

    /// <summary>Query string (with or without the leading '?'): a sensitive parameter name hides its value; other values are scanned. Parameters are kept in order; an unparsable pair is dropped.</summary>
    public static string RedactQuery(string? query)
    {
        if (string.IsNullOrEmpty(query)) return "";
        try
        {
            var q = query.Length > MaxTextLength ? query[..MaxTextLength] : query;
            var lead = q.StartsWith('?') ? "?" : "";
            var outp = new List<string>();
            foreach (var pair in q.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                var i = pair.IndexOf('=');
                var rawName = i < 0 ? pair : pair[..i];
                string name;
                try { name = Uri.UnescapeDataString(rawName.Replace('+', ' ')); } catch (Exception) { continue; }
                var value = i < 0 ? "" : pair[(i + 1)..];
                string decoded;
                try { decoded = Uri.UnescapeDataString(value.Replace('+', ' ')); } catch (Exception) { decoded = value; }
                var nameSafe = RedactText(name); // a secret-looking NAME (for example a bare token) is scanned too
                if (nameSafe != name) { outp.Add(Redacted + "=" + Redacted); continue; }
                if (IsSensitiveName(name)) { outp.Add(Neutralise(Uri.EscapeDataString(name)) + "=" + Redacted); continue; }
                outp.Add(Neutralise(Uri.EscapeDataString(name)) + "=" + (Uri.EscapeDataString(RedactText(decoded)).Replace("%5BREDACTED%5D", Redacted)));
            }
            return lead + string.Join("&", outp);
        }
        catch (Exception) { return Unsafe; }
    }

    /// <summary>JSON (also nested): property names that are sensitive hide their value whatever its type; string values are scanned; depth and size are bounded. Invalid or oversized JSON falls back to scanning the raw text.</summary>
    public static string RedactJson(string? json)
    {
        if (string.IsNullOrEmpty(json)) return "";
        if (json.Length > MaxJsonLength) return RedactText(json);
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = MaxJsonDepth });
            using var ms = new MemoryStream();
            using (var w = new Utf8JsonWriter(ms, new JsonWriterOptions { Indented = false }))
                WriteRedacted(doc.RootElement, w, 0);
            return Encoding.UTF8.GetString(ms.ToArray());
        }
        catch (JsonException) { return RedactText(json); }
        catch (Exception) { return Unsafe; }
    }

    private static void WriteRedacted(JsonElement e, Utf8JsonWriter w, int depth)
    {
        if (depth > MaxJsonDepth) { w.WriteStringValue(Unsafe); return; }
        switch (e.ValueKind)
        {
            case JsonValueKind.Object:
                w.WriteStartObject();
                foreach (var p in e.EnumerateObject())
                {
                    w.WritePropertyName(RedactText(p.Name));
                    if (IsSensitiveName(p.Name)) w.WriteStringValue(Redacted); else WriteRedacted(p.Value, w, depth + 1);
                }
                w.WriteEndObject(); break;
            case JsonValueKind.Array:
                w.WriteStartArray();
                foreach (var i in e.EnumerateArray()) WriteRedacted(i, w, depth + 1);
                w.WriteEndArray(); break;
            case JsonValueKind.String: w.WriteStringValue(RedactText(e.GetString())); break;
            case JsonValueKind.Number: case JsonValueKind.True: case JsonValueKind.False: case JsonValueKind.Null: e.WriteTo(w); break;
            default: w.WriteStringValue(Unsafe); break;
        }
    }
}

/// <summary>
/// Allow-list for structured log/health/bundle fields. A field name is loggable only if it was registered here; a name that itself looks sensitive cannot be registered (construction throws), so the allow-list cannot be used to leak a credential field.
/// Values: strings are scanned and truncated; numbers, booleans, Guid, DateTimeOffset, DateTime pass formatted invariantly; every other type is dropped (fail closed).
/// </summary>
public sealed class FieldAllowList
{
    private readonly HashSet<string> names;

    public FieldAllowList(IEnumerable<string> allowedNames)
    {
        names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var n in allowedNames)
        {
            if (string.IsNullOrWhiteSpace(n) || n.Length > 64 || !n.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '.' or '-')) throw new ArgumentException("Invalid loggable field name.", nameof(allowedNames));
            if (LogRedactor.IsSensitiveName(n)) throw new ArgumentException("A sensitive-looking field name cannot be allow-listed.", nameof(allowedNames));
            names.Add(n);
        }
    }

    /// <summary>Returns only the allow-listed fields with scrubbed values; everything else is dropped. The result is a new dictionary (the input is never mutated and never logged raw).</summary>
    public IReadOnlyDictionary<string, string> Apply(IEnumerable<KeyValuePair<string, object?>>? fields)
    {
        var r = new Dictionary<string, string>(StringComparer.Ordinal);
        if (fields is null) return r;
        foreach (var f in fields)
        {
            if (f.Key is null || !names.Contains(f.Key)) continue;
            var v = Format(f.Value);
            if (v is not null) r[f.Key] = v;
        }
        return r;
    }

    private static string? Format(object? v) => v switch
    {
        null => "",
        string s => Cut(LogRedactor.RedactText(s)),
        bool b => b ? "true" : "false",
        Guid g => g.ToString("D"),
        DateTimeOffset d => d.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
        DateTime d => d.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
        int or long or short or byte or uint or ulong or ushort or decimal or double or float => Convert.ToString(v, CultureInfo.InvariantCulture),
        _ => null
    };

    private static string Cut(string s) => s.Length > LogRedactor.MaxFieldValueLength ? s[..LogRedactor.MaxFieldValueLength] + "...[TRUNCATED]" : s;
}
