using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Hasm.Infrastructure.PrintTemplates;

/// <summary>
/// Phase 3.26: the safe template body model, validator and renderer. PURE (no I/O, no clock, no network, no reflection, no script engine): a template body is DATA in a closed vocabulary, never code.
/// Body (JSON object): <c>{"v":1,"nodes":[ node, ... ]}</c> where a node is
/// <c>{"t":"text","text":"Invoice {{doc.number}}"}</c>, <c>{"t":"el","tag":"p","attrs":{"class":"a b","dir":"rtl"},"nodes":[...]}</c> or <c>{"t":"each","over":"lines","nodes":[...]}</c>.
/// Placeholders are <c>{{path}}</c> only (no expressions, no filters, no helpers); every path must be in the allow-listed <see cref="PrintDataDictionary"/> of the document type. Everything not listed here is refused.
/// </summary>
public sealed record PrintTemplateLimits(int MaxBodyChars = PrintTemplateService.MaxBodyChars, int MaxDepth = 16, int MaxNodes = 5000, int MaxTextChars = 20_000, int MaxEachDepth = 2, int MaxRepeatItems = 2000, int MaxOutputChars = 2_000_000)
{
    public bool IsValid => MaxBodyChars is >= 2 and <= PrintTemplateService.MaxBodyChars && MaxDepth is >= 1 and <= 64 && MaxNodes is >= 1 and <= 100_000 && MaxTextChars is >= 1 and <= 100_000 && MaxEachDepth is >= 0 and <= 4 && MaxRepeatItems is >= 1 and <= 100_000 && MaxOutputChars is >= 1 and <= 20_000_000;
}

/// <summary>The allow-listed data dictionary of ONE document type: scalar paths (<c>doc.number</c>) and lists (<c>lines</c> with their item fields, referenced inside the list as <c>item.field</c>). There is no preset: an empty dictionary refuses every placeholder.</summary>
public sealed class PrintDataDictionary
{
    private static readonly Regex PathPattern = new("^[a-z][a-z0-9_]{0,39}(\\.[a-z][a-z0-9_]{0,39}){0,3}$", RegexOptions.Compiled | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
    public static PrintDataDictionary Empty { get; } = new([], new Dictionary<string, IReadOnlySet<string>>());
    public IReadOnlySet<string> Scalars { get; }
    public IReadOnlyDictionary<string, IReadOnlySet<string>> Lists { get; }

    public PrintDataDictionary(IEnumerable<string> scalars, IReadOnlyDictionary<string, IReadOnlySet<string>> lists)
    {
        Scalars = scalars.ToHashSet(StringComparer.Ordinal);
        Lists = lists.ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal);
        if (!Scalars.All(IsPath) || !Lists.Keys.All(IsPath) || Lists.Values.SelectMany(v => v).Any(f => !Regex.IsMatch(f, "^[a-z][a-z0-9_]{0,39}$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1))))
            throw new ArgumentException("A dictionary path is malformed.");
    }

    public static bool IsPath(string s) { try { return PathPattern.IsMatch(s); } catch (RegexMatchTimeoutException) { return false; } }
}

public sealed record PrintTemplateIssue(string Code, string Where);

public static class PrintTemplateVocabulary
{
    /// <summary>Layout only. No script, style, link, img, a, iframe, object, embed, form, input, svg, math, meta, base: nothing that can run code or fetch a resource.</summary>
    public static readonly IReadOnlySet<string> Tags = new HashSet<string>(StringComparer.Ordinal) { "div", "span", "p", "h1", "h2", "h3", "strong", "em", "br", "hr", "table", "thead", "tbody", "tr", "th", "td", "ul", "ol", "li" };
    public static readonly IReadOnlySet<string> VoidTags = new HashSet<string>(StringComparer.Ordinal) { "br", "hr" };
    public static readonly IReadOnlySet<string> Attributes = new HashSet<string>(StringComparer.Ordinal) { "class", "dir", "colspan", "rowspan", "align" };
    internal static readonly Regex ClassValue = new("^[A-Za-z0-9 _-]{0,100}$", RegexOptions.Compiled | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
    internal static readonly Regex Placeholder = new("\\{\\{([^{}]*)\\}\\}", RegexOptions.Compiled | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
}

public static class PrintTemplateValidator
{
    /// <summary>All issues (empty = valid). Never throws on hostile input: malformed, oversized, over-deep or ambiguous (duplicate keys) bodies are reported, not processed further.</summary>
    public static IReadOnlyList<PrintTemplateIssue> Validate(string? body, PrintDataDictionary dictionary, PrintTemplateLimits? limits = null)
    {
        limits ??= new PrintTemplateLimits();
        var issues = new List<PrintTemplateIssue>();
        if (!limits.IsValid) return [new("limits_invalid", "")];
        if (string.IsNullOrEmpty(body)) return [new("body_empty", "")];
        if (body.Length > limits.MaxBodyChars) return [new("body_too_large", "")];
        JsonDocument doc;
        try { doc = JsonDocument.Parse(body, new JsonDocumentOptions { MaxDepth = Math.Min(64, limits.MaxDepth * 2 + 4), AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow }); }
        catch (JsonException) { return [new("body_not_json", "")]; }
        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return [new("body_not_object", "")];
            var nodes = 0;
            if (!Keys(root, ["v", "nodes"], "$", issues)) return issues;
            if (!root.TryGetProperty("v", out var v) || v.ValueKind != JsonValueKind.Number || !v.TryGetInt32(out var ver) || ver != 1) issues.Add(new("version_unsupported", "$.v"));
            if (!root.TryGetProperty("nodes", out var arr) || arr.ValueKind != JsonValueKind.Array) { issues.Add(new("nodes_missing", "$.nodes")); return issues; }
            Walk(arr, "$.nodes", 1, 0, null, dictionary, limits, issues, ref nodes);
        }
        return issues;
    }

    private static bool Keys(JsonElement obj, string[] allowed, string where, List<PrintTemplateIssue> issues)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in obj.EnumerateObject())
        {
            if (!seen.Add(p.Name)) { issues.Add(new("duplicate_key", where + "." + p.Name)); return false; }   // ambiguous: parsers disagree on which value wins
            if (!allowed.Contains(p.Name)) issues.Add(new("unknown_key", where + "." + p.Name));
        }
        return true;
    }

    private static void Walk(JsonElement arr, string where, int depth, int eachDepth, string? listName, PrintDataDictionary dict, PrintTemplateLimits lim, List<PrintTemplateIssue> issues, ref int nodes)
    {
        if (depth > lim.MaxDepth) { issues.Add(new("depth_exceeded", where)); return; }
        var i = 0;
        foreach (var n in arr.EnumerateArray())
        {
            var at = $"{where}[{i++}]";
            if (++nodes > lim.MaxNodes) { issues.Add(new("too_many_nodes", at)); return; }
            if (n.ValueKind != JsonValueKind.Object) { issues.Add(new("node_not_object", at)); continue; }
            if (!n.TryGetProperty("t", out var t) || t.ValueKind != JsonValueKind.String) { issues.Add(new("node_type_missing", at)); continue; }
            switch (t.GetString())
            {
                case "text":
                    if (!Keys(n, ["t", "text"], at, issues)) return;
                    if (!n.TryGetProperty("text", out var tx) || tx.ValueKind != JsonValueKind.String) { issues.Add(new("text_missing", at)); break; }
                    CheckText(tx.GetString()!, at, listName, dict, lim, issues);
                    break;
                case "el":
                    if (!Keys(n, ["t", "tag", "attrs", "nodes"], at, issues)) return;
                    if (!n.TryGetProperty("tag", out var tag) || tag.ValueKind != JsonValueKind.String || !PrintTemplateVocabulary.Tags.Contains(tag.GetString()!)) { issues.Add(new("tag_not_allowed", at + ".tag")); break; }
                    if (n.TryGetProperty("attrs", out var attrs)) CheckAttrs(attrs, at + ".attrs", issues);
                    if (n.TryGetProperty("nodes", out var kids))
                    {
                        if (kids.ValueKind != JsonValueKind.Array) { issues.Add(new("nodes_not_array", at + ".nodes")); break; }
                        if (PrintTemplateVocabulary.VoidTags.Contains(tag.GetString()!) && kids.GetArrayLength() > 0) issues.Add(new("void_tag_has_children", at));
                        Walk(kids, at + ".nodes", depth + 1, eachDepth, listName, dict, lim, issues, ref nodes);
                    }
                    break;
                case "each":
                    if (!Keys(n, ["t", "over", "nodes"], at, issues)) return;
                    if (eachDepth >= lim.MaxEachDepth) { issues.Add(new("each_too_deep", at)); break; }
                    if (listName is not null) { issues.Add(new("nested_each_not_supported", at)); break; }   // item scope is one level: no nested iteration
                    if (!n.TryGetProperty("over", out var over) || over.ValueKind != JsonValueKind.String || !dict.Lists.ContainsKey(over.GetString()!)) { issues.Add(new("list_not_allowed", at + ".over")); break; }
                    if (!n.TryGetProperty("nodes", out var body) || body.ValueKind != JsonValueKind.Array) { issues.Add(new("nodes_missing", at + ".nodes")); break; }
                    Walk(body, at + ".nodes", depth + 1, eachDepth + 1, over.GetString(), dict, lim, issues, ref nodes);
                    break;
                default:
                    issues.Add(new("node_type_unknown", at));
                    break;
            }
        }
    }

    private static void CheckAttrs(JsonElement attrs, string where, List<PrintTemplateIssue> issues)
    {
        if (attrs.ValueKind != JsonValueKind.Object) { issues.Add(new("attrs_not_object", where)); return; }
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var a in attrs.EnumerateObject())
        {
            if (!seen.Add(a.Name)) { issues.Add(new("duplicate_key", where + "." + a.Name)); return; }
            if (!PrintTemplateVocabulary.Attributes.Contains(a.Name)) { issues.Add(new("attribute_not_allowed", where + "." + a.Name)); continue; }   // no on*, style, href, src, srcset, xlink, id, name, ...
            if (a.Value.ValueKind != JsonValueKind.String) { issues.Add(new("attribute_value_invalid", where + "." + a.Name)); continue; }
            var val = a.Value.GetString()!;
            var ok = a.Name switch
            {
                "class" => SafeMatch(PrintTemplateVocabulary.ClassValue, val),
                "dir" => val is "ltr" or "rtl",
                "colspan" or "rowspan" => val.Length is >= 1 and <= 2 && val.All(char.IsAsciiDigit) && val[0] != '0',
                "align" => val is "left" or "right" or "center",
                _ => false,
            };
            if (!ok) issues.Add(new("attribute_value_invalid", where + "." + a.Name));
        }
    }

    private static bool SafeMatch(Regex r, string s) { try { return r.IsMatch(s); } catch (RegexMatchTimeoutException) { return false; } }

    private static void CheckText(string text, string at, string? listName, PrintDataDictionary dict, PrintTemplateLimits lim, List<PrintTemplateIssue> issues)
    {
        if (text.Length > lim.MaxTextChars) { issues.Add(new("text_too_long", at)); return; }
        foreach (var c in text) if (char.IsControl(c) && c is not ('\n' or '\t')) { issues.Add(new("control_character", at)); return; }
        List<string> paths; string rest;
        try
        {
            paths = PrintTemplateVocabulary.Placeholder.Matches(text).Select(m => m.Groups[1].Value.Trim()).ToList();   // the collection is lazy: enumerate inside the try so a regex timeout is caught
            rest = PrintTemplateVocabulary.Placeholder.Replace(text, string.Empty);
        }
        catch (RegexMatchTimeoutException) { issues.Add(new("text_unprocessable", at)); return; }
        foreach (var path in paths)
            if (!ResolvesInDictionary(path, listName, dict)) issues.Add(new("placeholder_not_allowed", at));
        // every brace left after removing the valid {{...}} pairs is an unbalanced or nested placeholder
        if (rest.Contains('{') || rest.Contains('}')) issues.Add(new("placeholder_malformed", at));
    }

    internal static bool ResolvesInDictionary(string path, string? listName, PrintDataDictionary dict)
    {
        if (!PrintDataDictionary.IsPath(path)) return false;
        if (path.StartsWith("item.", StringComparison.Ordinal)) return listName is not null && dict.Lists.TryGetValue(listName, out var f) && f.Contains(path[5..]);
        return dict.Scalars.Contains(path);
    }
}

public sealed record PrintRenderData(IReadOnlyDictionary<string, string?> Scalars, IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyDictionary<string, string?>>> Lists);

public sealed record PrintRenderResult(bool IsOk, string? Output, string? Error);

public static class PrintTemplateRenderer
{
    /// <summary>Renders HTML. Text and every placeholder value are HTML-encoded (including quotes); tags and attributes come only from the allow-list; no value ever reaches a tag, attribute name or attribute value. Re-validates the body first. A missing value is an ERROR (a printed document never silently shows a blank); an explicit null is an empty string.</summary>
    public static PrintRenderResult RenderHtml(string body, PrintDataDictionary dictionary, PrintRenderData data, PrintTemplateLimits? limits = null) => Render(body, dictionary, data, limits, html: true);

    /// <summary>Renders plain text (block elements become line breaks, cells tab separated). Values are cleaned of control characters; nothing is encoded because nothing is interpreted.</summary>
    public static PrintRenderResult RenderText(string body, PrintDataDictionary dictionary, PrintRenderData data, PrintTemplateLimits? limits = null) => Render(body, dictionary, data, limits, html: false);

    private static PrintRenderResult Render(string body, PrintDataDictionary dict, PrintRenderData data, PrintTemplateLimits? limits, bool html)
    {
        limits ??= new PrintTemplateLimits();
        if (dict is null || data is null) return new(false, null, "render_input_invalid");
        var issues = PrintTemplateValidator.Validate(body, dict, limits);
        if (issues.Count > 0) return new(false, null, "template_invalid:" + issues[0].Code);
        var sb = new StringBuilder();
        using var doc = JsonDocument.Parse(body);
        try
        {
            var ctx = new Ctx(dict, data, limits, html, sb);
            EmitNodes(doc.RootElement.GetProperty("nodes"), ctx, null, null);
        }
        catch (RenderStop s) { return new(false, null, s.Code); }
        return new(true, sb.ToString(), null);
    }

    private sealed class RenderStop(string code) : Exception(code) { public string Code { get; } = code; }
    private sealed record Ctx(PrintDataDictionary Dict, PrintRenderData Data, PrintTemplateLimits Lim, bool Html, StringBuilder Sb)
    {
        public int Items;
        public void Append(string s) { if (Sb.Length + s.Length > Lim.MaxOutputChars) throw new RenderStop("output_too_large"); Sb.Append(s); }
    }

    private static void EmitNodes(JsonElement nodes, Ctx c, string? listName, IReadOnlyDictionary<string, string?>? item)
    {
        foreach (var n in nodes.EnumerateArray())
        {
            switch (n.GetProperty("t").GetString())
            {
                case "text": c.Append(ExpandText(n.GetProperty("text").GetString()!, c, listName, item)); break;
                case "el": EmitElement(n, c, listName, item); break;
                case "each":
                    {
                        var over = n.GetProperty("over").GetString()!;
                        if (!c.Data.Lists.TryGetValue(over, out var rows)) throw new RenderStop("list_value_missing");
                        foreach (var row in rows)
                        {
                            if (++c.Items > c.Lim.MaxRepeatItems) throw new RenderStop("too_many_repeat_items");
                            EmitNodes(n.GetProperty("nodes"), c, over, row);
                        }
                        break;
                    }
            }
        }
    }

    private static void EmitElement(JsonElement n, Ctx c, string? listName, IReadOnlyDictionary<string, string?>? item)
    {
        var tag = n.GetProperty("tag").GetString()!;
        var isVoid = PrintTemplateVocabulary.VoidTags.Contains(tag);
        if (c.Html)
        {
            var sb = new StringBuilder("<").Append(tag);
            if (n.TryGetProperty("attrs", out var attrs))
                foreach (var a in attrs.EnumerateObject()) sb.Append(' ').Append(a.Name).Append("=\"").Append(WebUtility.HtmlEncode(a.Value.GetString()!)).Append('"');
            c.Append(sb.Append('>').ToString());
        }
        if (!isVoid && n.TryGetProperty("nodes", out var kids)) EmitNodes(kids, c, listName, item);
        if (c.Html) { if (!isVoid) c.Append("</" + tag + ">"); }
        else if (tag is "p" or "div" or "h1" or "h2" or "h3" or "tr" or "li" or "br" or "hr" or "table") c.Append("\n");
        else if (tag is "td" or "th") c.Append("\t");
    }

    private static string ExpandText(string text, Ctx c, string? listName, IReadOnlyDictionary<string, string?>? item)
    {
        var sb = new StringBuilder();
        var pos = 0;
        foreach (Match m in PrintTemplateVocabulary.Placeholder.Matches(text))
        {
            sb.Append(Literal(text[pos..m.Index], c));
            var path = m.Groups[1].Value.Trim();
            string? value;
            if (path.StartsWith("item.", StringComparison.Ordinal)) { if (item is null || !item.TryGetValue(path[5..], out value)) throw new RenderStop("placeholder_value_missing"); }
            else if (!c.Data.Scalars.TryGetValue(path, out value)) throw new RenderStop("placeholder_value_missing");
            sb.Append(Literal(value ?? string.Empty, c));
            pos = m.Index + m.Length;
        }
        sb.Append(Literal(text[pos..], c));
        return sb.ToString();
    }

    /// <summary>Strips control characters except newline and tab, and the bidirectional embedding/override characters U+202A to U+202E (display spoofing); then encodes for HTML. Isolates (U+2066 to U+2069) stay: Arabic text needs them.</summary>
    private static string Literal(string s, Ctx c)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var ch in s)
        {
            if (char.IsControl(ch) && ch is not ('\n' or '\t')) continue;
            if ((int)ch is >= 0x202A and <= 0x202E) continue;
            sb.Append(ch);
        }
        return c.Html ? WebUtility.HtmlEncode(sb.ToString()) : sb.ToString();
    }
}
