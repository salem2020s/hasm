using System.Net;
using Hasm.Api.Company;
using Hasm.Infrastructure.Lookup;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Hasm.Api.Tests;

/// <summary>
/// N-4b: the entity lookup routes are mapped and pinned. Exactly the two GET routes under /api/v1/company/lookup, no write method, both authenticated, anonymous callers answered 401 before any database access;
/// the services are registered. Company scope and the uniform 403 live in <c>EntityLookupService</c> (unit tests in Hasm.Infrastructure.Tests) and, over HTTP with a real database, in the endpoint read permission matrix (PostgreSQL project).
/// </summary>
public class EntityLookupRouteTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    private const string Prefix = "/api/v1/company/lookup";

    private static readonly string[] Expected = ["GET /api/v1/company/lookup/{kind}", "GET /api/v1/company/lookup/{kind}/labels"];

    private List<(string Key, RouteEndpoint Endpoint)> Routes() =>
        [.. factory.Services.GetServices<EndpointDataSource>().SelectMany(s => s.Endpoints).OfType<RouteEndpoint>()
            .SelectMany(e => (e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? ["GET", "POST", "PUT", "PATCH", "DELETE"]).Select(m => (Key: $"{m.ToUpperInvariant()} /{(e.RoutePattern.RawText ?? "").Trim('/')}", Endpoint: e)))
            .Where(r => r.Key[(r.Key.IndexOf(' ') + 1)..].StartsWith(Prefix, StringComparison.Ordinal))];

    [Fact]
    public void The_lookup_routes_are_exactly_the_two_pinned_read_only_routes_and_both_are_authenticated()
    {
        var routes = Routes();
        Assert.Equal(Expected, routes.Select(r => r.Key).Distinct().Order(StringComparer.Ordinal));
        Assert.All(routes, r => Assert.True(r.Endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Count > 0 && r.Endpoint.Metadata.GetMetadata<IAllowAnonymous>() is null, r.Key));
    }

    [Fact]
    public void The_lookup_services_are_registered()
    {
        // resolving needs the company database configuration, so the registration is pinned by its descriptors
        var services = new ServiceCollection().AddHasmEntityLookup();
        Assert.Contains(services, d => d.ServiceType == typeof(IEntityLookupStore));
        Assert.Contains(services, d => d.ServiceType == typeof(IEntityLookupPermissions));
        Assert.Contains(services, d => d.ServiceType == typeof(EntityLookupService));
    }

    [Theory]
    [InlineData("/api/v1/company/lookup/item?q=a")]
    [InlineData("/api/v1/company/lookup/item/labels?ids=6f1d3c0a-0000-4000-8000-000000000001")]
    [InlineData("/api/v1/company/lookup/not-a-kind")]
    public async Task An_anonymous_caller_gets_401_without_a_database_and_never_a_kind_specific_answer(string path)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        using var req = new HttpRequestMessage(HttpMethod.Get, path);
        req.Headers.Add("X-Hasm-Request", "1");
        using var res = await client.SendAsync(req);
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }
}
