using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Hasm.Api.Company;
using Hasm.Infrastructure.Cash;
using Hasm.Infrastructure.PrintTemplates;
using Hasm.Infrastructure.PrintTemplates.Documents;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Ps = Hasm.Infrastructure.CompanyDatabase.CompanySchema.PrintTemplateSeal;
using Pv = Hasm.Infrastructure.CompanyDatabase.CompanySchema.PrintTemplateVersion;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// LW-M12 M-A phase 3.26 P3: the HTTP matrix of the print and template endpoints over the REAL services and PostgreSQL. Program.cs is not wired by this package (Cloud adds the two calls), so the endpoints run in a small test host
/// (TestServer) that maps exactly <c>MapHasmPrintApi</c> with a fake <see cref="IPrintAccess"/> standing in for the session lookup (the production <see cref="SessionPrintAccess"/> is exercised by the gate tests of the unit project and by the wiring slice).
/// </summary>
public class PrintEndpointTests : B6TestBase
{
    private sealed class FakeAccess : IPrintAccess
    {
        public bool Enabled { get; set; } = true;
        public PrintTemplatePrincipal? Principal { get; set; }
        public IResult? Failure { get; set; }
        public Task<(PrintTemplatePrincipal?, IResult?)> ResolveAsync(HttpContext http) => Task.FromResult((Principal, Failure));
    }

    private sealed class AllowAll(IOptionsMonitor<AuthenticationSchemeOptions> o, ILoggerFactory l, UrlEncoder e) : AuthenticationHandler<AuthenticationSchemeOptions>(o, l, e)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync() => Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity("T")), "T")));
    }

    private static readonly string[] All = [PrintTemplatePermissions.Design, PrintTemplatePermissions.Publish, PrintTemplatePermissions.Retire, PrintTemplatePermissions.Print];
    private FakeAccess Access_ = null!;
    private WebApplication App = null!;
    private HttpClient Http = null!;

    private async Task Host(params string[] permissions)
    {
        await PrepareB6();
        Access_ = new FakeAccess { Principal = new PrintTemplatePrincipal(Admin.Id, Company.Id, new HashSet<string>(permissions.Length == 0 ? All : permissions)) };
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddAuthentication("T").AddScheme<AuthenticationSchemeOptions, AllowAll>("T", _ => { });
        builder.Services.AddAuthorization();
        builder.Services.AddSingleton(Resolver);
        builder.Services.AddSingleton(Atx);
        builder.Services.AddSingleton<TimeProvider>(Clock);
        builder.Services.AddSingleton(Journal);
        builder.Services.AddSingleton(JMg);
        builder.Services.AddSingleton(new CashVoucherManagementService(Rbac, new CashVoucherService(Resolver, Atx, Clock)));
        builder.Services.AddSingleton(new Hasm.Infrastructure.Reporting.ExportGate(new Hasm.Infrastructure.Reporting.ReportOptions(), Clock));
        builder.Services.AddHasmPrintApi();
        builder.Services.AddSingleton<IPrintAccess>(Access_);               // the last registration wins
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

    private async Task<(HttpStatusCode Status, JsonElement Json, HttpResponseMessage Raw)> Call(HttpMethod m, string path, object? body = null, string? ifMatch = null, string? rawBody = null)
    {
        using var req = new HttpRequestMessage(m, path);
        if (rawBody is not null) req.Content = new StringContent(rawBody, Encoding.UTF8, "application/json");
        else if (body is not null) req.Content = JsonContent.Create(body);
        if (ifMatch is not null) req.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        var res = await Http.SendAsync(req);
        var bytes = await res.Content.ReadAsByteArrayAsync();
        JsonElement json = default;
        if (res.Content.Headers.ContentType?.MediaType == "application/json" && bytes.Length > 0) json = JsonDocument.Parse(bytes).RootElement.Clone();
        return (res.StatusCode, json, res);
    }

    private static string Err(JsonElement j) => j.ValueKind == JsonValueKind.Object && j.TryGetProperty("error", out var e) ? e.GetString()! : "";

    private const string T = "/api/v1/company/print/templates";
    private static object Valid(string title = "Journal") => new { body = JsonDocument.Parse("{\"v\":1,\"nodes\":[{\"t\":\"el\",\"tag\":\"p\",\"nodes\":[{\"t\":\"text\",\"text\":\"" + title + " {{doc.number}} {{doc.total}}\"}]}]}").RootElement };

    private async Task<Guid> NewTemplate(string code = "JV-A4", string paper = "a4")
    {
        var r = await Call(HttpMethod.Post, T, new { code, documentType = "journal_entry", paper, nameEn = "Journal" });
        Assert.Equal(HttpStatusCode.Created, r.Status);
        return r.Json.GetProperty("id").GetGuid();
    }

    [PostgresFact]
    public async Task Every_route_answers_501_print_not_enabled_while_the_permissions_are_unregistered_and_nothing_is_read_or_written()
    {
        await Host();
        Access_.Enabled = false;
        var id = Guid.NewGuid();
        var routes = new (HttpMethod, string)[] { (HttpMethod.Get, T), (HttpMethod.Post, T), (HttpMethod.Get, $"{T}/{id}"), (HttpMethod.Get, $"{T}/{id}/versions/1"), (HttpMethod.Post, $"{T}/{id}/check"), (HttpMethod.Post, $"{T}/{id}/versions"),
            (HttpMethod.Post, $"{T}/{id}/retire"), (HttpMethod.Post, $"{T}/{id}/reactivate"), (HttpMethod.Post, $"/api/v1/company/print/documents/journal_entry/{id}/print") };
        foreach (var (m, p) in routes)
        {
            var r = await Call(m, p, m == HttpMethod.Get ? null : new { });
            Assert.Equal(HttpStatusCode.NotImplemented, r.Status);
            Assert.Equal("print_not_enabled", Err(r.Json));
            Assert.Contains("no-store", r.Raw.Headers.CacheControl!.ToString());
        }
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Ps.Table}"));
        Assert.True(new SessionPrintAccess(null!).Enabled);
        // LW-M12 intake: the real catalog now registers the codes (the gate is open), but NO preset role holds any of them: nobody can use the feature until a role is granted
        Assert.All(All, c => Assert.DoesNotContain(PresetHolders.Before0050, d => d.Value.Permissions.Contains(c)));
        Assert.All(All, PresetHolders.AssertHeldOnlyAsTheMatrixSays);   // system 0050 seeds the operational holders; the routes stay 501 behind their gate
    }

    [PostgresFact]
    public async Task An_unauthenticated_call_is_refused_before_any_work()
    {
        await Host();
        Access_.Principal = null; Access_.Failure = Results.Json(new { error = "unauthenticated" }, statusCode: 401);
        var r = await Call(HttpMethod.Get, T);
        Assert.Equal(HttpStatusCode.Unauthorized, r.Status);
        Assert.Equal("unauthenticated", Err(r.Json));
    }

    [PostgresFact]
    public async Task Template_lifecycle_end_to_end_create_check_publish_read_retire_reactivate_with_revisions()
    {
        await Host();
        var id = await NewTemplate();
        var get = await Call(HttpMethod.Get, $"{T}/{id}");
        Assert.Equal(HttpStatusCode.OK, get.Status);
        Assert.Equal((1L, 0, "a4", true), (get.Json.GetProperty("revision").GetInt64(), get.Json.GetProperty("latestVersion").GetInt32(), get.Json.GetProperty("paper").GetString(), get.Json.GetProperty("isActive").GetBoolean()));

        var bad = await Call(HttpMethod.Post, $"{T}/{id}/check", new { body = JsonDocument.Parse("{\"v\":1,\"nodes\":[{\"t\":\"el\",\"tag\":\"script\"}]}").RootElement });
        Assert.Equal(HttpStatusCode.OK, bad.Status);
        Assert.False(bad.Json.GetProperty("valid").GetBoolean());
        Assert.Equal("tag_not_allowed", bad.Json.GetProperty("issues")[0].GetProperty("code").GetString());
        Assert.True((await Call(HttpMethod.Post, $"{T}/{id}/check", Valid())).Json.GetProperty("valid").GetBoolean());
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Pv.Table}"));                  // a check persists nothing

        var refused = await Call(HttpMethod.Post, $"{T}/{id}/versions", new { body = JsonDocument.Parse("{\"v\":1,\"nodes\":[{\"t\":\"text\",\"text\":\"{{doc.secret}}\"}]}").RootElement });
        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        Assert.Equal("print_template_body_invalid", Err(refused.Json));
        Assert.Equal("placeholder_not_allowed", refused.Json.GetProperty("fields")[0].GetProperty("code").GetString());
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Pv.Table}"));

        var pub = await Call(HttpMethod.Post, $"{T}/{id}/versions", Valid());
        Assert.Equal(HttpStatusCode.Created, pub.Status);
        Assert.Equal(1, pub.Json.GetProperty("version").GetInt32());
        Assert.Contains($"/versions/1", pub.Raw.Headers.Location!.ToString());
        var v = await Call(HttpMethod.Get, $"{T}/{id}/versions/1");
        Assert.Equal("p", v.Json.GetProperty("body").GetProperty("nodes")[0].GetProperty("tag").GetString());
        Assert.Equal(64, v.Json.GetProperty("bodySha256").GetString()!.Length);
        Assert.Equal(HttpStatusCode.NotFound, (await Call(HttpMethod.Get, $"{T}/{id}/versions/9")).Status);

        Assert.Equal(HttpStatusCode.PreconditionRequired, (await Call(HttpMethod.Post, $"{T}/{id}/retire")).Status);
        var stale = await Call(HttpMethod.Post, $"{T}/{id}/retire", ifMatch: "\"99\"");
        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.Status);
        var off = await Call(HttpMethod.Post, $"{T}/{id}/retire", ifMatch: "\"1\"");
        Assert.Equal(HttpStatusCode.OK, off.Status);
        Assert.False(off.Json.GetProperty("isActive").GetBoolean());
        Assert.Equal(HttpStatusCode.Conflict, (await Call(HttpMethod.Post, $"{T}/{id}/versions", Valid("Second"))).Status);   // retired: no new version
        var on = await Call(HttpMethod.Post, $"{T}/{id}/reactivate", ifMatch: "\"2\"");
        Assert.True(on.Json.GetProperty("isActive").GetBoolean());

        var list = await Call(HttpMethod.Get, $"{T}?documentType=journal_entry");
        Assert.Single(list.Json.GetProperty("items").EnumerateArray());
        Assert.Equal(1L, await Events(PrintTemplateAuditEvents.VersionAdded));
    }

    [PostgresFact]
    public async Task Permission_matrix_each_operation_needs_its_own_permission()
    {
        await Host();
        var id = await NewTemplate();
        await Call(HttpMethod.Post, $"{T}/{id}/versions", Valid());
        var cases = new (string Perm, Func<Task<HttpStatusCode>> Run)[]
        {
            (PrintTemplatePermissions.Design, async () => (await Call(HttpMethod.Post, T, new { code = "X1", documentType = "journal_entry", paper = "a4", nameEn = "x" })).Status),
            (PrintTemplatePermissions.Design, async () => (await Call(HttpMethod.Post, $"{T}/{id}/check", Valid())).Status),
            (PrintTemplatePermissions.Publish, async () => (await Call(HttpMethod.Post, $"{T}/{id}/versions", Valid("N"))).Status),
            (PrintTemplatePermissions.Retire, async () => (await Call(HttpMethod.Post, $"{T}/{id}/retire", ifMatch: "\"1\"")).Status),
            (PrintTemplatePermissions.Retire, async () => (await Call(HttpMethod.Post, $"{T}/{id}/reactivate", ifMatch: "\"1\"")).Status),
            (PrintTemplatePermissions.Print, async () => (await Call(HttpMethod.Post, $"/api/v1/company/print/documents/journal_entry/{Guid.NewGuid()}/print")).Status),
        };
        foreach (var (perm, run) in cases)
        {
            Access_.Principal = new PrintTemplatePrincipal(Admin.Id, Company.Id, All.Where(p => p != perm).ToHashSet());   // everything EXCEPT the one needed
            Assert.Equal(HttpStatusCode.Forbidden, await run());
        }
        Access_.Principal = new PrintTemplatePrincipal(Admin.Id, Company.Id, new HashSet<string>());                       // holds none: not even a read
        Assert.Equal(HttpStatusCode.Forbidden, (await Call(HttpMethod.Get, T)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await Call(HttpMethod.Get, $"{T}/{id}")).Status);
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Pv.Table}"));                                          // nothing was written by the refused calls
    }

    [PostgresFact]
    public async Task Unknown_query_and_body_properties_forged_actor_fields_and_hostile_bodies_are_refused()
    {
        await Host();
        var id = await NewTemplate("B1");
        Assert.Equal("unknown_property", (await Call(HttpMethod.Post, T, new { code = "B2", documentType = "journal_entry", paper = "a4", nameEn = "x", userId = Guid.NewGuid() })).Json.GetProperty("fields")[0].GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(HttpMethod.Post, T, new { code = "B3", documentType = "journal_entry", paper = "a4", nameEn = "x", companyId = Guid.NewGuid() })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(HttpMethod.Get, $"{T}?companyId={Guid.NewGuid()}")).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(HttpMethod.Get, $"{T}/{id}?x=1")).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(HttpMethod.Post, $"{T}/{id}/versions", rawBody: "{\"body\":{\"v\":1,\"nodes\":[]},\"extra\":1}")).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(HttpMethod.Post, $"{T}/{id}/versions", rawBody: "{\"body\":{\"v\":1,\"nodes\":[]},\"body\":{\"v\":1,\"nodes\":[]}}")).Status);     // duplicate property
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(HttpMethod.Post, $"{T}/{id}/versions", rawBody: "[1,2]")).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(HttpMethod.Post, $"{T}/{id}/versions", rawBody: "{\"body\":\"{\\\"v\\\":1}\"}")).Status);                                  // the body must be an object, not a string
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(HttpMethod.Post, $"{T}/{id}/versions", rawBody: "{not json")).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(HttpMethod.Post, T, new { code = "B4", documentType = "journal_entry", paper = "a3", nameEn = "x" })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(HttpMethod.Post, T, new { code = "b 4", documentType = "journal_entry", paper = "a4", nameEn = "x" })).Status);
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Pv.Table}"));
    }

    [PostgresFact]
    public async Task Printing_answers_an_attachment_pdf_with_no_store_seals_once_and_reprints_identically()
    {
        await Host();
        var id = await NewTemplate();
        Assert.Equal(HttpStatusCode.Created, (await Call(HttpMethod.Post, $"{T}/{id}/versions", Valid())).Status);
        var entry = (await Posted()).Header.Id;
        var url = $"/api/v1/company/print/documents/journal_entry/{entry}/print";

        var first = await Http.PostAsync(url + "?paper=a4&language=en", null);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var pdf1 = await first.Content.ReadAsByteArrayAsync();
        Assert.Equal("application/pdf", first.Content.Headers.ContentType!.MediaType);
        Assert.Equal("attachment", first.Content.Headers.ContentDisposition!.DispositionType);
        Assert.Contains("no-store", first.Headers.CacheControl!.ToString());
        Assert.Equal("nosniff", first.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("true", first.Headers.GetValues("X-Print-First").Single());
        Assert.Equal("1", first.Headers.GetValues("X-Print-Template-Version").Single());
        Assert.StartsWith("%PDF", Encoding.ASCII.GetString(pdf1, 0, 4));

        await Call(HttpMethod.Post, $"{T}/{id}/versions", Valid("Newer"));
        var second = await Http.PostAsync(url + "?paper=a4&language=en", null);
        Assert.Equal("false", second.Headers.GetValues("X-Print-First").Single());
        Assert.Equal(pdf1, await second.Content.ReadAsByteArrayAsync());
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Ps.Table}"));
    }

    [PostgresFact]
    public async Task Print_requests_refuse_bad_parameters_bodies_drafts_unknown_documents_and_types()
    {
        await Host();
        var id = await NewTemplate();
        await Call(HttpMethod.Post, $"{T}/{id}/versions", Valid());
        var draft = (await Draft()).Header.Id;
        var posted = (await Posted()).Header.Id;
        string Url(Guid g, string type = "journal_entry") => $"/api/v1/company/print/documents/{type}/{g}/print";
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(HttpMethod.Post, Url(posted) + "?paper=a3")).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(HttpMethod.Post, Url(posted) + "?language=fr")).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(HttpMethod.Post, Url(posted) + "?thermalWidthMm=70")).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(HttpMethod.Post, Url(posted) + "?companyId=" + Guid.NewGuid())).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(HttpMethod.Post, Url(posted), new { userId = Guid.NewGuid() })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Call(HttpMethod.Post, Url(posted, "Bad_Type"))).Status);                                     // a malformed document type is refused before any lookup
        var d = await Call(HttpMethod.Post, Url(draft));
        Assert.Equal((HttpStatusCode.Conflict, "print_document_not_final"), (d.Status, Err(d.Json)));
        var missing = await Call(HttpMethod.Post, Url(Guid.NewGuid()));
        Assert.Equal((HttpStatusCode.NotFound, "print_document_not_found"), (missing.Status, Err(missing.Json)));
        var type = await Call(HttpMethod.Post, Url(posted, "sales_invoice"));
        Assert.Equal((HttpStatusCode.BadRequest, "document_type_not_registered"), (type.Status, Err(type.Json)));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Ps.Table}"));
    }
}
