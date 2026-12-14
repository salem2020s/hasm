using System.Reflection;
using System.Text;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.PrintTemplates;
using Xunit;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 3.26: validator, safe renderer (including hostile templates) and lifecycle. No PostgreSQL: a fake port.</summary>
public class PrintTemplateRenderingTests
{
    private static readonly PrintDataDictionary Dict = new(["doc.number", "doc.customer", "company.name"], new Dictionary<string, IReadOnlySet<string>> { ["lines"] = new HashSet<string> { "name", "qty" } });

    private static PrintRenderData Data(string number = "INV-1", string customer = "Acme", IReadOnlyList<IReadOnlyDictionary<string, string?>>? lines = null) => new(
        new Dictionary<string, string?> { ["doc.number"] = number, ["doc.customer"] = customer, ["company.name"] = "Co" },
        new Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, string?>>> { ["lines"] = lines ?? [] });

    private static string Body(string nodes) => "{\"v\":1,\"nodes\":[" + nodes + "]}";
    private static string Text(string s) => "{\"t\":\"text\",\"text\":" + System.Text.Json.JsonSerializer.Serialize(s) + "}";
    private static string Codes(string body) => string.Join(",", PrintTemplateValidator.Validate(body, Dict).Select(i => i.Code));

    // ---- valid templates and rendering

    [Fact]
    public void RendersHtmlWithPlaceholdersAndAttributes()
    {
        var body = Body("{\"t\":\"el\",\"tag\":\"p\",\"attrs\":{\"class\":\"title big\",\"dir\":\"rtl\"},\"nodes\":[" + Text("Invoice {{doc.number}} for {{ doc.customer }}") + "]}");
        Assert.Empty(PrintTemplateValidator.Validate(body, Dict));
        var r = PrintTemplateRenderer.RenderHtml(body, Dict, Data());
        Assert.True(r.IsOk);
        Assert.Equal("<p class=\"title big\" dir=\"rtl\">Invoice INV-1 for Acme</p>", r.Output);
    }

    [Fact]
    public void RepeatRendersRowsAndItemPlaceholders()
    {
        var body = Body("{\"t\":\"el\",\"tag\":\"table\",\"nodes\":[{\"t\":\"each\",\"over\":\"lines\",\"nodes\":[{\"t\":\"el\",\"tag\":\"tr\",\"nodes\":[{\"t\":\"el\",\"tag\":\"td\",\"nodes\":[" + Text("{{item.name}}") + "]},{\"t\":\"el\",\"tag\":\"td\",\"nodes\":[" + Text("{{item.qty}} x {{company.name}}") + "]}]}]}]}");
        var lines = new IReadOnlyDictionary<string, string?>[] { new Dictionary<string, string?> { ["name"] = "A&B", ["qty"] = "1.50" }, new Dictionary<string, string?> { ["name"] = "C", ["qty"] = null } };
        var r = PrintTemplateRenderer.RenderHtml(body, Dict, Data(lines: lines));
        Assert.Equal("<table><tr><td>A&amp;B</td><td>1.50 x Co</td></tr><tr><td>C</td><td> x Co</td></tr></table>", r.Output);
    }

    [Fact]
    public void TextRenderingIsPlainWithLineBreaks()
    {
        var body = Body("{\"t\":\"el\",\"tag\":\"p\",\"nodes\":[" + Text("A {{doc.number}}") + "]},{\"t\":\"el\",\"tag\":\"br\"},{\"t\":\"el\",\"tag\":\"p\",\"nodes\":[" + Text("<b>x</b>") + "]}");
        var r = PrintTemplateRenderer.RenderText(body, Dict, Data());
        Assert.Equal("A INV-1\n\n<b>x</b>\n", r.Output);
    }

    [Fact]
    public void RenderingIsDeterministic()
    {
        var body = Body(Text("{{doc.number}}"));
        Assert.Equal(PrintTemplateRenderer.RenderHtml(body, Dict, Data()).Output, PrintTemplateRenderer.RenderHtml(body, Dict, Data()).Output);
    }

    [Fact]
    public void MissingValueIsAnErrorButExplicitNullIsEmpty()
    {
        var body = Body(Text("[{{doc.customer}}]"));
        var missing = new PrintRenderData(new Dictionary<string, string?> { ["doc.number"] = "1" }, new Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, string?>>>());
        Assert.Equal("placeholder_value_missing", PrintTemplateRenderer.RenderHtml(body, Dict, missing).Error);
        var nullValue = new PrintRenderData(new Dictionary<string, string?> { ["doc.customer"] = null }, new Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, string?>>>());
        Assert.Equal("[]", PrintTemplateRenderer.RenderHtml(body, Dict, nullValue).Output);
    }

    // ---- escaping: values can never become markup

    [Theory]
    [InlineData("<script>alert(1)</script>", "&lt;script&gt;alert(1)&lt;/script&gt;")]
    [InlineData("\"><img src=x onerror=alert(1)>", "&quot;&gt;&lt;img src=x onerror=alert(1)&gt;")]
    [InlineData("a' onmouseover='x", "a&#39; onmouseover=&#39;x")]
    [InlineData("&lt;already&gt;", "&amp;lt;already&amp;gt;")]
    public void ValuesAreHtmlEncoded(string value, string expected)
    {
        var r = PrintTemplateRenderer.RenderHtml(Body(Text("{{doc.number}}")), Dict, Data(number: value));
        Assert.Equal(expected, r.Output);
    }

    [Fact]
    public void ValueContainingPlaceholderSyntaxIsNotExpandedAgain()
    {
        var r = PrintTemplateRenderer.RenderHtml(Body(Text("{{doc.number}}")), Dict, Data(number: "{{doc.customer}}"));
        Assert.Equal("{{doc.customer}}", r.Output);   // single pass: data is never re-interpreted as a template
    }

    [Fact]
    public void ControlAndBidiOverrideCharactersAreStrippedButArabicAndIsolatesStay()
    {
        var value = "A\u0000B\u0007C‮DCBA‪⁧فاتورة⁩";
        var r = PrintTemplateRenderer.RenderHtml(Body(Text("{{doc.number}}")), Dict, Data(number: value));
        Assert.Equal("ABCDCBA⁧فاتورة⁩", r.Output);
    }

    [Fact]
    public void LiteralTemplateTextIsEncodedToo()
    {
        var r = PrintTemplateRenderer.RenderHtml(Body(Text("<b>bold</b> & more")), Dict, Data());
        Assert.Equal("&lt;b&gt;bold&lt;/b&gt; &amp; more", r.Output);
    }

    // ---- hostile templates: tags, attributes, URLs, scripts

    [Theory]
    [InlineData("script")] [InlineData("style")] [InlineData("img")] [InlineData("a")] [InlineData("iframe")] [InlineData("object")] [InlineData("embed")]
    [InlineData("link")] [InlineData("meta")] [InlineData("base")] [InlineData("form")] [InlineData("input")] [InlineData("svg")] [InlineData("math")] [InlineData("SCRIPT")] [InlineData("p onclick=x")] [InlineData("")]
    public void ExecutableOrFetchingTagsAreRefused(string tag) =>
        Assert.Contains("tag_not_allowed", Codes(Body("{\"t\":\"el\",\"tag\":" + System.Text.Json.JsonSerializer.Serialize(tag) + "}")));

    [Theory]
    [InlineData("onclick")] [InlineData("onerror")] [InlineData("style")] [InlineData("href")] [InlineData("src")] [InlineData("srcset")] [InlineData("xlink:href")] [InlineData("id")] [InlineData("name")] [InlineData("data-x")] [InlineData("formaction")] [InlineData("CLASS")]
    public void UnlistedAttributesAreRefused(string attr) =>
        Assert.Contains("attribute_not_allowed", Codes(Body("{\"t\":\"el\",\"tag\":\"p\",\"attrs\":{" + System.Text.Json.JsonSerializer.Serialize(attr) + ":\"x\"}}")));

    [Theory]
    [InlineData("class", "a\" onmouseover=\"x")]
    [InlineData("class", "a<b")]
    [InlineData("class", "javascript:alert(1)")]
    [InlineData("class", "http://evil.example/x")]
    [InlineData("dir", "auto")]
    [InlineData("dir", "rtl\" x=\"")]
    [InlineData("colspan", "0")]
    [InlineData("colspan", "999")]
    [InlineData("colspan", "-1")]
    [InlineData("align", "justify")]
    public void AttributeValuesOutsideTheirGrammarAreRefused(string attr, string value) =>
        Assert.Contains("attribute_value_invalid", Codes(Body("{\"t\":\"el\",\"tag\":\"td\",\"attrs\":{\"" + attr + "\":" + System.Text.Json.JsonSerializer.Serialize(value) + "}}")));

    [Fact]
    public void NonStringAttributeValueIsRefused() =>
        Assert.Contains("attribute_value_invalid", Codes(Body("{\"t\":\"el\",\"tag\":\"p\",\"attrs\":{\"class\":{\"a\":1}}}")));

    [Theory]
    [InlineData("{{doc.number|raw}}")]
    [InlineData("{{ doc.number.toString() }}")]
    [InlineData("{{constructor.constructor('x')()}}")]
    [InlineData("{{__proto__}}")]
    [InlineData("{{../secret}}")]
    [InlineData("{{/etc/passwd}}")]
    [InlineData("{{file:///etc/passwd}}")]
    [InlineData("{{http://evil.example/x}}")]
    [InlineData("{{doc.unknown}}")]
    [InlineData("{{item.name}}")]               // outside an each
    [InlineData("{{ }}")]
    [InlineData("{{}}")]
    [InlineData("{{doc.number}")]
    [InlineData("{{{doc.number}}}")]
    [InlineData("{{{{doc.number}}}}")]
    [InlineData("{{doc.number}}}}")]
    [InlineData("{% include 'x' %}")]
    [InlineData("${doc.number}")]
    public void UnlistedOrMalformedPlaceholdersAreRefused(string text)
    {
        var c = Codes(Body(Text(text)));
        Assert.True(c.Contains("placeholder_not_allowed") || c.Contains("placeholder_malformed"), text + " -> " + c);
    }

    [Fact]
    public void UrlsAndScriptTextAreJustInertEncodedText()
    {
        var body = Body(Text("see http://evil.example/x?a=1 <script>alert(1)</script> javascript:alert(1) file:///etc/passwd"));
        Assert.Empty(PrintTemplateValidator.Validate(body, Dict));          // allowed as literal text
        var r = PrintTemplateRenderer.RenderHtml(body, Dict, Data());
        Assert.DoesNotContain("<script", r.Output);
        Assert.DoesNotContain("<a ", r.Output);
        Assert.Contains("&lt;script&gt;", r.Output);
    }

    // ---- structure: JSON hostility, ambiguity, unknown keys

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("\"x\"")]
    [InlineData("null")]
    [InlineData("{\"v\":1,\"nodes\":[],}")]
    [InlineData("{\"v\":1,\"nodes\":[] /* c */}")]
    public void NotAJsonObjectOrMalformedIsRefused(string body) =>
        Assert.NotEmpty(PrintTemplateValidator.Validate(body, Dict));

    [Fact]
    public void DuplicateKeysAreRefusedBecauseParsersDisagreeOnTheWinner()
    {
        Assert.Contains("duplicate_key", Codes("{\"v\":1,\"nodes\":[],\"nodes\":[{\"t\":\"el\",\"tag\":\"script\"}]}"));
        Assert.Contains("duplicate_key", Codes(Body("{\"t\":\"text\",\"text\":\"a\",\"text\":\"b\"}")));
        Assert.Contains("duplicate_key", Codes(Body("{\"t\":\"el\",\"tag\":\"p\",\"attrs\":{\"class\":\"a\",\"class\":\"b\"}}")));
    }

    [Theory]
    [InlineData("{\"v\":2,\"nodes\":[]}", "version_unsupported")]
    [InlineData("{\"v\":\"1\",\"nodes\":[]}", "version_unsupported")]
    [InlineData("{\"nodes\":[]}", "version_unsupported")]
    [InlineData("{\"v\":1}", "nodes_missing")]
    [InlineData("{\"v\":1,\"nodes\":{}}", "nodes_missing")]
    [InlineData("{\"v\":1,\"nodes\":[],\"extra\":1}", "unknown_key")]
    [InlineData("{\"v\":1,\"nodes\":[1]}", "node_not_object")]
    [InlineData("{\"v\":1,\"nodes\":[{}]}", "node_type_missing")]
    [InlineData("{\"v\":1,\"nodes\":[{\"t\":\"raw\",\"html\":\"<b>\"}]}", "node_type_unknown")]
    [InlineData("{\"v\":1,\"nodes\":[{\"t\":\"text\"}]}", "text_missing")]
    [InlineData("{\"v\":1,\"nodes\":[{\"t\":\"text\",\"text\":\"a\",\"html\":\"b\"}]}", "unknown_key")]
    [InlineData("{\"v\":1,\"nodes\":[{\"t\":\"el\",\"tag\":\"p\",\"onclick\":\"x\"}]}", "unknown_key")]
    [InlineData("{\"v\":1,\"nodes\":[{\"t\":\"el\",\"tag\":\"p\",\"nodes\":\"x\"}]}", "nodes_not_array")]
    [InlineData("{\"v\":1,\"nodes\":[{\"t\":\"el\",\"tag\":\"br\",\"nodes\":[{\"t\":\"text\",\"text\":\"a\"}]}]}", "void_tag_has_children")]
    [InlineData("{\"v\":1,\"nodes\":[{\"t\":\"el\",\"tag\":\"p\",\"attrs\":[]}]}", "attrs_not_object")]
    public void StructuralViolationsAreNamed(string body, string code) => Assert.Contains(code, Codes(body));

    [Fact]
    public void ControlCharactersInTemplateTextAreRefused() => Assert.Contains("control_character", Codes(Body(Text("a\u0000b"))));

    // ---- each / recursion

    [Fact]
    public void EachOverUnknownListIsRefusedAndNestedEachIsNotSupported()
    {
        Assert.Contains("list_not_allowed", Codes(Body("{\"t\":\"each\",\"over\":\"secrets\",\"nodes\":[]}")));
        Assert.Contains("list_not_allowed", Codes(Body("{\"t\":\"each\",\"over\":\"doc.number\",\"nodes\":[]}")));
        Assert.Contains("nested_each_not_supported", Codes(Body("{\"t\":\"each\",\"over\":\"lines\",\"nodes\":[{\"t\":\"each\",\"over\":\"lines\",\"nodes\":[]}]}")));
        Assert.Contains("nodes_missing", Codes(Body("{\"t\":\"each\",\"over\":\"lines\"}")));
    }

    [Fact]
    public void ItemFieldOutsideTheListDictionaryIsRefused() =>
        Assert.Contains("placeholder_not_allowed", Codes(Body("{\"t\":\"each\",\"over\":\"lines\",\"nodes\":[" + Text("{{item.secret}}") + "]}")));

    [Fact]
    public void RepeatAmplificationIsBoundedByItemAndOutputLimits()
    {
        var body = Body("{\"t\":\"each\",\"over\":\"lines\",\"nodes\":[" + Text("{{item.name}}") + "]}");
        var rows = Enumerable.Range(0, 50).Select(i => (IReadOnlyDictionary<string, string?>)new Dictionary<string, string?> { ["name"] = new string('x', 1000), ["qty"] = "1" }).ToArray();
        Assert.Equal("too_many_repeat_items", PrintTemplateRenderer.RenderHtml(body, Dict, Data(lines: rows), new PrintTemplateLimits(MaxRepeatItems: 10)).Error);
        Assert.Equal("output_too_large", PrintTemplateRenderer.RenderHtml(body, Dict, Data(lines: rows), new PrintTemplateLimits(MaxOutputChars: 5000)).Error);
        Assert.True(PrintTemplateRenderer.RenderHtml(body, Dict, Data(lines: rows)).IsOk);
    }

    [Fact]
    public void HugeValueCannotExceedTheOutputLimit()
    {
        var r = PrintTemplateRenderer.RenderHtml(Body(Text("{{doc.number}}")), Dict, Data(number: new string('<', 400_000)), new PrintTemplateLimits(MaxOutputChars: 100_000));
        Assert.Equal("output_too_large", r.Error);   // each '<' encodes to four characters
    }

    // ---- size, depth, count limits

    [Fact]
    public void OversizedBodyIsRefusedBeforeParsing()
    {
        Assert.Equal("body_too_large", Codes(new string(' ', PrintTemplateService.MaxBodyChars + 1)));
        Assert.Equal("body_too_large", string.Join(",", PrintTemplateValidator.Validate(Body(Text("x")), Dict, new PrintTemplateLimits(MaxBodyChars: 10)).Select(i => i.Code)));
    }

    [Fact]
    public void DeepNestingIsRefusedWithoutStackOverflow()
    {
        string Nest(int d) => string.Concat(Enumerable.Repeat("{\"t\":\"el\",\"tag\":\"div\",\"nodes\":[", d)) + Text("x") + string.Concat(Enumerable.Repeat("]}", d));
        Assert.Empty(PrintTemplateValidator.Validate(Body(Nest(10)), Dict));
        Assert.Empty(PrintTemplateValidator.Validate(Body(Nest(15)), Dict));
        Assert.Contains("depth_exceeded", Codes(Body(Nest(16))));           // the walker's own limit (MaxDepth 16)
        Assert.Equal("body_not_json", Codes(Body(Nest(30))));               // beyond the JSON depth bound derived from the limit
        var hostile = Body(Nest(20_000));                                   // would overflow a recursive parser
        Assert.True(hostile.Length < PrintTemplateService.MaxBodyChars);
        Assert.Equal("body_not_json", Codes(hostile));                      // JSON depth limit stops it first
        var r = PrintTemplateRenderer.RenderHtml(hostile, Dict, Data());
        Assert.False(r.IsOk);
    }

    [Fact]
    public void ManyNodesAreRefused()
    {
        var many = string.Join(",", Enumerable.Range(0, 6000).Select(_ => Text("a")));
        Assert.Contains("too_many_nodes", Codes(Body(many)));
    }

    [Fact]
    public void OverlongTextNodeIsRefused() => Assert.Contains("text_too_long", Codes(Body(Text(new string('a', 20_001)))));

    [Fact]
    public void ManyPlaceholdersInOneTextDoNotHang()
    {
        var text = string.Concat(Enumerable.Repeat("{{doc.number}}", 1000));
        var r = PrintTemplateRenderer.RenderHtml(Body(Text(text)), Dict, Data(number: "1"));
        Assert.Equal(new string('1', 1000), r.Output);
        var adversarial = new string('{', 15000) + "x" + new string('}', 15000);
        Assert.NotEmpty(PrintTemplateValidator.Validate(Body(Text(adversarial)), Dict));
    }

    [Fact]
    public void InvalidLimitsFailClosed()
    {
        Assert.Equal("limits_invalid", string.Join(",", PrintTemplateValidator.Validate(Body(Text("x")), Dict, new PrintTemplateLimits(MaxDepth: 0)).Select(i => i.Code)));
        Assert.False(PrintTemplateRenderer.RenderHtml(Body(Text("x")), Dict, Data(), new PrintTemplateLimits(MaxNodes: 0)).IsOk);
    }

    [Fact]
    public void EmptyDictionaryRefusesEveryPlaceholder() =>
        Assert.Contains("placeholder_not_allowed", string.Join(",", PrintTemplateValidator.Validate(Body(Text("{{doc.number}}")), PrintDataDictionary.Empty).Select(i => i.Code)));

    [Theory]
    [InlineData("Doc.number")] [InlineData("doc..number")] [InlineData("doc.number ")] [InlineData("1doc")] [InlineData("a.b.c.d.e")] [InlineData("doc-number")]
    public void MalformedDictionaryPathsAreRejectedAtConstruction(string path) =>
        Assert.Throws<ArgumentException>(() => new PrintDataDictionary([path], new Dictionary<string, IReadOnlySet<string>>()));

    // ---- source scan: nothing in the renderer can fetch, run or reflect

    [Fact]
    public void RendererSourceHasNoNetworkProcessReflectionOrFileAccess()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "Hasm.sln")) && !Directory.Exists(Path.Combine(dir, "src", "backend"))) dir = Path.GetDirectoryName(dir);
        Assert.NotNull(dir);
        var src = File.ReadAllText(Path.Combine(dir!, "src", "backend", "Hasm.Infrastructure", "PrintTemplates", "PrintTemplateRendering.cs"));
        foreach (var banned in new[] { "HttpClient", "WebRequest", "Socket", "System.Diagnostics", "Process.", "Assembly.", "Activator", "File.", "Directory.", "Path.", "Environment.", "Type.GetType", "System.Linq.Expressions","CSharpScript", "DateTime.Now", "Random" })
            Assert.DoesNotContain(banned, src);
    }

    // ================= lifecycle

    private sealed class Principals : IPrintTemplatePrincipalSource { public PrintTemplatePrincipal? Current { get; set; } }
    private sealed class Dicts(PrintDataDictionary? d) : IPrintDataDictionaryProvider { public PrintDataDictionary? For(string documentType) => documentType == "sales_invoice" ? d : null; }
    private static readonly Guid Company = new(9, 0, 0, 0, 0, 0, 0, 0, 0, 0, 9), User = new(1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1), Tpl = new(5, 0, 0, 0, 0, 0, 0, 0, 0, 0, 5), Doc = new(6, 0, 0, 0, 0, 0, 0, 0, 0, 0, 6);

    private sealed class Port : IPrintTemplatePort
    {
        public List<string> Calls { get; } = [];
        public PrintTemplateView? Template = new(Tpl, "INV", "sales_invoice", PaperSize.A4, "x", null, true, 1, 1);
        public Dictionary<int, PrintTemplateVersionView> Versions { get; } = [];
        public PrintTemplateSealView? Seal;
        public Task<PrintTemplateView?> GetAsync(Guid c, Guid t, CancellationToken ct) { Calls.Add("Get"); return Task.FromResult(Template); }
        public Task<ConfigResult<PrintTemplateVersionView>> AddVersionAsync(Guid a, Guid c, Guid t, string body, CancellationToken ct) { Calls.Add("AddVersion"); var v = new PrintTemplateVersionView(t, Versions.Count + 1, body, PrintTemplateService.BodyHash(body), a, DateTimeOffset.UnixEpoch); Versions[v.Version] = v; return Task.FromResult(ConfigResult<PrintTemplateVersionView>.Ok(v)); }
        public Task<ConfigResult<PrintTemplateView>> DeactivateAsync(Guid a, Guid c, Guid t, long rev, CancellationToken ct) { Calls.Add("Deactivate"); return Task.FromResult(ConfigResult<PrintTemplateView>.Ok(Template! with { IsActive = false })); }
        public Task<ConfigResult<PrintTemplateView>> ReactivateAsync(Guid a, Guid c, Guid t, long rev, CancellationToken ct) { Calls.Add("Reactivate"); return Task.FromResult(ConfigResult<PrintTemplateView>.Ok(Template!)); }
        public Task<ConfigResult<PrintTemplateSealView>> SealDocumentAsync(Guid a, Guid c, string dt, Guid d, Guid t, int? version, CancellationToken ct) { Calls.Add("Seal:" + version); Seal = new PrintTemplateSealView(dt, d, t, version!.Value, Versions[version.Value].BodySha256, a, DateTimeOffset.UnixEpoch); return Task.FromResult(ConfigResult<PrintTemplateSealView>.Ok(Seal)); }
        public Task<PrintTemplateSealView?> GetSealAsync(Guid c, string dt, Guid d, CancellationToken ct) { Calls.Add("GetSeal"); return Task.FromResult(Seal); }
        public Task AuditPrintAsync(Guid actor, Guid c, string dt, Guid d, Guid t, int v, bool first, CancellationToken ct) { Calls.Add("AuditPrint"); return Task.CompletedTask; }
        public Task<PrintTemplateVersionView?> GetVersionAsync(Guid c, Guid t, int v, CancellationToken ct) { Calls.Add("GetVersion"); return Task.FromResult(Versions.TryGetValue(v, out var x) ? x : null); }
    }

    private static PrintTemplatePrincipal P(params string[] perms) => new(User, Company, new HashSet<string>(perms));
    private static (PrintTemplateLifecycle l, Port port, Principals pr) Lc(PrintTemplatePrincipal? p, PrintDataDictionary? d = null)
    {
        var port = new Port(); var pr = new Principals { Current = p };
        return (new PrintTemplateLifecycle(port, pr, new Dicts(d ?? Dict)), port, pr);
    }

    [Fact]
    public async Task NoPrincipalOrMissingPermissionRefusesEverythingAndCallsNothing()
    {
        var (l, port, _) = Lc(null);
        var body = Body(Text("x"));
        Assert.Equal("principal_required", (await l.PublishAsync(Tpl, body)).Code);
        Assert.Equal("principal_required", (await l.RetireAsync(Tpl, 1)).Code);
        Assert.Equal("principal_required", (await l.ReactivateAsync(Tpl, 1)).Code);
        Assert.Equal("principal_required", (await l.SealAsync("sales_invoice", Doc, Tpl, null)).Code);
        Assert.Equal("principal_required", (await l.RenderSealedAsync("sales_invoice", Doc, Data(), true)).Code);
        Assert.Equal("principal_required", l.Preview("sales_invoice", body, Data(), true).Code);
        Assert.Empty(port.Calls);
        var (l2, port2, _) = Lc(P(PrintTemplatePermissions.Design));
        Assert.Equal("permission_denied", (await l2.PublishAsync(Tpl, body)).Code);
        Assert.Equal("permission_denied", (await l2.RetireAsync(Tpl, 1)).Code);
        Assert.Empty(port2.Calls);
        Assert.Null(new NoPrintTemplatePrincipalSource().Current);
        Assert.Null(new NoPrintDataDictionaryProvider().For("sales_invoice"));
    }

    [Fact]
    public async Task PublishValidatesBeforeAnyVersionIsStored()
    {
        var (l, port, _) = Lc(P(PrintTemplatePermissions.Publish));
        var bad = await l.PublishAsync(Tpl, Body("{\"t\":\"el\",\"tag\":\"script\"}"));
        Assert.Equal((ConfigStatus.Invalid, "print_template_body_invalid"), (bad.Status, bad.Code));
        Assert.Equal([("body", "tag_not_allowed")], bad.Fields!.Select(f => (f.Field, f.Code)));   // single stable code, the issue travels in fields (LW-M3 L4)
        Assert.DoesNotContain("AddVersion", port.Calls);
        var ok = await l.PublishAsync(Tpl, Body(Text("{{doc.number}}")));
        Assert.True(ok.IsOk);
        Assert.Equal(1, ok.Value!.Version);
    }

    [Fact]
    public async Task PublishRefusesRetiredUnknownAndUnregisteredTypes()
    {
        var (l, port, _) = Lc(P(PrintTemplatePermissions.Publish));
        port.Template = port.Template! with { IsActive = false };
        Assert.Equal("print_template_inactive", (await l.PublishAsync(Tpl, Body(Text("x")))).Code);
        port.Template = null;
        Assert.Equal("print_template_not_found", (await l.PublishAsync(Tpl, Body(Text("x")))).Code);
        port.Template = new PrintTemplateView(Tpl, "X", "purchase_order", PaperSize.A4, "x", null, true, 1, 0);
        Assert.Equal("document_type_not_registered", (await l.PublishAsync(Tpl, Body(Text("x")))).Code);
        Assert.DoesNotContain("AddVersion", port.Calls);
        Assert.NotEmpty(l.Check("purchase_order", Body(Text("x"))));
        Assert.Empty(l.Check("sales_invoice", Body(Text("x"))));
    }

    [Fact]
    public async Task EveryPublishCreatesANewVersionAndNeverChangesAnOldOne()
    {
        var (l, port, _) = Lc(P(PrintTemplatePermissions.Publish));
        await l.PublishAsync(Tpl, Body(Text("first")));
        var firstHash = port.Versions[1].BodySha256;
        await l.PublishAsync(Tpl, Body(Text("second")));
        Assert.Equal(2, port.Versions.Count);
        Assert.Equal(firstHash, port.Versions[1].BodySha256);
    }

    [Fact]
    public void NoUpdateEditOrDeleteOfAPublishedVersionExists()
    {
        var banned = new[] { "Update", "Edit", "Replace", "Delete", "Remove", "Overwrite", "Modify", "SetBody" };
        foreach (var t in new[] { typeof(PrintTemplateLifecycle), typeof(IPrintTemplatePort) })
            Assert.DoesNotContain(t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly), m => banned.Any(b => m.Name.Contains(b, StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public async Task RetireAndReactivateNeedTheirPermissionAndPassTheRevision()
    {
        var (l, port, _) = Lc(P(PrintTemplatePermissions.Retire));
        Assert.True((await l.RetireAsync(Tpl, 1)).IsOk);
        Assert.True((await l.ReactivateAsync(Tpl, 1)).IsOk);
        Assert.Equal(["Deactivate", "Reactivate"], port.Calls.ToArray());
        Assert.Equal("print_template_invalid", (await l.RetireAsync(Guid.Empty, 1)).Code);
    }

    [Fact]
    public async Task SealFixesTheLatestVersionConcretelyAndRequiresAnActiveMatchingTemplate()
    {
        var (l, port, pr) = Lc(P(PrintTemplatePermissions.Publish, PrintTemplatePermissions.Print));
        await l.PublishAsync(Tpl, Body(Text("v1")));
        await l.PublishAsync(Tpl, Body(Text("v2")));
        port.Template = port.Template! with { LatestVersion = 2 };
        var s = await l.SealAsync("sales_invoice", Doc, Tpl, null);
        Assert.True(s.IsOk);
        Assert.Contains("Seal:2", port.Calls);                      // never a floating "latest"
        port.Template = port.Template with { IsActive = false };
        Assert.Equal("print_template_inactive", (await l.SealAsync("sales_invoice", Doc, Tpl, 1)).Code);
        port.Template = port.Template with { IsActive = true };
        Assert.Equal("print_template_document_type_mismatch", (await l.SealAsync("purchase_order", Doc, Tpl, 1)).Code);
        Assert.Equal("print_template_version_not_found", (await l.SealAsync("sales_invoice", Doc, Tpl, 9)).Code);
        Assert.Equal("print_seal_invalid", (await l.SealAsync("sales_invoice", Guid.Empty, Tpl, null)).Code);
        Assert.Equal("print_seal_invalid", (await l.SealAsync("sales_invoice", Doc, Tpl, 0)).Code);
    }

    [Fact]
    public async Task SealRefusesAVersionThatFailsTheCurrentValidator()
    {
        var (l, port, _) = Lc(P(PrintTemplatePermissions.Print));
        var evil = Body("{\"t\":\"el\",\"tag\":\"script\"}");
        port.Versions[1] = new PrintTemplateVersionView(Tpl, 1, evil, PrintTemplateService.BodyHash(evil), User, DateTimeOffset.UnixEpoch);   // e.g. stored before the validator existed
        Assert.Equal("print_template_body_invalid", (await l.SealAsync("sales_invoice", Doc, Tpl, 1)).Code);
        Assert.DoesNotContain(port.Calls, c => c.StartsWith("Seal:"));
    }

    [Fact]
    public async Task ReprintRendersTheSealedBodyAfterAnIntegrityCheck()
    {
        var (l, port, _) = Lc(P(PrintTemplatePermissions.Publish, PrintTemplatePermissions.Print));
        await l.PublishAsync(Tpl, Body(Text("Inv {{doc.number}}")));
        await l.SealAsync("sales_invoice", Doc, Tpl, 1);
        await l.PublishAsync(Tpl, Body(Text("CHANGED {{doc.number}}")));           // a later version does not change the sealed document
        var r = await l.RenderSealedAsync("sales_invoice", Doc, Data(), true);
        Assert.Equal("Inv INV-1", r.Value);
    }

    [Fact]
    public async Task TamperedStoredBodyFailsTheReprint()
    {
        var (l, port, _) = Lc(P(PrintTemplatePermissions.Publish, PrintTemplatePermissions.Print));
        await l.PublishAsync(Tpl, Body(Text("Inv")));
        await l.SealAsync("sales_invoice", Doc, Tpl, 1);
        var v = port.Versions[1];
        port.Versions[1] = v with { Body = Body(Text("Tampered")) };                // body changed, hash fields still the original
        Assert.Equal((ConfigStatus.Conflict, "sealed_body_integrity_failed"), Pair(await l.RenderSealedAsync("sales_invoice", Doc, Data(), true)));
        port.Versions[1] = v with { BodySha256 = new string('0', 64) };            // version hash disagrees with the seal
        Assert.Equal("sealed_body_integrity_failed", (await l.RenderSealedAsync("sales_invoice", Doc, Data(), true)).Code);
    }

    private static (ConfigStatus, string?) Pair<T>(ConfigResult<T> r) => (r.Status, r.Code);

    [Fact]
    public async Task ReprintOfUnsealedDocumentOrUnregisteredTypeIsRefused()
    {
        var (l, _, _) = Lc(P(PrintTemplatePermissions.Print));
        Assert.Equal("print_seal_not_found", (await l.RenderSealedAsync("sales_invoice", Doc, Data(), true)).Code);
        Assert.Equal("document_type_not_registered", (await l.RenderSealedAsync("purchase_order", Doc, Data(), true)).Code);
        var (l2, _, _) = Lc(P(PrintTemplatePermissions.Print), PrintDataDictionary.Empty);
        Assert.Equal("print_seal_not_found", (await l2.RenderSealedAsync("sales_invoice", Doc, Data(), true)).Code);
    }

    [Fact]
    public void PreviewRendersWithoutPersistingAnything()
    {
        var (l, port, _) = Lc(P(PrintTemplatePermissions.Design));
        var html = l.Preview("sales_invoice", Body(Text("{{doc.number}}")), Data(), true);
        Assert.Equal("INV-1", html.Value);
        Assert.Equal("INV-1", l.Preview("sales_invoice", Body(Text("{{doc.number}}")), Data(), false).Value);
        var refused = l.Preview("sales_invoice", Body("{\"t\":\"el\",\"tag\":\"iframe\"}"), Data(), true);
        Assert.Equal("template_invalid", refused.Code);   // never composite (LW-M3 L4)
        Assert.Equal([("body", "tag_not_allowed")], refused.Fields!.Select(f => (f.Field, f.Code)));
        Assert.Equal("document_type_not_registered", l.Preview("nope", Body(Text("x")), Data(), true).Code);
        Assert.Empty(port.Calls);
    }

    [Fact]
    public void PermissionCodesAreDistinctAndNotInAnyCatalogue()
    {
        var codes = typeof(PrintTemplatePermissions).GetFields(BindingFlags.Public | BindingFlags.Static).Select(f => (string)f.GetRawConstantValue()!).ToArray();
        Assert.Equal(codes.Length, codes.Distinct().Count());
        Assert.All(codes, c => Assert.StartsWith("company.printtemplates.", c));
    }
}
