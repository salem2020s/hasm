using System.Globalization;
using Hasm.Infrastructure.Cash;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.PrintTemplates;
using Hasm.Infrastructure.PrintTemplates.Documents;
using Xunit;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 3.26 P3: the document print service over in-memory fakes (the PostgreSQL behaviour is covered by DocumentPrintServiceTests in the database project).</summary>
public class PrintDocumentServiceTests
{
    private static readonly Guid Company = Guid.NewGuid(), User = Guid.NewGuid();

    private sealed class Principals : IPrintTemplatePrincipalSource { public PrintTemplatePrincipal? Current { get; set; } }

    private sealed class FakePort : IPrintTemplatePort, IPrintTemplateCatalog
    {
        public readonly List<PrintTemplateView> Templates = [];
        public readonly Dictionary<(Guid, int), PrintTemplateVersionView> Versions = [];
        public readonly Dictionary<(string, Guid), PrintTemplateSealView> Seals = [];
        public int SealCalls;
        public readonly List<int?> SealedVersions = [];
        public Task<PrintTemplateView?> GetAsync(Guid c, Guid id, CancellationToken ct) => Task.FromResult(Templates.FirstOrDefault(t => t.Id == id));
        public Task<IReadOnlyList<PrintTemplateView>> ListAsync(Guid c, string? dt, CancellationToken ct) => Task.FromResult<IReadOnlyList<PrintTemplateView>>(Templates.Where(t => dt is null || t.DocumentType == dt).ToList());
        public Task<ConfigResult<PrintTemplateVersionView>> AddVersionAsync(Guid actor, Guid c, Guid id, string body, CancellationToken ct) => throw new NotSupportedException();
        public Task<ConfigResult<PrintTemplateView>> DeactivateAsync(Guid actor, Guid c, Guid id, long rev, CancellationToken ct) => throw new NotSupportedException();
        public Task<ConfigResult<PrintTemplateView>> ReactivateAsync(Guid actor, Guid c, Guid id, long rev, CancellationToken ct) => throw new NotSupportedException();
        public Task<ConfigResult<PrintTemplateSealView>> SealDocumentAsync(Guid actor, Guid c, string type, Guid doc, Guid tid, int? version, CancellationToken ct)
        {
            SealCalls++; SealedVersions.Add(version);
            if (Seals.ContainsKey((type, doc))) return Task.FromResult(ConfigResult<PrintTemplateSealView>.Fail(ConfigStatus.Conflict, "document_already_sealed"));
            var v = Versions[(tid, version!.Value)];
            var s = new PrintTemplateSealView(type, doc, tid, v.Version, v.BodySha256, actor, DateTimeOffset.UnixEpoch);
            Seals[(type, doc)] = s;
            return Task.FromResult(ConfigResult<PrintTemplateSealView>.Ok(s));
        }
        public Task<PrintTemplateSealView?> GetSealAsync(Guid c, string type, Guid doc, CancellationToken ct) => Task.FromResult(Seals.GetValueOrDefault((type, doc)));
        public Task<PrintTemplateVersionView?> GetVersionAsync(Guid c, Guid tid, int version, CancellationToken ct) => Task.FromResult(Versions.GetValueOrDefault((tid, version)));
        public readonly List<(string Type, Guid Doc, Guid Tpl, int Version, bool First)> Audited = [];
        public bool AuditFails;
        public Task AuditPrintAsync(Guid actor, Guid c, string type, Guid doc, Guid tid, int version, bool first, CancellationToken ct) { if (AuditFails) throw new InvalidOperationException("audit down"); Audited.Add((type, doc, tid, version, first)); return Task.CompletedTask; }

        public PrintTemplateView AddTemplate(PaperSize paper = PaperSize.A4, bool active = true, string type = PrintDocumentTypes.JournalEntry)
        {
            var t = new PrintTemplateView(Guid.NewGuid(), "T" + Templates.Count, type, paper, "ن", "n", active, 1, 0);
            Templates.Add(t); return t;
        }
        public PrintTemplateVersionView AddVersion(PrintTemplateView t, string body)
        {
            var n = Templates.Single(x => x.Id == t.Id).LatestVersion + 1;
            var v = new PrintTemplateVersionView(t.Id, n, body, PrintTemplateService.BodyHash(body), User, DateTimeOffset.UnixEpoch);
            Versions[(t.Id, n)] = v;
            Templates[Templates.FindIndex(x => x.Id == t.Id)] = Templates.Single(x => x.Id == t.Id) with { LatestVersion = n };
            return v;
        }
    }

    private sealed class Source(Func<bool, PrintDocumentData?> load) : IPrintDocumentSource
    {
        public Task<PrintDocumentData?> LoadAsync(Guid c, Guid user, string type, Guid id, bool ar, CancellationToken ct) => Task.FromResult(load(ar));
    }

    private static string Body(string text) => PrintLayoutEngineTests.Body(PrintLayoutEngineTests.El("p", PrintLayoutEngineTests.Text(text)));

    private static PrintDocumentData Doc(Guid id, bool final = true, string number = "JV-1") => new(PrintDocumentTypes.JournalEntry, id, number, final, new PrintRenderData(
        new Dictionary<string, string?> { ["doc.number"] = number, ["doc.date"] = "2026-03-10", ["doc.description"] = "d", ["doc.currency"] = "JOD", ["doc.total"] = "100.000", ["doc.debit_total"] = "100.000", ["doc.credit_total"] = "100.000", ["barcode_code128.number"] = number },
        new Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, string?>>> { ["lines"] = [] }));

    private static (DocumentPrintService Svc, FakePort Port, Principals Who) Build(Func<bool, PrintDocumentData?>? load = null, params string[] perms)
    {
        var port = new FakePort();
        var who = new Principals { Current = new PrintTemplatePrincipal(User, Company, new HashSet<string>(perms.Length == 0 ? [PrintTemplatePermissions.Print] : perms)) };
        var dicts = new PrintDocumentDictionaries();
        var life = new PrintTemplateLifecycle(port, who, dicts);
        var src = new Source(load ?? (_ => Doc(Guid.Empty)));
        return (new DocumentPrintService(port, port, src, life, who, dicts), port, who);
    }

    [Fact]
    public async Task FirstPrintSealsTheLatestVersionOnceAndReprintUsesTheSealedVersionByteIdentical()
    {
        var id = Guid.NewGuid();
        var (svc, port, _) = Build(_ => Doc(id));
        var t = port.AddTemplate(); port.AddVersion(t, Body("Voucher {{doc.number}} total {{doc.total}}"));
        var first = await svc.PrintAsync(PrintDocumentTypes.JournalEntry, id, PaperSize.A4, "en");
        Assert.True(first.IsOk, first.Code);
        Assert.True(first.Value!.FirstPrint); Assert.Equal(1, first.Value.Version);
        port.AddVersion(t, Body("CHANGED {{doc.number}}"));                              // a later version exists
        var second = await svc.PrintAsync(PrintDocumentTypes.JournalEntry, id, PaperSize.A4, "en");
        Assert.True(second.IsOk, second.Code);
        Assert.False(second.Value!.FirstPrint); Assert.Equal(1, second.Value.Version);
        Assert.Equal(first.Value.Pdf, second.Value.Pdf);                                 // historic reproduction: identical bytes
        Assert.Equal(1, port.SealCalls);                                                 // sealed exactly once
        Assert.Equal("journal_entry-JV-1.pdf", first.Value.FileName);
    }

    [Fact]
    public async Task ALayoutFailureNeverLeavesASealOnTheDocument()   // review M-1 of LW-M12
    {
        var id = Guid.NewGuid();
        var (svc, port, _) = Build(_ => Doc(id, number: "€€"));                      // a character Code 128 cannot encode: the layout fails
        var t = port.AddTemplate(); port.AddVersion(t, Body("{{barcode_code128.number}}"));
        var r = await svc.PrintAsync(PrintDocumentTypes.JournalEntry, id, PaperSize.A4, "en");
        Assert.False(r.IsOk);
        Assert.StartsWith("print_layout_failed:", r.Code);
        Assert.Equal(0, port.SealCalls);                                             // nothing was sealed
        Assert.Empty(port.Seals);
        Assert.Empty(port.Audited);                                                  // nothing was delivered
        port.AddVersion(t, Body("{{doc.number}}"));                                  // the template is corrected: the same document now prints and seals the fixed version
        var ok = await svc.PrintAsync(PrintDocumentTypes.JournalEntry, id, PaperSize.A4, "en");
        Assert.True(ok.IsOk, ok.Code);
        Assert.Equal(2, ok.Value!.Version);
    }

    [Fact]
    public async Task EveryDeliveredPdfIsAuditedAndAFailedAuditRefusesDelivery()   // review M-2 of LW-M12
    {
        var id = Guid.NewGuid();
        var (svc, port, _) = Build(_ => Doc(id));
        var t = port.AddTemplate(); port.AddVersion(t, Body("{{doc.number}}"));
        Assert.True((await svc.PrintAsync(PrintDocumentTypes.JournalEntry, id, null, "en")).IsOk);
        Assert.True((await svc.PrintAsync(PrintDocumentTypes.JournalEntry, id, null, "en")).IsOk);
        Assert.Equal([(PrintDocumentTypes.JournalEntry, id, t.Id, 1, true), (PrintDocumentTypes.JournalEntry, id, t.Id, 1, false)], port.Audited.ToArray());
        port.AuditFails = true;
        var r = await svc.PrintAsync(PrintDocumentTypes.JournalEntry, id, null, "en");
        Assert.Equal((ConfigStatus.Conflict, "print_audit_failed"), (r.Status, r.Code));
        Assert.Null(r.Value);
    }

    [Fact]
    public async Task ADocumentTheUserMayNotSeeIsAnsweredAsMissingAndNeverSealed()   // review H-1 of LW-M12 (the source answers null for a user without the view permission)
    {
        var (svc, port, _) = Build(_ => null);
        var t = port.AddTemplate(); port.AddVersion(t, Body("{{doc.number}}"));
        var r = await svc.PrintAsync(PrintDocumentTypes.JournalEntry, Guid.NewGuid(), null, "en");
        Assert.Equal((ConfigStatus.NotFound, "print_document_not_found"), (r.Status, r.Code));
        Assert.Equal(0, port.SealCalls);
    }

    [Fact]
    public void BothDictionariesCarryTheDocumentStatusSoReversedAndVoidedDocumentsCanBeMarked()   // review M-4 of LW-M12
    {
        Assert.Contains("doc.status", PrintDocumentDictionaries.Journal.Scalars);
        Assert.Contains("doc.status", PrintDocumentDictionaries.Voucher.Scalars);
    }

    [Fact]
    public async Task TheSealedVersionIsTheOneThatWasLaidOutEvenWhenANewerOneIsPublishedMeanwhile()   // review L-1 of LW-M12
    {
        var id = Guid.NewGuid();
        var (svc, port, _) = Build(_ => Doc(id));
        var t = port.AddTemplate(); port.AddVersion(t, Body("{{doc.number}}"));
        var r = await svc.PrintAsync(PrintDocumentTypes.JournalEntry, id, null, "en");
        Assert.True(r.IsOk, r.Code);
        Assert.Equal((int?)1, port.SealedVersions.Single());                               // an explicit version is passed to the seal, never null ("latest")
    }

    [Fact]
    public void VoucherStatusIsDerivedFromTheAccountingStateAndNeverPrintsAReversalInProgressAsValid()   // review L-3 of LW-M12
    {
        static CashVoucherApprovalView A(CashVoucherAccountingState s, short? voidKind = null) => new(Guid.NewGuid(), DateTimeOffset.UnixEpoch, 1, "CV-1", Guid.NewGuid(), 4, s, voidKind is { } k ? new CashVoucherVoidView(k, "r", Guid.NewGuid(), DateTimeOffset.UnixEpoch, null) : null);
        string? S(CashVoucherAccountingState s, bool ar = false, short? k = null) => PrintDocumentDictionaries.VoucherStatus(A(s, k), "CV-1", ar);
        Assert.Equal("Approved", S(CashVoucherAccountingState.Pending));
        Assert.Equal("Approved", S(CashVoucherAccountingState.Posted));
        Assert.Equal("VOID", S(CashVoucherAccountingState.Voided, k: 1));
        Assert.Equal("REVERSED", S(CashVoucherAccountingState.Reversed, k: 2));
        Assert.Equal("REVERSAL PENDING", S(CashVoucherAccountingState.ReversalPending, k: 2));
        Assert.Equal("UNDER REVIEW", S(CashVoucherAccountingState.Inconsistent));
        Assert.Equal("ملغى", S(CashVoucherAccountingState.Voided, true, 1));
        Assert.Null(PrintDocumentDictionaries.VoucherStatus(null, null, false));
    }

    [Fact]
    public async Task ReprintStillWorksAfterTheTemplateIsRetiredButANewDocumentCannotBeSealed()
    {
        var a = Guid.NewGuid(); var b = Guid.NewGuid();
        var current = a;
        var (svc, port, _) = Build(_ => Doc(current));
        var t = port.AddTemplate(); port.AddVersion(t, Body("{{doc.number}}"));
        Assert.True((await svc.PrintAsync(PrintDocumentTypes.JournalEntry, a, null, "en")).IsOk);
        port.Templates[0] = port.Templates[0] with { IsActive = false };
        Assert.True((await svc.PrintAsync(PrintDocumentTypes.JournalEntry, a, null, "en")).IsOk);
        current = b;
        var r = await svc.PrintAsync(PrintDocumentTypes.JournalEntry, b, null, "en");
        Assert.Equal((ConfigStatus.NotFound, "print_template_not_found"), (r.Status, r.Code));   // the only template is inactive
        Assert.Single(port.Seals);
    }

    [Fact]
    public async Task TamperedStoredBodyFailsClosedOnReprint()
    {
        var id = Guid.NewGuid();
        var (svc, port, _) = Build(_ => Doc(id));
        var t = port.AddTemplate(); var v = port.AddVersion(t, Body("{{doc.number}}"));
        Assert.True((await svc.PrintAsync(PrintDocumentTypes.JournalEntry, id, null, "en")).IsOk);
        port.Versions[(t.Id, 1)] = v with { Body = Body("TAMPERED {{doc.number}}") };     // body changed, hash not
        var r = await svc.PrintAsync(PrintDocumentTypes.JournalEntry, id, null, "en");
        Assert.Equal((ConfigStatus.Conflict, "sealed_body_integrity_failed"), (r.Status, r.Code));
        port.Versions.Remove((t.Id, 1));
        var gone = await svc.PrintAsync(PrintDocumentTypes.JournalEntry, id, null, "en");
        Assert.Equal("print_template_version_not_found", gone.Code);
    }

    [Fact]
    public async Task DraftDocumentsUnknownTypesAndMissingDocumentsAreRefused()
    {
        var id = Guid.NewGuid();
        var (svc, port, _) = Build(_ => Doc(id, final: false));
        var t = port.AddTemplate(); port.AddVersion(t, Body("{{doc.number}}"));
        Assert.Equal("print_document_not_final", (await svc.PrintAsync(PrintDocumentTypes.JournalEntry, id, null, "en")).Code);
        Assert.Empty(port.Seals);
        Assert.Equal("document_type_not_registered", (await svc.PrintAsync("sales_invoice", id, null, "en")).Code);
        var (svc2, _, _) = Build(_ => null);
        Assert.Equal((ConfigStatus.NotFound, "print_document_not_found"), ((await svc2.PrintAsync(PrintDocumentTypes.JournalEntry, id, null, "en")) is var r ? (r.Status, r.Code) : default));
    }

    [Fact]
    public async Task PermissionPrincipalPaperAndLanguageAreEnforced()
    {
        var id = Guid.NewGuid();
        var (svc, port, who) = Build(_ => Doc(id), PrintTemplatePermissions.Design);
        var t = port.AddTemplate(); port.AddVersion(t, Body("{{doc.number}}"));
        Assert.Equal((ConfigStatus.Forbidden, "permission_denied"), ((await svc.PrintAsync(PrintDocumentTypes.JournalEntry, id, null, "en")) is var r ? (r.Status, r.Code) : default));
        who.Current = null;
        Assert.Equal("principal_required", (await svc.PrintAsync(PrintDocumentTypes.JournalEntry, id, null, "en")).Code);
        who.Current = new PrintTemplatePrincipal(User, Company, new HashSet<string> { PrintTemplatePermissions.Print });
        Assert.Equal("print_language_invalid", (await svc.PrintAsync(PrintDocumentTypes.JournalEntry, id, null, "fr")).Code);
        Assert.Equal("print_request_invalid", (await svc.PrintAsync(PrintDocumentTypes.JournalEntry, Guid.Empty, null, "en")).Code);
        Assert.Equal("print_template_not_found", (await svc.PrintAsync(PrintDocumentTypes.JournalEntry, id, PaperSize.A5, "en")).Code);   // no A5 template
        Assert.Empty(port.Seals);
    }

    [Fact]
    public async Task TwoActiveTemplatesForTheSamePaperAreAmbiguousNotGuessed()
    {
        var id = Guid.NewGuid();
        var (svc, port, _) = Build(_ => Doc(id));
        foreach (var _ in new[] { 1, 2 }) port.AddVersion(port.AddTemplate(), Body("{{doc.number}}"));
        Assert.Equal((ConfigStatus.Conflict, "print_template_ambiguous"), ((await svc.PrintAsync(PrintDocumentTypes.JournalEntry, id, null, "en")) is var r ? (r.Status, r.Code) : default));
        Assert.Empty(port.Seals);
    }

    [Fact]
    public async Task SealedPaperDecidesTheReprintWhateverIsAsked()
    {
        var id = Guid.NewGuid();
        var (svc, port, _) = Build(_ => Doc(id));
        var a5 = port.AddTemplate(PaperSize.A5); port.AddVersion(a5, Body("{{doc.number}}"));
        var first = await svc.PrintAsync(PrintDocumentTypes.JournalEntry, id, PaperSize.A5, "ar");
        Assert.True(first.IsOk, first.Code);
        var again = await svc.PrintAsync(PrintDocumentTypes.JournalEntry, id, PaperSize.A4, "ar");   // asks for A4, the sealed template is A5
        Assert.True(again.IsOk, again.Code);
        Assert.Equal(first.Value!.Pdf, again.Value!.Pdf);
    }

    // ---- figures come from the source services' decimals, exactly

    [Fact]
    public void PrintedFiguresEqualTheSourceDecimalsForRandomExactValues()
    {
        var rnd = new Random(7);
        for (var i = 0; i < 400; i++)
        {
            var scale = rnd.Next(0, 7);
            var d = Math.Round((decimal)(rnd.NextDouble() * 1e9), scale) * (rnd.Next(2) == 0 ? 1 : -1);
            var text = Hasm.Infrastructure.Reporting.PdfReportRenderer.FormatMoney(d, 2);
            var back = decimal.Parse(text.Replace('−', '-').Replace(",", ""), CultureInfo.InvariantCulture);
            Assert.Equal(d, back);                                  // no rounding drift, ever
        }
    }

    [Fact]
    public void JournalAndVoucherDataCarryExactlyTheDictionaryFields()
    {
        var provider = new PrintDocumentDictionaries();
        var j = provider.For(PrintDocumentTypes.JournalEntry)!;
        var v = provider.For(PrintDocumentTypes.CashVoucher)!;
        Assert.Null(provider.For("sales_invoice"));
        Assert.Contains("barcode_code128.number", j.Scalars);
        Assert.Contains("amount", v.Lists["lines"]);
        Assert.Empty(PrintTemplateValidator.Validate(Body("Doc {{doc.number}} {{doc.total}}"), j));
        Assert.NotEmpty(PrintTemplateValidator.Validate(Body("{{doc.secret}}"), j));
    }

    private sealed class OneDictionary(string type, PrintDataDictionary dict) : IPrintDataDictionaryProvider { public PrintDataDictionary? For(string documentType) => documentType == type ? dict : null; }

    [Theory]
    [InlineData("a4", "en")]
    [InlineData("a5", "en")]
    [InlineData("thermal", "en")]
    [InlineData("a4", "ar")]
    public async Task EveryStandardCommercialTemplatePrintsAnApprovedCommercialDocumentThroughTheService(string paper, string language)
    {
        var type = Hasm.Infrastructure.PrintTemplates.Sources.ExtendedPrintDocumentTypes.CommercialDocument;
        var dict = Hasm.Infrastructure.PrintTemplates.CommercialSources.StandardPrintTemplates.DictionaryFor(type)!;
        var id = Guid.NewGuid();
        var scalars = new Dictionary<string, string?>
        {
            ["doc.number"] = "SI-2026-000001", ["doc.type"] = "Supplier invoice", ["doc.date"] = "2026-06-12", ["doc.party"] = Guid.NewGuid().ToString("D"), ["doc.branch"] = Guid.NewGuid().ToString("D"),
            ["doc.currency"] = "jod", ["doc.status"] = "Approved", ["doc.note"] = null, ["doc.total_net"] = "15.75", ["doc.total_tax"] = "0.00", ["doc.total_gross"] = "15.75", ["barcode_code128.number"] = "SI-2026-000001",
        };
        var line = new Dictionary<string, string?> { ["line_no"] = "1", ["item"] = Guid.NewGuid().ToString("D"), ["unit"] = Guid.NewGuid().ToString("D"), ["quantity"] = "3.00", ["warehouse"] = Guid.NewGuid().ToString("D"), ["line_net"] = "15.75" };
        var data = new PrintRenderData(scalars, new Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, string?>>> { ["lines"] = [line] });
        var port = new FakePort();
        var who = new Principals { Current = new PrintTemplatePrincipal(User, Company, new HashSet<string>([PrintTemplatePermissions.Print])) };
        var dicts = new OneDictionary(type, dict);
        var svc = new DocumentPrintService(port, port, new Source(_ => new PrintDocumentData(type, id, "SI-2026-000001", true, data, "Approved")), new PrintTemplateLifecycle(port, who, dicts), who, dicts);
        var pp = paper == "a4" ? PaperSize.A4 : paper == "a5" ? PaperSize.A5 : PaperSize.Thermal;
        var t = port.AddTemplate(pp, true, type);
        port.AddVersion(t, Hasm.Infrastructure.PrintTemplates.CommercialSources.StandardPrintTemplates.Body(type, paper, language)!);
        var r = await svc.PrintAsync(type, id, pp, language);
        Assert.True(r.IsOk, r.Code);
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(r.Value!.Pdf, 0, 4));
    }
}
