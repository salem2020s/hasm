using System.Net;
using System.Text;
using System.Text.Json;
using Hasm.Api.Company;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Parties;
using Hasm.Infrastructure.Purchasing;
using Hasm.Infrastructure.Sales;
using Microsoft.Extensions.DependencyInjection;
using LP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.LocalParty;
using SH = Hasm.Infrastructure.CompanyDatabase.CompanySchema.SalesDocumentHeader;

namespace Hasm.Database.IntegrationTests;

/// <summary>Pure tests (no database): the strict header body parser and the details body mapping.</summary>
public class SalesDocumentBodyTests
{
    private static JsonElement J(string json) => StrictJson.Parse(Encoding.UTF8.GetBytes(json)).Root!.Value;

    [Fact]
    public void A_valid_header_body_maps_field_by_field_and_null_clears()
    {
        var rep = Guid.NewGuid();
        var (i, f) = SalesDocumentEndpoints.ParseHeader(J($$"""{"reference":"r","customerReference":"PO-1","representativeId":"{{rep}}"}"""));
        Assert.Null(f); Assert.Equal(new SalesHeaderInput("r", "PO-1", rep), i);
        Assert.Equal(new SalesHeaderInput(null, null, null), SalesDocumentEndpoints.ParseHeader(J("""{"reference":null,"representativeId":null}""")).Input);
        Assert.Equal(new SalesHeaderInput(null, null, null), SalesDocumentEndpoints.ParseHeader(J("{}")).Input);
    }

    [Theory]
    [InlineData("""{"total":5}""", "total", "unknown_field")]
    [InlineData("""{"price":1}""", "price", "unknown_field")]
    [InlineData("""{"Reference":"x"}""", "Reference", "unknown_field")]
    [InlineData("""{"reference":"a","reference":"b"}""", "reference", "duplicate_field")]
    [InlineData("""{"reference":5}""", "reference", "invalid")]
    [InlineData("""{"customerReference":["a"]}""", "customerReference", "invalid")]
    [InlineData("""{"representativeId":"x"}""", "representativeId", "invalid")]
    [InlineData("""{"representativeId":"{00000000-0000-0000-0000-000000000001}"}""", "representativeId", "invalid")]
    [InlineData("""{"representativeId":7}""", "representativeId", "invalid")]
    public void A_bad_header_body_is_refused_with_field_and_code(string json, string field, string code)
    {
        var (i, f) = SalesDocumentEndpoints.ParseHeader(J(json));
        Assert.Null(i); Assert.Equal(new StrictJson.Failure(field, code), f);
    }

    [Fact]
    public void The_details_body_carries_the_view_fields()
    {
        var u = Guid.NewGuid(); var at = new DateTimeOffset(2026, 6, 1, 0, 0, 0, TimeSpan.Zero); var rep = Guid.NewGuid();
        var v = new SalesDetailsView(Guid.NewGuid(), "quotation", Guid.NewGuid(), Guid.NewGuid(), "JOD", CommercialStatus.Draft, new SalesHeaderView("r", "c", rep, 4, u, at, u, at));
        var j = JsonSerializer.SerializeToElement(SalesDocumentEndpoints.Body(v));
        Assert.Equal(("quotation", 4L, rep), (j.GetProperty("docType").GetString(), j.GetProperty("header").GetProperty("revision").GetInt64(), j.GetProperty("header").GetProperty("representativeId").GetGuid()));
        Assert.Equal(JsonValueKind.Null, JsonSerializer.SerializeToElement(SalesDocumentEndpoints.Body(v with { Header = null })).GetProperty("header").ValueKind);
    }
}

/// <summary>Plain route tests (no database).</summary>
public class SalesDocumentRoutesNoDatabaseTests : IDisposable
{
    private readonly Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory = Lw13NoDb.Factory(s => s.AddHasmSalesDocuments(), app => app.MapSalesDocumentEndpoints());
    public void Dispose() => factory.Dispose();

    [Fact]
    public async Task Anonymous_and_forged_callers_get_401_and_wrong_methods_are_405()
    {
        var c = Lw13NoDb.Client(factory);
        var id = Guid.NewGuid();
        foreach (var (m, p) in new[] { (HttpMethod.Get, $"/{id}"), (HttpMethod.Put, $"/{id}/header") })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await c.SendAsync(Lw13NoDb.Request(m, SalesDocumentEndpoints.Root + p, m == HttpMethod.Put ? "{}" : null))).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await c.SendAsync(Lw13NoDb.Request(m, SalesDocumentEndpoints.Root + p, m == HttpMethod.Put ? "{}" : null, cookie: "forged"))).StatusCode);
        }
        Assert.Equal(HttpStatusCode.NotFound, (await c.SendAsync(Lw13NoDb.Request(HttpMethod.Get, SalesDocumentEndpoints.Root + "/not-a-guid", cookie: "forged"))).StatusCode);
        foreach (var (m, p) in new[] { (HttpMethod.Post, $"/{id}"), (HttpMethod.Delete, $"/{id}"), (HttpMethod.Post, $"/{id}/header"), (HttpMethod.Delete, $"/{id}/header"), (HttpMethod.Get, $"/{id}/header") })
            Assert.Equal(HttpStatusCode.MethodNotAllowed, (await c.SendAsync(Lw13NoDb.Request(m, SalesDocumentEndpoints.Root + p, "{}"))).StatusCode);
    }
}

/// <summary>The fixtures for the sales routes over HTTP. The sales types are registered ONLY in the TEST composition (production registers none); the production-like host keeps the production registry.</summary>
public abstract class Lw13SalesHttpTestBase : Lw13HttpTestBase
{
    protected static readonly string[] ViewCodes = [PermissionCatalog.Codes.SalesView];
    protected static readonly string[] UpdateCodes = [PermissionCatalog.Codes.SalesUpdate];
    protected CommercialDocumentService SDocs = null!;
    protected Guid Branch, Customer, Item, UnitId, Rep;
    private int seq;

    protected async Task StartSales(bool salesTypes)
    {
        await StartLw13(s =>
        {
            s.AddHasmSalesDocuments();
            if (salesTypes) s.AddSingleton<ICommercialDocumentTypeRegistry>(new CommercialDocumentTypeRegistry([.. SalesDocumentTypes.All], SalesComposition.LinkPairs, null, SalesComposition.SkeletonRoles));   // the REAL sales composition roles (test only; production registers none); later registration wins over the production registry
        }, b => b.MapSalesDocumentEndpoints());
        var tx = new CompanyAuditedTransactions(Resolver, Audit, Clock);
        SDocs = new CommercialDocumentService(Resolver, tx, Clock, new CommercialDocumentTypeRegistry([.. SalesDocumentTypes.All, .. PurchaseDocumentTypes.All]), Pricing, Tax);   // the TEST side may create any type; the HTTP host keeps its own registry
        Branch = await NewBranchId("SB1");
        Customer = await NewCustomerId("SC1");
        (Item, UnitId) = await NewItemAndUnit("SU1");
        Rep = Ok(await Roles.CreateRepresentativeAsync(Admin.Id, Company.Id, new SalesRepresentativeInput("R1", "مندوب", "Rep 1", null))).Id;
    }

    protected async Task<CommercialDocumentView> NewDoc(string type = SalesDocumentTypes.Quotation, Guid? party = null, Guid? branch = null)
    {
        var input = new CommercialDocumentInput(type, branch ?? Branch, party ?? Customer, "jod", Day, 1, null, $"lw13-s-{Interlocked.Increment(ref seq):00000}", [new CommercialLineInput(Item, UnitId, 2m, null)]);
        return Ok(await SDocs.CreateAsync(Admin.Id, Company.Id, input));
    }

    protected async Task<Guid> NewSupplier(string code)
    {
        var id = Guid.NewGuid();
        await Sql($"INSERT INTO {LP.Table} ({LP.Id}, {LP.Code}, {LP.DisplayName}, {LP.IsActive}, {LP.LinkState}, {LP.Revision}, {LP.CreatedBy}, {LP.CreatedAtUtc}, {LP.UpdatedAtUtc}) VALUES ('{id}', '{code}', 'supplier', true, 1, 1, '{Admin.Id}', now(), now())");
        Ok(await Roles.CreateRoleAsync(Admin.Id, Company.Id, new PartyRoleInput(id, PartyRoleKind.Supplier, PartyPaymentMode.Cash, null, null, null, null)));
        return id;
    }

    protected static string U(Guid id, string tail = "") => $"{SalesDocumentEndpoints.Root}/{id}{tail}";
}

/// <summary>The sales header routes over real HTTP and PostgreSQL, with the TEST composition that registers the sales types, plus the fail-closed pin on the production-like registry.</summary>
public class SalesDocumentEndpointTests : Lw13SalesHttpTestBase
{
    [PostgresFact]
    public async Task It_authenticates_enforces_branch_scoped_permissions_and_saves_the_header_with_the_revision_fence()
    {
        await StartSales(salesTypes: true);
        var doc = await NewDoc(SalesDocumentTypes.SalesOrder);
        var other = await NewBranchId("SB2");
        var otherDoc = await NewDoc(branch: other);
        foreach (var (m, p) in new[] { (HttpMethod.Get, U(doc.Id)), (HttpMethod.Put, U(doc.Id, "/header")) })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await SendRaw(m, p, "{}")).Status);
            Assert.Equal(HttpStatusCode.Unauthorized, (await SendRaw(m, p, "{}", cookie: "forged")).Status);
        }
        Assert.Equal(HttpStatusCode.Forbidden, (await SendRaw(HttpMethod.Get, U(doc.Id), null, cookie: await SignIn(Admin))).Status);   // no preset holds a sales code
        var viewer = await CookieOfDirect(ViewCodes, ScopeKind.Branch, Branch);
        var viewerAll = await CookieOfDirect(ViewCodes);
        var updater = await CookieOfDirect([.. UpdateCodes, .. ViewCodes], ScopeKind.Branch, Branch);
        var updateOnly = await CookieOfDirect(UpdateCodes, ScopeKind.Branch, Branch);

        var got = await SendRaw(HttpMethod.Get, U(doc.Id), null, cookie: viewer);
        Assert.Equal(HttpStatusCode.OK, got.Status); Assert.Contains("no-store", got.CacheControl); Assert.Equal("\"0\"", got.Headers.ETag!.Tag);
        Assert.Equal(JsonValueKind.Null, got.Json.GetProperty("header").ValueKind);
        Assert.Equal("sales_document_not_found", (await SendRaw(HttpMethod.Get, U(otherDoc.Id), null, cookie: viewer)).Error);   // another branch answers like an unknown id
        Assert.Equal("sales_document_not_found", (await SendRaw(HttpMethod.Get, U(Guid.NewGuid()), null, cookie: viewer)).Error);
        Assert.Equal(HttpStatusCode.OK, (await SendRaw(HttpMethod.Get, U(otherDoc.Id), null, cookie: viewerAll)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendRaw(HttpMethod.Get, U(doc.Id), null, cookie: updateOnly)).Status);   // update does not imply view
        Assert.Equal(HttpStatusCode.Forbidden, (await SendRaw(HttpMethod.Put, U(doc.Id, "/header"), "{}", cookie: viewer, ifMatch: "\"0\"")).Status);
        Assert.Equal("sales_document_not_found", (await SendRaw(HttpMethod.Put, U(otherDoc.Id, "/header"), """{"total":1}""", cookie: updater, ifMatch: "\"0\"")).Error);   // a bad body never reveals more

        var path = U(doc.Id, "/header");
        var body = $$"""{"reference":"  ref-1 ","customerReference":" PO-77 ","representativeId":"{{Rep}}"}""";
        Assert.Equal((HttpStatusCode)428, (await SendRaw(HttpMethod.Put, path, body, cookie: updater)).Status);
        Assert.Equal("invalid_if_match", (await SendRaw(HttpMethod.Put, path, body, cookie: updater, ifMatch: "abc")).Error);
        var stale = await SendRaw(HttpMethod.Put, path, body, cookie: updater, ifMatch: "\"7\"");
        Assert.Equal((HttpStatusCode.PreconditionFailed, "revision_conflict"), (stale.Status, stale.Error));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {SH.Table}"));
        var saved = await SendRaw(HttpMethod.Put, path, body, cookie: updater, ifMatch: "\"0\"");
        Assert.True(saved.Status == HttpStatusCode.OK, saved.Body);
        Assert.Equal("\"1\"", saved.Headers.ETag!.Tag);
        var h = saved.Json.GetProperty("header");
        Assert.Equal(("ref-1", "PO-77", Rep), (h.GetProperty("reference").GetString(), h.GetProperty("customerReference").GetString(), h.GetProperty("representativeId").GetGuid()));
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await SendRaw(HttpMethod.Put, path, body, cookie: updater, ifMatch: "\"0\"")).Status);   // not replayed
        var cleared = await SendRaw(HttpMethod.Put, path, """{"reference":null}""", cookie: updater, ifMatch: "\"1\"");
        Assert.Equal(JsonValueKind.Null, cleared.Json.GetProperty("header").GetProperty("reference").ValueKind);
        Assert.Equal("representative_inactive_or_unknown", (await SendRaw(HttpMethod.Put, path, $$"""{"representativeId":"{{Guid.NewGuid()}}"}""", cookie: updater, ifMatch: "\"2\"")).Error);
        var supplier = await NewSupplier("SS1");
        var forSupplier = await NewDoc(party: supplier);
        Assert.Equal("customer_required", (await SendRaw(HttpMethod.Put, U(forSupplier.Id, "/header"), body, cookie: updater, ifMatch: "\"0\"")).Error);
    }

    [PostgresFact]
    public async Task The_production_like_registry_registers_no_sales_type_so_every_id_answers_404_sales_document_not_found()
    {
        await StartSales(salesTypes: false);                                                                                          // the production registry: purchase_order only
        var supplier = await NewSupplier("SS2");
        var po = await NewDoc(PurchaseDocumentTypes.PurchaseOrder, supplier);
        var sale = await NewDoc(SalesDocumentTypes.Quotation);                                                                         // created by the test side; the HTTP host's registry does not know the type
        var viewer = await CookieOfDirect(ViewCodes); var updater = await CookieOfDirect([.. UpdateCodes, .. ViewCodes]);
        foreach (var id in new[] { po.Id, sale.Id, Guid.NewGuid() })
        {
            var g = await SendRaw(HttpMethod.Get, U(id), null, cookie: viewer);
            Assert.Equal((HttpStatusCode.NotFound, "sales_document_not_found"), (g.Status, g.Error));
            var w = await SendRaw(HttpMethod.Put, U(id, "/header"), """{"reference":"x"}""", cookie: updater, ifMatch: "\"0\"");
            Assert.True(w.Status is HttpStatusCode.NotFound or HttpStatusCode.Conflict, w.Status + " " + w.Body);
            Assert.NotEqual(HttpStatusCode.OK, w.Status);
        }
        Assert.Equal((HttpStatusCode.NotFound, "sales_document_not_found"), ((await SendRaw(HttpMethod.Get, U(po.Id), null, cookie: viewer)).Status, (await SendRaw(HttpMethod.Get, U(po.Id), null, cookie: viewer)).Error));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {SH.Table}"));                                                       // nothing ever written
    }
}

/// <summary>Hostile inputs of the sales header routes.</summary>
public class SalesDocumentIsolationTests : Lw13SalesHttpTestBase
{
    [PostgresFact]
    public async Task Hostile_ids_bodies_sizes_and_content_types_are_refused_without_writing()
    {
        await StartSales(salesTypes: true);
        var doc = await NewDoc();
        var updater = await CookieOfDirect([.. UpdateCodes, .. ViewCodes], ScopeKind.Branch, Branch);
        var path = U(doc.Id, "/header");
        var before = await Footprint();
        foreach (var body in new[] { "[]", "{", "", "null", """{"reference":"a","reference":"b"}""", """{"companyId":"x"}""", """{"representativeId":"not-a-guid"}""", """{"reference":5}""" })
        {
            var r = await SendRaw(HttpMethod.Put, path, body, cookie: updater, ifMatch: "\"0\"");
            Assert.True(r.Status == HttpStatusCode.BadRequest, body + " -> " + r.Status + " " + r.Body);
            NoLeak(r.Body);
        }
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, (await SendRaw(HttpMethod.Put, path, "{}", "text/plain", updater, "\"0\"")).Status);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, (await SendRaw(HttpMethod.Put, path, "{}", null, updater, "\"0\"")).Status);
        var big = await SendRaw(HttpMethod.Put, path, "{\"reference\":\"" + new string('a', 70 * 1024) + "\"}", cookie: updater, ifMatch: "\"0\"");
        Assert.True(big.Status is HttpStatusCode.RequestEntityTooLarge or HttpStatusCode.BadRequest, big.Status.ToString()); NoLeak(big.Body);
        var tooLong = await SendRaw(HttpMethod.Put, path, "{\"reference\":\"" + new string('a', 201) + "\"}", cookie: updater, ifMatch: "\"0\"");   // the service limit surfaces as a 400, never a 500
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.Status); NoLeak(tooLong.Body);
        Assert.Equal(before, await Footprint());
        foreach (var bad in new[] { "/00000000-0000-0000-0000-00000000000g", "/..%2f..%2fx" })
            Assert.Equal(HttpStatusCode.NotFound, (await SendRaw(HttpMethod.Get, SalesDocumentEndpoints.Root + bad, null, cookie: updater)).Status);
        Assert.Equal("sales_document_not_found", (await SendRaw(HttpMethod.Get, U(Guid.NewGuid()), null, cookie: await CookieOfDirect(ViewCodes))).Error);   // a foreign company id is just unknown: the company comes only from the session
    }
}
