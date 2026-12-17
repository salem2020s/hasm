using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Hasm.Api.Company;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Cash;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.PrintTemplates;
using Hasm.Infrastructure.PrintTemplates.Documents;
using Hasm.Infrastructure.PrintTemplates.Sources;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Ps = Hasm.Infrastructure.CompanyDatabase.CompanySchema.PrintTemplateSeal;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// LW-M14 M-C: the print route over the decorated source (stock documents, stocktakes, cash transfers) with the REAL management services and PostgreSQL. The print host composes <c>AddHasmPrintApi()</c> then <c>AddHasmPrintSources()</c>
/// exactly as Cloud will; the session lookup is replaced by a fake that names the user and the four print permissions, while the document's own permission and scope come from the real RBAC.
/// </summary>
public class PrintSourcesEndpointTests : StocktakeTestBase
{
    private sealed class FakeAccess : IPrintAccess
    {
        public bool Enabled => true;
        public PrintTemplatePrincipal? Principal { get; set; }
        public Task<(PrintTemplatePrincipal?, IResult?)> ResolveAsync(HttpContext http) => Task.FromResult((Principal, (IResult?)null));
    }

    private sealed class AllowAll(IOptionsMonitor<AuthenticationSchemeOptions> o, ILoggerFactory l, UrlEncoder e) : AuthenticationHandler<AuthenticationSchemeOptions>(o, l, e)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync() => Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity("T")), "T")));
    }

    private static readonly string[] AllPrint = [PrintTemplatePermissions.Design, PrintTemplatePermissions.Publish, PrintTemplatePermissions.Retire, PrintTemplatePermissions.Print];
    private FakeAccess Access_ = null!;
    private WebApplication App = null!;
    private HttpClient Http = null!;
    private const string T = "/api/v1/company/print/templates";

    private PrintTemplatePrincipal As(UserRecordLike u, params string[] perms) => new(u.Id, Company.Id, new HashSet<string>(perms.Length == 0 ? AllPrint : perms));
    private readonly record struct UserRecordLike(Guid Id);

    private async Task Host()
    {
        await PrepareStocktake();
        Access_ = new FakeAccess { Principal = As(new UserRecordLike(Admin.Id)) };
        var atx = new CompanyAuditedTransactions(Resolver, Audit, Clock);
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddAuthentication("T").AddScheme<AuthenticationSchemeOptions, AllowAll>("T", _ => { });
        builder.Services.AddAuthorization();
        builder.Services.AddSingleton(Resolver);
        builder.Services.AddSingleton(atx);
        builder.Services.AddSingleton<TimeProvider>(Clock);
        builder.Services.AddSingleton(new JournalManagementService(Rbac, new JournalService(Resolver, atx, Clock)));
        builder.Services.AddSingleton(new CashVoucherManagementService(Rbac, new CashVoucherService(Resolver, atx, Clock)));
        builder.Services.AddSingleton(new CashTransferManagementService(Rbac, new CashTransferService(Resolver, atx, Clock)));
        builder.Services.AddSingleton(new Hasm.Infrastructure.Cheques.ChequeReadService(Rbac, Resolver, Clock));   // M3 cheque print source dependency
        builder.Services.AddSingleton(DocMgmt);
        builder.Services.AddSingleton(TakeMgmt);
        builder.Services.AddSingleton(new Hasm.Infrastructure.Reporting.ExportGate(new Hasm.Infrastructure.Reporting.ReportOptions(), Clock));
        builder.Services.AddHasmPrintApi();
        builder.Services.AddHasmPrintSources();
        builder.Services.AddHasmPrintSources();                                   // idempotent
        builder.Services.AddSingleton<IPrintAccess>(Access_);
        Assert.Equal(4, builder.Services.Count(d => d.ServiceType == typeof(IExtendedPrintSource)));   // stock document, stocktake, cash transfer + M3 cheque (read-only)
        App = builder.Build();
        App.UseAuthentication(); App.UseAuthorization();
        App.MapHasmPrintApi();
        await App.StartAsync();
        Http = App.GetTestClient();
    }

    public override async Task DisposeAsync()
    {
        Http?.Dispose();
        if (App is not null) await App.DisposeAsync();
        await base.DisposeAsync();
    }

    private async Task<(HttpStatusCode Status, JsonElement Json)> Call(HttpMethod m, string path, object? body = null)
    {
        using var req = new HttpRequestMessage(m, path);
        if (body is not null) req.Content = JsonContent.Create(body);
        var res = await Http.SendAsync(req);
        var bytes = await res.Content.ReadAsByteArrayAsync();
        JsonElement json = default;
        if (res.Content.Headers.ContentType?.MediaType == "application/json" && bytes.Length > 0) json = JsonDocument.Parse(bytes).RootElement.Clone();
        return (res.StatusCode, json);
    }

    private static string Err(JsonElement j) => j.ValueKind == JsonValueKind.Object && j.TryGetProperty("error", out var e) ? e.GetString()! : "";

    private static object Body(string title) => new { body = JsonDocument.Parse("{\"v\":1,\"nodes\":[{\"t\":\"el\",\"tag\":\"p\",\"nodes\":[{\"t\":\"text\",\"text\":\"" + title + " {{doc.number}} {{doc.date}}\"}]}]}").RootElement };

    private async Task<Guid> Publish(string type, string code, string title = "Doc")
    {
        var r = await Call(HttpMethod.Post, T, new { code, documentType = type, paper = "a4", nameEn = code });
        Assert.Equal(HttpStatusCode.Created, r.Status);
        var id = r.Json.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Created, (await Call(HttpMethod.Post, $"{T}/{id}/versions", Body(title))).Status);
        return id;
    }

    private static string Url(string type, Guid id) => $"/api/v1/company/print/documents/{type}/{id}/print?paper=a4&language=en";

    private async Task<StockDocumentView> ApprovedStockDocument()
    {
        var (_, sub) = await Submitted();
        var approver = await Approver();
        return Ok(await Docs.ApproveAsync(approver.Id, Company.Id, sub.Id, sub.Revision));
    }

    [PostgresFact]
    public async Task An_approved_stock_document_prints_a_pdf_and_a_template_for_the_new_type_is_accepted_by_the_decorated_dictionary()
    {
        await Host();
        await Publish("stock_document", "SD-A4");
        var doc = await ApprovedStockDocument();
        Assert.NotNull(doc.Number);
        var res = await Http.PostAsync(Url("stock_document", doc.Id), null);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var pdf = await res.Content.ReadAsByteArrayAsync();
        Assert.StartsWith("%PDF", Encoding.ASCII.GetString(pdf, 0, 4));
        Assert.Contains("no-store", res.Headers.CacheControl!.ToString());
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Ps.Table}"));
    }

    [PostgresFact]
    public async Task An_approved_stocktake_prints_a_pdf()
    {
        await Host();
        await Publish("stocktake", "ST-A4");
        var sub = await SubmittedTake();
        var approver = await TakeApprover();
        var done = Ok(await Takes.ApproveAsync(approver.Id, Company.Id, sub.Id, sub.Revision));
        Assert.NotNull(done.Number);
        var res = await Http.PostAsync(Url("stocktake", done.Id), null);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.StartsWith("%PDF", Encoding.ASCII.GetString((await res.Content.ReadAsByteArrayAsync()).AsSpan(0, 4)));
    }

    [PostgresFact]
    public async Task A_draft_or_submitted_document_is_refused_as_not_final_and_nothing_is_sealed()
    {
        await Host();
        await Publish("stock_document", "SD-A4");
        await Publish("stocktake", "ST-A4");
        var draft = Ok(await Docs.CreateAsync(Admin.Id, Company.Id, Receipt()));          // a stock document draft (Draft() of this base is the stocktake one)
        var r = await Call(HttpMethod.Post, Url("stock_document", draft.Id));
        Assert.Equal((HttpStatusCode.Conflict, "print_document_not_final"), (r.Status, Err(r.Json)));
        var (_, submitted) = await Submitted();
        r = await Call(HttpMethod.Post, Url("stock_document", submitted.Id));
        Assert.Equal((HttpStatusCode.Conflict, "print_document_not_final"), (r.Status, Err(r.Json)));
        var take = await SubmittedTake();
        r = await Call(HttpMethod.Post, Url("stocktake", take.Id));
        Assert.Equal((HttpStatusCode.Conflict, "print_document_not_final"), (r.Status, Err(r.Json)));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Ps.Table}"));
    }

    [PostgresFact]
    public async Task Printing_needs_the_print_permission_and_the_documents_own_view_permission_and_scope()
    {
        await Host();
        await Publish("stock_document", "SD-A4");
        var doc = await ApprovedStockDocument();              // a receipt into W1
        // no print permission: 403, whatever the document
        Access_.Principal = As(new UserRecordLike(Admin.Id), PrintTemplatePermissions.Design, PrintTemplatePermissions.Publish, PrintTemplatePermissions.Retire);
        Assert.Equal(HttpStatusCode.Forbidden, (await Call(HttpMethod.Post, Url("stock_document", doc.Id))).Status);
        // print permission but the view permission only on ANOTHER warehouse: answered exactly like a missing document
        var other = (await Member([PermissionCatalog.Codes.StockDocsView], ScopeKind.Warehouse, W2.Id)).User;
        Access_.Principal = As(new UserRecordLike(other.Id), PrintTemplatePermissions.Print);
        var denied = await Call(HttpMethod.Post, Url("stock_document", doc.Id));
        var missing = await Call(HttpMethod.Post, Url("stock_document", Guid.NewGuid()));
        Assert.Equal((HttpStatusCode.NotFound, "print_document_not_found"), (denied.Status, Err(denied.Json)));
        Assert.Equal((denied.Status, Err(denied.Json)), (missing.Status, Err(missing.Json)));
        // print permission and no stock view at all: the same not-found
        var nobody = (await Member([PermissionCatalog.Codes.StocktakeView], ScopeKind.Company, null)).User;
        Access_.Principal = As(new UserRecordLike(nobody.Id), PrintTemplatePermissions.Print);
        Assert.Equal(HttpStatusCode.NotFound, (await Call(HttpMethod.Post, Url("stock_document", doc.Id))).Status);
        // the right warehouse prints
        var holder = (await Member([PermissionCatalog.Codes.StockDocsView], ScopeKind.Warehouse, W1.Id)).User;
        Access_.Principal = As(new UserRecordLike(holder.Id), PrintTemplatePermissions.Print);
        Assert.Equal(HttpStatusCode.OK, (await Http.PostAsync(Url("stock_document", doc.Id), null)).StatusCode);
    }

    [PostgresFact]
    public async Task A_sealed_reprint_keeps_the_first_template_version_after_a_newer_one_is_published()
    {
        await Host();
        var tpl = await Publish("stock_document", "SD-A4", "First");
        var doc = await ApprovedStockDocument();
        var first = await Http.PostAsync(Url("stock_document", doc.Id), null);
        Assert.Equal("true", first.Headers.GetValues("X-Print-First").Single());
        var pdf1 = await first.Content.ReadAsByteArrayAsync();
        Assert.Equal(HttpStatusCode.Created, (await Call(HttpMethod.Post, $"{T}/{tpl}/versions", Body("Second"))).Status);
        var second = await Http.PostAsync(Url("stock_document", doc.Id), null);
        Assert.Equal("false", second.Headers.GetValues("X-Print-First").Single());
        Assert.Equal("1", second.Headers.GetValues("X-Print-Template-Version").Single());
        Assert.Equal(pdf1, await second.Content.ReadAsByteArrayAsync());
    }

    [PostgresFact]
    public async Task Cash_transfer_unknown_ids_are_not_found_and_merged_types_still_route_to_their_own_source_and_unregistered_types_are_refused()
    {
        await Host();
        await Publish("cash_transfer", "CT-A4");
        var ct = await Call(HttpMethod.Post, Url("cash_transfer", Guid.NewGuid()));
        Assert.Equal((HttpStatusCode.NotFound, "print_document_not_found"), (ct.Status, Err(ct.Json)));
        var j = await Call(HttpMethod.Post, Url("journal_entry", Guid.NewGuid()));                // regression: the merged source still answers
        Assert.Equal((HttpStatusCode.NotFound, "print_document_not_found"), (j.Status, Err(j.Json)));
        var v = await Call(HttpMethod.Post, Url("cash_voucher", Guid.NewGuid()));
        Assert.Equal((HttpStatusCode.NotFound, "print_document_not_found"), (v.Status, Err(v.Json)));
        var u = await Call(HttpMethod.Post, Url("sales_invoice", Guid.NewGuid()));
        Assert.Equal((HttpStatusCode.BadRequest, "document_type_not_registered"), (u.Status, Err(u.Json)));
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(HttpMethod.Post, Url("Stock_Document", Guid.NewGuid()))).Status);
        // a template for a journal entry is still accepted, a placeholder outside the new dictionary is refused for the new type
        var jt = await Call(HttpMethod.Post, T, new { code = "JV", documentType = "journal_entry", paper = "a4", nameEn = "J" });
        Assert.Equal(HttpStatusCode.Created, jt.Status);
        var st = await Call(HttpMethod.Post, T, new { code = "SD2", documentType = "stock_document", paper = "a4", nameEn = "S" });
        var bad = await Call(HttpMethod.Post, $"{T}/{st.Json.GetProperty("id").GetGuid()}/versions", new { body = JsonDocument.Parse("{\"v\":1,\"nodes\":[{\"t\":\"text\",\"text\":\"{{doc.secret}}\"}]}").RootElement });
        Assert.Equal(HttpStatusCode.BadRequest, bad.Status);
        // current contract (CT-4 L4, docs/api-contracts/print-templates.md): one stable code, the issue code in fields[0]
        Assert.Equal("print_template_body_invalid", Err(bad.Json));
        Assert.Equal("placeholder_not_allowed", bad.Json.GetProperty("fields")[0].GetProperty("code").GetString());
    }
}
