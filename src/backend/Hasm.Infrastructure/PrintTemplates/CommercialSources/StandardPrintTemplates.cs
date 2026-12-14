using System.Text.Json;
using System.Text.Json.Nodes;
using Hasm.Infrastructure.PrintTemplates.Documents;
using Hasm.Infrastructure.PrintTemplates.Sources;

namespace Hasm.Infrastructure.PrintTemplates.CommercialSources;

/// <summary>One standard template as offered for adoption (data only; nothing is created or published by listing it).</summary>
public sealed record StandardTemplateInfo(string DocumentType, string Paper, string Language, int Version);

/// <summary>
/// LW-M14 M-D: ready layouts in the CLOSED vocabulary of the merged engine (text, el, each, placeholders, barcode_code128.number) for every printable type, for A4, A5 and thermal, Arabic (RTL) and English.
/// Pure code: a company adopts one by saving it through the EXISTING template create and publish routes; nothing here is ever auto-published or auto-activated.
/// </summary>
public static class StandardPrintTemplates
{
    public const int Version = 1;
    public static readonly IReadOnlyList<string> Papers = ["a4", "a5", "thermal"];
    public static readonly IReadOnlyList<string> Languages = ["en", "ar"];

    private sealed record Field(string Path, string En, string Ar);
    private sealed record Col(string Name, string En, string Ar, bool Numeric, bool Thermal);
    private sealed record Spec(string Type, string TitleEn, string TitleAr, Field[] Head, Col[] Cols, Field[] Totals);

    private static Col C(string n, string en, string ar, bool num = false, bool thermal = true) => new(n, en, ar, num, thermal);
    private static Field F(string p, string en, string ar) => new(p, en, ar);

    private static readonly Spec[] Specs =
    [
        new(PrintDocumentTypes.JournalEntry, "Journal entry", "قيد يومية",
            [F("doc.number", "Number", "الرقم"), F("doc.date", "Date", "التاريخ"), F("doc.description", "Description", "البيان"), F("doc.currency", "Currency", "العملة"), F("doc.status", "Status", "الحالة")],
            [C("line_no", "#", "م", thermal: false), C("account", "Account", "الحساب"), C("description", "Description", "البيان", thermal: false), C("debit", "Debit", "مدين", true), C("credit", "Credit", "دائن", true)],
            [F("doc.debit_total", "Total debit", "إجمالي المدين"), F("doc.credit_total", "Total credit", "إجمالي الدائن")]),
        new(PrintDocumentTypes.CashVoucher, "Cash voucher", "سند نقدي",
            [F("doc.number", "Number", "الرقم"), F("doc.kind", "Kind", "النوع"), F("doc.date", "Date", "التاريخ"), F("doc.account", "Cash account", "حساب النقد"), F("doc.party", "Party", "الطرف"),
             F("doc.currency", "Currency", "العملة"), F("doc.reference", "Reference", "المرجع"), F("doc.note", "Note", "ملاحظة"), F("doc.status", "Status", "الحالة")],
            [C("line_no", "#", "م", thermal: false), C("account", "Account", "الحساب"), C("description", "Description", "البيان", thermal: false), C("amount", "Amount", "المبلغ", true)],
            [F("doc.total", "Total", "الإجمالي")]),
        new(ExtendedPrintDocumentTypes.StockDocument, "Stock document", "سند مخزني",
            [F("doc.number", "Number", "الرقم"), F("doc.kind", "Kind", "النوع"), F("doc.date", "Date", "التاريخ"), F("doc.branch", "Branch", "الفرع"), F("doc.source_warehouse", "From warehouse", "من مستودع"),
             F("doc.target_warehouse", "To warehouse", "إلى مستودع"), F("doc.reference", "Reference", "المرجع"), F("doc.note", "Note", "ملاحظة"), F("doc.status", "Status", "الحالة")],
            [C("line_no", "#", "م", thermal: false), C("item", "Item", "الصنف"), C("unit", "Unit", "الوحدة"), C("quantity", "Quantity", "الكمية", true), C("base_quantity", "Base qty", "الكمية الأساسية", true, false), C("notes", "Notes", "ملاحظات", false, false)],
            []),
        new(ExtendedPrintDocumentTypes.Stocktake, "Stocktake", "جرد مخزني",
            [F("doc.number", "Number", "الرقم"), F("doc.date", "Count date", "تاريخ الجرد"), F("doc.branch", "Branch", "الفرع"), F("doc.warehouse", "Warehouse", "المستودع"), F("doc.reference", "Reference", "المرجع"),
             F("doc.note", "Note", "ملاحظة"), F("doc.status", "Status", "الحالة")],
            [C("line_no", "#", "م", thermal: false), C("item", "Item", "الصنف"), C("unit", "Unit", "الوحدة", thermal: false), C("counted_quantity", "Counted", "المعدود", true), C("book_quantity", "Book", "الدفتري", true, false),
             C("variance", "Variance", "الفرق", true), C("reason", "Reason", "السبب", false, false)],
            []),
        new(ExtendedPrintDocumentTypes.CashTransfer, "Cash transfer", "تحويل نقدي",
            [F("doc.number", "Number", "الرقم"), F("doc.date", "Date", "التاريخ"), F("doc.branch", "Branch", "الفرع"), F("doc.from_account", "From account", "من حساب"), F("doc.to_account", "To account", "إلى حساب"),
             F("doc.currency", "Currency", "العملة"), F("doc.reference", "Reference", "المرجع"), F("doc.note", "Note", "ملاحظة"), F("doc.status", "Status", "الحالة")],
            [C("line_no", "#", "م", thermal: false), C("account", "Account", "الحساب"), C("debit", "Debit", "مدين", true), C("credit", "Credit", "دائن", true)],
            [F("doc.amount", "Amount", "المبلغ")]),
        new(ExtendedPrintDocumentTypes.CommercialDocument, "Commercial document", "مستند تجاري",
            [F("doc.number", "Number", "الرقم"), F("doc.type", "Type", "النوع"), F("doc.date", "Date", "التاريخ"), F("doc.party", "Party", "الطرف"), F("doc.branch", "Branch", "الفرع"),
             F("doc.currency", "Currency", "العملة"), F("doc.note", "Note", "ملاحظة"), F("doc.status", "Status", "الحالة")],
            [C("line_no", "#", "م", thermal: false), C("item", "Item", "الصنف"), C("unit", "Unit", "الوحدة", thermal: false), C("quantity", "Quantity", "الكمية", true), C("warehouse", "Warehouse", "المستودع", false, false), C("line_net", "Net", "الصافي", true)],
            [F("doc.total_net", "Total net", "الصافي"), F("doc.total_tax", "Total tax", "الضريبة"), F("doc.total_gross", "Total", "الإجمالي")]),
    ];

    public static IReadOnlyList<string> Types => [.. Specs.Select(s => s.Type)];

    /// <summary>The dictionary of every printable type (merged and extended).</summary>
    public static PrintDataDictionary? DictionaryFor(string type) => type switch
    {
        PrintDocumentTypes.JournalEntry => PrintDocumentDictionaries.Journal,
        PrintDocumentTypes.CashVoucher => PrintDocumentDictionaries.Voucher,
        ExtendedPrintDocumentTypes.StockDocument => StockDocumentPrintSource.Layout,
        ExtendedPrintDocumentTypes.Stocktake => StocktakePrintSource.Layout,
        ExtendedPrintDocumentTypes.CashTransfer => CashTransferPrintSource.Layout,
        ExtendedPrintDocumentTypes.CommercialDocument => CommercialDocumentPrintSource.Layout,
        _ => null,
    };

    public static IReadOnlyList<StandardTemplateInfo> List() =>
        [.. from s in Specs from p in Papers from l in Languages select new StandardTemplateInfo(s.Type, p, l, Version)];

    /// <summary>The template body (JSON text) or null for an unknown type, paper or language.</summary>
    public static string? Body(string type, string paper, string language)
    {
        var spec = Specs.FirstOrDefault(s => s.Type == type);
        if (spec is null || !Papers.Contains(paper) || !Languages.Contains(language)) return null;
        var ar = language == "ar";
        var thermal = paper == "thermal";
        string L(string en, string arabic) => ar ? arabic : en;

        static JsonObject Text(string t) => new() { ["t"] = "text", ["text"] = t };
        static JsonObject El(string tag, JsonObject? attrs, params JsonNode[] kids)
        {
            var o = new JsonObject { ["t"] = "el", ["tag"] = tag };
            if (attrs is not null) o["attrs"] = attrs;
            o["nodes"] = new JsonArray(kids);
            return o;
        }
        static JsonObject Attr(string k, string v) => new() { [k] = v };

        var kids = new List<JsonNode> { El("h1", null, Text(L(spec.TitleEn, spec.TitleAr))) };
        foreach (var f in spec.Head) kids.Add(El("p", null, El("strong", null, Text(L(f.En, f.Ar) + ": ")), Text("{{" + f.Path + "}}")));
        var cols = spec.Cols.Where(c => !thermal || c.Thermal).ToArray();
        // The "num" class draws a run in the Latin face only (PrintTextMetrics.Runs): right for numeric DATA cells, wrong for headings, which are words (Arabic in the Arabic templates) and would render as missing-glyph boxes. Headings keep the alignment only (review M-1).
        JsonObject? CellAttrs(Col c, bool heading)
        {
            if (!c.Numeric) return null;
            var a = new JsonObject();
            if (!heading) a["class"] = "num";
            a["align"] = ar ? "left" : "right";
            return a;
        }
        kids.Add(El("table", null,
            El("thead", null, El("tr", null, [.. cols.Select(c => (JsonNode)El("th", CellAttrs(c, true), Text(L(c.En, c.Ar))))])),
            El("tbody", null, new JsonObject
            {
                ["t"] = "each", ["over"] = "lines",
                ["nodes"] = new JsonArray(El("tr", null, [.. cols.Select(c => (JsonNode)El("td", CellAttrs(c, false), Text("{{item." + c.Name + "}}")))])),
            })));
        kids.Add(El("hr", null));
        foreach (var t in spec.Totals) kids.Add(El("p", null, El("strong", null, Text(L(t.En, t.Ar) + ": ")), Text("{{" + t.Path + "}}")));
        kids.Add(El("p", Attr("align", "center"), Text("{{barcode_code128.number}}")));
        var root = new JsonObject { ["v"] = 1, ["nodes"] = new JsonArray(El("div", Attr("dir", ar ? "rtl" : "ltr"), [.. kids])) };
        return root.ToJsonString(new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }
}
