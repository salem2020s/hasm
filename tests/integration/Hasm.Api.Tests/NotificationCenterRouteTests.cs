using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Hasm.Api.Tests;

/// <summary>
/// NC-T-06 (D-576, FR-NC-3): the Notification Center adds READ-ONLY routes only. Its route set is pinned: exactly these GET routes under its prefixes, each protected, and no POST/PUT/PATCH/DELETE route at all,
/// so no decision, dismissal or write path can be added to the inbox without changing this test (decisions stay on the sources' own routes).
/// </summary>
public class NotificationCenterRouteTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    private static readonly string[] Prefixes = ["/api/v1/company/inbox", "/api/v1/me/inbox", "/api/v1/company/documents"];

    private static readonly string[] Expected =
    [
        "GET /api/v1/company/documents/{docType}/{id:guid}/activity",
        "GET /api/v1/company/inbox",
        "GET /api/v1/company/inbox/alerts",
        "GET /api/v1/company/inbox/my-requests",
        "GET /api/v1/company/inbox/summary",
        "GET /api/v1/me/inbox/companies",
    ];

    [Fact]
    public void NC_T_06_the_notification_center_routes_are_exactly_the_pinned_read_only_set_and_all_protected()
    {
        var routes = factory.Services.GetServices<EndpointDataSource>().SelectMany(s => s.Endpoints).OfType<RouteEndpoint>()
            .SelectMany(e => (e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? ["GET", "POST", "PUT", "PATCH", "DELETE"]).Select(m => (Key: $"{m.ToUpperInvariant()} /{(e.RoutePattern.RawText ?? "").Trim('/')}", Endpoint: e)))
            .Where(r => Prefixes.Any(p => r.Key[(r.Key.IndexOf(' ') + 1)..].StartsWith(p, StringComparison.Ordinal)))
            .ToList();
        Assert.Equal(Expected, routes.Select(r => r.Key).Distinct().Order(StringComparer.Ordinal));
        Assert.All(routes, r => Assert.True(r.Endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Count > 0 && r.Endpoint.Metadata.GetMetadata<IAllowAnonymous>() is null, r.Key));
    }
}
