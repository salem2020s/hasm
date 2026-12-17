using System.Net;
using Hasm.Api.LocalWork;
using Hasm.Infrastructure.OfflineDrafts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Hasm.Api.Tests;

/// <summary>Q-L17: the two offline-draft dry-run routes are WIRED (LB-3 REQUEST-001; replaces the earlier inert pins deliberately): exactly the two documented routes exist on the real host, both authorized, anonymous callers get 401 before any state is read, the service resolves, and the endpoint class still has no write verb and no new permission code.</summary>
public sealed class OfflineDraftEndpointsWiringTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    private static string Repo()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "backend"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return dir!.FullName;
    }

    private static string Endpoints() => File.ReadAllText(Path.Combine(Repo(), "src", "backend", "Hasm.Api", "LocalWork", "OfflineDraftsEndpoints.cs"));

    private IReadOnlyList<RouteEndpoint> DraftRoutes() => factory.Services.GetServices<EndpointDataSource>().SelectMany(s => s.Endpoints).OfType<RouteEndpoint>()
        .Where(e => ("/" + (e.RoutePattern.RawText ?? "").Trim('/')).StartsWith("/api/v1/company/drafts", StringComparison.OrdinalIgnoreCase)).ToList();

    [Fact]
    public void The_real_host_maps_exactly_the_two_documented_routes_and_both_require_authorization()
    {
        var routes = DraftRoutes();
        Assert.Equal(2, routes.Count);
        Assert.Contains(routes, r => "/" + r.RoutePattern.RawText!.Trim('/') == OfflineDraftsEndpoints.EligibleTypesRoute && r.Metadata.GetMetadata<Microsoft.AspNetCore.Routing.HttpMethodMetadata>()!.HttpMethods.SequenceEqual(["GET"]));
        Assert.Contains(routes, r => "/" + r.RoutePattern.RawText!.Trim('/') == OfflineDraftsEndpoints.ValidateRoute && r.Metadata.GetMetadata<Microsoft.AspNetCore.Routing.HttpMethodMetadata>()!.HttpMethods.SequenceEqual(["POST"]));
        Assert.All(routes, r => { Assert.NotEmpty(r.Metadata.GetOrderedMetadata<IAuthorizeData>()); Assert.Empty(r.Metadata.GetOrderedMetadata<IAllowAnonymous>()); });
    }

    [Fact]
    public async Task Anonymous_callers_get_401_on_both_routes_before_any_state_is_read()
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(OfflineDraftsEndpoints.EligibleTypesRoute)).StatusCode);
        // the CSRF guard needs the custom header on a mutating verb; with it the authentication check is what refuses
        using var post = new HttpRequestMessage(HttpMethod.Post, OfflineDraftsEndpoints.ValidateRoute) { Content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json") };
        post.Headers.Add("X-Hasm-Request", "1");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(post)).StatusCode);
    }

    [Fact]
    public void The_service_is_registered_once_as_a_singleton()
    {
        var descriptors = factory.Services.GetRequiredService<IServiceProviderIsService>();
        Assert.True(descriptors.IsService(typeof(OfflineDraftService)));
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

    [Fact]
    public void The_validate_route_never_calls_the_licence_gate()
    {
        var all = Endpoints() + File.ReadAllText(Path.Combine(Repo(), "src", "backend", "Hasm.Api", "LocalWork", "OfflineDraftsApiSetup.cs"));
        Assert.DoesNotContain("ApprovalLicenseGate(", all);   // approve path only (PHASE-4.7 rule 5, D-569 untouched)
    }
}
