using Hasm.Api.LocalWork;
using Hasm.Infrastructure.OfflineDrafts;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Hasm.Api.Tests;

/// <summary>LB-3 S0 pin, kept (no test is removed) and INVERTED deliberately by Q-L17, which wires the two dry-run routes (REQUEST-001): the routes and the service now exist on the real host, only through the setup wrapper; the shape and permission pins are unchanged. See also OfflineDraftEndpointsWiringTests.</summary>
public sealed class OfflineDraftEndpointsInertTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    /// <summary>L-1 (LB-3 review), inverted by Q-L17: the routing table of the real host has EXACTLY the two documented draft routes (nothing else under /drafts) and the service resolves.</summary>
    [Fact]
    public void The_real_host_routing_table_has_exactly_the_two_offline_draft_routes_and_the_service()
    {
        var paths = factory.Services.GetServices<EndpointDataSource>().SelectMany(s => s.Endpoints).OfType<RouteEndpoint>().Select(e => "/" + (e.RoutePattern.RawText ?? "").Trim('/')).ToList();
        var drafts = paths.Where(p => p.StartsWith("/api/v1/company/drafts", StringComparison.OrdinalIgnoreCase)).OrderBy(p => p, StringComparer.Ordinal).ToList();
        Assert.Equal(new[] { OfflineDraftsEndpoints.EligibleTypesRoute, OfflineDraftsEndpoints.ValidateRoute }.OrderBy(p => p, StringComparer.Ordinal), drafts);
        Assert.True(factory.Services.GetRequiredService<IServiceProviderIsService>().IsService(typeof(OfflineDraftService)));   // registered (resolving it needs a configured database)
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
    public void Program_maps_and_registers_the_offline_drafts_only_through_the_one_setup_wrapper()
    {
        var program = File.ReadAllText(Path.Combine(Repo(), "src", "backend", "Hasm.Api", "Program.cs"));
        Assert.DoesNotContain("MapOfflineDraftsEndpoints", program);   // never the endpoint extension directly
        Assert.DoesNotContain("OfflineDraftService", program);
        Assert.Equal(1, program.Split("builder.Services.AddHasmOfflineDrafts()").Length - 1);
        Assert.Equal(1, program.Split("app.MapHasmOfflineDrafts()").Length - 1);
        var setups = Directory.EnumerateFiles(Path.Combine(Repo(), "src", "backend", "Hasm.Api"), "*Setup.cs", SearchOption.AllDirectories).Where(f => File.ReadAllText(f).Contains("OfflineDraft")).ToList();
        Assert.Single(setups);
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
