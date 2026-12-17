using System.Net;
using System.Text;
using Hasm.Api.Auth;
using Hasm.Infrastructure.CompanySelection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Hasm.Api.Tests;

/// <summary>Q-L42 (D-595 option A): the company-selection routes exist, are protected exactly as documented (installation administrator, fresh second factor on the write), answer 401 to anonymous callers before any state is read,
/// and are INERT: nothing registers <see cref="ICompanySelectionApi"/>, so nothing about licensing is active (D-569).</summary>
public sealed class CompanySelectionEndpointsTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    private const string Route = "/api/v1/admin/license/company-selection";

    private IReadOnlyList<RouteEndpoint> Routes() => factory.Services.GetServices<EndpointDataSource>().SelectMany(s => s.Endpoints).OfType<RouteEndpoint>()
        .Where(e => ("/" + (e.RoutePattern.RawText ?? "").Trim('/')).Equals(Route, StringComparison.OrdinalIgnoreCase)).ToList();

    private HttpClient Client() => factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    private static string[] Policies(RouteEndpoint e) => e.Metadata.GetOrderedMetadata<IAuthorizeData>().Select(a => a.Policy ?? "").Where(p => p.Length > 0).ToArray();
    private static string[] Verbs(RouteEndpoint e) => e.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.ToArray();

    [Fact]
    public void Exactly_a_get_and_a_put_exist_both_for_installation_administrators_and_the_write_needs_a_fresh_proof()
    {
        var routes = Routes();
        Assert.Equal(2, routes.Count);
        var get = Assert.Single(routes, r => Verbs(r).SequenceEqual(["GET"]));
        var put = Assert.Single(routes, r => Verbs(r).SequenceEqual(["PUT"]));
        Assert.All(routes, r => { Assert.Contains(AuthDefaults.AdministratorPolicy, Policies(r)); Assert.Contains(AuthDefaults.AuthenticatedPolicy, Policies(r)); Assert.Empty(r.Metadata.GetOrderedMetadata<IAllowAnonymous>()); });
        Assert.DoesNotContain(AuthDefaults.AuthenticatedFreshPolicy, Policies(get));
        Assert.Contains(AuthDefaults.AuthenticatedFreshPolicy, Policies(put));
    }

    [Fact]
    public async Task Anonymous_callers_get_401_on_both_verbs()
    {
        var c = Client();
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync(Route)).StatusCode);
        using var put = new HttpRequestMessage(HttpMethod.Put, Route) { Content = new StringContent("{\"companyIds\":[],\"confirmed\":true}", Encoding.UTF8, "application/json") };
        put.Headers.Add("X-Hasm-Request", "1"); put.Headers.Add("If-Match", "\"0\""); put.Headers.Add("Idempotency-Key", "key-00000001");
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.SendAsync(put)).StatusCode);
    }

    [Fact]
    public void Nothing_registers_the_selection_api_or_its_ports_in_the_real_host()
    {
        var probe = factory.Services.GetRequiredService<IServiceProviderIsService>();
        foreach (var t in new[] { typeof(ICompanySelectionApi), typeof(CompanySelectionService), typeof(ICompanySelectionStore), typeof(ICompanySelectionFacts), typeof(CompanySelectionSnapshotCache) })
            Assert.False(probe.IsService(t), t.Name);
    }

    [Fact]
    public void The_endpoint_file_invents_no_permission_code_and_exposes_no_other_verb()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "backend"))) dir = dir.Parent;
        var text = File.ReadAllText(Path.Combine(dir!.FullName, "src", "backend", "Hasm.Api", "Licensing", "CompanySelectionEndpoints.cs"));
        Assert.DoesNotContain("\"company.", text); Assert.DoesNotContain("\"system.", text);
        foreach (var verb in new[] { "g.MapPost(", "g.MapDelete(", "g.MapPatch(" }) Assert.DoesNotContain(verb, text);
        Assert.Contains("AuthDefaults.AdministratorPolicy", text);
    }
}
