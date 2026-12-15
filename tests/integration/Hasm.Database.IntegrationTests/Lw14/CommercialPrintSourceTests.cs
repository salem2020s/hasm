using System.Net;
using System.Text.Json;
using Hasm.Api.Company;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.Identity;
using Hasm.Infrastructure.PrintTemplates;
using Hasm.Infrastructure.PrintTemplates.CommercialSources;
using Hasm.Infrastructure.PrintTemplates.Sources;
using Hasm.Infrastructure.Purchasing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Pv = Hasm.Infrastructure.CompanyDatabase.CompanySchema.PrintTemplateVersion;

namespace Hasm.Database.IntegrationTests;

/// <summary>Shared fixture of the LW-M14 M-D tests: the REAL host (real sessions, CSRF, permissions) with the print API as Program.cs wires it, the decorator and the commercial source on top, an approved supplier invoice.</summary>
public abstract class CommercialPrintTestBase : Lw14TestBase
{
    protected static readonly string[] PrintAll = [PrintTemplatePermissions.Design, PrintTemplatePermissions.Publish, PrintTemplatePermissions.Retire, PrintTemplatePermissions.Print];
    protected Guid BranchA, BranchB, Supplier, Item, WhA, WhB, Approver;
    protected new Guid Unit;
    protected CommercialDocumentView Approved = null!, Draft = null!;
    private int roles;

    /// <summary>Collects the host's error-level log entries (with exceptions) so a failing request explains itself; test-only, nothing in production code changes.</summary>
    private sealed class ErrorSink : ILoggerProvider
    {
        public readonly System.Collections.Concurrent.ConcurrentQueue<string> Entries = new();
        public ILogger CreateLogger(string category) => new L(this, category);
        public void Dispose() { }
        private sealed class L(ErrorSink o, string c) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel level) => level >= LogLevel.Error;
            public void Log<TState>(LogLevel level, EventId id, TState state, Exception? ex, Func<TState, Exception?, string> f) { if (IsEnabled(level)) o.Entries.Enqueue($"[{level}] {c}: {f(state, ex)} {ex}"); }
        }
    }
    private readonly ErrorSink errors = new();

    protected new Task Start() => StartLw14Async(s => { s.AddHasmPrintSources(); s.AddHasmCommercialPrintSource(); s.AddLogging(l => l.AddProvider(errors)); }, e => e.MapPrintStandardTemplateEndpoints());

    /// <summary>A failure message that carries the response body, the error code and the host's logged exceptions.</summary>
    protected string Why(string what, dynamic r) { var body = (string?)r.Body ?? ""; string? error; try { error = (string?)r.Error; } catch (Exception) { error = "(body is not JSON)"; } return $"{what}: status {r.Status}, error {error}, body {body[..Math.Min(2000, body.Length)]}, host errors: {string.Join(" || ", errors.Entries)}"; }

    protected async Task SeedAsync()
    {
        BranchA = await NewBranchId("PA"); BranchB = await NewBranchId("PB"); Supplier = await NewSupplier("PSUP1");
        (Item, Unit) = await NewItemAndUnit("PIT1"); WhA = await NewWarehouseId("PWA", BranchA); WhB = await NewWarehouseId("PWB", BranchB); Approver = await NewApprover();
        Approved = await ApprovedPurchase(PurchaseDocumentTypes.SupplierInvoice, BranchA, Supplier, Approver, new DateOnly(2026, 6, 12), WhA, (Item, Unit, 3m, 5.25m));
        var input = new CommercialDocumentInput(PurchaseDocumentTypes.SupplierInvoice, BranchA, Supplier, "jod", new DateOnly(2026, 6, 13), 1, null, "l14-draft-1", [new CommercialLineInput(Item, Unit, 1m, WhA)]);
        Draft = Ok(await FDocs.CreateAsync(Admin.Id, Company.Id, input));
    }

    /// <summary>A member who may print (company), view commercial documents (company) and view purchasing documents on branch A, plus any extra grants.</summary>
    protected async Task<UserRecord> Printer(bool purchasingOnA = true, params (string[] Codes, ScopeKind Scope, Guid? Id)[] extra)
    {
        var u = await Holder(PrintAll, ScopeKind.Company, null);
        await GrantAsync(u, [PermissionCatalog.Codes.CommercialView], ScopeKind.Company, null, "l14cv" + Interlocked.Increment(ref roles));
        if (purchasingOnA) await GrantAsync(u, [PermissionCatalog.Codes.PurchasingView], ScopeKind.Branch, BranchA, "l14pv" + Interlocked.Increment(ref roles));
        foreach (var (codes, scope, id) in extra) await GrantAsync(u, codes, scope, id, "l14x" + Interlocked.Increment(ref roles));
        return u;
    }

    protected async Task<JsonElement> NewPublishedTemplate(string cookie, string type, string code, string body)
    {
        var c = await Send(HttpMethod.Post, "/api/v1/company/print/templates", new { code, documentType = type, paper = "a4", nameEn = code }, cookie);
        Assert.Equal(HttpStatusCode.Created, c.Status);
        var id = c.Json.GetProperty("id").GetGuid();
        var v = await Send(HttpMethod.Post, $"/api/v1/company/print/templates/{id}/versions", new { body = JsonDocument.Parse(body).RootElement }, cookie);
        Assert.Equal(HttpStatusCode.Created, v.Status);
        return v.Json;
    }

    protected const string Body = "{\"v\":1,\"nodes\":[{\"t\":\"el\",\"tag\":\"p\",\"nodes\":[{\"t\":\"text\",\"text\":\"{{doc.number}} P={{doc.party}} B={{doc.branch}}\"}]},{\"t\":\"each\",\"over\":\"lines\",\"nodes\":[{\"t\":\"el\",\"tag\":\"p\",\"nodes\":[{\"t\":\"text\",\"text\":\"I={{item.item}} U={{item.unit}} W={{item.warehouse}} N={{item.line_net}}\"}]}]}]}";

    protected static string Url(Guid id, string lang = "en") => $"/api/v1/company/print/documents/commercial_document/{id}/print?paper=a4&language={lang}";

    protected async Task<(PrintDocumentDataLike? Data, string Text)> Loaded(UserRecord user, Guid documentId)
    {
        var src = factory!.Services.GetServices<IExtendedPrintSource>().Single(s => s.DocumentType == ExtendedPrintDocumentTypes.CommercialDocument);
        var data = await src.LoadAsync(Company.Id, user.Id, documentId, false, default);
        if (data is null) return (null, "");
        var r = PrintTemplateRenderer.RenderText(Body, src.Dictionary, data.Render);
        Assert.True(r.IsOk, r.Error);
        return (new PrintDocumentDataLike(data.Render.Scalars, data.Render.Lists["lines"], data.IsFinal), r.Output!);
    }

    protected sealed record PrintDocumentDataLike(IReadOnlyDictionary<string, string?> Scalars, IReadOnlyList<IReadOnlyDictionary<string, string?>> Lines, bool IsFinal);
}

public class CommercialPrintSourceTests : CommercialPrintTestBase
{
    [PostgresFact]
    public async Task Print_and_document_view_permissions_alone_print_ids_only_never_master_data_names()
    {
        await Start(); await SeedAsync();
        var u = await Printer();
        var (d, text) = await Loaded(u, Approved.Id);
        Assert.NotNull(d);
        Assert.True(d!.IsFinal);
        Assert.Equal(Supplier.ToString("D"), d.Scalars["doc.party"]);
        Assert.Equal(BranchA.ToString("D"), d.Scalars["doc.branch"]);
        Assert.Equal(Item.ToString("D"), d.Lines[0]["item"]);
        Assert.Equal(Unit.ToString("D"), d.Lines[0]["unit"]);
        Assert.Equal(WhA.ToString("D"), d.Lines[0]["warehouse"]);
        Assert.Contains(Supplier.ToString("D"), text);
        Assert.DoesNotContain("PSUP1", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("PIT1", text, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("15.75", d.Lines[0]["line_net"]);                                                  // the sealed net, formatted (3 x 5.25)
    }

    [PostgresFact]
    public async Task With_the_master_data_view_permissions_and_scope_names_are_printed()
    {
        await Start(); await SeedAsync();
        var u = await Printer(true,
            ([PermissionCatalog.Codes.PartiesView, PermissionCatalog.Codes.ItemsView, PermissionCatalog.Codes.UnitsView], ScopeKind.Company, null),
            ([PermissionCatalog.Codes.BranchesView], ScopeKind.Branch, BranchA),
            ([PermissionCatalog.Codes.WarehousesView], ScopeKind.Warehouse, WhA));
        var (d, text) = await Loaded(u, Approved.Id);
        Assert.Contains("PSUP1", d!.Scalars["doc.party"]!, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("PIT1", d.Lines[0]["item"]!, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("PA", d.Scalars["doc.branch"]!, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("PWA", d.Lines[0]["warehouse"]!, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Supplier.ToString("D"), text);
        Assert.DoesNotContain(Item.ToString("D"), text);
    }

    [PostgresFact]
    public async Task A_scope_that_excludes_the_referenced_branch_or_warehouse_falls_back_to_the_id()
    {
        await Start(); await SeedAsync();
        var u = await Printer(true,
            ([PermissionCatalog.Codes.PartiesView], ScopeKind.Company, null),
            ([PermissionCatalog.Codes.BranchesView], ScopeKind.Branch, BranchB),
            ([PermissionCatalog.Codes.WarehousesView], ScopeKind.Warehouse, WhB));
        var (d, _) = await Loaded(u, Approved.Id);
        Assert.Contains("PSUP1", d!.Scalars["doc.party"]!, StringComparison.OrdinalIgnoreCase);       // party view held
        Assert.Equal(BranchA.ToString("D"), d.Scalars["doc.branch"]);                                   // branch view only on B
        Assert.Equal(WhA.ToString("D"), d.Lines[0]["warehouse"]);                                       // warehouse view only on B
        Assert.Equal(Item.ToString("D"), d.Lines[0]["item"]);                                           // no item view
    }

    [PostgresFact]
    public async Task Hostile_and_unknown_ids_print_the_id_and_never_fail()
    {
        await Start(); await SeedAsync();
        var u = await Printer(true, ([PermissionCatalog.Codes.PartiesView, PermissionCatalog.Codes.ItemsView, PermissionCatalog.Codes.UnitsView, PermissionCatalog.Codes.AccountsView], ScopeKind.Company, null));
        var resolver = factory!.Services.GetRequiredService<IPrintLabelResolver>();
        Assert.IsType<PermissionAwarePrintLabelResolver>(resolver);
        foreach (var kind in Enum.GetValues<PrintEntityKind>())
        {
            var random = Guid.NewGuid();
            Assert.Equal(random.ToString("D"), await resolver.LabelAsync(Company.Id, u.Id, kind, random, true, default));
            Assert.Equal(Guid.Empty.ToString("D"), await resolver.LabelAsync(Company.Id, u.Id, kind, Guid.Empty, false, default));
            Assert.Equal(random.ToString("D"), await resolver.LabelAsync(Company.Id, Guid.Empty, kind, random, false, default));      // no user
            Assert.Equal(random.ToString("D"), await resolver.LabelAsync(Guid.NewGuid(), u.Id, kind, random, false, default));        // a company the user does not belong to
        }
        Assert.Equal(Supplier.ToString("D"), await resolver.LabelAsync(Guid.NewGuid(), u.Id, PrintEntityKind.Party, Supplier, false, default));   // the real party id through a foreign company: id only
    }

    [PostgresFact]
    public async Task Only_approved_documents_print_over_http_and_a_branch_the_user_cannot_view_answers_not_found()
    {
        await Start(); await SeedAsync();
        var u = await Printer();
        var cookie = await SignIn(u);
        await NewPublishedTemplate(cookie, "commercial_document", "CD-A4", Body);
        var draft = await Send(HttpMethod.Post, Url(Draft.Id), cookie: cookie);
        Assert.Equal((HttpStatusCode.Conflict, "print_document_not_final"), (draft.Status, draft.Error));
        var ok = await Send(HttpMethod.Post, Url(Approved.Id), cookie: cookie);
        Assert.True(ok.Status == HttpStatusCode.OK, Why("hand-written template print", ok));
        Assert.StartsWith("%PDF", ok.Body);
        var missing = await Send(HttpMethod.Post, Url(Guid.NewGuid()), cookie: cookie);
        Assert.Equal((HttpStatusCode.NotFound, "print_document_not_found"), (missing.Status, missing.Error));
        // purchasing view on the OTHER branch only: the same answer as a missing document
        var other = await Printer(false, ([PermissionCatalog.Codes.PurchasingView], ScopeKind.Branch, BranchB));
        var r = await Send(HttpMethod.Post, Url(Approved.Id), cookie: await SignIn(other));
        Assert.Equal((HttpStatusCode.NotFound, "print_document_not_found"), (r.Status, r.Error));
        // no print permission: 403
        var viewer = await Holder([PermissionCatalog.Codes.CommercialView], ScopeKind.Company, null);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Post, Url(Approved.Id), cookie: await SignIn(viewer))).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Post, Url(Approved.Id))).Status);
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Pv.Table}"));
    }
}

public class StandardTemplateEndpointTests : CommercialPrintTestBase
{
    private const string S = "/api/v1/company/print/standard-templates";

    [PostgresFact]
    public async Task The_catalogue_needs_the_design_permission_and_lists_every_template_without_creating_anything()
    {
        await Start(); await SeedAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, S)).Status);
        var printOnly = await Holder([PrintTemplatePermissions.Print], ScopeKind.Company, null);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, S, cookie: await SignIn(printOnly))).Status);
        var designer = await Holder([PrintTemplatePermissions.Design], ScopeKind.Company, null);
        var cookie = await SignIn(designer);
        var list = await Send(HttpMethod.Get, S, cookie: cookie);
        Assert.Equal(HttpStatusCode.OK, list.Status);
        Assert.Contains("no-store", list.Headers.CacheControl!.ToString());
        Assert.Equal(36, list.Json.GetProperty("items").GetArrayLength());
        var one = await Send(HttpMethod.Get, $"{S}/stock_document/thermal/ar", cookie: cookie);
        Assert.Equal(HttpStatusCode.OK, one.Status);
        Assert.Equal(1, one.Json.GetProperty("body").GetProperty("v").GetInt32());
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Pv.Table}"));
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Get, $"{S}/stock_document/a3/ar", cookie: cookie)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Get, $"{S}/stock_document/a4/fr", cookie: cookie)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Get, $"{S}/unknown_type/a4/en", cookie: cookie)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Get, $"{S}/Bad_Type/a4/en", cookie: cookie)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Get, $"{S}?companyId={Guid.NewGuid()}", cookie: cookie)).Status);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await Send(HttpMethod.Post, S, new { }, cookie)).Status);
    }

    [PostgresFact]
    public async Task A_standard_template_saved_through_the_real_routes_prints_a_real_approved_document()
    {
        await Start(); await SeedAsync();
        var u = await Printer();
        var cookie = await SignIn(u);
        // the printer also holds design (PrintAll)
        var std = await Send(HttpMethod.Get, $"{S}/commercial_document/a4/en", cookie: cookie);
        Assert.Equal(HttpStatusCode.OK, std.Status);
        await NewPublishedTemplate(cookie, "commercial_document", "STD-CD", std.Json.GetProperty("body").GetRawText());
        var pdf = await Send(HttpMethod.Post, Url(Approved.Id), cookie: cookie);
        Assert.True(pdf.Status == HttpStatusCode.OK, Why("standard template print", pdf));
        Assert.StartsWith("%PDF", pdf.Body);
        // the Arabic one too (a second template, language chosen at print time)
        var ar = await Send(HttpMethod.Get, $"{S}/commercial_document/a4/ar", cookie: cookie);
        Assert.Equal(HttpStatusCode.OK, ar.Status);
    }
}
