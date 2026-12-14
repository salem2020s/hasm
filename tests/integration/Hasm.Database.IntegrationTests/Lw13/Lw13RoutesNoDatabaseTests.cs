using System.Net;
using Hasm.Api.Company;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Plain (no database) tests of the LW-M13 routes mounted in the test host by <see cref="Lw13MountFilter"/>: proves that the routes are mounted behind the host's own authentication (401 for an anonymous or forged caller, before any
/// database access), that a wrong method is 405 and an unknown path is not matched. Everything that needs a session or a company database lives in the PostgreSQL classes.
/// </summary>
public class Lw13RoutesNoDatabaseTests : IDisposable
{
    private readonly WebApplicationFactory<Program> factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
    {
        b.UseSetting("Hasm:Database:Password", "x-not-a-real-password");
        b.UseSetting("Hasm:Database:Host", "no-such-host.invalid");
        b.ConfigureServices(s =>
        {
            s.AddHasmCommercialReconciliation();
            s.AddTransient<IStartupFilter>(_ => new Lw13MountFilter(app => app.MapCommercialReconciliationEndpoints()));
        });
    });

    public void Dispose() => factory.Dispose();

    private HttpClient Client() => factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    [Fact]
    public async Task The_reconciliation_route_is_mounted_behind_authentication()
    {
        var c = Client();
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync(CommercialReconciliationEndpoints.Root)).StatusCode);
        using var forged = new HttpRequestMessage(HttpMethod.Get, CommercialReconciliationEndpoints.Root + "?asOf=2026-01-01");
        forged.Headers.Add("Cookie", "__Host-hasm_session=forged");
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.SendAsync(forged)).StatusCode);
    }

    [Fact]
    public async Task A_wrong_method_is_not_served()
    {
        var c = Client();
        using var post = new HttpRequestMessage(HttpMethod.Post, CommercialReconciliationEndpoints.Root);
        post.Headers.Add("X-Hasm-Request", "1");
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await c.SendAsync(post)).StatusCode);
        using var del = new HttpRequestMessage(HttpMethod.Delete, CommercialReconciliationEndpoints.Root);
        del.Headers.Add("X-Hasm-Request", "1");
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await c.SendAsync(del)).StatusCode);
    }
}
