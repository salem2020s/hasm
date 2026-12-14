using System.Net;
using Hasm.Api.Company;
using Hasm.Infrastructure.Access;
using Microsoft.Extensions.DependencyInjection;

namespace Hasm.Database.IntegrationTests;

internal static class Lw13AllRoutes
{
    public static void Services(IServiceCollection s)
    {
        s.AddHasmCommercialReconciliation(); s.AddHasmInterBranch(); s.AddHasmPurchaseDocuments(); s.AddHasmPurchaseAccounting(); s.AddHasmSalesDocuments();
    }

    public static void Map(Microsoft.AspNetCore.Routing.IEndpointRouteBuilder app)
    {
        app.MapCommercialReconciliationEndpoints(); app.MapMigrationTemplateEndpoints(); app.MapInterBranchEndpoints();
        app.MapPurchaseDocumentEndpoints(); app.MapPurchaseAccountingEndpoints(); app.MapSalesDocumentEndpoints();
    }

    /// <summary>Every route of the package: method, path, whether it takes a JSON body.</summary>
    public static IEnumerable<(HttpMethod Method, string Path, bool Body)> Routes(Guid id) =>
    [
        (HttpMethod.Get, CommercialReconciliationEndpoints.Root, false),
        (HttpMethod.Get, MigrationTemplateEndpoints.Root, false),
        (HttpMethod.Get, MigrationTemplateEndpoints.Root + "/some-code", false),
        (HttpMethod.Get, InterBranchEndpoints.Root + "/clearing-balance", false),
        (HttpMethod.Get, $"{PurchaseDocumentEndpoints.Root}/{id}", false),
        (HttpMethod.Put, $"{PurchaseDocumentEndpoints.Root}/{id}/header", true),
        (HttpMethod.Put, $"{PurchaseDocumentEndpoints.Root}/{id}/prices", true),
        (HttpMethod.Get, PurchaseAccountingEndpoints.Root + "/versions", false),
        (HttpMethod.Get, PurchaseAccountingEndpoints.Root + "/effective", false),
        (HttpMethod.Get, PurchaseAccountingEndpoints.Root + "/drafts", false),
        (HttpMethod.Post, PurchaseAccountingEndpoints.Root + "/drafts", true),
        (HttpMethod.Get, $"{PurchaseAccountingEndpoints.Root}/drafts/{id}", false),
        (HttpMethod.Put, $"{PurchaseAccountingEndpoints.Root}/drafts/{id}", true),
        (HttpMethod.Post, $"{PurchaseAccountingEndpoints.Root}/drafts/{id}/submit", false),
        (HttpMethod.Post, $"{PurchaseAccountingEndpoints.Root}/drafts/{id}/cancel", false),
        (HttpMethod.Post, $"{PurchaseAccountingEndpoints.Root}/drafts/{id}/approve", false),
        (HttpMethod.Post, $"{PurchaseAccountingEndpoints.Root}/drafts/{id}/reject", true),
        (HttpMethod.Get, $"{SalesDocumentEndpoints.Root}/{id}", false),
        (HttpMethod.Put, $"{SalesDocumentEndpoints.Root}/{id}/header", true),
    ];
}

/// <summary>Cross-route hostile input without a database: every route refuses anonymous and forged sessions with 401, a wrong method is 405, a malformed guid is not matched, and no body leaks a stack trace or SQL text.</summary>
public class Lw13RouteHardeningNoDatabaseTests : IDisposable
{
    private readonly Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory = Lw13NoDb.Factory(Lw13AllRoutes.Services, Lw13AllRoutes.Map);
    public void Dispose() => factory.Dispose();

    [Fact]
    public async Task Every_route_answers_401_to_anonymous_and_forged_callers_without_leaking_anything()
    {
        var c = Lw13NoDb.Client(factory);
        foreach (var (m, p, body) in Lw13AllRoutes.Routes(Guid.NewGuid()))
            foreach (var cookie in new string?[] { null, "forged", new string('a', 5000) })
            {
                using var r = await c.SendAsync(Lw13NoDb.Request(m, p, body ? "{}" : null, cookie: cookie));
                Assert.True(r.StatusCode == HttpStatusCode.Unauthorized, $"{m} {p} -> {r.StatusCode}");
                Lw13Http.NoLeak(await r.Content.ReadAsStringAsync());
            }
    }

    [Fact]
    public async Task Wrong_methods_are_405_and_malformed_ids_are_not_matched()
    {
        var c = Lw13NoDb.Client(factory);
        var id = Guid.NewGuid();
        foreach (var (m, p) in new[]
        {
            (HttpMethod.Post, CommercialReconciliationEndpoints.Root), (HttpMethod.Delete, CommercialReconciliationEndpoints.Root), (HttpMethod.Put, MigrationTemplateEndpoints.Root), (HttpMethod.Post, MigrationTemplateEndpoints.Root + "/x"),
            (HttpMethod.Post, InterBranchEndpoints.Root + "/clearing-balance"), (HttpMethod.Delete, $"{PurchaseDocumentEndpoints.Root}/{id}"), (HttpMethod.Post, $"{PurchaseDocumentEndpoints.Root}/{id}/prices"),
            (HttpMethod.Delete, $"{PurchaseAccountingEndpoints.Root}/drafts/{id}"), (HttpMethod.Put, $"{PurchaseAccountingEndpoints.Root}/drafts/{id}/approve"), (HttpMethod.Post, PurchaseAccountingEndpoints.Root + "/versions"),
            (HttpMethod.Delete, $"{SalesDocumentEndpoints.Root}/{id}"), (HttpMethod.Post, $"{SalesDocumentEndpoints.Root}/{id}/header"),
        })
        {
            using var r = await c.SendAsync(Lw13NoDb.Request(m, p, "{}", cookie: "forged"));
            Assert.True(r.StatusCode == HttpStatusCode.MethodNotAllowed, $"{m} {p} -> {r.StatusCode}");
        }
        foreach (var p in new[] { PurchaseDocumentEndpoints.Root + "/not-a-guid", SalesDocumentEndpoints.Root + "/12345", PurchaseAccountingEndpoints.Root + "/drafts/..%2fversions", PurchaseAccountingEndpoints.Root + "/drafts/{id}" })
        {
            using var r = await c.SendAsync(Lw13NoDb.Request(HttpMethod.Get, p, cookie: "forged"));
            Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
        }
    }
}

/// <summary>Cross-route hostile input over real HTTP and PostgreSQL for a caller who holds every permission of the package: wrong content type, oversized and hostile bodies, malformed ids; no-store on every authenticated answer; no stack trace or SQL text.</summary>
public class Lw13RouteHardeningTests : Lw13HttpTestBase
{
    private static readonly string[] All =
    [
        PermissionCatalog.Codes.PurchasingView, PermissionCatalog.Codes.PurchasingUpdate, PermissionCatalog.Codes.PurchasingPricingUpdate, PermissionCatalog.Codes.SalesView, PermissionCatalog.Codes.SalesUpdate,
        PermissionCatalog.Codes.PurchaseMappingsView, PermissionCatalog.Codes.PurchaseMappingsConfigure, PermissionCatalog.Codes.PurchaseMappingsApprove,
    ];

    [PostgresFact]
    public async Task Every_body_route_refuses_a_wrong_content_type_and_hostile_bodies_and_every_answer_is_no_store_and_leak_free()
    {
        await StartLw13(Lw13AllRoutes.Services, Lw13AllRoutes.Map);
        var cookie = await CookieOfDirect(All);
        var id = Guid.NewGuid();
        var before = await Footprint();
        foreach (var (m, p, body) in Lw13AllRoutes.Routes(id))
        {
            var plain = await SendRaw(m, p, body ? "{}" : null, cookie: cookie, ifMatch: "\"0\"");
            Assert.Contains("no-store", plain.CacheControl ?? "");
            Lw13Http.NoLeak(plain.Body);
            Assert.True((int)plain.Status < 500, $"{m} {p} -> {plain.Status}");
            if (!body) continue;
            // a body route with an unknown id answers 404 before judging the body (the caller learns nothing about it); a collection route judges the body
            var wrongType = await SendRaw(m, p, "{}", "text/plain", cookie, "\"0\"");
            Assert.True(wrongType.Status is HttpStatusCode.UnsupportedMediaType or HttpStatusCode.NotFound, $"{m} {p} text/plain -> {wrongType.Status}");
            var huge = await SendRaw(m, p, "{\"reference\":\"" + new string('a', 70 * 1024) + "\"}", "application/json", cookie, "\"0\"");
            Assert.True(huge.Status is HttpStatusCode.RequestEntityTooLarge or HttpStatusCode.BadRequest or HttpStatusCode.NotFound, $"{m} {p} huge -> {huge.Status}");
            Lw13Http.NoLeak(huge.Body);
            foreach (var hostile in new[] { "[]", "{", "{\"a\":1,\"a\":2}", "\u0000", "{\"__proto__\":{}}" })
            {
                var r = await SendRaw(m, p, hostile, "application/json", cookie, "\"0\"");
                Assert.True((int)r.Status is >= 400 and < 500, $"{m} {p} {hostile} -> {r.Status}");
                Lw13Http.NoLeak(r.Body);
            }
        }
        Assert.Equal(before, await Footprint());                                                                              // nothing was written by any refusal
    }
}
