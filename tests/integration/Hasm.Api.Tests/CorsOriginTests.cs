using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Hasm.Api.Tests;

// QA-06 (D-279): the CORS allow-list is exactly what is configured; the Windows desktop (Tauri 2, useHttpsScheme not set) origin is http://tauri.localhost.
public class CorsOriginTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    private const string Tauri = "http://tauri.localhost";

    private HttpClient Client(params string[] origins) => factory.WithWebHostBuilder(b =>
    {
        b.UseEnvironment("Production");   // the packaged API runs as Production: appsettings.Development.json (dev origins) must not leak into the list
        for (var i = 0; i < origins.Length; i++) b.UseSetting($"Cors:AllowedOrigins:{i}", origins[i]);
    }).CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

    private static HttpRequestMessage Preflight(string origin)
    {
        var r = new HttpRequestMessage(HttpMethod.Options, "/api/v1/health");
        r.Headers.Add("Origin", origin);
        r.Headers.Add("Access-Control-Request-Method", "POST");
        r.Headers.Add("Access-Control-Request-Headers", "content-type,x-hasm-client");
        return r;
    }

    [Fact]
    public async Task Configured_tauri_origin_is_allowed_and_echoed_exactly_with_credentials()
    {
        var response = await Client(Tauri).SendAsync(Preflight(Tauri));
        Assert.Equal(Tauri, Assert.Single(response.Headers.GetValues("Access-Control-Allow-Origin")));
        Assert.Equal("true", Assert.Single(response.Headers.GetValues("Access-Control-Allow-Credentials")));
    }

    [Theory]
    [InlineData("https://evil.example")]
    [InlineData("https://tauri.localhost")]      // the other Tauri scheme is NOT allowed unless configured
    [InlineData("http://tauri.localhost.evil.example")]
    [InlineData("http://tauri.localhost:8080")]
    [InlineData("null")]
    public async Task Foreign_origins_get_no_cors_headers_on_preflight_and_on_requests(string origin)
    {
        var client = Client(Tauri);
        var pre = await client.SendAsync(Preflight(origin));
        Assert.False(pre.Headers.Contains("Access-Control-Allow-Origin"));
        Assert.False(pre.Headers.Contains("Access-Control-Allow-Credentials"));
        var get = new HttpRequestMessage(HttpMethod.Get, "/api/v1/health");
        get.Headers.Add("Origin", origin);
        var response = await client.SendAsync(get);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Theory]
    [InlineData("*")]
    [InlineData("http://*.localhost")]
    [InlineData("http://tauri.localhost/")]
    [InlineData("http://tauri.localhost/path")]
    [InlineData("tauri.localhost")]
    [InlineData("ftp://tauri.localhost")]
    public void Wildcards_and_malformed_origins_stop_the_process_at_startup(string origin)
    {
        Assert.ThrowsAny<Exception>(() => Client(origin));
    }
}
