using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Hasm.Api.Tests;

// QA-06 (D-279): the CORS allow-list is exactly what is configured; the Windows desktop (Tauri 2, useHttpsScheme not set) origin is http://tauri.localhost.
public class CorsOriginTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>, IDisposable
{
    private const string Tauri = "http://tauri.localhost";

    private readonly List<IDisposable> _disposables = [];

    public void Dispose() { foreach (var d in _disposables) d.Dispose(); }

    private WebApplicationFactory<Program> Host(Action<IWebHostBuilder> configure)
    {
        var f = factory.WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Production");   // the packaged API runs as Production: appsettings.Development.json (dev origins) must not leak into the list
            configure(b);
        });
        _disposables.Add(f);
        return f;
    }

    private HttpClient Client(params string[] origins)
    {
        var f = Host(b => { for (var i = 0; i < origins.Length; i++) b.UseSetting($"Cors:AllowedOrigins:{i}", origins[i]); });
        var c = f.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        _disposables.Add(c);
        return c;
    }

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

    [Fact]
    public async Task Allowed_origin_exposes_exactly_Retry_After_and_ETag_to_scripts()
    {
        // NC-S5/S6 polling reads the ETag of /me/inbox/summary cross-origin (Tauri, split-origin Web). Only these two non-sensitive headers are exposed; credentials and the origin allow-list are unchanged.
        var get = new HttpRequestMessage(HttpMethod.Get, "/api/v1/health");
        get.Headers.Add("Origin", Tauri);
        var response = await Client(Tauri).SendAsync(get);
        var exposed = string.Join(",", response.Headers.GetValues("Access-Control-Expose-Headers")).Split(',', StringSplitOptions.TrimEntries).Order(StringComparer.OrdinalIgnoreCase).ToArray();
        Assert.Equal(new[] { "ETag", "Retry-After" }, exposed);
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
    [InlineData("http://user@tauri.localhost")]
    [InlineData("http://tauri.localhost?x=1")]
    [InlineData("http://tauri.localhost#f")]
    [InlineData(" http://tauri.localhost")]
    [InlineData("http://tauri.localhost ")]
    [InlineData("http://tauri.localhost:80")]
    [InlineData("https://tauri.localhost:443")]
    [InlineData("http://tauri.localhost.")]
    [InlineData("HTTP://Tauri.Localhost")]
    public void Wildcards_and_malformed_origins_stop_the_process_at_startup(string origin)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Client(origin));
        Assert.Contains("Cors:AllowedOrigins", ex.Message);
    }

    [Fact]
    public void A_single_comma_separated_value_fails_loudly_instead_of_binding_empty()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            Host(b => b.UseSetting("Cors:AllowedOrigins", "http://tauri.localhost,https://app.example")).CreateClient());
        Assert.Contains("comma-separated", ex.Message);
    }

    [Fact]
    public async Task Exact_origins_with_non_default_ports_are_accepted()
    {
        var client = Client("http://localhost:5173", "https://app.example:8443");
        var response = await client.SendAsync(Preflight("https://app.example:8443"));
        Assert.Equal("https://app.example:8443", Assert.Single(response.Headers.GetValues("Access-Control-Allow-Origin")));
    }
}
