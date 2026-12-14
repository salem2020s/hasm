using Microsoft.AspNetCore.Mvc.Testing;

namespace Hasm.Api.Tests;

/// <summary>Per-user preferences (P1 backend, D-297): every response of <c>/api/v1/me</c> is <c>Cache-Control: no-store</c> (filters may hold short search terms), whatever the answer. No database needed.</summary>
public class PreferenceNoStoreTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    [Theory]
    [InlineData("GET", "/api/v1/me/preferences")]
    [InlineData("GET", "/api/v1/me/preferences/language")]
    [InlineData("PUT", "/api/v1/me/preferences/language")]
    [InlineData("DELETE", "/api/v1/me/preferences?global=true")]
    [InlineData("GET", "/api/v1/me/security-notices")]
    [InlineData("GET", "/api/v1/me/security-notices/unread-count")]
    [InlineData("GET", "/api/v1/me/notes")]
    [InlineData("POST", "/api/v1/me/notes")]
    [InlineData("PUT", "/api/v1/me/notes/00000000-0000-0000-0000-000000000001")]
    public async Task Responses_are_never_cacheable(string method, string path)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var request = new HttpRequestMessage(new HttpMethod(method), path);
        request.Headers.Add("X-Hasm-Request", "1");
        var response = await client.SendAsync(request);
        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
    }
}
