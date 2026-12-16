using System.Text.RegularExpressions;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Purchasing;
using Hasm.Infrastructure.Sales;
using Hasm.Infrastructure.PrintTemplates;
using Hasm.Infrastructure.PrintTemplates.CommercialSources;
using Hasm.Infrastructure.PrintTemplates.Documents;
using Hasm.Infrastructure.PrintTemplates.Layout;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// DATA-06 and DATA-07: the print contracts proved against the sources. Source/dictionary parity (what a source fills equals what its dictionary allows: no cross-document field, none missing), template/dictionary coverage with the intentional omissions
/// pinned, approved bilingual labels, paper geometry, and the preview / check / dictionary contract the shared designer consumes (design permission, escaping, closed vocabulary).
/// </summary>
public sealed partial class PrintContractsTests
{
    private static string Src(string rel)
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "src", "backend", "Hasm.Api", "Program.cs"))) d = d.Parent;
        Assert.NotNull(d);
        return File.ReadAllText(Path.Combine(d!.FullName, "src/backend/Hasm.Infrastructure/PrintTemplates", rel));
    }

    [GeneratedRegex("\\[\"((?:doc|barcode_code128)\\.[a-z_]+)\"\\]\\s*=")] private static partial Regex ScalarKey();
    [GeneratedRegex("\\[\"([a-z_]+)\"\\]\\s*=")] private static partial Regex AnyKey();

    private static HashSet<string> Scalars(string classText) => [.. ScalarKey().Matches(classText).Select(m => m.Groups[1].Value)];

    private static string ClassBlock(string text, string cls)
    {
        var i = text.IndexOf($"class {cls}(", StringComparison.Ordinal);
        Assert.True(i >= 0, cls);
        var j = text.IndexOf("\n/// <summary>", i + 10, StringComparison.Ordinal);
        return text[i..(j < 0 ? text.Length : j)];
    }

    [Theory]
    [InlineData("Sources/OperationsPrintSources.cs", "StockDocumentPrintSource", "stock_document")]
    [InlineData("Sources/OperationsPrintSources.cs", "StocktakePrintSource", "stocktake")]
    [InlineData("Sources/OperationsPrintSources.cs", "CashTransferPrintSource", "cash_transfer")]
    [InlineData("CommercialSources/CommercialDocumentPrintSource.cs", "CommercialDocumentPrintSource", "commercial_document")]
    public void A_source_fills_exactly_the_scalars_its_dictionary_allows(string file, string cls, string type)
    {
        var dict = StandardPrintTemplates.DictionaryFor(type)!;
        var filled = Scalars(ClassBlock(Src(file), cls));
        Assert.Equal(dict.Scalars.Order(StringComparer.Ordinal), filled.Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("Sources/OperationsPrintSources.cs", "StockDocumentPrintSource", "stock_document")]
    [InlineData("Sources/OperationsPrintSources.cs", "StocktakePrintSource", "stocktake")]
    [InlineData("Sources/OperationsPrintSources.cs", "CashTransferPrintSource", "cash_transfer")]
    [InlineData("CommercialSources/CommercialDocumentPrintSource.cs", "CommercialDocumentPrintSource", "commercial_document")]
    public void A_source_fills_exactly_the_line_fields_its_dictionary_allows(string file, string cls, string type)
    {
        var dict = StandardPrintTemplates.DictionaryFor(type)!;
        var block = ClassBlock(Src(file), cls);
        // the line fields are the quoted keys assigned in the line dictionaries (not doc.* / barcode keys)
        var keys = AnyKey().Matches(block).Select(m => m.Groups[1].Value).Where(k => !k.StartsWith("doc", StringComparison.Ordinal) && !k.StartsWith("barcode", StringComparison.Ordinal) && k != "lines").ToHashSet();
        Assert.Equal(dict.Lists["lines"].Order(StringComparer.Ordinal), keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Standard_templates_use_only_dictionary_paths_and_the_unprinted_fields_are_the_pinned_ones()
    {
        foreach (var type in StandardPrintTemplates.Types)
        {
            var dict = StandardPrintTemplates.DictionaryFor(type)!;
            var body = StandardPrintTemplates.Body(type, "a4", "en")!;
            var used = Regex.Matches(body, @"\{\{([a-z_.]+)\}\}").Select(m => m.Groups[1].Value).ToHashSet();
            foreach (var u in used)
                Assert.True(u.StartsWith("item.", StringComparison.Ordinal) ? dict.Lists["lines"].Contains(u[5..]) : dict.Scalars.Contains(u), $"{type}: {u}");
            Assert.All(used, u => Assert.True(u.StartsWith("doc.") || u.StartsWith("item.") || u.StartsWith("barcode_code128.")));
            var unusedScalars = dict.Scalars.Where(s => !used.Contains(s)).Order(StringComparer.Ordinal).ToArray();
            // every document identity field is printed; only these totals/derived scalars are left to custom templates
            var allowedUnprinted = new HashSet<string>(["doc.total", "doc.account", "barcode_code128.number"], StringComparer.Ordinal);
            Assert.All(unusedScalars, s => Assert.True(allowedUnprinted.Contains(s), $"{type}: {s} is in the dictionary but not printed by the standard template"));
        }
    }

    [Fact]
    public void Commercial_type_labels_exist_only_for_approved_types_and_never_print_blank()
    {
        string L(string t, bool ar) => CommercialDocumentPrintSource.TypeLabel(t, ar);
        foreach (var t in new[] { "purchase_order", "supplier_invoice", "purchase_return", "sales_invoice", "sales_return" })
        {
            Assert.NotEqual(t, L(t, false)); Assert.NotEqual(t, L(t, true));
            Assert.Matches("[\\u0600-\\u06FF]", L(t, true));
            Assert.DoesNotMatch("[\\u0600-\\u06FF]", L(t, false));
        }
        // no approved Arabic term exists in the glossary for these types: the raw type is printed (fail closed, never an invented term)
        foreach (var t in new[] { SalesDocumentTypes.Quotation, SalesDocumentTypes.SalesOrder, SalesDocumentTypes.DeliveryNote, PurchaseDocumentTypes.GoodsReceipt })
            Assert.Equal((t, t), (L(t, false), L(t, true)));
    }

    [Fact]
    public void Arabic_and_english_standard_templates_never_mix_scripts_in_labels()
    {
        foreach (var t in StandardPrintTemplates.List())
        {
            var body = StandardPrintTemplates.Body(t.DocumentType, t.Paper, t.Language)!;
            var texts = Regex.Matches(body, "\"text\":\"([^\"]*)\"").Select(m => Regex.Replace(m.Groups[1].Value, @"\{\{[^}]*\}\}", "")).ToList();
            var hasArabic = texts.Any(x => Regex.IsMatch(x, "[\\u0600-\\u06FF]"));
            Assert.Equal(t.Language == "ar", hasArabic);
        }
    }

    [Theory]
    [InlineData(PaperSize.A4, 595f, 842f)]
    [InlineData(PaperSize.A5, 420f, 595f)]
    public void Paper_geometry_matches_the_contract(PaperSize paper, float w, float h)
    {
        var g = PrintPageGeometry.For(paper);
        Assert.Equal((w, h, false), (g.Width, g.Height, g.Continuous));
    }

    [Fact]
    public void Thermal_widths_are_58_and_80_millimetres_and_continuous()
    {
        Assert.Equal((164f, true), (PrintPageGeometry.For(PaperSize.Thermal, 58).Width, PrintPageGeometry.For(PaperSize.Thermal, 58).Continuous));
        Assert.Equal(227f, PrintPageGeometry.For(PaperSize.Thermal, 80).Width);
        Assert.False(new PrintLayoutOptions(PaperSize.Thermal, false, 70).IsValid);
    }

    [Theory]
    [InlineData(58)]
    [InlineData(80)]
    public void Every_thermal_standard_template_lays_out_at_both_roll_widths(int mm)
    {
        foreach (var t in StandardPrintTemplates.List().Where(x => x.Paper == "thermal"))
        {
            var dict = StandardPrintTemplates.DictionaryFor(t.DocumentType)!;
            var r = PrintLayoutEngine.Layout(StandardPrintTemplates.Body(t.DocumentType, "thermal", t.Language)!, dict, Sample(dict), new PrintLayoutOptions(PaperSize.Thermal, t.Language == "ar", mm));
            Assert.True(r.IsOk, $"{t.DocumentType}/{t.Language}/{mm}: {r.Error}");
            Assert.All(r.Pages, p => Assert.Equal(mm == 58 ? 164f : 227f, p.Width));
        }
    }

    // ---- DATA-07: designer contract ----
    private static PrintRenderData Sample(PrintDataDictionary d) => new(
        d.Scalars.ToDictionary(s => s, s => (string?)(s == "barcode_code128.number" ? "DOC-1" : "v"), StringComparer.Ordinal),
        d.Lists.ToDictionary(kv => kv.Key, kv => (IReadOnlyList<IReadOnlyDictionary<string, string?>>)[kv.Value.ToDictionary(f => f, f => (string?)"1", StringComparer.Ordinal)], StringComparer.Ordinal));

    private sealed class Dicts : IPrintDataDictionaryProvider { public PrintDataDictionary? For(string t) => StandardPrintTemplates.DictionaryFor(t); }
    private sealed class Who(params string[] permissions) : IPrintTemplatePrincipalSource
    {
        public PrintTemplatePrincipal? Current => permissions.Length == 1 && permissions[0] == "-" ? null : new(Guid.NewGuid(), Guid.NewGuid(), new HashSet<string>(permissions));
    }
    private static PrintTemplateLifecycle Life(params string[] permissions) => new(null!, new Who(permissions), new Dicts());

    [Fact]
    public void The_dictionary_provider_serves_all_six_types_and_nothing_else()
    {
        var p = new Dicts();
        foreach (var t in StandardPrintTemplates.Types) Assert.NotNull(p.For(t));
        Assert.Equal(6, StandardPrintTemplates.Types.Count);
        Assert.Null(p.For("invoice_x"));
    }

    [Fact]
    public void Check_accepts_every_standard_body_and_refuses_foreign_fields_and_unknown_types()
    {
        var life = Life();
        foreach (var t in StandardPrintTemplates.List()) Assert.Empty(life.Check(t.DocumentType, StandardPrintTemplates.Body(t.DocumentType, t.Paper, t.Language)));
        var foreign = "{\"v\":1,\"nodes\":[{\"t\":\"text\",\"text\":\"{{doc.party_balance}}\"}]}";
        Assert.NotEmpty(life.Check("commercial_document", foreign));
        Assert.NotEmpty(life.Check("stock_document", "{\"v\":1,\"nodes\":[{\"t\":\"text\",\"text\":\"{{doc.total_gross}}\"}]}"));   // a commercial field is not a stock field
        Assert.Equal("document_type_not_registered", Assert.Single(life.Check("nope", "{}")).Code);
    }

    [Fact]
    public void Preview_needs_the_design_permission_and_a_principal()
    {
        var body = StandardPrintTemplates.Body("stock_document", "a4", "en")!;
        var data = Sample(StandardPrintTemplates.DictionaryFor("stock_document")!);
        Assert.Equal((ConfigStatus.Forbidden, "principal_required"), (Life("-").Preview("stock_document", body, data, true).Status, Life("-").Preview("stock_document", body, data, true).Code));
        Assert.Equal("permission_denied", Life(PrintTemplatePermissions.Print).Preview("stock_document", body, data, true).Code);
        Assert.Equal("document_type_not_registered", Life(PrintTemplatePermissions.Design).Preview("nope", body, data, true).Code);
        Assert.True(Life(PrintTemplatePermissions.Design).Preview("stock_document", body, data, true).IsOk);
    }

    [Fact]
    public void Preview_renders_every_standard_template_as_html_and_text_and_escapes_values()
    {
        var life = Life(PrintTemplatePermissions.Design);
        foreach (var t in StandardPrintTemplates.List())
        {
            var dict = StandardPrintTemplates.DictionaryFor(t.DocumentType)!;
            var body = StandardPrintTemplates.Body(t.DocumentType, t.Paper, t.Language)!;
            Assert.True(life.Preview(t.DocumentType, body, Sample(dict), true).IsOk, $"{t.DocumentType}/{t.Paper}/{t.Language} html");
            Assert.True(life.Preview(t.DocumentType, body, Sample(dict), false).IsOk, $"{t.DocumentType}/{t.Paper}/{t.Language} text");
        }
        var d2 = StandardPrintTemplates.DictionaryFor("cash_transfer")!;
        var hostile = new PrintRenderData(Sample(d2).Scalars.ToDictionary(kv => kv.Key, kv => (string?)"<script>alert(1)</script>\"'", StringComparer.Ordinal), Sample(d2).Lists);
        var html = life.Preview("cash_transfer", StandardPrintTemplates.Body("cash_transfer", "a4", "ar")!, hostile, true).Value!;
        Assert.DoesNotContain("<script>", html);
        Assert.Contains("dir=\"rtl\"", html);
    }

    [Fact]
    public void Preview_with_a_missing_value_is_an_error_never_a_silent_blank()
    {
        var d = StandardPrintTemplates.DictionaryFor("stock_document")!;
        var data = Sample(d);
        var missing = new PrintRenderData(data.Scalars.Where(kv => kv.Key != "doc.number").ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal), data.Lists);
        var r = Life(PrintTemplatePermissions.Design).Preview("stock_document", StandardPrintTemplates.Body("stock_document", "a4", "en")!, missing, true);
        Assert.False(r.IsOk);
        Assert.Equal("placeholder_value_missing", r.Code);
    }
}
