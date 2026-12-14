using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Hasm.Infrastructure.Identity;
using Hasm.Infrastructure.Security;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using SN = Hasm.Infrastructure.SystemDatabase.SystemSchema.SecurityNotice;
using SR = Hasm.Infrastructure.SystemDatabase.SystemSchema.SecurityNoticeRead;
using U = Hasm.Infrastructure.SystemDatabase.SystemSchema.User;
using AE = Hasm.Infrastructure.SystemDatabase.SystemSchema.AuditEvent;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 4.1 S5a read side through the REAL API graph (D-102, D-575 wiring gate M-1; contract docs/api-contracts/security-notices.md): <c>/api/v1/me/security-notices</c> and <c>/unread-count</c> for the authenticated user only, the
/// audience decided from a user row whose integrity tag verifies (a tampered or untagged row sees nothing and is never an administrator), no mark-read route, bounded and validated queries. Disposable cluster only.
/// </summary>
public class SecurityNoticeApiTests : AuditTestBase
{
    private WebApplicationFactory<Program>? factory;
    private HttpClient client = null!;
    private readonly InMemoryKekRing ring = new("k1", TestIdentityKeys.Master);
    private IdentityKeys? sessionKeys;
    protected override IdentityKeys SessionKeys => sessionKeys ??= new IdentityKeys(ring);
    private const string Path = "/api/v1/me/security-notices";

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


    private Guid Evt;

    private async Task<Guid> Notice(Guid? user, bool admins, short code, Guid? subject = null)
    {
        var id = Guid.NewGuid();
        await Exec($"INSERT INTO {SN.Table} ({SN.Id},{SN.CreatedAtUtc},{SN.AudienceUserId},{SN.AudienceAdmins},{SN.SubjectUserId},{SN.Code},{SN.AuditEventId}) VALUES (@i,now(),@u,@a,@s,@c,@e)",
            ("i", id), ("u", (object?)user ?? DBNull.Value), ("a", admins), ("s", (object?)subject ?? DBNull.Value), ("c", code), ("e", Evt));
        Clock.Advance(TimeSpan.FromSeconds(1));
        return id;
    }

    /// <summary>Makes the user an identity administrator the way every writer does: under the row lock, verified, re-tagged under the key (so the row still verifies).</summary>
    private async Task MakeIdentityAdministrator(Guid id)
    {
        await using var conn = new NpgsqlConnection(Options.BuildSystemConnectionString(admin: true));
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        var ok = await UserRow.ChangeAsync(conn, tx, SessionKeys, id, async () =>
        {
            await using var up = new NpgsqlCommand($"UPDATE {U.Table} SET {U.IsIdentityAdministrator} = true WHERE {U.Id} = @id", conn, tx);
            up.Parameters.AddWithValue("id", id);
            return await up.ExecuteNonQueryAsync() == 1;
        }, bump: true, requireValid: true, default);
        Assert.True(ok);
        await tx.CommitAsync();
    }

    private async Task Start()
    {
        await StartApi();
        await NewAdmin(await NewCompany());
        Evt = await Scalar<Guid>($"SELECT {AE.EventId} FROM {AE.Table} ORDER BY {AE.OccurredAtUtc} LIMIT 1");
    }

    [PostgresFact]
    public async Task Both_routes_refuse_an_anonymous_caller_and_no_mark_read_route_exists()
    {
        await Start();
        foreach (var path in new[] { Path, Path + "/unread-count" }) Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Get, path, null)).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Get, Path, "not-a-token")).Status);
        var token = await Login(await NewPerson());
        foreach (var method in new[] { HttpMethod.Post, HttpMethod.Put, HttpMethod.Delete })
            Assert.True((await SendAsync(method, Path, token, "{}", "\"0\"")).Status is HttpStatusCode.MethodNotAllowed or HttpStatusCode.NotFound);
    }

    [PostgresFact]
    public async Task A_user_reads_only_their_own_notices_with_localized_text_and_the_session_is_the_only_identity()
    {
        await Start();
        var a = await NewPerson(); var b = await NewPerson();
        var forA = await Notice(a.Id, false, 3, subject: a.Id);
        await Notice(b.Id, false, 4, subject: b.Id);
        await Notice(null, true, 6, subject: b.Id);
        var token = await Login(a);
        var list = await SendAsync(HttpMethod.Get, Path + $"?userId={b.Id}", token);
        Assert.Equal(HttpStatusCode.BadRequest, list.Status);                                                        // a user parameter is refused, never honoured
        var ok = await SendAsync(HttpMethod.Get, Path, token);
        Assert.Equal(HttpStatusCode.OK, ok.Status);
        var items = ok.Json.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal([forA], items.Select(n => n.GetProperty("id").GetGuid()));
        Assert.Equal((3, true, false, false), (items[0].GetProperty("code").GetInt32(), items[0].GetProperty("aboutYou").GetBoolean(), items[0].GetProperty("forAdministrators").GetBoolean(), items[0].GetProperty("isRead").GetBoolean()));
        Assert.False(string.IsNullOrEmpty(items[0].GetProperty("textAr").GetString())); Assert.False(string.IsNullOrEmpty(items[0].GetProperty("textEn").GetString()));
        Assert.Equal(JsonValueKind.Null, items[0].GetProperty("auditEventId").ValueKind);
        var count = (await SendAsync(HttpMethod.Get, Path + "/unread-count", token)).Json;
        Assert.Equal((1, false), (count.GetProperty("count").GetInt32(), count.GetProperty("capped").GetBoolean()));
        Assert.Equal(0, (await SendAsync(HttpMethod.Get, Path + "?unread=false&take=1", await Login(await NewPerson()))).Json.GetProperty("items").GetArrayLength());
    }

    [PostgresFact]
    public async Task The_administrator_audience_needs_a_verified_active_identity_administrator()
    {
        await Start();
        var admin = await NewPerson(); var plain = await NewPerson();
        await MakeIdentityAdministrator(admin.Id);
        var adminNotice = await Notice(null, true, 6, subject: plain.Id);
        var ownNotice = await Notice(admin.Id, false, 1, subject: admin.Id);
        var seen = (await SendAsync(HttpMethod.Get, Path, await Login(admin))).Json.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(new[] { ownNotice, adminNotice }.Order(), seen.Select(n => n.GetProperty("id").GetGuid()).Order());
        Assert.NotEqual(JsonValueKind.Null, seen.Single(n => n.GetProperty("id").GetGuid() == adminNotice).GetProperty("auditEventId").ValueKind);   // the pointer is for administrators only
        Assert.Empty((await SendAsync(HttpMethod.Get, Path, await Login(plain))).Json.GetProperty("items").EnumerateArray());

        // a row whose covered flag was changed WITHOUT the key does not verify: the service gives it nothing (service level: the session lookup already refuses such a row)
        var forged = await NewPerson();
        // NOT Exec: the identity suites re-tag users after every Exec on the user table (AfterExecAsync), which would bless the forged row; a direct owner connection is a write without the key
        await using (var owner = new NpgsqlConnection(Options.BuildSystemConnectionString(admin: true)))
        {
            await owner.OpenAsync();
            await using var up = new NpgsqlCommand($"UPDATE {U.Table} SET {U.IsIdentityAdministrator} = true WHERE {U.Id} = @i", owner);
            up.Parameters.AddWithValue("i", forged.Id);
            Assert.Equal(1, await up.ExecuteNonQueryAsync());
        }
        await using (var check = new NpgsqlConnection(Options.BuildSystemConnectionString(admin: true)))
        {
            await check.OpenAsync();
            await using var tx = await check.BeginTransactionAsync();
            Assert.False((await UserRow.LoadAsync(check, tx, forged.Id, false, default))!.IsValid(SessionKeys));   // the arrangement itself: the forged row does not verify
        }
        await Notice(forged.Id, false, 2, subject: forged.Id);
        await using var svc = new SecurityNoticeService(Options.BuildSystemConnectionString(admin: true), SessionKeys);
        Assert.Empty((await svc.ListAsync(forged.Id)).Value!);
        Assert.Equal(0, (await svc.UnreadCountAsync(forged.Id)).Value);
        Assert.Empty((await svc.ListAsync(Guid.NewGuid())).Value!);                                                  // unknown caller
        Assert.Equal(AccessStatusForbidden, (await svc.ListAsync(Guid.Empty)).Status);
    }

    private const Hasm.Infrastructure.Access.AccessStatus AccessStatusForbidden = Hasm.Infrastructure.Access.AccessStatus.Forbidden;

    [PostgresFact]
    public async Task Queries_are_validated_never_dropped_and_the_page_is_bounded()
    {
        await Start();
        var u = await NewPerson();
        for (var i = 0; i < 3; i++) await Notice(u.Id, false, 3, subject: u.Id);
        var token = await Login(u);
        foreach (var bad in new[] { "take=0", "take=201", "take=x", "take=-1", "unread=maybe", "foo=1" })
            Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Get, Path + "?" + bad, token)).Status);
        var err = await SendAsync(HttpMethod.Get, Path + "?take=201", token);
        Assert.Equal(("validation_failed", "take", "out_of_range"), (err.Error, err.Json.GetProperty("fields")[0].GetProperty("field").GetString()!, err.Json.GetProperty("fields")[0].GetProperty("code").GetString()!));
        Assert.Equal(2, (await SendAsync(HttpMethod.Get, Path + "?take=2", token)).Json.GetProperty("items").GetArrayLength());
        Assert.Equal(3, (await SendAsync(HttpMethod.Get, Path + "/unread-count", token)).Json.GetProperty("count").GetInt32());
    }
}
