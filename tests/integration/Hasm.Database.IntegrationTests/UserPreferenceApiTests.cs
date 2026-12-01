using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Hasm.Infrastructure.Identity;
using Hasm.Infrastructure.Security;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Per-user preferences through the REAL API graph (P1 backend, D-297): <c>/api/v1/me/preferences</c> for a bearer (desktop) and a cookie (web) session, the user taken only from the session, revisions as ETag and
/// If-Match, validation answers, company access, body limit and persistence across sign-out and a new login. Against a real disposable PostgreSQL system database.
/// </summary>
public class UserPreferenceApiTests : AccessTestBase
{
    private WebApplicationFactory<Program>? factory;
    private HttpClient client = null!;
    private readonly InMemoryKekRing ring = new("k1", TestIdentityKeys.Master);
    private IdentityKeys? sessionKeys;
    protected override IdentityKeys SessionKeys => sessionKeys ??= new IdentityKeys(ring);
    private const string Path = "/api/v1/me/preferences";

    private async Task StartApi()
    {
        await StartAccess();
        factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Production");
            b.UseSetting("Hasm:Database:Host", Options.Host);
            b.UseSetting("Hasm:Database:Port", Options.Port.ToString());
            b.UseSetting("Hasm:Database:SystemDatabaseName", Options.SystemDatabaseName);
            b.UseSetting("Hasm:Database:Username", Options.Username);
            b.UseSetting("Hasm:Database:Password", Options.Password);
            b.UseSetting("Hasm:Database:AdminUsername", Options.AdminUsername);
            b.UseSetting("Hasm:Database:AdminPassword", Options.AdminPassword);
            b.UseSetting("Hasm:Database:SslMode", Options.SslMode.ToString());
            b.UseSetting("Hasm:Database:AllowInsecureTransport", "true");       // disposable loopback test server only
            b.UseSetting("Hasm:Auth:Pbkdf2Iterations", "100000");
            b.ConfigureServices(s =>
            {
                s.AddSingleton<TimeProvider>(Clock);
                s.AddSingleton(_ => Audit);
                s.AddSingleton<KekRing>(ring);
            });
        });
        client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = false, AllowAutoRedirect = false });
    }

    public override async Task DisposeAsync()
    {
        factory?.Dispose();
        await base.DisposeAsync();
    }

    private sealed record Reply(HttpStatusCode Status, string Body, string? ETag)
    {
        public JsonElement Json => JsonDocument.Parse(Body).RootElement;
        public string Error => Json.GetProperty("error").GetString()!;
    }

    private async Task<Reply> SendAsync(HttpMethod method, string path, string? token, string? json = null, string? ifMatch = null, string? cookie = null, bool csrf = true)
    {
        using var request = new HttpRequestMessage(method, path);
        if (json is not null) request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        if (csrf) request.Headers.Add("X-Hasm-Request", "1");
        if (token is not null) request.Headers.Add("Authorization", "Bearer " + token);
        if (cookie is not null) request.Headers.Add("Cookie", cookie);
        if (ifMatch is not null) request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        using var response = await client.SendAsync(request);
        return new Reply(response.StatusCode, await response.Content.ReadAsStringAsync(), response.Headers.ETag?.Tag);
    }

    private async Task<string> Login(UserRecord user)
    {
        var r = await SendAsync(HttpMethod.Post, "/api/v1/auth/login", null, JsonSerializer.Serialize(new { login = user.Login, password = Pw, client = "desktop" }));
        Assert.Equal(HttpStatusCode.OK, r.Status);
        return r.Json.GetProperty("token").GetString()!;
    }

    private async Task<string> WebLogin(UserRecord user)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login") { Content = JsonContent.Create(new { login = user.Login, password = Pw, client = "web" }) };
        request.Headers.Add("X-Hasm-Request", "1");
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return response.Headers.GetValues("Set-Cookie").Single().Split(';')[0];
    }

    [PostgresFact]
    public async Task Every_route_refuses_an_anonymous_caller()
    {
        await StartApi();
        foreach (var (method, path) in new[] { (HttpMethod.Get, Path), (HttpMethod.Delete, Path + "?global=true"), (HttpMethod.Get, Path + "/language"), (HttpMethod.Put, Path + "/language"), (HttpMethod.Delete, Path + "/language") })
            Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(method, path, null, method == HttpMethod.Put ? """{"value":"ar"}""" : null, "\"0\"")).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Get, Path, "not-a-token")).Status);
    }

    [PostgresFact]
    public async Task A_bearer_client_creates_reads_replaces_lists_and_deletes_with_revisions()
    {
        await StartApi();
        var token = await Login(await NewPerson());
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Get, Path + "/language", token)).Status);
        var created = await SendAsync(HttpMethod.Put, Path + "/language", token, """{"value":"ar"}""", "\"0\"");
        Assert.Equal(HttpStatusCode.OK, created.Status);
        Assert.Equal("\"1\"", created.ETag);
        Assert.Equal(("language", "ar", 1), (created.Json.GetProperty("key").GetString(), created.Json.GetProperty("value").GetString(), created.Json.GetProperty("revision").GetInt32()));
        Assert.Equal(JsonValueKind.Null, created.Json.GetProperty("screen").ValueKind);
        var read = await SendAsync(HttpMethod.Get, Path + "/language", token);
        Assert.Equal(("\"1\"", "ar"), (read.ETag, read.Json.GetProperty("value").GetString()));
        var replaced = await SendAsync(HttpMethod.Put, Path + "/language", token, """{"value":"en"}""", read.ETag);
        Assert.Equal("\"2\"", replaced.ETag);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Put, Path + "/columns?screen=items.list", token, """{"value":{"visible":["code"]}}""", "0")).Status);   // an unquoted number is accepted too
        var list = await SendAsync(HttpMethod.Get, Path, token);
        Assert.Equal(["columns", "language"], list.Json.GetProperty("preferences").EnumerateArray().Select(p => p.GetProperty("key").GetString()));
        Assert.Equal("items.list", list.Json.GetProperty("preferences")[0].GetProperty("screen").GetString());
        Assert.Single((await SendAsync(HttpMethod.Get, Path + "?global=true", token)).Json.GetProperty("preferences").EnumerateArray());
        Assert.Single((await SendAsync(HttpMethod.Get, Path + "?screen=items.list", token)).Json.GetProperty("preferences").EnumerateArray());
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Delete, Path + "/language", token, null, replaced.ETag)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Delete, Path + "/language", token, null, replaced.ETag)).Status);
        var reset = await SendAsync(HttpMethod.Delete, Path + "?screen=items.list", token);
        Assert.Equal(1, reset.Json.GetProperty("deleted").GetInt32());
        Assert.Empty((await SendAsync(HttpMethod.Get, Path, token)).Json.GetProperty("preferences").EnumerateArray());
    }

    [PostgresFact]
    public async Task A_cookie_session_works_the_same_and_the_csrf_header_is_required_for_changes()
    {
        await StartApi();
        var user = await NewPerson();
        var cookie = await WebLogin(user);
        var put = await SendAsync(HttpMethod.Put, Path + "/focusMode", null, """{"value":true}""", "\"0\"", cookie);
        Assert.Equal(HttpStatusCode.OK, put.Status);
        var noCsrf = await SendAsync(HttpMethod.Put, Path + "/focusMode", null, """{"value":false}""", "\"1\"", cookie, csrf: false);
        Assert.True(noCsrf.Status is HttpStatusCode.BadRequest or HttpStatusCode.Forbidden, noCsrf.Status.ToString());
        var bearer = await Login(user);                                                                              // the same user on another client sees the same state
        Assert.True((await SendAsync(HttpMethod.Get, Path + "/focusMode", bearer)).Json.GetProperty("value").GetBoolean());
        Assert.True((await SendAsync(HttpMethod.Get, Path + "/focusMode", null, null, null, cookie)).Json.GetProperty("value").GetBoolean());
    }

    [PostgresFact]
    public async Task Preferences_survive_sign_out_and_a_new_login_and_belong_to_the_session_user_only()
    {
        await StartApi();
        var a = await NewPerson("alice");
        var b = await NewPerson("bobby");
        var tokenA = await Login(a);
        var tokenB = await Login(b);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Put, Path + "/language", tokenA, """{"value":"ar"}""", "\"0\"")).Status);
        Assert.True((int)(await SendAsync(HttpMethod.Post, "/api/v1/auth/logout", tokenA)).Status < 300);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Get, Path + "/language", tokenA)).Status);
        var again = await Login(a);
        Assert.Equal("ar", (await SendAsync(HttpMethod.Get, Path + "/language", again)).Json.GetProperty("value").GetString());
        // B sees nothing of A; naming A in every place a client could (query, body, headers) is refused or ignored
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Get, Path + "/language", tokenB)).Status);
        Assert.Equal("invalid_scope", (await SendAsync(HttpMethod.Get, Path + $"?userId={a.Id}", tokenB)).Error);
        var spoof = await SendAsync(HttpMethod.Put, Path + "/language", tokenB, JsonSerializer.Serialize(new { value = "en", userId = a.Id }), "\"0\"");
        Assert.Equal(HttpStatusCode.OK, spoof.Status);
        Assert.Equal("ar", (await SendAsync(HttpMethod.Get, Path + "/language", again)).Json.GetProperty("value").GetString());   // A's row is untouched
        Assert.Equal("en", (await SendAsync(HttpMethod.Get, Path + "/language", tokenB)).Json.GetProperty("value").GetString());
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Delete, Path + "/language", tokenB, null, "\"1\"")).Status);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, Path + "/language", again)).Status);
    }

    [PostgresFact]
    public async Task Concurrency_validation_and_limits_are_answered_with_stable_codes()
    {
        await StartApi();
        var token = await Login(await NewPerson());
        var missing = await SendAsync(HttpMethod.Put, Path + "/language", token, """{"value":"ar"}""");
        Assert.Equal((HttpStatusCode)428, missing.Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Put, Path + "/language", token, """{"value":"ar"}""", "abc")).Status);
        Assert.Equal("invalid_if_match", (await SendAsync(HttpMethod.Put, Path + "/language", token, """{"value":"ar"}""", "abc")).Error);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Put, Path + "/language", token, """{"value":"ar"}""", "\"0\"")).Status);
        var stale = await SendAsync(HttpMethod.Put, Path + "/language", token, """{"value":"en"}""", "\"0\"");
        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.Status);
        Assert.Equal((("revision_conflict"), 1), (stale.Error, stale.Json.GetProperty("currentRevision").GetInt32()));
        Assert.Equal((HttpStatusCode)428, (await SendAsync(HttpMethod.Delete, Path + "/language", token)).Status);
        Assert.Equal("unknown_key", (await SendAsync(HttpMethod.Put, Path + "/nope", token, """{"value":1}""", "\"0\"")).Error);
        Assert.Equal("unknown_key", (await SendAsync(HttpMethod.Get, Path + "/nope", token)).Error);
        Assert.Equal("invalid_value", (await SendAsync(HttpMethod.Put, Path + "/language", token, """{"value":"fr"}""", "\"1\"")).Error);
        Assert.Equal("invalid_value", (await SendAsync(HttpMethod.Put, Path + "/language", token, """{}""", "\"1\"")).Error);
        Assert.Equal("value_too_large", (await SendAsync(HttpMethod.Put, Path + "/language", token, """{"value":"aaaaaaaaaaaaaaaaaaaaaaaaaaaa"}""", "\"1\"")).Error);
        Assert.Equal("invalid_scope", (await SendAsync(HttpMethod.Put, Path + "/language?screen=items.list", token, """{"value":"ar"}""", "\"1\"")).Error);
        Assert.Equal("invalid_scope", (await SendAsync(HttpMethod.Put, Path + "/columns", token, """{"value":{}}""", "\"0\"")).Error);
        Assert.Equal("invalid_scope", (await SendAsync(HttpMethod.Get, Path + "?companyId=not-a-guid", token)).Error);
        Assert.Equal("invalid_scope", (await SendAsync(HttpMethod.Delete, Path, token)).Error);                       // a reset needs a scope
        Assert.Equal("invalid_scope", (await SendAsync(HttpMethod.Get, Path + "/language?global=true", token)).Error);
        var big = JsonSerializer.Serialize(new { value = new string('x', 30000) });
        var tooBig = await SendAsync(HttpMethod.Put, Path + "/language", token, big, "\"1\"");   // the 20 KiB request limit is enforced by Kestrel (413; checked by RequestSizeLimitTests and the real-Kestrel suites); the in-process host answers with the service's own refusal
        Assert.True(tooBig.Status == HttpStatusCode.RequestEntityTooLarge || (tooBig.Status == HttpStatusCode.BadRequest && tooBig.Error == "value_too_large"), tooBig.Status + tooBig.Body);
        Assert.Equal("ar", (await SendAsync(HttpMethod.Get, Path + "/language", token)).Json.GetProperty("value").GetString());   // nothing of the refused requests was stored
    }

    [PostgresFact]
    public async Task A_company_scoped_preference_needs_membership_through_the_api()
    {
        await StartApi();
        var company = await NewCompany();
        var admin = await NewAdmin(company);
        var member = await NewMember(company, admin);
        var outsider = await NewPerson("outsider");
        var memberToken = await Login(member);
        var outsiderToken = await Login(outsider);
        var url = Path + $"/favorites?companyId={company}";
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Put, url, memberToken, """{"value":{"items":[{"kind":"item","id":"7"}]}}""", "\"0\"")).Status);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, url, memberToken)).Status);
        foreach (var (m, p, body) in new[] { (HttpMethod.Get, url, null), (HttpMethod.Put, url, """{"value":{"items":[]}}"""), (HttpMethod.Delete, url, null), (HttpMethod.Get, Path + $"?companyId={company}", null), (HttpMethod.Delete, Path + $"?companyId={company}", null) })
        {
            var r = await SendAsync(m, p, outsiderToken, body, "\"1\"");
            Assert.Equal(HttpStatusCode.Forbidden, r.Status);
            Assert.Equal("forbidden", r.Error);
        }
        Assert.Equal(1, (await SendAsync(HttpMethod.Get, Path + $"?companyId={company}", memberToken)).Json.GetProperty("preferences").GetArrayLength());
    }
}
