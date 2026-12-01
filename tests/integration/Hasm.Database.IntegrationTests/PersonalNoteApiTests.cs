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
/// Personal notes through the REAL API graph (W2-S8, D-306): <c>/api/v1/me/notes</c> for a bearer (desktop) and a cookie (web) session, the owner taken only from the session, privacy between users (also from a company administrator),
/// revisions as ETag and If-Match, validation answers, company membership, request size and persistence across sign-out and a new login. Against a real disposable PostgreSQL system database.
/// </summary>
public class PersonalNoteApiTests : AccessTestBase
{
    private WebApplicationFactory<Program>? factory;
    private HttpClient client = null!;
    private readonly InMemoryKekRing ring = new("k1", TestIdentityKeys.Master);
    private IdentityKeys? sessionKeys;
    protected override IdentityKeys SessionKeys => sessionKeys ??= new IdentityKeys(ring);
    private const string Path = "/api/v1/me/notes";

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

    private sealed record Reply(HttpStatusCode Status, string Body, string? ETag, string? CacheControl)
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
        return new Reply(response.StatusCode, await response.Content.ReadAsStringAsync(), response.Headers.ETag?.Tag, response.Headers.CacheControl?.ToString());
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
        var id = Guid.NewGuid();
        foreach (var (method, path) in new[] { (HttpMethod.Get, Path), (HttpMethod.Post, Path), (HttpMethod.Get, $"{Path}/{id}"), (HttpMethod.Put, $"{Path}/{id}"), (HttpMethod.Delete, $"{Path}/{id}") })
            Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(method, path, null, method == HttpMethod.Get || method == HttpMethod.Delete ? null : """{"title":"t","body":"b"}""", "\"0\"")).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Get, Path, "not-a-token")).Status);
    }

    [PostgresFact]
    public async Task A_bearer_client_creates_reads_changes_lists_and_deletes_with_revisions()
    {
        await StartApi();
        var token = await Login(await NewPerson());
        var created = await SendAsync(HttpMethod.Post, Path, token, """{"title":"  Ideas ","body":"line one\nسطر"}""");
        Assert.Equal(HttpStatusCode.Created, created.Status);
        Assert.Equal("\"1\"", created.ETag);
        var id = created.Json.GetProperty("id").GetGuid();
        Assert.Equal(("Ideas", "line one\nسطر", 1), (created.Json.GetProperty("title").GetString(), created.Json.GetProperty("body").GetString(), created.Json.GetProperty("revision").GetInt32()));
        Assert.Equal(JsonValueKind.Null, created.Json.GetProperty("companyId").ValueKind);
        var read = await SendAsync(HttpMethod.Get, $"{Path}/{id}", token);
        Assert.Equal(("\"1\"", "Ideas"), (read.ETag, read.Json.GetProperty("title").GetString()));
        var changed = await SendAsync(HttpMethod.Put, $"{Path}/{id}", token, """{"title":"Ideas 2","body":""}""", read.ETag);
        Assert.Equal(("\"2\"", ""), (changed.ETag, changed.Json.GetProperty("body").GetString()));
        var list = await SendAsync(HttpMethod.Get, Path, token);
        var item = Assert.Single(list.Json.GetProperty("notes").EnumerateArray());
        Assert.Equal(("Ideas 2", 0, 2), (item.GetProperty("title").GetString(), item.GetProperty("bodyLength").GetInt32(), item.GetProperty("revision").GetInt32()));
        Assert.False(item.TryGetProperty("body", out _));                                                           // the list never carries the text
        Assert.Single((await SendAsync(HttpMethod.Get, Path + "?global=true", token)).Json.GetProperty("notes").EnumerateArray());
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Delete, $"{Path}/{id}", token, null, changed.ETag)).Status);
        Assert.Equal("note_not_found", (await SendAsync(HttpMethod.Delete, $"{Path}/{id}", token, null, changed.ETag)).Error);
        Assert.Empty((await SendAsync(HttpMethod.Get, Path, token)).Json.GetProperty("notes").EnumerateArray());
    }

    [PostgresFact]
    public async Task A_cookie_session_works_the_same_and_the_csrf_header_is_required_for_changes()
    {
        await StartApi();
        var user = await NewPerson();
        var cookie = await WebLogin(user);
        var post = await SendAsync(HttpMethod.Post, Path, null, """{"title":"Web note","body":"b"}""", null, cookie);
        Assert.Equal(HttpStatusCode.Created, post.Status);
        var noCsrf = await SendAsync(HttpMethod.Post, Path, null, """{"title":"No csrf","body":"b"}""", null, cookie, csrf: false);
        Assert.True(noCsrf.Status is HttpStatusCode.BadRequest or HttpStatusCode.Forbidden, noCsrf.Status.ToString());
        var bearer = await Login(user);                                                                              // the same user on another client sees the same notes
        Assert.Equal("Web note", (await SendAsync(HttpMethod.Get, $"{Path}/{post.Json.GetProperty("id").GetGuid()}", bearer)).Json.GetProperty("title").GetString());
        Assert.Single((await SendAsync(HttpMethod.Get, Path, null, null, null, cookie)).Json.GetProperty("notes").EnumerateArray());
    }

    [PostgresFact]
    public async Task Notes_are_private_to_their_owner_survive_sign_out_and_are_never_cached()
    {
        await StartApi();
        var company = await NewCompany();
        var admin = await NewAdmin(company);                                                                         // a company administrator is an ordinary user here
        var a = await NewMember(company, admin, "alice");
        var tokenA = await Login(a);
        var tokenAdmin = await Login(admin);
        var note = await SendAsync(HttpMethod.Post, Path, tokenA, JsonSerializer.Serialize(new { title = "Private", body = "alice only", companyId = company }));
        Assert.Equal(HttpStatusCode.Created, note.Status);
        Assert.Equal("no-store", note.CacheControl);
        var id = note.Json.GetProperty("id").GetGuid();
        Assert.True((int)(await SendAsync(HttpMethod.Post, "/api/v1/auth/logout", tokenA)).Status < 300);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Get, Path, tokenA)).Status);
        var again = await Login(a);
        Assert.Equal("alice only", (await SendAsync(HttpMethod.Get, $"{Path}/{id}", again)).Json.GetProperty("body").GetString());
        // the administrator sees nothing, can change nothing; naming Alice anywhere is refused or ignored
        Assert.Empty((await SendAsync(HttpMethod.Get, Path, tokenAdmin)).Json.GetProperty("notes").EnumerateArray());
        Assert.Empty((await SendAsync(HttpMethod.Get, Path + $"?companyId={company}", tokenAdmin)).Json.GetProperty("notes").EnumerateArray());
        Assert.Equal("invalid_scope", (await SendAsync(HttpMethod.Get, Path + $"?userId={a.Id}", tokenAdmin)).Error);
        foreach (var (m, body) in new[] { (HttpMethod.Get, (string?)null), (HttpMethod.Put, """{"title":"hijack","body":"x"}"""), (HttpMethod.Delete, null) })
        {
            var r = await SendAsync(m, $"{Path}/{id}", tokenAdmin, body, "\"1\"");
            Assert.Equal((HttpStatusCode.NotFound, "note_not_found"), (r.Status, r.Error));
            Assert.DoesNotContain("alice only", r.Body);
        }
        var spoof = await SendAsync(HttpMethod.Post, Path, tokenAdmin, JsonSerializer.Serialize(new { title = "Admin note", body = "b", userId = a.Id }));
        Assert.Equal(HttpStatusCode.Created, spoof.Status);                                                          // the extra field is ignored: the note is the administrator's own
        Assert.Single((await SendAsync(HttpMethod.Get, Path, again)).Json.GetProperty("notes").EnumerateArray());
        Assert.Equal("alice only", (await SendAsync(HttpMethod.Get, $"{Path}/{id}", again)).Json.GetProperty("body").GetString());
    }

    [PostgresFact]
    public async Task Concurrency_and_validation_are_answered_with_stable_codes()
    {
        await StartApi();
        var token = await Login(await NewPerson());
        var id = (await SendAsync(HttpMethod.Post, Path, token, """{"title":"t","body":"b"}""")).Json.GetProperty("id").GetGuid();
        var url = $"{Path}/{id}";
        Assert.Equal((HttpStatusCode)428, (await SendAsync(HttpMethod.Put, url, token, """{"title":"t2","body":"b"}""")).Status);
        Assert.Equal("invalid_if_match", (await SendAsync(HttpMethod.Put, url, token, """{"title":"t2","body":"b"}""", "abc")).Error);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Put, url, token, """{"title":"t2","body":"b"}""", "\"1\"")).Status);
        var stale = await SendAsync(HttpMethod.Put, url, token, """{"title":"t3","body":"b"}""", "\"1\"");
        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.Status);
        Assert.Equal(("revision_conflict", 2), (stale.Error, stale.Json.GetProperty("currentRevision").GetInt32()));
        Assert.Equal((HttpStatusCode)428, (await SendAsync(HttpMethod.Delete, url, token)).Status);
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await SendAsync(HttpMethod.Delete, url, token, null, "\"1\"")).Status);
        Assert.Equal("title_required", (await SendAsync(HttpMethod.Post, Path, token, """{"title":" ","body":"b"}""")).Error);
        Assert.Equal("title_required", (await SendAsync(HttpMethod.Post, Path, token, """{"body":"b"}""")).Error);
        Assert.Equal("invalid_body", (await SendAsync(HttpMethod.Post, Path, token, """{"title":"t"}""")).Error);
        Assert.Equal("title_too_long", (await SendAsync(HttpMethod.Post, Path, token, JsonSerializer.Serialize(new { title = new string('t', 201), body = "b" }))).Error);
        Assert.Equal("body_too_long", (await SendAsync(HttpMethod.Post, Path, token, JsonSerializer.Serialize(new { title = "t", body = new string('b', 15001) }))).Error);
        Assert.Equal("invalid_text", (await SendAsync(HttpMethod.Post, Path, token, """{"title":"t","body":"a\u202Eb"}""")).Error);
        Assert.Equal("invalid_scope", (await SendAsync(HttpMethod.Get, Path + "?companyId=not-a-guid", token)).Error);
        Assert.Equal("invalid_scope", (await SendAsync(HttpMethod.Post, Path, token, JsonSerializer.Serialize(new { title = "t", body = "b", companyId = Guid.Empty }))).Error);
        Assert.Equal("forbidden", (await SendAsync(HttpMethod.Post, Path, token, JsonSerializer.Serialize(new { title = "t", body = "b", companyId = Guid.NewGuid() }))).Error);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Get, Path + "/not-a-guid", token)).Status);
        Assert.Single((await SendAsync(HttpMethod.Get, Path, token)).Json.GetProperty("notes").EnumerateArray());   // nothing of the refused requests was stored
    }

    [PostgresFact]
    public async Task A_note_of_a_company_the_caller_has_left_answers_exactly_like_an_unknown_id()
    {
        await StartApi();
        var company = await NewCompany();
        var admin = await NewAdmin(company);
        var member = await NewMember(company, admin);
        var token = await Login(member);
        var id = (await SendAsync(HttpMethod.Post, Path, token, JsonSerializer.Serialize(new { title = "t", body = "b", companyId = company }))).Json.GetProperty("id").GetGuid();
        await Exec($"UPDATE {Hasm.Infrastructure.SystemDatabase.SystemSchema.UserCompanyAccess.Table} SET {Hasm.Infrastructure.SystemDatabase.SystemSchema.UserCompanyAccess.RevokedAtUtc} = now() WHERE {Hasm.Infrastructure.SystemDatabase.SystemSchema.UserCompanyAccess.UserId} = @u AND {Hasm.Infrastructure.SystemDatabase.SystemSchema.UserCompanyAccess.CompanyId} = @c", ("u", member.Id), ("c", company));
        var unknown = Guid.NewGuid();
        foreach (var (m, body) in new[] { (HttpMethod.Get, (string?)null), (HttpMethod.Put, """{"title":"x","body":"y"}"""), (HttpMethod.Delete, null) })
        {
            var left = await SendAsync(m, $"{Path}/{id}", token, body, "\"1\"");
            var none = await SendAsync(m, $"{Path}/{unknown}", token, body, "\"1\"");
            Assert.Equal((HttpStatusCode.NotFound, none.Body, null), (left.Status, left.Body, left.ETag));
            Assert.Null(none.ETag);
        }
        Assert.Empty((await SendAsync(HttpMethod.Get, Path, token)).Json.GetProperty("notes").EnumerateArray());
    }

    [PostgresFact]
    public async Task The_request_limit_is_64_KiB_and_a_maximal_multi_byte_body_is_accepted()
    {
        await StartApi();
        var token = await Login(await NewPerson());
        var maximal = JsonSerializer.Serialize(new { title = new string('t', 200), body = new string('\u20AC', 15000) }, new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        Assert.True(Encoding.UTF8.GetByteCount(maximal) < 64 * 1024);
        var ok = await SendAsync(HttpMethod.Post, Path, token, maximal);
        Assert.Equal(HttpStatusCode.Created, ok.Status);
        Assert.Equal(15000, ok.Json.GetProperty("body").GetString()!.Length);
        var tooBig = await SendAsync(HttpMethod.Post, Path, token, JsonSerializer.Serialize(new { title = "t", body = new string('x', 70 * 1024) }));
        Assert.True(tooBig.Status is HttpStatusCode.RequestEntityTooLarge or HttpStatusCode.BadRequest, tooBig.Status.ToString());   // Kestrel answers 413; the in-process test host reports the same refusal as a bad request (as for the preferences)
        Assert.Single((await SendAsync(HttpMethod.Get, Path, token)).Json.GetProperty("notes").EnumerateArray());
    }
}
