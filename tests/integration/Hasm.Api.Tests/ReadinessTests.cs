using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Hasm.Api.Tests;

/// <summary>
/// QA-05: liveness (/health) stays "healthy" while the system database is unreachable, but readiness (/health/ready) says database_unavailable and login answers a stable, safe 503
/// service_unavailable with Retry-After. The database is a loopback port that nothing listens on (the owner's 55432 case); no PostgreSQL is needed.
/// </summary>
public class ReadinessTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    private const string Secret = "Zx9-very-secret-pw";

    private static int ClosedPort()
    {
        var l = new TcpListener(System.Net.IPAddress.Loopback, 0);
        l.Start();
        var port = ((System.Net.IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }

    private HttpClient Client(int port) => factory.WithWebHostBuilder(b =>
    {
        b.UseSetting("Hasm:Database:Host", "127.0.0.1");
        b.UseSetting("Hasm:Database:Port", port.ToString());
        b.UseSetting("Hasm:Database:SystemDatabaseName", "d00112233445566778899aabbccddeeff");
        b.UseSetting("Hasm:Database:Username", "hasm_runtime_test");
        b.UseSetting("Hasm:Database:Password", Secret);
        b.UseSetting("Hasm:Database:AllowInsecureTransport", "true");
        b.UseSetting("Hasm:Database:SslMode", "Disable");
    }).CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    private static string All(HttpResponseMessage r, string body) => body + string.Join(";", r.Headers.Select(h => $"{h.Key}={string.Join(",", h.Value)}"));

    [Fact]
    public async Task With_the_database_unreachable_health_is_healthy_readiness_is_unavailable_and_login_is_a_safe_503()
    {
        var port = ClosedPort();
        var client = Client(port);

        var health = await client.GetAsync("/api/v1/health");
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        Assert.Equal("healthy", (await health.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());

        var ready = await client.GetAsync("/api/v1/health/ready");
        var readyBody = await ready.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.ServiceUnavailable, ready.StatusCode);
        Assert.Equal("database_unavailable", JsonDocument.Parse(readyBody).RootElement.GetProperty("status").GetString());
        Assert.True(ready.Headers.Contains("Retry-After"));
        Assert.Equal(["service", "status"], JsonDocument.Parse(readyBody).RootElement.EnumerateObject().Select(p => p.Name).Order().ToArray());

        using var login = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login") { Content = JsonContent.Create(new { login = "alice", password = "Whatever-Password-1" }) };
        login.Headers.Add("X-Hasm-Request", "1");
        var response = await client.SendAsync(login);
        var loginBody = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("service_unavailable", JsonDocument.Parse(loginBody).RootElement.GetProperty("error").GetString());
        Assert.True(response.Headers.Contains("Retry-After"));

        foreach (var text in new[] { All(ready, readyBody), All(response, loginBody) })
        {
            Assert.DoesNotContain(Secret, text);
            Assert.DoesNotContain("127.0.0.1", text);
            Assert.DoesNotContain(port.ToString(), text);
            Assert.DoesNotContain("hasm_runtime_test", text);
            Assert.DoesNotContain("Npgsql", text);
            Assert.DoesNotContain("Exception", text);
            Assert.DoesNotContain("d00112233445566778899aabbccddeeff", text);
        }
    }

    [Fact]
    public async Task Without_database_configuration_readiness_is_unavailable_without_leaking_the_setting_names()
    {
        var response = await factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") }).GetAsync("/api/v1/health/ready");
        var text = All(response, await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Contains("database_unavailable", text);
        Assert.DoesNotContain("Hasm:Database", text);
    }
}
