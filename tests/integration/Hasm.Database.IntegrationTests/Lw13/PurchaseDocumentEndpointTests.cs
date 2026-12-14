using System.Net;
using System.Text;
using System.Text.Json;
using Hasm.Api.Company;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.Purchasing;

namespace Hasm.Database.IntegrationTests;

/// <summary>Pure tests (no database): the strict JSON reader, the header and price body parsers and the details body mapping.</summary>
public class PurchaseDocumentBodyTests
{
    private static JsonElement J(string json) => StrictJson.Parse(Encoding.UTF8.GetBytes(json)).Root!.Value;

    [Fact]
    public void A_valid_header_body_maps_field_by_field_and_null_clears()
    {
        var (i, f) = PurchaseDocumentEndpoints.ParseHeader(J("""{"supplierDocumentNumber":"INV-1","supplierDocumentDate":"2026-06-01","reference":"r"}"""));
        Assert.Null(f); Assert.Equal(new PurchaseHeaderInput("INV-1", new DateOnly(2026, 6, 1), "r"), i);
        var (i2, f2) = PurchaseDocumentEndpoints.ParseHeader(J("""{"supplierDocumentNumber":null}"""));
        Assert.Null(f2); Assert.Equal(new PurchaseHeaderInput(null, null, null), i2);
        Assert.Equal(new PurchaseHeaderInput(null, null, null), PurchaseDocumentEndpoints.ParseHeader(J("{}")).Input);
    }

    [Theory]
    [InlineData("""{"total":5}""", "total", "unknown_field")]
    [InlineData("""{"Reference":"x"}""", "Reference", "unknown_field")]
    [InlineData("""{"reference":"a","reference":"b"}""", "reference", "duplicate_field")]
    [InlineData("""{"reference":5}""", "reference", "invalid")]
    [InlineData("""{"reference":["a"]}""", "reference", "invalid")]
    [InlineData("""{"supplierDocumentNumber":true}""", "supplierDocumentNumber", "invalid")]
    [InlineData("""{"supplierDocumentDate":"2026-6-1"}""", "supplierDocumentDate", "invalid")]
    [InlineData("""{"supplierDocumentDate":"2026-02-30"}""", "supplierDocumentDate", "invalid")]
    [InlineData("""{"supplierDocumentDate":20260601}""", "supplierDocumentDate", "invalid")]
    [InlineData("""{"netTotal":1,"reference":"x"}""", "netTotal", "unknown_field")]
    public void A_bad_header_body_is_refused_with_field_and_code(string json, string field, string code)
    {
        var (i, f) = PurchaseDocumentEndpoints.ParseHeader(J(json));
        Assert.Null(i); Assert.Equal(new StrictJson.Failure(field, code), f);
    }

    [Fact]
    public void A_valid_prices_body_maps_exact_decimals_from_numbers_and_strings()
    {
        var (i, f) = PurchaseDocumentEndpoints.ParsePrices(J("""{"lines":[{"lineNo":1,"unitPrice":10.5,"discountPercent":"10","expectedDate":"2026-07-01","evidenceReference":"Q-1"},{"lineNo":2,"unitPrice":"0.0001","evidenceReference":"Q-2"}]}"""));
        Assert.Null(f);
        Assert.Equal([new PurchaseLinePriceInput(1, 10.5m, 10m, new DateOnly(2026, 7, 1), "Q-1"), new PurchaseLinePriceInput(2, 0.0001m, null, null, "Q-2")], i!.Lines);
        Assert.Null(PurchaseDocumentEndpoints.ParsePrices(J("{}")).Input!.Lines);      // the service answers lines required
    }

    [Theory]
    [InlineData("""{"lines":[{"lineNo":1,"unitPrice":1,"evidenceReference":"e","netUnitPrice":1}]}""", "lines[0].netUnitPrice")]
    [InlineData("""{"lines":[{"lineNo":1,"unitPrice":1,"evidenceReference":"e","lineNet":1}]}""", "lines[0].lineNet")]
    [InlineData("""{"lines":[{"lineNo":1,"unitPrice":1,"evidenceReference":"e","taxAmount":1}]}""", "lines[0].taxAmount")]
    [InlineData("""{"lines":[{"lineNo":1,"unitPrice":1,"evidenceReference":"e","unitCost":1}]}""", "lines[0].unitCost")]
    [InlineData("""{"lines":[{"lineNo":1,"unitPrice":1,"evidenceReference":"e","total":1}]}""", "lines[0].total")]
    [InlineData("""{"lines":[{"lineNo":1,"unitPrice":1,"evidenceReference":"e"}],"total":9}""", "total")]
    [InlineData("""{"lines":[{"lineNo":1,"lineNo":2,"unitPrice":1,"evidenceReference":"e"}]}""", "lines[0].lineNo")]
    [InlineData("""{"lines":[{"lineNo":"1","unitPrice":1,"evidenceReference":"e"}]}""", "lines[0].lineNo")]
    [InlineData("""{"lines":[{"lineNo":1.5,"unitPrice":1,"evidenceReference":"e"}]}""", "lines[0].lineNo")]
    [InlineData("""{"lines":[{"lineNo":1,"unitPrice":1e2,"evidenceReference":"e"}]}""", "lines[0].unitPrice")]
    [InlineData("""{"lines":[{"lineNo":1,"unitPrice":"1,5","evidenceReference":"e"}]}""", "lines[0].unitPrice")]
    [InlineData("""{"lines":[{"lineNo":1,"unitPrice":"abc","evidenceReference":"e"}]}""", "lines[0].unitPrice")]
    [InlineData("""{"lines":[{"lineNo":1,"unitPrice":true,"evidenceReference":"e"}]}""", "lines[0].unitPrice")]
    [InlineData("""{"lines":[{"lineNo":1,"unitPrice":1,"expectedDate":"x","evidenceReference":"e"}]}""", "lines[0].expectedDate")]
    [InlineData("""{"lines":[{"lineNo":1,"unitPrice":1,"evidenceReference":5}]}""", "lines[0].evidenceReference")]
    [InlineData("""{"lines":"x"}""", "lines")]
    [InlineData("""{"lines":[5]}""", "lines[0]")]
    public void Computed_extra_duplicate_and_mistyped_price_fields_are_refused_not_ignored(string json, string field)
    {
        var (i, f) = PurchaseDocumentEndpoints.ParsePrices(J(json));
        Assert.Null(i); Assert.Equal(field, f!.Field);
    }

    [Fact]
    public void The_strict_reader_refuses_non_objects_empty_and_broken_json_and_bounds_the_depth()
    {
        Assert.Equal("required", StrictJson.Parse([]).Failure!.Code);
        foreach (var bad in new[] { "[]", "5", "\"x\"", "null", "true" }) Assert.Equal("invalid", StrictJson.Parse(Encoding.UTF8.GetBytes(bad)).Failure!.Code);
        foreach (var bad in new[] { "{", "{\"a\":}", "{\"a\":1,}", "{'a':1}", "{\"a\":1} x", "// c\n{}", "{/*c*/}", "{\"a\":" + new string('[', 100) + "}" })
            Assert.Equal("invalid_json", StrictJson.Parse(Encoding.UTF8.GetBytes(bad)).Failure!.Code);
        Assert.Equal("body", StrictJson.SafeField("bad field\r\n"));
        Assert.Equal("body", StrictJson.SafeField(new string('a', 65)));
        Assert.Equal("lines[0].lineNo", StrictJson.SafeField("lines[0].lineNo"));
    }

    [Fact]
    public void The_details_body_is_exact_strings_with_the_service_flags()
    {
        var doc = Guid.NewGuid(); var branch = Guid.NewGuid(); var party = Guid.NewGuid(); var item = Guid.NewGuid(); var unit = Guid.NewGuid(); var user = Guid.NewGuid();
        var at = new DateTimeOffset(2026, 6, 1, 10, 0, 0, TimeSpan.Zero);
        var v = new PurchaseDetailsView(doc, "purchase_order", branch, party, "JOD", CommercialStatus.Draft, new PurchaseHeaderView("N", new DateOnly(2026, 6, 1), null, 3, user, at, user, at),
            [new PurchaseLineView(1, item, unit, 2m, "JOD", 10.5m, 10m, new DateOnly(2026, 7, 1), 9.45m, 18.9m, 1, "Q", "v1", "h", user, at, true, true)]);
        var j = JsonSerializer.SerializeToElement(PurchaseDocumentEndpoints.Body(v));
        Assert.Equal("2026-06-01", j.GetProperty("header").GetProperty("supplierDocumentDate").GetString());
        Assert.Equal(3, j.GetProperty("header").GetProperty("revision").GetInt64());
        var l = j.GetProperty("lines")[0];
        Assert.Equal("9.45", l.GetProperty("netUnitPrice").GetString()); Assert.Equal("18.9", l.GetProperty("lineNet").GetString()); Assert.Equal("10.5", l.GetProperty("unitPrice").GetString());
        Assert.True(l.GetProperty("stale").GetBoolean()); Assert.True(l.GetProperty("verified").GetBoolean());
        Assert.Equal(JsonValueKind.Null, JsonSerializer.SerializeToElement(PurchaseDocumentEndpoints.Body(v with { Header = null })).GetProperty("header").ValueKind);
    }
}

/// <summary>Plain route tests (no database).</summary>
public class PurchaseDocumentRoutesNoDatabaseTests : IDisposable
{
    private readonly Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory = Lw13NoDb.Factory(s => s.AddHasmPurchaseDocuments(), app => app.MapPurchaseDocumentEndpoints());
    public void Dispose() => factory.Dispose();

    [Fact]
    public async Task Anonymous_and_forged_callers_get_401_a_malformed_id_is_not_matched_and_a_wrong_method_is_405()
    {
        var c = Lw13NoDb.Client(factory);
        var id = Guid.NewGuid();
        foreach (var (m, p) in new[] { (HttpMethod.Get, $"/{id}"), (HttpMethod.Put, $"/{id}/header"), (HttpMethod.Put, $"/{id}/prices") })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await c.SendAsync(Lw13NoDb.Request(m, PurchaseDocumentEndpoints.Root + p, m == HttpMethod.Put ? "{}" : null))).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await c.SendAsync(Lw13NoDb.Request(m, PurchaseDocumentEndpoints.Root + p, m == HttpMethod.Put ? "{}" : null, cookie: "forged"))).StatusCode);
        }
        Assert.Equal(HttpStatusCode.NotFound, (await c.SendAsync(Lw13NoDb.Request(HttpMethod.Get, PurchaseDocumentEndpoints.Root + "/not-a-guid", cookie: "forged"))).StatusCode);   // the guid constraint does not match
        foreach (var (m, p) in new[] { (HttpMethod.Post, $"/{id}"), (HttpMethod.Delete, $"/{id}"), (HttpMethod.Post, $"/{id}/header"), (HttpMethod.Get, $"/{id}/prices"), (HttpMethod.Delete, $"/{id}/header") })
            Assert.Equal(HttpStatusCode.MethodNotAllowed, (await c.SendAsync(Lw13NoDb.Request(m, PurchaseDocumentEndpoints.Root + p, "{}"))).StatusCode);
    }
}

/// <summary>The purchase header and price routes over real HTTP and PostgreSQL: the production composition (it registers purchase_order only), documents created through the commercial service.</summary>
public class PurchaseDocumentEndpointTests : Lw13PurchaseHttpTestBase
{
    private static string Url(Guid id, string tail = "") => $"{PurchaseDocumentEndpoints.Root}/{id}{tail}";
    private static readonly string[] View = [PermissionCatalog.Codes.PurchasingView];
    private static readonly string[] UpdateCodes = [PermissionCatalog.Codes.PurchasingUpdate];
    private static readonly string[] Pricing_ = [PermissionCatalog.Codes.PurchasingUpdate, PermissionCatalog.Codes.PurchasingPricingUpdate];

    private Task StartPd() => StartPurchaseApi(s => s.AddHasmPurchaseDocuments(), b => b.MapPurchaseDocumentEndpoints());

    private const string Header1 = """{"supplierDocumentNumber":"  inv-100 ","supplierDocumentDate":"2026-06-01","reference":"ref"}""";

    [PostgresFact]
    public async Task It_authenticates_and_enforces_branch_scoped_permissions_with_404_for_another_branch_a_foreign_type_or_an_unknown_id()
    {
        await StartPd();
        var doc = await NewPurchase();
        var other = await NewBranchId("PB2");
        var otherDoc = await NewPurchase(branch: other);
        foreach (var (m, p) in new[] { (HttpMethod.Get, Url(doc.Id)), (HttpMethod.Put, Url(doc.Id, "/header")), (HttpMethod.Put, Url(doc.Id, "/prices")) })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await SendRaw(m, p, "{}")).Status);
            Assert.Equal(HttpStatusCode.Unauthorized, (await SendRaw(m, p, "{}", cookie: "forged")).Status);
            var nc = await Send(m, p, m == HttpMethod.Get ? null : new { }, await SignIn(Admin, selectCompany: false), ifMatch: "\"0\"");
            Assert.Equal("company_not_selected", nc.Error);
        }
        var admin = await SignIn(Admin);                                                                                    // no preset holds a purchasing code
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, Url(doc.Id), cookie: admin)).Status);
        var viewer = await CookieOfHolder(View, ScopeKind.Branch, Branch);
        var viewerAll = await CookieOfHolder(View);
        var updater = await CookieOfHolder(UpdateCodes,ScopeKind.Branch, Branch);
        var pricerNoUpdate = await CookieOfHolder([PermissionCatalog.Codes.PurchasingPricingUpdate], ScopeKind.Branch, Branch);

        var got = await Send(HttpMethod.Get, Url(doc.Id), cookie: viewer);
        Assert.Equal(HttpStatusCode.OK, got.Status);
        Assert.Contains("no-store", got.Headers.CacheControl!.ToString());
        Assert.Equal("\"0\"", Etag(got));                                                                                   // no header yet: revision 0
        Assert.Equal(JsonValueKind.Null, got.Json.GetProperty("header").ValueKind);
        Assert.Equal(doc.Id, got.Json.GetProperty("documentId").GetGuid());
        Assert.Equal(Branch, got.Json.GetProperty("branchId").GetGuid());
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Get, Url(otherDoc.Id), cookie: viewer)).Status);       // another branch answers like an unknown id
        Assert.Equal("purchase_document_not_found", (await Send(HttpMethod.Get, Url(otherDoc.Id), cookie: viewer)).Error);
        Assert.Equal("purchase_document_not_found", (await Send(HttpMethod.Get, Url(Guid.NewGuid()), cookie: viewer)).Error);
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Get, Url(otherDoc.Id), cookie: viewerAll)).Status);
        var plain = Ok(await Docs.CreateAsync(Admin.Id, Company.Id, Doc(Branch, await NewCustomerId("PC1"), Item, Unit, "pd-plain-0001")));   // a commercial_test document is not a purchase document
        Assert.Equal("purchase_document_not_found", (await Send(HttpMethod.Get, Url(plain.Id), cookie: viewerAll)).Error);

        // view alone cannot write; update alone cannot price; pricing alone is not update
        Assert.Equal(HttpStatusCode.Forbidden, (await SendRaw(HttpMethod.Put, Url(doc.Id, "/header"), Header1, cookie: viewer, ifMatch: "\"0\"")).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendRaw(HttpMethod.Put, Url(doc.Id, "/prices"), """{"lines":[]}""", cookie: updater, ifMatch: "\"0\"")).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendRaw(HttpMethod.Put, Url(doc.Id, "/prices"), """{"lines":[]}""", cookie: pricerNoUpdate, ifMatch: "\"0\"")).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendRaw(HttpMethod.Get, Url(doc.Id), null, cookie: updater)).Status);   // update does not imply view
        // the updater on branch X gets 404 for a document of branch Y, whatever the body
        Assert.Equal("purchase_document_not_found", (await SendRaw(HttpMethod.Put, Url(otherDoc.Id, "/header"), Header1, cookie: updater, ifMatch: "\"0\"")).Error);
        Assert.Equal("purchase_document_not_found", (await SendRaw(HttpMethod.Put, Url(otherDoc.Id, "/header"), """{"total":1}""", cookie: updater, ifMatch: "\"0\"")).Error);   // a bad body never reveals more than a good one
        Assert.Equal(0L, await Rows(PH_Table));
    }

    private const string PH_Table = Hasm.Infrastructure.CompanyDatabase.CompanySchema.PurchaseDocumentHeader.Table;
    private const string PL_Table = Hasm.Infrastructure.CompanyDatabase.CompanySchema.PurchaseDocumentLine.Table;

    [PostgresFact]
    public async Task The_header_is_saved_with_the_revision_fence_428_400_412_and_a_strict_body()
    {
        await StartPd();
        var doc = await NewPurchase();
        var updater = await CookieOfHolder([.. UpdateCodes,.. View], ScopeKind.Branch, Branch);
        var path = Url(doc.Id, "/header");
        Assert.Equal((HttpStatusCode)428, (await SendRaw(HttpMethod.Put, path, Header1, cookie: updater)).Status);                 // If-Match missing
        Assert.Equal("invalid_if_match", (await SendRaw(HttpMethod.Put, path, Header1, cookie: updater, ifMatch: "abc")).Error);       // malformed
        Assert.Equal("invalid_if_match", (await SendRaw(HttpMethod.Put, path, Header1, cookie: updater, ifMatch: "\"-1\"")).Error);
        var stale = await SendRaw(HttpMethod.Put, path, Header1, cookie: updater, ifMatch: "\"7\"");                                  // stale: the repo's convention is 412 revision_conflict
        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.Status); Assert.Equal("revision_conflict", stale.Error);
        Assert.Equal(0L, await Rows(PH_Table));                                                                                      // nothing written by any refusal
        var saved = await SendRaw(HttpMethod.Put, path, Header1, cookie: updater, ifMatch: "\"0\"");
        Assert.True(saved.Status == HttpStatusCode.OK, saved.Body);
        Assert.Equal("\"1\"", saved.Headers.ETag!.Tag);
        Assert.Equal("inv-100", saved.Json.GetProperty("header").GetProperty("supplierDocumentNumber").GetString());            // trimmed by the service
        Assert.Equal("2026-06-01", saved.Json.GetProperty("header").GetProperty("supplierDocumentDate").GetString());
        var again = await SendRaw(HttpMethod.Put, path, Header1, cookie: updater, ifMatch: "\"0\"");                                // the same request again: the revision moved, so it is not replayed
        Assert.Equal(HttpStatusCode.PreconditionFailed, again.Status); Assert.Equal(1L, again.Json.GetProperty("currentRevision").GetInt64());
        var second = await SendRaw(HttpMethod.Put, path, """{"supplierDocumentNumber":null,"reference":"only-ref"}""", cookie: updater, ifMatch: "\"1\"");
        Assert.Equal("\"2\"", second.Headers.ETag!.Tag); Assert.Equal(JsonValueKind.Null, second.Json.GetProperty("header").GetProperty("supplierDocumentNumber").ValueKind);   // null clears
        Assert.Equal(2L, await Events(PurchaseAuditEvents.HeaderSaved));
        // a strict body: every one of these is a 400 and writes nothing
        var rows = await Rows(PH_Table); var revision = await Sql<long>($"SELECT {Hasm.Infrastructure.CompanyDatabase.CompanySchema.PurchaseDocumentHeader.Revision} FROM {PH_Table}");
        foreach (var (body, field, code) in new[]
        {
            ("""{"total":1}""", "total", "unknown_field"), ("""{"reference":"a","reference":"b"}""", "reference", "duplicate_field"), ("""{"reference":5}""", "reference", "invalid"),
            ("""{"supplierDocumentDate":"2026-6-1"}""", "supplierDocumentDate", "invalid"), ("[]", "body", "invalid"), ("{", "body", "invalid_json"), ("", "body", "required"),
            ("""{"supplierDocumentNumber":"a\u0001b"}""", "supplierDocumentNumber", "supplier_document_number_invalid"), ("""{"supplierDocumentDate":"1999-01-01"}""", "supplierDocumentDate", "supplier_document_date_invalid"),
        })
        {
            var r = await SendRaw(HttpMethod.Put, path, body, cookie: updater, ifMatch: "\"2\"");
            Assert.True(r.Status == HttpStatusCode.BadRequest, body + " -> " + r.Status + " " + r.Body);
            Assert.Equal("validation_failed", r.Error);
            Assert.Equal((field, code), (r.Json.GetProperty("fields")[0].GetProperty("field").GetString(), r.Json.GetProperty("fields")[0].GetProperty("code").GetString()));
            NoLeak(r.Body);
        }
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, (await SendRaw(HttpMethod.Put, path, Header1, "text/plain", updater, "\"2\"")).Status);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, (await SendRaw(HttpMethod.Put, path, Header1, null, updater, "\"2\"")).Status);
        Assert.Equal((rows, revision), (await Rows(PH_Table), await Sql<long>($"SELECT {Hasm.Infrastructure.CompanyDatabase.CompanySchema.PurchaseDocumentHeader.Revision} FROM {PH_Table}")));
    }

    [PostgresFact]
    public async Task Prices_need_the_header_and_both_permissions_are_sealed_by_the_server_and_refuse_any_computed_field()
    {
        await StartPd();
        var doc = await NewPurchase(quantities: [2m, 3m]);
        var pricer = await CookieOfHolder([.. Pricing_, .. View], ScopeKind.Branch, Branch);
        var path = Url(doc.Id, "/prices");
        const string Prices = """{"lines":[{"lineNo":1,"unitPrice":10.5,"discountPercent":10,"expectedDate":"2026-07-01","evidenceReference":"QUOTE-A"},{"lineNo":2,"unitPrice":"4","evidenceReference":"QUOTE-B"}]}""";
        var noHeader = await SendRaw(HttpMethod.Put, path, Prices, cookie: pricer, ifMatch: "\"0\"");
        Assert.Equal(HttpStatusCode.Conflict, noHeader.Status); Assert.Equal("purchase_header_required", noHeader.Error);
        Ok(await Purchases.SaveHeaderAsync(Admin.Id, Company.Id, doc.Id, 0, new PurchaseHeaderInput("n-1", null, null)));          // header revision 1
        Assert.Equal((HttpStatusCode)428, (await SendRaw(HttpMethod.Put, path, Prices, cookie: pricer)).Status);
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await SendRaw(HttpMethod.Put, path, Prices, cookie: pricer, ifMatch: "\"0\"")).Status);
        var ok = await SendRaw(HttpMethod.Put, path, Prices, cookie: pricer, ifMatch: "\"1\"");
        Assert.True(ok.Status == HttpStatusCode.OK, ok.Body);
        Assert.Equal("\"2\"", ok.Headers.ETag!.Tag);
        var lines = ok.Json.GetProperty("lines").EnumerateArray().ToArray();
        Assert.Equal(["9.45", "4.0"], lines.Select(l => l.GetProperty("netUnitPrice").GetString()));                                  // computed and sealed by the server
        Assert.Equal(["18.9", "12.0"], lines.Select(l => l.GetProperty("lineNet").GetString()));
        Assert.All(lines, l => { Assert.True(l.GetProperty("verified").GetBoolean()); Assert.False(l.GetProperty("stale").GetBoolean()); Assert.Equal(1, l.GetProperty("priceSource").GetInt32()); });
        Assert.Equal(2L, await Rows(PL_Table));
        var rev = (long)2;
        // computed or foreign fields are refused (not ignored) and nothing changes
        var before = await Footprint();
        foreach (var extra in new[] { "netUnitPrice", "lineNet", "total", "taxAmount", "unitCost", "tax", "net", "cost", "itemId", "quantity" })
        {
            var body = $$"""{"lines":[{"lineNo":1,"unitPrice":1,"evidenceReference":"e","{{extra}}":5},{"lineNo":2,"unitPrice":1,"evidenceReference":"e"}]}""";
            var r = await SendRaw(HttpMethod.Put, path, body, cookie: pricer, ifMatch: $"\"{rev}\"");
            Assert.Equal(HttpStatusCode.BadRequest, r.Status); Assert.Equal("unknown_field", r.Json.GetProperty("fields")[0].GetProperty("code").GetString());
            Assert.Equal($"lines[0].{extra}", r.Json.GetProperty("fields")[0].GetProperty("field").GetString());
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await SendRaw(HttpMethod.Put, path, """{"lines":[{"lineNo":1,"unitPrice":1,"evidenceReference":"e"}],"total":3}""", cookie: pricer, ifMatch: "\"2\"")).Status);
        // service rules surface with their codes
        async Task<(string? Field, string? Code)> Fail(string body)
        {
            var r = await SendRaw(HttpMethod.Put, path, body, cookie: pricer, ifMatch: "\"2\"");
            Assert.Equal(HttpStatusCode.BadRequest, r.Status); NoLeak(r.Body);
            return (r.Json.GetProperty("fields")[0].GetProperty("field").GetString(), r.Json.GetProperty("fields")[0].GetProperty("code").GetString());
        }
        Assert.Equal(("lines", "lines_mismatch"), await Fail("""{"lines":[{"lineNo":1,"unitPrice":1,"evidenceReference":"e"}]}"""));              // every line, once
        Assert.Equal(("lines[0].evidenceReference", "required"), await Fail("""{"lines":[{"lineNo":1,"unitPrice":1},{"lineNo":2,"unitPrice":1,"evidenceReference":"e"}]}"""));
        Assert.Equal(("lines[1].lineNo", "duplicate_line"), await Fail("""{"lines":[{"lineNo":1,"unitPrice":1,"evidenceReference":"e"},{"lineNo":1,"unitPrice":1,"evidenceReference":"e"}]}"""));
        Assert.Equal(("lines[0].unitPrice", "required"), await Fail("""{"lines":[{"lineNo":1,"evidenceReference":"e"},{"lineNo":2,"unitPrice":1,"evidenceReference":"e"}]}"""));
        Assert.Equal(("lines", "required"), await Fail("""{"lines":[]}"""));
        Assert.Equal(("lines", "required"), await Fail("""{}"""));
        Assert.Equal(before, await Footprint());
        // a replaced draft line makes the price stale, and GET says so
        Ok(await PDocs.UpdateAsync(Admin.Id, Company.Id, doc.Id, await Rev(doc.Id), new CommercialDocumentInput(PurchaseDocumentTypes.PurchaseOrder, Branch, Supplier, "jod", Day, 1, null, null, [new(Item, Unit, 7m, null), new(Item, Unit, 3m, null)])));
        var viewer = await CookieOfHolder(View);
        Assert.Equal([true, false], (await Send(HttpMethod.Get, Url(doc.Id), cookie: viewer)).Json.GetProperty("lines").EnumerateArray().Select(l => l.GetProperty("stale").GetBoolean()));
        // after the document leaves the draft status nothing can be written over HTTP
        Ok(await PDocs.CancelAsync(Admin.Id, Company.Id, doc.Id, await Rev(doc.Id), "test"));
        var frozen = await SendRaw(HttpMethod.Put, path, Prices, cookie: pricer, ifMatch: "\"2\"");
        Assert.Equal(HttpStatusCode.Conflict, frozen.Status); Assert.Equal("document_not_draft", frozen.Error);
        var frozenHeader = await SendRaw(HttpMethod.Put, Url(doc.Id, "/header"), Header1, cookie: await CookieOfHolder(UpdateCodes,ScopeKind.Branch, Branch), ifMatch: "\"2\"");
        Assert.Equal("document_not_draft", frozenHeader.Error);
        Assert.Equal(1L, await Events(PurchaseAuditEvents.PricesSet));
    }

    [PostgresFact]
    public async Task A_purchase_type_that_production_does_not_register_is_refused_for_writes_and_the_same_header_works_for_a_purchase_order()
    {
        await StartPd();
        var invoice = await NewPurchase(PurchaseDocumentTypes.SupplierInvoice);                                                       // created by the test composition, which registers every purchase type
        var po = await NewPurchase();
        var holder = await CookieOfHolder([.. UpdateCodes,.. View]);
        var r = await SendRaw(HttpMethod.Put, Url(invoice.Id, "/header"), Header1, cookie: holder, ifMatch: "\"0\"");
        Assert.Equal(HttpStatusCode.Conflict, r.Status); Assert.Equal("purchase_type_not_registered", r.Error);
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Get, Url(invoice.Id), cookie: holder)).Status);                          // reading does not need the registration
        Assert.Equal(HttpStatusCode.OK, (await SendRaw(HttpMethod.Put, Url(po.Id, "/header"), Header1, cookie: holder, ifMatch: "\"0\"")).Status);
        Assert.Equal(1L, await Rows(PH_Table));
    }
}

/// <summary>Isolation and hostile input of the purchase routes.</summary>
public class PurchaseDocumentIsolationTests : Lw13PurchaseHttpTestBase
{
    private static string Url(Guid id, string tail = "") => $"{PurchaseDocumentEndpoints.Root}/{id}{tail}";
    private Task StartPd() => StartPurchaseApi(s => s.AddHasmPurchaseDocuments(), b => b.MapPurchaseDocumentEndpoints());

    [PostgresFact]
    public async Task A_document_of_company_A_is_unknown_to_a_session_of_company_B_and_a_company_id_in_the_request_changes_nothing()
    {
        await StartPd();
        var doc = await NewPurchase();
        var other = await ReadyCompany();
        var otherAdmin = await NewAdminOf(other);
        Credentials.Set(other.Id, new Hasm.Infrastructure.CompanyDatabase.CompanyCredential(Hasm.Infrastructure.CompanyDatabase.CompanyRuntimeRole.NameFor(other.PhysicalDatabaseName), "unused-in-single-principal-tests"));
        var user = await PHolder([PermissionCatalog.Codes.PurchasingView, PermissionCatalog.Codes.PurchasingUpdate], ScopeKind.Company, null);   // holds both in company A
        Assert.True((await Access.GrantMembershipAsync(otherAdmin.Id, other.Id, user.Login)).IsOk);
        var cookie = await SignIn(user);
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Get, Url(doc.Id), cookie: cookie)).Status);                            // own company
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Post, "/api/v1/session/company", new { companyId = other.Id }, cookie)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, Url(doc.Id), cookie: cookie)).Status);                       // B: the grant is A's only
        Assert.Equal(HttpStatusCode.Forbidden, (await SendRaw(HttpMethod.Put, Url(doc.Id, "/header"), """{"reference":"x"}""", cookie: cookie, ifMatch: "\"0\"")).Status);
        // a holder in B asks for A's document id: unknown, exactly like a random id
        var inB = await Send(HttpMethod.Get, Url(Guid.NewGuid()), cookie: cookie);
        Assert.Equal(inB.Status, (await Send(HttpMethod.Get, Url(doc.Id), cookie: cookie)).Status);
        Assert.Equal(0L, await Rows(Hasm.Infrastructure.CompanyDatabase.CompanySchema.PurchaseDocumentHeader.Table));
    }

    [PostgresFact]
    public async Task Hostile_ids_oversized_bodies_duplicate_keys_and_extra_properties_are_refused_cleanly()
    {
        await StartPd();
        var doc = await NewPurchase();
        var cookie = await CookieOfHolder([PermissionCatalog.Codes.PurchasingView, PermissionCatalog.Codes.PurchasingUpdate, PermissionCatalog.Codes.PurchasingPricingUpdate]);
        foreach (var id in new[] { "not-a-guid", "00000000-0000-0000-0000-000000000000", "{" + doc.Id + "}", doc.Id.ToString("N"), "'; DROP TABLE x;--", "../" + doc.Id, new string('a', 3000) })
        {
            var r = await SendRaw(HttpMethod.Get, $"{PurchaseDocumentEndpoints.Root}/{Uri.EscapeDataString(id)}", null, cookie: cookie);
            Assert.True(r.Status is HttpStatusCode.NotFound or HttpStatusCode.BadRequest, id + " " + r.Status);
            NoLeak(r.Body);
        }
        Assert.Equal("purchase_document_not_found", (await SendRaw(HttpMethod.Get, Url(Guid.Empty), null, cookie: cookie)).Error);
        // oversized body (the limit is 64 KB): refused, nothing written
        var big = "{\"reference\":\"" + new string('x', 70_000) + "\"}";
        var tooBig = await SendRaw(HttpMethod.Put, Url(doc.Id, "/header"), big, cookie: cookie, ifMatch: "\"0\"");
        Assert.True(tooBig.Status is HttpStatusCode.RequestEntityTooLarge or HttpStatusCode.BadRequest, tooBig.Status.ToString());
        NoLeak(tooBig.Body);
        // duplicate keys and extra properties at every level
        Assert.Equal("duplicate_field", (await SendRaw(HttpMethod.Put, Url(doc.Id, "/header"), """{"reference":"a","reference":"b"}""", cookie: cookie, ifMatch: "\"0\"")).Json.GetProperty("fields")[0].GetProperty("code").GetString());
        Assert.Equal("unknown_field", (await SendRaw(HttpMethod.Put, Url(doc.Id, "/header"), """{"reference":"a","__proto__":{}}""", cookie: cookie, ifMatch: "\"0\"")).Json.GetProperty("fields")[0].GetProperty("code").GetString());
        Assert.Equal("unknown_field", (await SendRaw(HttpMethod.Put, Url(doc.Id, "/prices"), """{"lines":[{"lineNo":1,"unitPrice":1,"evidenceReference":"e","x":1}]}""", cookie: cookie, ifMatch: "\"0\"")).Json.GetProperty("fields")[0].GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await SendRaw(HttpMethod.Put, Url(doc.Id, "/header"), "{\"reference\":\"a\u0000b\"}", cookie: cookie, ifMatch: "\"0\"")).Status);   // NUL is refused by the host guard or the service
        Assert.Equal(0L, await Rows(Hasm.Infrastructure.CompanyDatabase.CompanySchema.PurchaseDocumentHeader.Table));
        // the response never carries another document's data or a stack trace
        var ok = await Send(HttpMethod.Get, Url(doc.Id), cookie: cookie);
        NoLeak(ok.Body);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await SendRaw(HttpMethod.Delete, Url(doc.Id), null, cookie: cookie)).Status);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await SendRaw(HttpMethod.Post, Url(doc.Id, "/header"), "{}", cookie: cookie)).Status);
    }
}
