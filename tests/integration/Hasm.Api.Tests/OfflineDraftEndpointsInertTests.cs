using Hasm.Api.LocalWork;
using Hasm.Infrastructure.OfflineDrafts;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Hasm.Api.Tests;

/// <summary>LB-3 S0: the offline-draft endpoints exist as an inert class (unmapped, no DI registration), carry exactly the two documented routes, are authorized and bounded. Cloud wires them (REQUEST-001).</summary>
public sealed class OfflineDraftEndpointsInertTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    /// <summary>L-1 (LB-3 review): the routing table of the real host, so mapping from any file (not only Program.cs) is caught. Changes deliberately when Cloud wires the endpoints.</summary>
    [Fact]
    public void The_real_host_routing_table_has_no_offline_draft_route_and_no_service()
    {
        var paths = factory.Services.GetServices<EndpointDataSource>().SelectMany(s => s.Endpoints).OfType<RouteEndpoint>().Select(e => "/" + (e.RoutePattern.RawText ?? "").Trim('/')).ToList();
        Assert.DoesNotContain(paths, p => p.StartsWith("/api/v1/company/drafts", StringComparison.OrdinalIgnoreCase));
        Assert.Null(factory.Services.GetService<OfflineDraftService>());
    }

    private static string Repo()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "backend"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return dir!.FullName;
    }

    private static string Endpoints() => File.ReadAllText(Path.Combine(Repo(), "src", "backend", "Hasm.Api", "LocalWork", "OfflineDraftsEndpoints.cs"));

    [Fact]
    public void Program_neither_maps_nor_registers_the_offline_draft_endpoints_or_service()
    {
        var program = File.ReadAllText(Path.Combine(Repo(), "src", "backend", "Hasm.Api", "Program.cs"));
        Assert.DoesNotContain("MapOfflineDraftsEndpoints", program);
        Assert.DoesNotContain("OfflineDraftService", program);
        foreach (var f in Directory.EnumerateFiles(Path.Combine(Repo(), "src", "backend", "Hasm.Api"), "*Setup.cs", SearchOption.AllDirectories))
            Assert.DoesNotContain("OfflineDraft", File.ReadAllText(f));
    }

    [Fact]
    public void Exactly_one_get_and_one_post_route_on_an_authorized_group_and_no_other_verb()
    {
        var text = Endpoints();
        Assert.Equal(1, text.Split("g.MapGet(").Length - 1);
        Assert.Equal(1, text.Split("g.MapPost(").Length - 1);
        foreach (var verb in new[] { "g.MapPut(", "g.MapDelete(", "g.MapPatch(" }) Assert.DoesNotContain(verb, text);
        Assert.Contains(".RequireAuthorization()", text);
        Assert.Contains("\"/api/v1/company/drafts\"", text);
    }

    [Fact]
    public void The_endpoint_class_uses_no_new_permission_code_and_no_write_service()
    {
        var text = Endpoints() + File.ReadAllText(Path.Combine(Repo(), "src", "backend", "Hasm.Infrastructure", "OfflineDrafts", "OfflineDraftService.cs"));
        Assert.DoesNotContain("CommercialDocumentService", text);
        Assert.DoesNotContain("CommercialDocumentManagementService", text);
        Assert.DoesNotContain("\"company.", text);   // permission codes come from PermissionCatalog only
        Assert.Equal("/api/v1/company/drafts/validate", OfflineDraftsEndpoints.ValidateRoute);
        Assert.Equal("/api/v1/company/drafts/eligible-types", OfflineDraftsEndpoints.EligibleTypesRoute);
    }
}
