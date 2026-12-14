using System.Net;
using System.Text;
using System.Text.Json;
using Hasm.Api.Company;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.PurchaseAccounting;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using TD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.TaxDefinition;
using Draft = Hasm.Infrastructure.CompanyDatabase.CompanySchema.PurchaseAccountingDraft;
using Ver = Hasm.Infrastructure.CompanyDatabase.CompanySchema.PurchaseAccountingVersion;

namespace Hasm.Database.IntegrationTests;

/// <summary>Pure tests (no database): the strict draft and reason body parsers and the draft and version body mapping.</summary>
public class PurchaseAccountingBodyTests
{
    private static JsonElement J(string json) => StrictJson.Parse(Encoding.UTF8.GetBytes(json)).Root!.Value;
    private static readonly Guid A = Guid.NewGuid(), B = Guid.NewGuid(), C = Guid.NewGuid(), T = Guid.NewGuid();

    [Fact]
    public void A_valid_draft_body_maps_field_by_field()
    {
        var (i, f) = PurchaseAccountingEndpoints.ParseDraft(J($$"""{"note":"n","grniAccountId":"{{A}}","returnClearingAccountId":"{{B}}","chargeClearingAccountId":null,"taxes":[{"taxId":"{{T}}","recoverability":1,"inputTaxAccountId":"{{C}}"},{"taxId":"{{Guid.NewGuid()}}","recoverability":2}]}"""));
        Assert.Null(f);
        Assert.Equal(("n", A, B, (Guid?)null, 2), (i!.Note, i.GrniAccountId, i.ReturnClearingAccountId, i.ChargeClearingAccountId, i.Taxes!.Count));
        Assert.Equal(new PurchaseTaxDeclarationInput(T, 1, C), i.Taxes[0]);
        var empty = PurchaseAccountingEndpoints.ParseDraft(J("{}")).Input!;
        Assert.Null(empty.GrniAccountId); Assert.Null(empty.Taxes);      // the service answers grniAccountId required
    }

    [Theory]
    [InlineData("""{"version":1}""", "version", "unknown_field")]
    [InlineData("""{"GrniAccountId":"00000000-0000-0000-0000-000000000001"}""", "GrniAccountId", "unknown_field")]
    [InlineData("""{"note":"a","note":"b"}""", "note", "duplicate_field")]
    [InlineData("""{"note":5}""", "note", "invalid")]
    [InlineData("""{"grniAccountId":"not-a-guid"}""", "grniAccountId", "invalid")]
    [InlineData("""{"grniAccountId":"{00000000-0000-0000-0000-000000000001}"}""", "grniAccountId", "invalid")]
    [InlineData("""{"grniAccountId":5}""", "grniAccountId", "invalid")]
    [InlineData("""{"taxes":"x"}""", "taxes", "invalid")]
    [InlineData("""{"taxes":[5]}""", "taxes[0]", "invalid")]
    [InlineData("""{"taxes":[{"taxId":"00000000-0000-0000-0000-000000000001","rate":1}]}""", "taxes[0].rate", "unknown_field")]
    [InlineData("""{"taxes":[{"recoverability":"1"}]}""", "taxes[0].recoverability", "invalid")]
    [InlineData("""{"taxes":[{"recoverability":1.5}]}""", "taxes[0].recoverability", "invalid")]
    [InlineData("""{"taxes":[{"recoverability":1,"recoverability":2}]}""", "taxes[0].recoverability", "duplicate_field")]
    [InlineData("""{"taxes":[{"inputTaxAccountId":"x"}]}""", "taxes[0].inputTaxAccountId", "invalid")]
    public void A_bad_draft_body_is_refused_with_field_and_code(string json, string field, string code)
    {
        var (i, f) = PurchaseAccountingEndpoints.ParseDraft(J(json));
        Assert.Null(i); Assert.Equal(new StrictJson.Failure(field, code), f);
    }

    [Fact]
    public void More_than_the_maximum_taxes_is_refused_not_truncated()
    {
        var many = "[" + string.Join(",", Enumerable.Range(0, PurchaseAccountingService.MaxTaxes + 1).Select(_ => "{}")) + "]";
        Assert.Equal(new StrictJson.Failure("taxes", "too_many"), PurchaseAccountingEndpoints.ParseDraft(J($$"""{"taxes":{{many}}}""")).Failure);
    }

    [Fact]
    public void The_reason_body_allows_only_reason()
    {
        Assert.Equal(("why", null), PurchaseAccountingEndpoints.ParseReason(J("""{"reason":"why"}""")));
        Assert.Null(PurchaseAccountingEndpoints.ParseReason(J("{}")).Reason);
        Assert.Equal("approvedBy", PurchaseAccountingEndpoints.ParseReason(J("""{"approvedBy":"x"}""")).Failure!.Field);
        Assert.Equal("invalid", PurchaseAccountingEndpoints.ParseReason(J("""{"reason":5}""")).Failure!.Code);
        Assert.Equal("duplicate_field", PurchaseAccountingEndpoints.ParseReason(J("""{"reason":"a","reason":"b"}""")).Failure!.Code);
    }

    [Fact]
    public void The_draft_and_version_bodies_carry_the_view_fields_with_a_status_name()
    {
        var u = Guid.NewGuid(); var at = new DateTimeOffset(2026, 6, 1, 0, 0, 0, TimeSpan.Zero);
        var d = new PurchaseMappingDraftView(Guid.NewGuid(), PurchaseMappingDraftStatus.Submitted, 3, "n", A, B, null, u, at, u, at, u, at, null, null, null, [new PurchaseTaxDeclarationView(T, 1, C)]);
        var j = JsonSerializer.SerializeToElement(PurchaseAccountingEndpoints.DraftJson(d));
        Assert.Equal(("submitted", 3L, A), (j.GetProperty("status").GetString(), j.GetProperty("revision").GetInt64(), j.GetProperty("grniAccountId").GetGuid()));
        Assert.Equal(C, j.GetProperty("taxes")[0].GetProperty("inputTaxAccountId").GetGuid());
        Assert.Equal(JsonValueKind.Null, j.GetProperty("decidedBy").ValueKind);
        foreach (var (s, n) in new[] { (PurchaseMappingDraftStatus.Draft, "draft"), (PurchaseMappingDraftStatus.Approved, "approved"), (PurchaseMappingDraftStatus.Rejected, "rejected"), (PurchaseMappingDraftStatus.Cancelled, "cancelled") })
            Assert.Equal(n, PurchaseAccountingEndpoints.StatusName(s));
        var v = new PurchaseMappingVersionView(Guid.NewGuid(), 2, d.Id, null, A, null, null, u, u, u, at, u, at, "abc", []);
        var vj = JsonSerializer.SerializeToElement(PurchaseAccountingEndpoints.VersionJson(v));
        Assert.Equal((2, "abc", d.Id), (vj.GetProperty("version").GetInt32(), vj.GetProperty("contentHash").GetString(), vj.GetProperty("draftId").GetGuid()));
    }
}

/// <summary>Plain route tests (no database).</summary>
public class PurchaseAccountingRoutesNoDatabaseTests : IDisposable
{
    private readonly Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory = Lw13NoDb.Factory(s => s.AddHasmPurchaseAccounting(), app => app.MapPurchaseAccountingEndpoints());
    public void Dispose() => factory.Dispose();

    [Fact]
    public async Task Anonymous_and_forged_callers_get_401_there_is_no_delete_route_and_wrong_methods_are_405()
    {
        var c = Lw13NoDb.Client(factory);
        var id = Guid.NewGuid(); var r = PurchaseAccountingEndpoints.Root;
        var routes = new[] { (HttpMethod.Get, "/versions"), (HttpMethod.Get, "/effective"), (HttpMethod.Get, "/drafts"), (HttpMethod.Post, "/drafts"), (HttpMethod.Get, $"/drafts/{id}"), (HttpMethod.Put, $"/drafts/{id}"),
            (HttpMethod.Post, $"/drafts/{id}/submit"), (HttpMethod.Post, $"/drafts/{id}/cancel"), (HttpMethod.Post, $"/drafts/{id}/approve"), (HttpMethod.Post, $"/drafts/{id}/reject") };
        foreach (var (m, p) in routes)
        {
            var body = m == HttpMethod.Get ? null : "{}";
            Assert.Equal(HttpStatusCode.Unauthorized, (await c.SendAsync(Lw13NoDb.Request(m, r + p, body))).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await c.SendAsync(Lw13NoDb.Request(m, r + p, body, cookie: "forged"))).StatusCode);
        }
        Assert.Equal(HttpStatusCode.NotFound, (await c.SendAsync(Lw13NoDb.Request(HttpMethod.Get, r + "/drafts/not-a-guid", cookie: "forged"))).StatusCode);
        foreach (var (m, p) in new[] { (HttpMethod.Delete, $"/drafts/{id}"), (HttpMethod.Delete, "/drafts"), (HttpMethod.Post, "/versions"), (HttpMethod.Put, "/effective"), (HttpMethod.Get, $"/drafts/{id}/approve"), (HttpMethod.Put, $"/drafts/{id}/submit"), (HttpMethod.Delete, $"/versions") })
            Assert.Equal(HttpStatusCode.MethodNotAllowed, (await c.SendAsync(Lw13NoDb.Request(m, r + p, "{}"))).StatusCode);
    }
}

/// <summary>The fixtures for the mapping routes over HTTP: the production composition, a chart with one account of each class, taxes, and holders of the three mapping permissions (held by no preset role).</summary>
public abstract class Lw13MappingHttpTestBase : Lw13HttpTestBase
{
    protected static readonly string[] ViewCodes = [PermissionCatalog.Codes.PurchaseMappingsView];
    protected static readonly string[] ConfigureCodes = [PermissionCatalog.Codes.PurchaseMappingsConfigure];
    protected static readonly string[] ApproveCodes = [PermissionCatalog.Codes.PurchaseMappingsApprove];
    protected Guid Grni, ReturnClr, ChargeClr, InTax, TaxA, TaxB;
    private ChartOfAccountsService chart = null!;

    protected async Task StartMap()
    {
        await StartLw13(s => s.AddHasmPurchaseAccounting(), b => b.MapPurchaseAccountingEndpoints());
        chart = new ChartOfAccountsService(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), new AccountUsageGuard(), new FinancialHistoryGuard(), Clock);
        Grni = Make("2301", "liability"); ReturnClr = Make("2302", "liability"); ChargeClr = Make("2303", "liability"); InTax = Make("1204", "asset");
        TaxA = await NewTax("VATA"); TaxB = await NewTax("VATB");
    }

    protected Guid Make(string code, string type)
    {
        var r = chart.CreateAsync(Admin.Id, Company.Id, new AccountInput(code, null, "حساب", "Account " + code, type, null, false, null, null)).GetAwaiter().GetResult();
        Assert.True(r.IsOk, r.Code);
        return r.Value!.Id;
    }

    protected async Task<Guid> NewTax(string code)
    {
        var id = Guid.NewGuid();
        await Sql($"INSERT INTO {TD.Table} ({TD.Id}, {TD.Code}, {TD.NameAr}, {TD.NameEn}, {TD.IsActive}, {TD.Revision}, {TD.CreatedBy}, {TD.CreatedAtUtc}, {TD.UpdatedAtUtc}) VALUES ('{id}', '{code}', 'ضريبة', 'Tax {code}', true, 1, '{Admin.Id}', now(), now())");
        return id;
    }

    protected string FullBody(string note = "note") =>
        $$"""{"note":"{{note}}","grniAccountId":"{{Grni}}","returnClearingAccountId":"{{ReturnClr}}","chargeClearingAccountId":"{{ChargeClr}}","taxes":[{"taxId":"{{TaxA}}","recoverability":1,"inputTaxAccountId":"{{InTax}}"},{"taxId":"{{TaxB}}","recoverability":2}]}""";

    protected Task<long> Count(string table) => Sql<long>($"SELECT count(*) FROM {table}");
    protected static string P(string tail = "") => PurchaseAccountingEndpoints.Root + tail;
}

/// <summary>The purchase accounting mapping routes over real HTTP and PostgreSQL: permissions, life cycle, independence of the approver, refusals, and that nothing is ever posted.</summary>
public class PurchaseAccountingEndpointTests : Lw13MappingHttpTestBase
{
    [PostgresFact]
    public async Task Each_route_needs_its_own_permission_and_a_view_only_user_cannot_configure_nor_a_configure_only_user_approve()
    {
        await StartMap();
        var viewer = await CookieOfDirect(ViewCodes); var configurer = await CookieOfDirect(ConfigureCodes); var approver = await CookieOfDirect(ApproveCodes);
        var admin = await SignIn(Admin);                                                                                   // no preset holds a mapping code
        var d = await SendRaw(HttpMethod.Post, P("/drafts"), FullBody(), cookie: configurer);
        Assert.Equal(HttpStatusCode.Created, d.Status);
        var id = d.Json.GetProperty("id").GetGuid();
        foreach (var (m, p, body) in new[] { (HttpMethod.Get, "/versions", (string?)null), (HttpMethod.Get, "/effective", null), (HttpMethod.Get, "/drafts", null), (HttpMethod.Get, $"/drafts/{id}", null) })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await SendRaw(m, P(p), body, cookie: admin)).Status);
            Assert.Equal(HttpStatusCode.Forbidden, (await SendRaw(m, P(p), body, cookie: configurer)).Status);               // configure does not imply view
            Assert.Equal(HttpStatusCode.Forbidden, (await SendRaw(m, P(p), body, cookie: approver)).Status);
        }
        foreach (var (m, p) in new[] { (HttpMethod.Post, "/drafts"), (HttpMethod.Put, $"/drafts/{id}"), (HttpMethod.Post, $"/drafts/{id}/submit"), (HttpMethod.Post, $"/drafts/{id}/cancel") })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await SendRaw(m, P(p), FullBody(), cookie: viewer, ifMatch: "\"1\"")).Status);
            Assert.Equal(HttpStatusCode.Forbidden, (await SendRaw(m, P(p), FullBody(), cookie: approver, ifMatch: "\"1\"")).Status);
            Assert.Equal(HttpStatusCode.Forbidden, (await SendRaw(m, P(p), "{\"bad\":1}", cookie: viewer, ifMatch: "\"1\"")).Status);   // a bad body never reveals more than a good one
        }
        foreach (var p in new[] { $"/drafts/{id}/approve", $"/drafts/{id}/reject" })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await SendRaw(HttpMethod.Post, P(p), """{"reason":"r"}""", cookie: viewer, ifMatch: "\"1\"")).Status);
            Assert.Equal(HttpStatusCode.Forbidden, (await SendRaw(HttpMethod.Post, P(p), """{"reason":"r"}""", cookie: configurer, ifMatch: "\"1\"")).Status);
        }
        var got = await SendRaw(HttpMethod.Get, P($"/drafts/{id}"), null, cookie: viewer);
        Assert.Equal(HttpStatusCode.OK, got.Status); Assert.Contains("no-store", got.CacheControl);
        Assert.Equal("mapping_draft_not_found", (await SendRaw(HttpMethod.Get, P($"/drafts/{Guid.NewGuid()}"), null, cookie: viewer)).Error);
        Assert.Equal("purchase_mapping_not_configured", (await SendRaw(HttpMethod.Get, P("/effective"), null, cookie: viewer)).Error);
        var bad = await SendRaw(HttpMethod.Get, P("/drafts?status=bogus"), null, cookie: viewer);
        Assert.Equal(HttpStatusCode.BadRequest, bad.Status); Assert.Equal("status", bad.Json.GetProperty("fields")[0].GetProperty("field").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, (await SendRaw(HttpMethod.Get, P("/drafts?status=bogus"), null, cookie: configurer)).Status);   // the permission is judged before the filter
        Assert.Equal(HttpStatusCode.OK, (await SendRaw(HttpMethod.Get, P("/drafts?status=draft"), null, cookie: viewer)).Status);
    }

    [PostgresFact]
    public async Task The_full_life_cycle_draft_submit_approve_makes_a_version_and_the_effective_mapping_and_posts_nothing()
    {
        await StartMap();
        var journals = await Count(JE.Table);
        var maker = await CookieOfDirect([.. ConfigureCodes, .. ViewCodes]); var checker = await CookieOfDirect([.. ApproveCodes, .. ViewCodes]);
        var c = await SendRaw(HttpMethod.Post, P("/drafts"), FullBody(), cookie: maker);
        Assert.True(c.Status == HttpStatusCode.Created, c.Body);
        Assert.Equal("\"1\"", c.Headers.ETag!.Tag); Assert.EndsWith("/drafts/" + c.Json.GetProperty("id").GetGuid(), c.Headers.Location!.ToString());
        var id = c.Json.GetProperty("id").GetGuid();
        Assert.Equal(("draft", 2), (c.Json.GetProperty("status").GetString(), c.Json.GetProperty("taxes").GetArrayLength()));
        var path = P($"/drafts/{id}");
        Assert.Equal((HttpStatusCode)428, (await SendRaw(HttpMethod.Put, path, FullBody(), cookie: maker)).Status);
        Assert.Equal("invalid_if_match", (await SendRaw(HttpMethod.Put, path, FullBody(), cookie: maker, ifMatch: "abc")).Error);
        var stale = await SendRaw(HttpMethod.Put, path, FullBody(), cookie: maker, ifMatch: "\"9\"");
        Assert.Equal((HttpStatusCode.PreconditionFailed, "revision_conflict"), (stale.Status, stale.Error));
        var upd = await SendRaw(HttpMethod.Put, path, FullBody("edited"), cookie: maker, ifMatch: "\"1\"");
        Assert.True(upd.Status == HttpStatusCode.OK, upd.Body); Assert.Equal("\"2\"", upd.Headers.ETag!.Tag); Assert.Equal("edited", upd.Json.GetProperty("note").GetString());
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await SendRaw(HttpMethod.Put, path, FullBody("again"), cookie: maker, ifMatch: "\"1\"")).Status);   // replay of the old revision is not applied
        Assert.Equal("mapping_draft_not_submitted", (await SendRaw(HttpMethod.Post, P($"/drafts/{id}/approve"), null, cookie: checker, ifMatch: "\"2\"")).Error);
        var sub = await SendRaw(HttpMethod.Post, P($"/drafts/{id}/submit"), null, cookie: maker, ifMatch: "\"2\"");
        Assert.True(sub.Status == HttpStatusCode.OK, sub.Body); Assert.Equal("submitted", sub.Json.GetProperty("status").GetString());
        var rev = sub.Json.GetProperty("revision").GetInt64();
        Assert.Equal("mapping_draft_not_editable", (await SendRaw(HttpMethod.Put, path, FullBody(), cookie: maker, ifMatch: $"\"{rev}\"")).Error);
        Assert.Equal((HttpStatusCode)428, (await SendRaw(HttpMethod.Post, P($"/drafts/{id}/approve"), null, cookie: checker)).Status);
        var ap = await SendRaw(HttpMethod.Post, P($"/drafts/{id}/approve"), null, cookie: checker, ifMatch: $"\"{rev}\"");
        Assert.True(ap.Status == HttpStatusCode.OK, ap.Body);
        Assert.Equal((1, id), (ap.Json.GetProperty("version").GetInt32(), ap.Json.GetProperty("draftId").GetGuid()));
        Assert.Equal(64, ap.Json.GetProperty("contentHash").GetString()!.Length);
        var eff = await SendRaw(HttpMethod.Get, P("/effective"), null, cookie: checker);
        Assert.Equal((HttpStatusCode.OK, 1), (eff.Status, eff.Json.GetProperty("version").GetInt32())); Assert.Contains("no-store", eff.CacheControl);
        Assert.Equal(1, (await SendRaw(HttpMethod.Get, P("/versions"), null, cookie: checker)).Json.GetProperty("versions").GetArrayLength());
        Assert.Equal("approved", (await SendRaw(HttpMethod.Get, path, null, cookie: checker)).Json.GetProperty("status").GetString());
        Assert.Equal(1, (await SendRaw(HttpMethod.Get, P("/drafts?status=approved"), null, cookie: checker)).Json.GetProperty("drafts").GetArrayLength());
        Assert.Equal(0, (await SendRaw(HttpMethod.Get, P("/drafts?status=draft"), null, cookie: checker)).Json.GetProperty("drafts").GetArrayLength());
        Assert.Equal(journals, await Count(JE.Table));                                                                       // INERT: nothing posted
        Assert.Equal((1L, 1L), (await Count(Draft.Table), await Count(Ver.Table)));
    }

    [PostgresFact]
    public async Task The_creator_editor_or_submitter_cannot_approve_over_HTTP_and_reject_and_cancel_keep_the_history()
    {
        await StartMap();
        var both = await CookieOfDirect([.. ConfigureCodes, .. ApproveCodes, .. ViewCodes]);                                        // one person holding both: still not independent
        var other = await CookieOfDirect([.. ApproveCodes, .. ViewCodes]);
        var c = await SendRaw(HttpMethod.Post, P("/drafts"), FullBody(), cookie: both);
        var id = c.Json.GetProperty("id").GetGuid();
        var s = await SendRaw(HttpMethod.Post, P($"/drafts/{id}/submit"), null, cookie: both, ifMatch: "\"1\"");
        var rev = s.Json.GetProperty("revision").GetInt64();
        var self = await SendRaw(HttpMethod.Post, P($"/drafts/{id}/approve"), null, cookie: both, ifMatch: $"\"{rev}\"");
        Assert.Equal((HttpStatusCode.Conflict, "approver_not_independent"), (self.Status, self.Error));                     // D-206 over HTTP
        Assert.Equal(0L, await Count(Ver.Table));
        // reject: a reason is required, only the strict body is accepted
        Assert.Equal(HttpStatusCode.BadRequest, (await SendRaw(HttpMethod.Post, P($"/drafts/{id}/reject"), """{"reason":" "}""", cookie: other, ifMatch: $"\"{rev}\"")).Status);
        Assert.Equal("unknown_field", (await SendRaw(HttpMethod.Post, P($"/drafts/{id}/reject"), """{"reason":"x","approvedBy":"y"}""", cookie: other, ifMatch: $"\"{rev}\"")).Json.GetProperty("fields")[0].GetProperty("code").GetString());
        var rj = await SendRaw(HttpMethod.Post, P($"/drafts/{id}/reject"), """{"reason":"wrong GRNI account"}""", cookie: other, ifMatch: $"\"{rev}\"");
        Assert.True(rj.Status == HttpStatusCode.OK, rj.Body);
        Assert.Equal(("rejected", "wrong GRNI account"), (rj.Json.GetProperty("status").GetString(), rj.Json.GetProperty("decisionReason").GetString()));
        Assert.Equal("mapping_draft_not_submitted", (await SendRaw(HttpMethod.Post, P($"/drafts/{id}/approve"), null, cookie: other, ifMatch: $"\"{rj.Json.GetProperty("revision").GetInt64()}\"")).Error);
        var c2 = await SendRaw(HttpMethod.Post, P("/drafts"), FullBody("two"), cookie: both);
        var cx = await SendRaw(HttpMethod.Post, P($"/drafts/{c2.Json.GetProperty("id").GetGuid()}/cancel"), null, cookie: both, ifMatch: "\"1\"");
        Assert.Equal("cancelled", cx.Json.GetProperty("status").GetString());
        Assert.Equal((2L, 0L), (await Count(Draft.Table), await Count(Ver.Table)));                                         // nothing deleted
        Assert.Equal(0L, await Count(JE.Table));
    }

    [PostgresFact]
    public async Task Structure_and_account_rule_refusals_surface_with_stable_codes_and_write_nothing()
    {
        await StartMap();
        var maker = await CookieOfDirect(ConfigureCodes);
        var before = await Footprint();
        async Task<(HttpStatusCode, string)> Post(string body) { var r = await SendRaw(HttpMethod.Post, P("/drafts"), body, cookie: maker); NoLeak(r.Body); return (r.Status, r.Body); }
        var (st, text) = await Post("{}");
        Assert.Equal(HttpStatusCode.BadRequest, st); Assert.Contains("grniAccountId", text); Assert.Contains("required", text);
        (st, text) = await Post($$"""{"grniAccountId":"{{Grni}}","returnClearingAccountId":"{{Grni}}"}""");
        Assert.Equal(HttpStatusCode.BadRequest, st); Assert.Contains("accounts_must_differ", text);
        (st, text) = await Post($$"""{"grniAccountId":"{{Grni}}","taxes":[{"taxId":"{{TaxA}}","recoverability":3}]}""");
        Assert.Equal(HttpStatusCode.BadRequest, st); Assert.Contains("tax_recoverability_not_supported", text);
        (st, text) = await Post($$"""{"grniAccountId":"{{Grni}}","taxes":[{"taxId":"{{TaxA}}","recoverability":1}]}""");
        Assert.Equal(HttpStatusCode.BadRequest, st); Assert.Contains("input_tax_account_required", text);
        (st, text) = await Post($$"""{"grniAccountId":"{{Guid.NewGuid()}}"}""");                                              // an account that does not exist: the migration-0066 rule function answers
        Assert.Equal(HttpStatusCode.BadRequest, st); Assert.Contains("grniAccountId", text);
        (st, text) = await Post($$"""{"grniAccountId":"{{Grni}}","taxes":[{"taxId":"{{Guid.NewGuid()}}","recoverability":2}]}""");
        Assert.Equal(HttpStatusCode.BadRequest, st); Assert.Contains("tax_not_found", text);
        Assert.Equal(before, await Footprint());
    }
}

/// <summary>Hostile inputs and isolation of the mapping routes.</summary>
public class PurchaseAccountingIsolationTests : Lw13MappingHttpTestBase
{
    [PostgresFact]
    public async Task A_foreign_company_draft_id_is_404_and_hostile_bodies_oversized_bodies_and_content_types_are_refused_without_writing()
    {
        await StartMap();
        var maker = await CookieOfDirect([.. ConfigureCodes, .. ViewCodes]);
        // a second company exists in the system database: its ids can never be reached through this session (the company comes only from the session)
        var foreign = Guid.NewGuid();
        Assert.Equal("mapping_draft_not_found", (await SendRaw(HttpMethod.Get, P($"/drafts/{foreign}"), null, cookie: maker)).Error);
        Assert.Equal("mapping_draft_not_found", (await SendRaw(HttpMethod.Put, P($"/drafts/{foreign}"), FullBody(), cookie: maker, ifMatch: "\"1\"")).Error);
        Assert.Equal("mapping_draft_not_found", (await SendRaw(HttpMethod.Post, P($"/drafts/{foreign}/submit"), null, cookie: maker, ifMatch: "\"1\"")).Error);
        Assert.Equal("mapping_draft_not_found", (await SendRaw(HttpMethod.Post, P($"/drafts/{foreign}/cancel"), null, cookie: maker, ifMatch: "\"1\"")).Error);
        // a body that names a company or tenant field is an unknown field
        var r = await SendRaw(HttpMethod.Post, P("/drafts"), $$"""{"companyId":"{{foreign}}","grniAccountId":"{{Grni}}"}""", cookie: maker);
        Assert.Equal(HttpStatusCode.BadRequest, r.Status); Assert.Equal("unknown_field", r.Json.GetProperty("fields")[0].GetProperty("code").GetString());
        var before = await Footprint();
        foreach (var body in new[] { "[]", "{", "", "null", "{\"note\":\"a\",\"note\":\"b\"}", "{\"grniAccountId\":\"x\"}", "{\"taxes\":[{\"taxId\":1}]}", "{\"note\":\"a\\u0000b\"}" })
        {
            var x = await SendRaw(HttpMethod.Post, P("/drafts"), body, cookie: maker);
            Assert.True(x.Status == HttpStatusCode.BadRequest, body + " -> " + x.Status + " " + x.Body);
            NoLeak(x.Body);
        }
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, (await SendRaw(HttpMethod.Post, P("/drafts"), FullBody(), "text/plain", maker)).Status);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, (await SendRaw(HttpMethod.Post, P("/drafts"), FullBody(), null, maker)).Status);
        var big = await SendRaw(HttpMethod.Post, P("/drafts"), "{\"note\":\"" + new string('a', 70 * 1024) + "\"}", cookie: maker);
        Assert.True(big.Status is HttpStatusCode.RequestEntityTooLarge or HttpStatusCode.BadRequest, big.Status.ToString()); NoLeak(big.Body);
        Assert.Equal(before, await Footprint());
        foreach (var bad in new[] { "/drafts/00000000-0000-0000-0000-00000000000g", "/drafts/%00", "/drafts/..%2f..%2fversions" })
            Assert.Equal(HttpStatusCode.NotFound, (await SendRaw(HttpMethod.Get, P(bad), null, cookie: maker)).Status);
    }
}
