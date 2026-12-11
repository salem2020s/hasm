using System.Reflection;
using Hasm.Infrastructure.Approvals;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Hasm.Api.Tests;

/// <summary>
/// Finding H2 (Phase 4.1 S4, docs/PHASE-4.1-S4-PLAN.md section 7), widened by review M-1: the inventory is taken from the REAL endpoint data source for EVERY non-GET route of the API (every group, no path prefix), together with the handler method each route
/// is bound to. A route is in scope when it is under <c>/api/v1/admin</c> or <c>/api/v1/access</c> OR its handler is declared in an endpoint class that can reach the identity and access services; every in-scope route must be classified in
/// <see cref="ApprovalRouting.ApiRoutes"/>. Independently, each GUARDED handler (the ones that call a privilege primitive) may be bound ONLY to its own classified route, wherever it is mapped: a second route bound to the user-state handler under another prefix fails here.
/// </summary>
public class PrivilegeRouteInventoryTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    private static readonly string[] Prefixes = ["/api/v1/admin", "/api/v1/access"];
    private static readonly string[] ReachingTypes = ["AuthEndpoints", "AccessEndpoints"];

    /// <summary>Handler method name to the ONLY route it may be mapped to. Every handler that calls a privilege primitive is listed; a new such handler fails the source scan of PrivilegeRoutingTests until it is added here.</summary>
    public static readonly IReadOnlyDictionary<string, string> GuardedHandlers = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["CreateUser"] = "POST /api/v1/admin/users",
        ["SetState"] = "POST /api/v1/admin/users/{id:guid}/state",
        ["AssignRole"] = "POST /api/v1/access/assignments",
        ["SetRolePermissions"] = "PUT /api/v1/access/roles/{id:guid}/permissions",
        ["GrantMembership"] = "POST /api/v1/access/members",
        ["CreateRole"] = "POST /api/v1/access/roles",
    };

    public sealed record Mapped(string Key, string? Handler, string? HandlerType);

    public IReadOnlyList<Mapped> AllMutatingRoutes() =>
        factory.Services.GetServices<EndpointDataSource>().SelectMany(s => s.Endpoints).OfType<RouteEndpoint>()
            .SelectMany(e =>
            {
                var method = e.Metadata.OfType<MethodInfo>().FirstOrDefault();
                return (e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? ["GET", "POST", "PUT", "PATCH", "DELETE"])
                    .Select(m => new Mapped($"{m.ToUpperInvariant()} /{(e.RoutePattern.RawText ?? "").Trim('/')}", method?.Name, method?.DeclaringType?.Name));
            })
            .Where(r => !r.Key.StartsWith("GET ", StringComparison.Ordinal) && !r.Key.StartsWith("HEAD ", StringComparison.Ordinal) && !r.Key.StartsWith("OPTIONS ", StringComparison.Ordinal))
            .DistinctBy(r => (r.Key, r.Handler)).ToList();

    private static bool InScope(Mapped r) => Prefixes.Any(p => r.Key[(r.Key.IndexOf(' ') + 1)..].StartsWith(p, StringComparison.OrdinalIgnoreCase)) || (r.HandlerType is { } t && ReachingTypes.Contains(t));

    private IReadOnlyList<string> InScopeRoutes() => [.. AllMutatingRoutes().Where(InScope).Select(r => r.Key).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.Ordinal)];

    [Fact]
    public void Every_mutating_route_that_can_reach_the_identity_and_access_services_is_classified_for_independent_approval()
    {
        var all = AllMutatingRoutes();
        Assert.True(all.Count > 100, $"Only {all.Count} mutating routes discovered; the enumeration is broken.");
        Assert.True(all.Any(r => r.Handler is not null), "no handler metadata discovered; the binding check below would be vacuous");
        var routes = InScopeRoutes();
        Assert.True(routes.Count >= 12, $"Only {routes.Count} in-scope routes discovered; the enumeration is broken.");
        var unclassified = routes.Where(r => !ApprovalRouting.ApiRoutes.ContainsKey(r)).ToList();
        Assert.True(unclassified.Count == 0, "Unclassified mutating routes (add them to ApprovalRouting.ApiRoutes and route them through the approval framework, docs/PHASE-4.1-S4-PLAN.md section 7):\n" + string.Join("\n", unclassified));
    }

    [Fact]
    public void Every_classified_route_exists_and_every_classification_has_a_reason()
    {
        var routes = InScopeRoutes().ToHashSet(StringComparer.OrdinalIgnoreCase);
        var stale = ApprovalRouting.ApiRoutes.Keys.Where(k => !routes.Contains(k)).ToList();
        Assert.True(stale.Count == 0, "Classified routes that do not exist (remove or correct): " + string.Join(", ", stale));
        Assert.All(ApprovalRouting.ApiRoutes.Values, r => Assert.False(string.IsNullOrWhiteSpace(r.Reason)));
    }

    [Fact]
    public void A_guarded_handler_is_bound_only_to_its_own_classified_route_wherever_it_is_mapped()
    {
        var all = AllMutatingRoutes();
        foreach (var (handler, expected) in GuardedHandlers)
        {
            var bound = all.Where(r => r.Handler == handler && r.HandlerType is "AuthEndpoints" or "AccessEndpoints").Select(r => r.Key).ToList();
            Assert.True(bound.Count > 0, $"the guarded handler {handler} is not mapped at all (stale entry)");
            Assert.True(bound.All(k => string.Equals(k, expected, StringComparison.OrdinalIgnoreCase)), $"guarded handler {handler} is also bound to: {string.Join(", ", bound.Where(k => !string.Equals(k, expected, StringComparison.OrdinalIgnoreCase)))}");
            Assert.NotEqual(RouteClass.NotPrivilegeGranting, ApprovalRouting.ApiRoutes[expected].Class);
        }
    }

    [Fact]
    public void No_route_that_accepts_a_privilege_grant_is_left_unrouted_without_being_listed_as_pending()
    {
        Assert.Empty(ApprovalRouting.PendingRoutes);   // audit 5.2 SA-01 (owner option A, D-571): every privilege-granting access route is Routed
        Assert.All(GuardedHandlers.Values.Where(r => r.StartsWith("POST /api/v1/access", StringComparison.Ordinal) || r.StartsWith("PUT /api/v1/access", StringComparison.Ordinal)),
            route => Assert.Equal(RouteClass.Routed, ApprovalRouting.ApiRoutes[route].Class));
        Assert.All(GuardedHandlers.Values, route => Assert.NotEqual(RouteClass.NotPrivilegeGranting, ApprovalRouting.ApiRoutes[route].Class));
    }
}
