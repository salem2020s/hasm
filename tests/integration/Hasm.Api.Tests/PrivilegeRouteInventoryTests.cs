using Hasm.Infrastructure.Approvals;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Hasm.Api.Tests;

/// <summary>
/// Finding H2 (Phase 4.1 S4, docs/PHASE-4.1-S4-PLAN.md section 7): every non-GET route under <c>/api/v1/admin</c> and <c>/api/v1/access</c> of the REAL endpoint data source is classified in <see cref="ApprovalRouting.ApiRoutes"/> (routed through the approval
/// framework, removed, not privilege-granting, or an explicit pending entry). A route added without classification fails here, so a new privilege-granting route cannot slip in unrouted; a classification of a route that no longer exists fails too.
/// </summary>
public class PrivilegeRouteInventoryTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    private static readonly string[] Prefixes = ["/api/v1/admin", "/api/v1/access"];

    private IReadOnlyList<string> MutatingRoutes() =>
        factory.Services.GetServices<EndpointDataSource>().SelectMany(s => s.Endpoints).OfType<RouteEndpoint>()
            .SelectMany(e => (e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? ["GET", "POST", "PUT", "PATCH", "DELETE"])
                .Select(m => (Method: m.ToUpperInvariant(), Pattern: "/" + (e.RoutePattern.RawText ?? "").Trim('/'))))
            .Where(r => r.Method != "GET" && r.Method != "HEAD" && r.Method != "OPTIONS" && Prefixes.Any(p => r.Pattern.StartsWith(p, StringComparison.OrdinalIgnoreCase)))
            .Select(r => $"{r.Method} {r.Pattern}").Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.Ordinal).ToList();

    [Fact]
    public void Every_mutating_admin_and_access_route_is_classified_for_independent_approval()
    {
        var routes = MutatingRoutes();
        Assert.True(routes.Count >= 12, $"Only {routes.Count} routes discovered; the enumeration is broken.");
        var unclassified = routes.Where(r => !ApprovalRouting.ApiRoutes.ContainsKey(r)).ToList();
        Assert.True(unclassified.Count == 0, "Unclassified mutating routes (add them to ApprovalRouting.ApiRoutes and route them through the approval framework, docs/PHASE-4.1-S4-PLAN.md section 7):\n" + string.Join("\n", unclassified));
    }

    [Fact]
    public void Every_classified_route_exists_and_every_classification_has_a_reason()
    {
        var routes = MutatingRoutes().ToHashSet(StringComparer.OrdinalIgnoreCase);
        var stale = ApprovalRouting.ApiRoutes.Keys.Where(k => !routes.Contains(k)).ToList();
        Assert.True(stale.Count == 0, "Classified routes that do not exist (remove or correct): " + string.Join(", ", stale));
        Assert.All(ApprovalRouting.ApiRoutes.Values, r => Assert.False(string.IsNullOrWhiteSpace(r.Reason)));
    }

    [Fact]
    public void No_route_that_accepts_a_privilege_grant_is_left_unrouted_without_being_listed_as_pending()
    {
        // the routes that can create or restore privilege are exactly: routed, removed, or an explicit pending entry
        var granting = new[] { "POST /api/v1/admin/users", "POST /api/v1/admin/users/{id:guid}/state", "POST /api/v1/access/roles", "PUT /api/v1/access/roles/{id:guid}/permissions", "POST /api/v1/access/members", "POST /api/v1/access/assignments" };
        foreach (var route in granting)
            Assert.NotEqual(RouteClass.NotPrivilegeGranting, ApprovalRouting.ApiRoutes[route].Class);
        Assert.Equal(["POST /api/v1/access/assignments", "POST /api/v1/access/members", "POST /api/v1/access/roles", "PUT /api/v1/access/roles/{id:guid}/permissions"], ApprovalRouting.PendingRoutes);
    }
}
