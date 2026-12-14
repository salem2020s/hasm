using Hasm.Infrastructure.Cash;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.PrintTemplates;
using Hasm.Infrastructure.PrintTemplates.Documents;
using Hasm.Infrastructure.PrintTemplates.Layout;
using Pv = Hasm.Infrastructure.CompanyDatabase.CompanySchema.PrintTemplateVersion;
using Ps = Hasm.Infrastructure.CompanyDatabase.CompanySchema.PrintTemplateSeal;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// LW-M12 M-A phase 3.26 P3: <see cref="DocumentPrintService"/> over the real PostgreSQL print template service (company 0075) and the real <c>JournalService</c> as the only source of printed figures. Written by Local, run through
/// <c>scripts/test-pg/local-pg-test.sh --class DocumentPrintServiceTests</c> on the isolated cluster.
/// </summary>
public class DocumentPrintServiceTests : B6TestBase
{
    private sealed class Principals : IPrintTemplatePrincipalSource { public PrintTemplatePrincipal? Current { get; set; } }

    private PrintTemplateService Svc = null!;
    private DocumentPrintService Print = null!;
    private PrintTemplateLifecycle Life = null!;
    private Principals Who = null!;

    private static readonly string[] All = [PrintTemplatePermissions.Design, PrintTemplatePermissions.Publish, PrintTemplatePermissions.Retire, PrintTemplatePermissions.Print];

    private async Task Prep(params string[] permissions)
    {
        await PrepareB6();
        Svc = new PrintTemplateService(Resolver, Atx, Clock);
        Who = new Principals { Current = new PrintTemplatePrincipal(Admin.Id, Company.Id, new HashSet<string>(permissions.Length == 0 ? All : permissions)) };
        var dicts = new PrintDocumentDictionaries();
        var port = new PrintTemplateServicePort(Svc);
        Life = new PrintTemplateLifecycle(port, Who, dicts);
        Print = new DocumentPrintService(port, new PrintTemplateServiceCatalog(Svc), new ServicePrintDocumentSource(JMg, new CashVoucherManagementService(Rbac, new CashVoucherService(Resolver, Atx, Clock))), Life, Who, dicts);
    }

    private static string Q(string s) => System.Text.Json.JsonSerializer.Serialize(s);

    private static string JournalBody(string title) => "{\"v\":1,\"nodes\":[" +
        "{\"t\":\"el\",\"tag\":\"h1\",\"nodes\":[{\"t\":\"text\",\"text\":" + Q(title + " {{doc.number}}") + "}]}," +
        "{\"t\":\"el\",\"tag\":\"p\",\"nodes\":[{\"t\":\"text\",\"text\":\"{{doc.date}} {{doc.currency}} {{doc.total}}\"}]}," +
        "{\"t\":\"text\",\"text\":\"{{barcode_code128.number}}\"}," +
        "{\"t\":\"el\",\"tag\":\"table\",\"nodes\":[{\"t\":\"el\",\"tag\":\"thead\",\"nodes\":[{\"t\":\"el\",\"tag\":\"tr\",\"nodes\":[{\"t\":\"el\",\"tag\":\"th\",\"nodes\":[{\"t\":\"text\",\"text\":\"Debit\"}]},{\"t\":\"el\",\"tag\":\"th\",\"nodes\":[{\"t\":\"text\",\"text\":\"Credit\"}]}]}]}," +
        "{\"t\":\"each\",\"over\":\"lines\",\"nodes\":[{\"t\":\"el\",\"tag\":\"tr\",\"nodes\":[{\"t\":\"el\",\"tag\":\"td\",\"attrs\":{\"class\":\"num\"},\"nodes\":[{\"t\":\"text\",\"text\":\"{{item.debit}}\"}]},{\"t\":\"el\",\"tag\":\"td\",\"attrs\":{\"class\":\"num\"},\"nodes\":[{\"t\":\"text\",\"text\":\"{{item.credit}}\"}]}]}]}]}]}";

    private async Task<PrintTemplateView> Template(string code = "JV-A4", PaperSize paper = PaperSize.A4) =>
        Ok(await Svc.CreateAsync(Actor, Company.Id, new PrintTemplateInput(code, PrintDocumentTypes.JournalEntry, paper, "قيد", "Journal"))).Let(t => t);

    private async Task<(PrintTemplateView Template, Guid Entry)> Ready(decimal amount = 1234.567m)
    {
        var t = await Template();
        Ok(await Life.PublishAsync(t.Id, JournalBody("Journal")));
        var posted = await Posted(Simple(amount: amount));
        return (t, posted.Header.Id);
    }

    [PostgresFact]
    public async Task First_print_seals_once_and_the_reprint_after_a_newer_version_is_byte_identical_and_uses_the_sealed_version()
    {
        await Prep();
        var (t, entry) = await Ready();
        var first = Ok(await Print.PrintAsync(PrintDocumentTypes.JournalEntry, entry, PaperSize.A4, "en"));
        Assert.True(first.FirstPrint); Assert.Equal(1, first.Version);
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(first.Pdf, 0, 4));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Ps.Table}"));
        Ok(await Life.PublishAsync(t.Id, JournalBody("CHANGED LAYOUT")));
        var again = Ok(await Print.PrintAsync(PrintDocumentTypes.JournalEntry, entry, PaperSize.A4, "en"));
        Assert.False(again.FirstPrint); Assert.Equal(1, again.Version);
        Assert.Equal(first.Pdf, again.Pdf);
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Ps.Table}"));
        var seal = (await Svc.GetSealAsync(Company.Id, PrintDocumentTypes.JournalEntry, entry))!;
        Assert.Equal((1, PrintTemplateService.BodyHash(JournalBody("Journal"))), (seal.Version, seal.BodySha256));
        Assert.Equal(1L, await Events(PrintTemplateAuditEvents.DocumentSealed));
    }

    [PostgresFact]
    public async Task A_user_without_the_document_view_permission_gets_not_found_and_nothing_is_sealed_and_a_delivered_print_is_audited()   // review H-1 and M-2 of LW-M12
    {
        await Prep();
        var (_, entry) = await Ready();
        Who.Current = new PrintTemplatePrincipal(Guid.NewGuid(), Company.Id, new HashSet<string>(All));          // holds the print permission, is nobody in the company: no journal.view anywhere
        var denied = await Print.PrintAsync(PrintDocumentTypes.JournalEntry, entry, PaperSize.A4, "en");
        Assert.Equal((ConfigStatus.NotFound, "print_document_not_found"), (denied.Status, denied.Code));          // answered like a missing document: no existence leak
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Ps.Table}"));                                    // and no permanent seal written on a document the user may not see
        Assert.Equal(0L, await Events(PrintTemplateAuditEvents.DocumentPrinted));
        Who.Current = new PrintTemplatePrincipal(Admin.Id, Company.Id, new HashSet<string>(All));                 // the company administrator holds journal.view
        Ok(await Print.PrintAsync(PrintDocumentTypes.JournalEntry, entry, PaperSize.A4, "en"));
        Assert.Equal(1L, await Events(PrintTemplateAuditEvents.DocumentPrinted));
    }

    [PostgresFact]
    public async Task Printed_figures_are_exactly_the_journal_services_decimals()
    {
        await Prep();
        var (_, entry) = await Ready(1234.567m);
        var view = (await Journal.GetAsync(Company.Id, entry))!;
        var data = PrintDocumentDictionaries.FromJournal(view, false);
        var layout = PrintLayoutEngine.Layout(JournalBody("Journal"), PrintDocumentDictionaries.Journal, data.Render, new PrintLayoutOptions(PaperSize.A4, false));
        Assert.True(layout.IsOk, layout.Error);
        var texts = layout.Pages.SelectMany(p => p.Ops.OfType<PrintTextOp>()).Select(o => o.Text).ToList();
        Assert.Contains("1,234.567", texts);                                                  // debit and credit sides, grouped, three decimals kept
        Assert.Equal(2, texts.Count(x => x == "1,234.567"));
        Assert.Contains(texts, x => x.Contains("1,234.567") && x.Contains("JOD"));           // the total line
        Assert.Contains(view.Header.Number!, texts);                                         // the human readable barcode text
        Assert.Contains(layout.Pages[0].Ops, o => o is PrintBarOp);
    }

    [PostgresFact]
    public async Task A_tampered_stored_body_is_refused_on_reprint_and_nothing_is_rendered()
    {
        await Prep();
        var (_, entry) = await Ready();
        Ok(await Print.PrintAsync(PrintDocumentTypes.JournalEntry, entry, null, "en"));
        await Sql($"ALTER TABLE {Pv.Table} DISABLE TRIGGER USER; UPDATE {Pv.Table} SET {Pv.Body} = replace({Pv.Body}, 'Journal', 'Forged'); ALTER TABLE {Pv.Table} ENABLE TRIGGER USER");
        var r = await Print.PrintAsync(PrintDocumentTypes.JournalEntry, entry, null, "en");
        Fails(r, ConfigStatus.Conflict, "sealed_body_integrity_failed");
    }

    [PostgresFact]
    public async Task An_inactive_template_cannot_seal_a_new_document_but_documents_already_sealed_still_reprint()
    {
        await Prep();
        var (t, entry) = await Ready();
        var first = Ok(await Print.PrintAsync(PrintDocumentTypes.JournalEntry, entry, null, "en"));
        Ok(await Life.RetireAsync(t.Id, (await Svc.GetAsync(Company.Id, t.Id))!.Revision));
        var reprint = Ok(await Print.PrintAsync(PrintDocumentTypes.JournalEntry, entry, null, "en"));
        Assert.Equal(first.Pdf, reprint.Pdf);
        var other = (await Posted(Simple(amount: 5m))).Header.Id;
        Fails(await Print.PrintAsync(PrintDocumentTypes.JournalEntry, other, null, "en"), ConfigStatus.NotFound, "print_template_not_found");
        Fails(await Life.SealAsync(PrintDocumentTypes.JournalEntry, other, t.Id, 1), ConfigStatus.Conflict, "print_template_inactive");
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Ps.Table}"));
    }

    [PostgresFact]
    public async Task A_draft_entry_is_not_printed_or_sealed()
    {
        await Prep();
        await Ready();
        var draft = (await Draft()).Header.Id;
        Fails(await Print.PrintAsync(PrintDocumentTypes.JournalEntry, draft, null, "en"), ConfigStatus.Conflict, "print_document_not_final");
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Ps.Table}"));
    }

    [PostgresFact]
    public async Task Permission_matrix_only_the_print_permission_prints_and_nothing_is_sealed_without_it()
    {
        await Prep();
        var (_, entry) = await Ready();
        foreach (var denied in new[] { new[] { PrintTemplatePermissions.Design }, [PrintTemplatePermissions.Publish], [PrintTemplatePermissions.Retire], Array.Empty<string>() })
        {
            Who.Current = new PrintTemplatePrincipal(Admin.Id, Company.Id, new HashSet<string>(denied));
            Fails(await Print.PrintAsync(PrintDocumentTypes.JournalEntry, entry, null, "en"), ConfigStatus.Forbidden, "permission_denied");
        }
        Who.Current = null;
        Fails(await Print.PrintAsync(PrintDocumentTypes.JournalEntry, entry, null, "en"), ConfigStatus.Forbidden, "principal_required");
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Ps.Table}"));
        Who.Current = new PrintTemplatePrincipal(Admin.Id, Company.Id, new HashSet<string> { PrintTemplatePermissions.Print });
        Ok(await Print.PrintAsync(PrintDocumentTypes.JournalEntry, entry, null, "en"));
    }

    [PostgresFact]
    public async Task Another_company_sees_neither_the_templates_the_documents_nor_the_seals()
    {
        await Prep();
        var (_, entry) = await Ready();
        Ok(await Print.PrintAsync(PrintDocumentTypes.JournalEntry, entry, null, "en"));
        var other = await ReadyCompany();
        Who.Current = new PrintTemplatePrincipal(Actor, other.Id, new HashSet<string>(All));
        // the test resolver is bound to the first company's database: the other company's data is unreachable, so every call fails CLOSED with the resolver's exception and no data (physical separation per company, D-029)
        // printing authorizes through the user's own document view permission FIRST (review H-1 of LW-M12), so the other company is refused either as a missing document (the user holds nothing there) or by the resolver; never with data
        try { Fails(await Print.PrintAsync(PrintDocumentTypes.JournalEntry, entry, null, "en"), ConfigStatus.NotFound, "print_document_not_found"); }
        catch (Hasm.Infrastructure.CompanyDatabase.CompanyDatabaseException) { /* the resolver refused: also closed */ }
        await Assert.ThrowsAsync<Hasm.Infrastructure.CompanyDatabase.CompanyDatabaseException>(() => Svc.ListAsync(other.Id, null));
        await Assert.ThrowsAsync<Hasm.Infrastructure.CompanyDatabase.CompanyDatabaseException>(() => Svc.GetSealAsync(other.Id, PrintDocumentTypes.JournalEntry, entry));
        // and the permission/principal of the first company never reaches the other one: the seal of the first company is untouched
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Ps.Table}"));
    }

    [PostgresFact]
    public async Task Concurrent_first_prints_seal_exactly_one_version_and_all_use_it()
    {
        await Prep();
        var (_, entry) = await Ready();
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Print.PrintAsync(PrintDocumentTypes.JournalEntry, entry, null, "en")));
        Assert.All(results, r => Assert.True(r.IsOk, r.Code));
        Assert.Equal(1, results.Count(r => r.Value!.FirstPrint));
        Assert.Single(results.Select(r => Convert.ToHexString(r.Value!.Pdf)).Distinct());
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Ps.Table}"));
        Assert.Equal(1L, await Events(PrintTemplateAuditEvents.DocumentSealed));
    }

    [PostgresFact]
    public async Task Two_active_templates_for_one_paper_are_refused_and_paper_choice_picks_its_own_template()
    {
        await Prep();
        var (_, entry) = await Ready();
        var thermal = await Template("JV-TH", PaperSize.Thermal);
        Ok(await Life.PublishAsync(thermal.Id, JournalBody("Receipt")));
        var second = await Template("JV-A4B");
        Ok(await Life.PublishAsync(second.Id, JournalBody("Second")));
        Fails(await Print.PrintAsync(PrintDocumentTypes.JournalEntry, entry, PaperSize.A4, "ar"), ConfigStatus.Conflict, "print_template_ambiguous");
        var r = Ok(await Print.PrintAsync(PrintDocumentTypes.JournalEntry, entry, PaperSize.Thermal, "ar", 58));
        Assert.Equal(thermal.Id, r.TemplateId);
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Ps.Table}"));
    }
}

internal static class DocumentPrintTestExtensions
{
    internal static T Let<T>(this T value, Func<T, T> f) => f(value);
}
