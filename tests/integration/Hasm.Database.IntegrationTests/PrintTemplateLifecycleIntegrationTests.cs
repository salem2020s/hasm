using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.PrintTemplates;
using Pv = Hasm.Infrastructure.CompanyDatabase.CompanySchema.PrintTemplateVersion;
using Ps = Hasm.Infrastructure.CompanyDatabase.CompanySchema.PrintTemplateSeal;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// LW-M3 phase 3.26: the NEW <see cref="PrintTemplateLifecycle"/>, validator, renderer and <see cref="PrintTemplateServicePort"/> over the real PostgreSQL service (company 0075). Written by Local; registered and run by Cloud/owner on the disposable cluster only.
/// The existing data-model coverage is <see cref="PrintTemplateTests"/>. The key new question answered here: does a body validated and rendered in memory survive the PostgreSQL round trip byte-for-byte, so the seal hash re-check holds?
/// </summary>
public class PrintTemplateLifecycleIntegrationTests : B6TestBase
{
    private sealed class Principals : IPrintTemplatePrincipalSource { public PrintTemplatePrincipal? Current { get; set; } }
    private sealed class Dicts : IPrintDataDictionaryProvider
    {
        public static readonly PrintDataDictionary Invoice = new(["doc.number", "doc.customer"], new Dictionary<string, IReadOnlySet<string>> { ["lines"] = new HashSet<string> { "name", "qty" } });
        public PrintDataDictionary? For(string documentType) => documentType == "sales_invoice" ? Invoice : null;
    }

    private PrintTemplateService Svc = null!;
    private PrintTemplateLifecycle Life = null!;
    private Principals Who = null!;

    private async Task Prep(params string[] permissions)
    {
        await PrepareB6();
        Svc = new PrintTemplateService(Resolver, Atx, Clock);
        Who = new Principals { Current = new PrintTemplatePrincipal(Actor, Company.Id, new HashSet<string>(permissions)) };
        Life = new PrintTemplateLifecycle(new PrintTemplateServicePort(Svc), Who, new Dicts());
    }

    private static string Body(string text) => "{\"v\":1,\"nodes\":[{\"t\":\"el\",\"tag\":\"p\",\"attrs\":{\"dir\":\"rtl\"},\"nodes\":[{\"t\":\"text\",\"text\":" + System.Text.Json.JsonSerializer.Serialize(text) + "}]}]}";
    private static PrintRenderData Data() => new(new Dictionary<string, string?> { ["doc.number"] = "INV-<1>", ["doc.customer"] = "عميل" }, new Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, string?>>> { ["lines"] = [] });
    private async Task<PrintTemplateView> NewTemplate(string code = "INV-A4") => Ok(await Svc.CreateAsync(Actor, Company.Id, new PrintTemplateInput(code, "sales_invoice", PaperSize.A4, "فاتورة", "Invoice")));

    [PostgresFact]
    public async Task Publish_stores_only_validated_bodies_and_the_stored_hash_matches_the_body()
    {
        await Prep(PrintTemplatePermissions.Publish);
        var t = await NewTemplate();
        var evil = await Life.PublishAsync(t.Id, "{\"v\":1,\"nodes\":[{\"t\":\"el\",\"tag\":\"script\"}]}");
        Fails(evil, ConfigStatus.Invalid, "print_template_body_invalid");
        Assert.Equal([("body", "tag_not_allowed")], evil.Fields!.Select(f => (f.Field, f.Code)));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Pv.Table}"));                          // nothing reached the table
        var body = Body("Invoice {{doc.number}} for {{doc.customer}}");
        var v = Ok(await Life.PublishAsync(t.Id, body));
        Assert.Equal((1, PrintTemplateService.BodyHash(body)), (v.Version, v.BodySha256));
        var read = (await Svc.GetVersionAsync(Company.Id, t.Id, 1))!;
        Assert.Equal(body, read.Body);                                                                  // the round trip returns the exact text, so hashes stay comparable
        Assert.Equal(PrintTemplateService.BodyHash(read.Body), read.BodySha256);
        var v2 = Ok(await Life.PublishAsync(t.Id, Body("second")));
        Assert.Equal(2, v2.Version);
        Assert.Equal(2L, await Sql<long>($"SELECT count(*) FROM {Pv.Table}"));
    }

    [PostgresFact]
    public async Task An_unregistered_document_type_and_a_retired_template_cannot_publish()
    {
        await Prep(PrintTemplatePermissions.Publish, PrintTemplatePermissions.Retire);
        var other = Ok(await Svc.CreateAsync(Actor, Company.Id, new PrintTemplateInput("PO-A4", "purchase_order", PaperSize.A4, null, "PO")));
        Fails(await Life.PublishAsync(other.Id, Body("x")), ConfigStatus.Invalid, "document_type_not_registered");
        var t = await NewTemplate();
        var off = Ok(await Life.RetireAsync(t.Id, t.Revision));
        Assert.False(off.IsActive);
        Fails(await Life.PublishAsync(t.Id, Body("x")), ConfigStatus.Conflict, "print_template_inactive");
        Assert.True(Ok(await Life.ReactivateAsync(t.Id, off.Revision)).IsActive);
        Ok(await Life.PublishAsync(t.Id, Body("x")));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Pv.Table}"));
    }

    [PostgresFact]
    public async Task Seal_fixes_a_concrete_version_once_and_the_reprint_renders_it_after_the_hash_recheck_even_when_a_newer_version_exists()
    {
        await Prep(PrintTemplatePermissions.Publish, PrintTemplatePermissions.Print);
        var t = await NewTemplate();
        Ok(await Life.PublishAsync(t.Id, Body("Inv {{doc.number}} / {{doc.customer}}")));
        var doc = Guid.NewGuid();
        var seal = Ok(await Life.SealAsync("sales_invoice", doc, t.Id, null));                            // "latest" is resolved to a number, then fixed
        Assert.Equal(1, seal.Version);
        Ok(await Life.PublishAsync(t.Id, Body("CHANGED")));
        Fails(await Life.SealAsync("sales_invoice", doc, t.Id, 2), ConfigStatus.Conflict, "document_already_sealed");   // PostgreSQL: one seal per document
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Ps.Table}"));
        var html = Ok(await Life.RenderSealedAsync("sales_invoice", doc, Data(), true));
        Assert.Equal("<p dir=\"rtl\">Inv INV-&lt;1&gt; / عميل</p>", html);
        Assert.Equal("Inv INV-<1> / عميل\n", Ok(await Life.RenderSealedAsync("sales_invoice", doc, Data(), false)));
        Fails(await Life.RenderSealedAsync("sales_invoice", Guid.NewGuid(), Data(), true), ConfigStatus.NotFound, "print_seal_not_found");
    }

    [PostgresFact]
    public async Task Seal_refuses_an_inactive_template_a_wrong_document_type_and_a_missing_version()
    {
        await Prep(PrintTemplatePermissions.Publish, PrintTemplatePermissions.Print, PrintTemplatePermissions.Retire);
        var t = await NewTemplate();
        Ok(await Life.PublishAsync(t.Id, Body("x")));
        Fails(await Life.SealAsync("sales_invoice", Guid.NewGuid(), t.Id, 7), ConfigStatus.NotFound, "print_template_version_not_found");
        Fails(await Life.SealAsync("purchase_order", Guid.NewGuid(), t.Id, 1), ConfigStatus.Conflict, "print_template_document_type_mismatch");
        var current = (await Svc.GetAsync(Company.Id, t.Id))!;
        Ok(await Life.RetireAsync(t.Id, current.Revision));
        Fails(await Life.SealAsync("sales_invoice", Guid.NewGuid(), t.Id, 1), ConfigStatus.Conflict, "print_template_inactive");
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Ps.Table}"));
    }

    [PostgresFact]
    public async Task Without_a_principal_or_the_permission_nothing_is_written()
    {
        await Prep(PrintTemplatePermissions.Design);
        var t = await NewTemplate();
        Fails(await Life.PublishAsync(t.Id, Body("x")), ConfigStatus.Forbidden, "permission_denied");
        Who.Current = null;
        Fails(await Life.PublishAsync(t.Id, Body("x")), ConfigStatus.Forbidden, "principal_required");
        Fails(await Life.RetireAsync(t.Id, 1), ConfigStatus.Forbidden, "principal_required");
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Pv.Table}"));
        Assert.True((await Svc.GetAsync(Company.Id, t.Id))!.IsActive);
    }
}
