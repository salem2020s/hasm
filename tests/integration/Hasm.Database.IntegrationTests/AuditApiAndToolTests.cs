using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Ev = Hasm.Infrastructure.SystemDatabase.SystemSchema.AuditEvent;
using Us = Hasm.Infrastructure.SystemDatabase.SystemSchema.User;
using Mem = Hasm.Infrastructure.SystemDatabase.SystemSchema.UserCompanyAccess;

namespace Hasm.Database.IntegrationTests;

/// <summary>The HTTP API with the real audit wiring: file keys and checkpoints from configuration, and fail-closed behaviour when they are missing.</summary>
public class AuditApiTests : FileEvidenceTestBase
{
    private const string RootPassword = "Root-Passphrase-Strong-1";
    private readonly LogCapture logs = new();
    private WebApplicationFactory<Program>? factory;
    private HttpClient client = null!;

    public override async Task DisposeAsync()
    {
        factory?.Dispose();
        await base.DisposeAsync();
    }

    /// <summary>Starts the API. <paramref name="configureAudit"/>: use the file-based keys and checkpoint directory through configuration, exactly as in production.</summary>
    private async Task StartApi(bool configureAudit)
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
            if (configureAudit)
            {
                b.UseSetting("Hasm:Audit:KeyDirectory", KeyDir);
                b.UseSetting("Hasm:Audit:ActiveKeyId", "k1");
                b.UseSetting("Hasm:Audit:CheckpointDirectory", CpDir);
            }
            b.ConfigureLogging(l => l.SetMinimumLevel(LogLevel.Debug).AddProvider(logs));
            b.ConfigureServices(s => s.AddSingleton<TimeProvider>(Clock));
        });
        client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = false, AllowAutoRedirect = false });
    }

    private async Task<ApiResponse> Send(HttpMethod method, string path, object? body = null, string? bearer = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null) request.Content = JsonContent.Create(body);
        request.Headers.Add("X-Hasm-Request", "1");
        if (bearer is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        using var response = await client.SendAsync(request);
        return new ApiResponse(response.StatusCode, response.Headers, await response.Content.ReadAsStringAsync());
    }

    private async Task<string> DesktopLogin(string login, string password)
    {
        var r = await Send(HttpMethod.Post, "/api/v1/auth/login", new { login, password, client = "desktop" });
        Assert.Equal(HttpStatusCode.OK, r.Status);
        return r.Json.GetProperty("token").GetString()!;
    }

    private (AuthService Auth, IdentityStore Store) FileBackedIdentity()
    {
        var store = new IdentityStore(Options.BuildSystemConnectionString(admin: true), Clock, AuditTrail.FromOptions(Opts("k1"), Clock), keys: TestIdentityKeys.Instance);
        return (new AuthService(store, Passwords, AuthSettings), store);
    }

    [PostgresFact]
    public async Task Without_audit_configuration_audited_mutations_fail_closed_and_anonymous_endpoints_keep_working()
    {
        await StartApi(configureAudit: false);
        var root = (await Auth.BootstrapAdministratorAsync("root", "Root", RootPassword))!.User!;     // seeded through the suite's own trail
        var token = await DesktopLogin("root", RootPassword);
        var before = await EventCount();

        var create = await Send(HttpMethod.Post, "/api/v1/admin/users", new { login = "newuser", displayName = "New", password = "New-Passphrase-Strong-3", isIdentityAdministrator = false }, token);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, create.Status);
        Assert.Equal("audit_unavailable", create.Error);
        Assert.Null(await Store.FindUserByLoginAsync("newuser"));                                          // the mutation did not happen
        Assert.Equal(before, await EventCount());
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Get, "/api/v1/health")).Status);
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Get, "/api/v1/auth/status", bearer: token)).Status);
        // The client learns nothing about the cause; the operator finds the short code in the log, without any path or secret.
        var everything = create.Body + string.Join("|", logs.Entries);
        Assert.DoesNotContain("KeyDirectory", create.Body);
        Assert.DoesNotContain(Root, everything);
        Assert.Contains(logs.Entries, e => e.Contains("audit.unavailable") && e.Contains("audit_not_configured"));
        _ = root;
    }

    [PostgresFact]
    public async Task Api_mutations_are_chained_anchored_and_verifiable_with_the_configured_files()
    {
        await StartApi(configureAudit: true);
        FileAuditKeyRing.Generate(KeyDir, "k1");
        var (auth, store) = FileBackedIdentity();
        await using var _s = store;
        var root = (await auth.BootstrapAdministratorAsync("root", "Root", RootPassword))!.User!;
        var token = await DesktopLogin("root", RootPassword);

        var created = await Send(HttpMethod.Post, "/api/v1/admin/users", new { login = "dave", displayName = "Dave", password = "Dave-Passphrase-Strong-4", isIdentityAdministrator = false }, token);
        Assert.Equal(HttpStatusCode.Created, created.Status);
        var daveId = created.Json.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NoContent, (await Send(HttpMethod.Post, $"/api/v1/admin/users/{daveId}/state", new { state = "disabled" }, token)).Status);

        var events = await Events(AuditStream.System);
        Assert.Equal([AuditEventTypes.InitialAdministratorCreated, AuditEventTypes.UserCreated, AuditEventTypes.UserStateChanged], events.Select(e => e.EventType));
        Assert.Equal(root.Id, events[1].ActorUserId);                                                      // the acting administrator comes from the session
        Assert.Equal(daveId, events[2].TargetUserId);
        AssertVerified(await FileVerifier().VerifyAsync(AuditStream.System), 3);

        var everything = created.Body + string.Join("|", logs.Entries);
        Assert.DoesNotContain(Convert.ToBase64String(await File.ReadAllBytesAsync(Path.Combine(KeyDir, "k1.hkey"))).TrimEnd('='), everything);
        Assert.DoesNotContain(KeyDir, everything);
        Assert.DoesNotContain(CpDir, everything);
        Assert.DoesNotContain(Options.SystemDatabaseName!, everything);
        Assert.DoesNotContain("Dave-Passphrase-Strong-4", everything);
    }

    [PostgresFact]
    public async Task A_tampered_stream_makes_the_api_refuse_audited_changes_with_a_generic_error()
    {
        await StartApi(configureAudit: true);
        FileAuditKeyRing.Generate(KeyDir, "k1");
        var (auth, store) = FileBackedIdentity();
        await using var _s = store;
        await auth.BootstrapAdministratorAsync("root", "Root", RootPassword);
        var token = await DesktopLogin("root", RootPassword);
        Assert.Equal(HttpStatusCode.Created, (await Send(HttpMethod.Post, "/api/v1/admin/users", new { login = "erin", displayName = "Erin", password = "Erin-Passphrase-Strong-5", isIdentityAdministrator = false }, token)).Status);
        await Tamper($"UPDATE {Ev.Table} SET {Ev.Detail} = 'tampered' WHERE {Ev.StreamKey} = 'system' AND {Ev.Seq} = 2");

        var refused = await Send(HttpMethod.Post, "/api/v1/admin/users", new { login = "frank", displayName = "Frank", password = "Frank-Passphrase-Strong-6", isIdentityAdministrator = false }, token);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, refused.Status);
        Assert.Equal("audit_unavailable", refused.Error);
        Assert.DoesNotContain("tamper", refused.Body, StringComparison.OrdinalIgnoreCase);
        Assert.Null(await Store.FindUserByLoginAsync("frank"));
        Assert.Contains(logs.Entries, e => e.Contains("audit_head_corrupt"));
    }
}

/// <summary>The command-line verification tool: exit codes, read-only behaviour and what it prints.</summary>
public class AuditAdminToolTests : FileEvidenceTestBase
{
    private static string? adminDll;

    private static string AdminDll()
    {
        if (adminDll is not null) return adminDll;
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        var configuration = dir.Parent!.Name;                                                               // .../bin/<Configuration>/net10.0/
        for (var d = dir; d is not null; d = d.Parent)
        {
            var candidate = Path.Combine(d.FullName, "src", "backend", "Hasm.Admin", "bin", configuration, dir.Name, "Hasm.Admin.dll");
            if (File.Exists(candidate)) return adminDll = candidate;
        }
        throw new FileNotFoundException("Hasm.Admin.dll was not built; build the solution first.");
    }

    private sealed record Run(int Exit, string Out, string Err) { public string All => Out + Err; }

    private async Task<Run> Tool(Dictionary<string, string?>? extra, params string[] args)
    {
        var info = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, UseShellExecute = false };
        info.ArgumentList.Add(AdminDll());
        foreach (var a in args) info.ArgumentList.Add(a);
        foreach (var key in info.Environment.Keys.Where(k => k.StartsWith("Hasm__", StringComparison.OrdinalIgnoreCase)).ToList()) info.Environment.Remove(key);
        var env = new Dictionary<string, string?>
        {
            ["Hasm__Database__Host"] = Options.Host, ["Hasm__Database__Port"] = Options.Port.ToString(),
            ["Hasm__Database__SystemDatabaseName"] = Options.SystemDatabaseName, ["Hasm__Database__Username"] = Options.Username,
            ["Hasm__Database__Password"] = Options.Password, ["Hasm__Database__SslMode"] = Options.SslMode.ToString(),
            ["Hasm__Database__AllowInsecureTransport"] = "true",
            ["Hasm__Audit__KeyDirectory"] = KeyDir, ["Hasm__Audit__ActiveKeyId"] = "k1", ["Hasm__Audit__CheckpointDirectory"] = CpDir,
        };
        foreach (var (k, v) in extra ?? []) env[k] = v;
        foreach (var (k, v) in env) if (v is null) info.Environment.Remove(k); else info.Environment[k] = v;
        using var process = Process.Start(info)!;
        process.StandardInput.Close();
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        await process.WaitForExitAsync(timeout.Token);
        return new Run(process.ExitCode, await stdout, await stderr);
    }

    // H2 (Phase 4.1 S4): the grants of privileged roles of the tool now need an approved request (covered by ApprovalFrameworkTests and the routing tests). The tests below use the audited grant of a role that is NOT privileged
    // (the Commercial Document Closer, D-254) as the "audited offline operation", with the membership it needs seeded WITHOUT an audit event (the audit evidence of these tests is the tool's own).
    private Task SeedMembership(Guid user, Guid company) =>
        Exec($"INSERT INTO {Mem.Table} ({Mem.UserId},{Mem.CompanyId},{Mem.GrantedAtUtc}) VALUES (@u,@c,now())", ("u", user), ("c", company));

    private Task<long> ClosersOf(Guid user, Guid company) =>
        Scalar<long>($"SELECT count(*) FROM {Hasm.Infrastructure.SystemDatabase.SystemSchema.RoleAssignment.Table} WHERE {Hasm.Infrastructure.SystemDatabase.SystemSchema.RoleAssignment.UserId} = @u AND {Hasm.Infrastructure.SystemDatabase.SystemSchema.RoleAssignment.CompanyId} = @c AND {Hasm.Infrastructure.SystemDatabase.SystemSchema.RoleAssignment.RoleId} = @r AND {Hasm.Infrastructure.SystemDatabase.SystemSchema.RoleAssignment.RevokedAtUtc} IS NULL", ("u", user), ("c", company), ("r", PresetRoles.CommercialDocumentCloserId));

    [PostgresFact]
    public async Task The_identity_tag_command_is_refused_until_the_reviewed_report_exists_and_changes_nothing()
    {
        // review H1 of PR 235 (owner decision OD-3): tagging the existing users blesses whatever the rows say now, a row written with the runtime credentials included
        await StartAccess();
        await using (var conn = new Npgsql.NpgsqlConnection(Options.BuildSystemConnectionString(admin: true)))
        {
            await conn.OpenAsync();
            await using var ins = new Npgsql.NpgsqlCommand($"INSERT INTO {Hasm.Infrastructure.SystemDatabase.SystemSchema.User.Table} ({Hasm.Infrastructure.SystemDatabase.SystemSchema.User.Id},{Hasm.Infrastructure.SystemDatabase.SystemSchema.User.Login},{Hasm.Infrastructure.SystemDatabase.SystemSchema.User.DisplayName},{Hasm.Infrastructure.SystemDatabase.SystemSchema.User.PasswordHash},{Hasm.Infrastructure.SystemDatabase.SystemSchema.User.State},{Hasm.Infrastructure.SystemDatabase.SystemSchema.User.IsIdentityAdministrator},{Hasm.Infrastructure.SystemDatabase.SystemSchema.User.CreatedAtUtc},{Hasm.Infrastructure.SystemDatabase.SystemSchema.User.StateChangedAtUtc},{Hasm.Infrastructure.SystemDatabase.SystemSchema.User.PasswordChangedAtUtc}) VALUES (gen_random_uuid(),'minted','M',@h,0,true,now(),now(),now())", conn);
            ins.Parameters.AddWithValue("h", Passwords.Hash(Pw));
            await ins.ExecuteNonQueryAsync();
        }
        foreach (var args in new[] { new[] { "identity-tag" }, ["identity-tag", "--confirm-reviewed"] })
        {
            var run = await Tool(null, args);
            Assert.NotEqual(0, run.Exit);
            Assert.Contains("OD-3", run.Err);
            Assert.Contains("S-2c", run.Err);
            Assert.DoesNotContain("tagged;", run.Out);
        }
        Assert.Equal(0L, await Scalar<long>($"SELECT count(*) FROM {Hasm.Infrastructure.SystemDatabase.SystemSchema.User.Table} WHERE {Hasm.Infrastructure.SystemDatabase.SystemSchema.UserTag.Tag} IS NOT NULL"));   // nothing was tagged
    }

    [PostgresFact]
    public async Task The_identity_audit_report_command_reconciles_the_users_with_the_verified_chain_and_prints_codes_and_a_hash_only()
    {
        // identity integrity S-2c: read-only, prints counts, ids and the report hash; refuses when the stream does not verify
        await StartAccess();
        FileAuditKeyRing.Generate(KeyDir, "k1");
        var store = new IdentityStore(Options.BuildSystemConnectionString(admin: true), Clock, AuditTrail.FromOptions(Opts("k1"), Clock), keys: TestIdentityKeys.Instance);
        var auth = new AuthService(store, Passwords, AuthSettings);
        Assert.Equal(CreateUserStatus.Created, (await auth.BootstrapAdministratorAsync("reported", "Reported", Pw))!.Status);
        var encryption = new Dictionary<string, string?>
        {
            ["Hasm__Encryption__KeyDirectory"] = Environment.GetEnvironmentVariable("Hasm__Encryption__KeyDirectory"), ["Hasm__Encryption__ActiveKeyId"] = "k1", ["Hasm__Encryption__AllowInsecureFilePermissions"] = "true",
        };
        var run = await Tool(encryption, "identity-audit-report");
        Assert.True(run.Exit == 0, run.All);
        Assert.Contains("MATCHED: 1", run.Out);
        Assert.Contains("administrator ", run.Out);
        Assert.Matches("Report hash: [0-9a-f]{64}", run.Out);
        Assert.DoesNotContain(Pw, run.All);
        var again = await Tool(encryption, "identity-audit-report");
        Assert.Equal(run.Out, again.Out);                                                                                  // the same state, the same report, the same hash
        await Tamper($"UPDATE {Ev.Table} SET {Ev.Detail} = 'tampered' WHERE {Ev.StreamKey} = 'system' AND {Ev.Seq} = 1");
        var refused = await Tool(encryption, "identity-audit-report");
        Assert.NotEqual(0, refused.Exit);
        Assert.Contains("REFUSED", refused.Out + refused.Err);
        Assert.DoesNotContain("Report hash", refused.Out);
    }

    [PostgresFact]
    public async Task F393_the_identity_audit_report_out_file_is_owner_only_and_never_overwritten_without_the_flag()
    {
        await StartAccess();
        FileAuditKeyRing.Generate(KeyDir, "k1");
        var store = new IdentityStore(Options.BuildSystemConnectionString(admin: true), Clock, AuditTrail.FromOptions(Opts("k1"), Clock), keys: TestIdentityKeys.Instance);
        Assert.Equal(CreateUserStatus.Created, (await new AuthService(store, Passwords, AuthSettings).BootstrapAdministratorAsync("reported2", "Reported", Pw))!.Status);
        var encryption = new Dictionary<string, string?>
        {
            ["Hasm__Encryption__KeyDirectory"] = Environment.GetEnvironmentVariable("Hasm__Encryption__KeyDirectory"), ["Hasm__Encryption__ActiveKeyId"] = "k1", ["Hasm__Encryption__AllowInsecureFilePermissions"] = "true"
        };
        var dir = Path.Combine(Path.GetTempPath(), "hasm-f393-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "report.txt");
            var first = await Tool(encryption, "identity-audit-report", "--out", path);
            Assert.True(first.Exit == 0, first.All);
            Assert.Equal(first.Out, await File.ReadAllTextAsync(path));
            if (!OperatingSystem.IsWindows()) Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
            await File.WriteAllTextAsync(path, "precious");
            var refused = await Tool(encryption, "identity-audit-report", "--out", path);
            Assert.NotEqual(0, refused.Exit);
            Assert.Equal("precious", await File.ReadAllTextAsync(path));
            Assert.Equal(2, (await Tool(encryption, "identity-audit-report", "--out", path, "--force")).Exit);                // unknown flag: usage error, file untouched
            Assert.Equal("precious", await File.ReadAllTextAsync(path));
            Assert.Equal(0, (await Tool(encryption, "identity-audit-report", "--out", path, "--overwrite")).Exit);
            Assert.Equal(first.Out, await File.ReadAllTextAsync(path));
        }
        finally { Directory.Delete(dir, true); }
    }

    [PostgresFact]
    public async Task F392_the_admin_tool_itself_records_the_operator_in_the_offline_grant_audit_detail()
    {
        // fails when the Hasm.Admin wiring (OfflineOperator on the AccessService) is removed
        var (company, admin, _, service) = await Written();
        await using var _s = service;
        var run = await Tool(new() { ["Hasm__Database__AdminUsername"] = Options.AdminUsername, ["Hasm__Database__AdminPassword"] = Options.AdminPassword }, "grant-commercial-document-closer", admin.Login, company.ToString());
        Assert.True(run.Exit == 0, run.All);
        var detail = await Scalar<string>($"SELECT {Hasm.Infrastructure.SystemDatabase.SystemSchema.AccessAudit.Detail} FROM {Hasm.Infrastructure.SystemDatabase.SystemSchema.AccessAudit.Table} WHERE {Hasm.Infrastructure.SystemDatabase.SystemSchema.AccessAudit.Detail} LIKE 'scope: company; offline commercial document closer delegation%'");
        Assert.Equal("scope: company; offline commercial document closer delegation; operator: " + Hasm.Infrastructure.Security.OfflineOperator.Current(), detail);
    }

    [PostgresFact]
    public async Task Verification_of_an_intact_stream_exits_zero_and_prints_the_verified_range_without_secrets()
    {
        var (company, admin, stream, service) = await Written();
        await using var _s = service;
        Ok(await service.CreateRoleAsync(admin.Id, company, "Payroll approvers", [PermissionCatalog.Codes.AuditView]));

        var run = await Tool(null, "audit-verify", stream.Key);

        Assert.Equal(0, run.Exit);
        Assert.Contains("Verdict: VERIFIED", run.Out);
        Assert.Contains("sequence 1..6", run.Out);
        Assert.Contains("Verified through sequence: 6", run.Out);
        Assert.DoesNotContain("Payroll", run.All);                                                         // no event payloads
        Assert.DoesNotContain("permissions:", run.All);
        Assert.DoesNotContain(Convert.ToBase64String(await File.ReadAllBytesAsync(Path.Combine(KeyDir, "k1.hkey"))).TrimEnd('='), run.All);
        Assert.DoesNotContain(Options.Password!, run.All);
        Assert.DoesNotContain(Options.SystemDatabaseName!, run.All);
        Assert.DoesNotContain(KeyDir, run.All);
    }

    [PostgresFact]
    public async Task Verification_works_with_the_runtime_account_alone_and_with_an_unqualified_company_id()
    {
        var (company, _, _, service) = await Written();
        await using var _s = service;

        var run = await Tool(new() { ["Hasm__Database__AdminUsername"] = null, ["Hasm__Database__AdminPassword"] = null }, "audit-verify", company.ToString());

        Assert.Equal(0, run.Exit);
        Assert.Contains($"Stream: company:{company:N}", run.Out);
    }

    [PostgresFact]
    public async Task Tampering_makes_the_tool_exit_six_naming_the_broken_records_but_not_their_content()
    {
        var (_, _, stream, service) = await Written();
        await using var _s = service;
        await Tamper($"UPDATE {Ev.Table} SET {Ev.Detail} = 'confidential-marker' WHERE {Ev.StreamKey} = @s AND {Ev.Seq} = 3", ("s", stream.Key));
        await Tamper($"DELETE FROM {Ev.Table} WHERE {Ev.StreamKey} = @s AND {Ev.Seq} = 4", ("s", stream.Key));

        var run = await Tool(null, "audit-verify", stream.Key);

        Assert.Equal(6, run.Exit);
        Assert.Contains("Verdict: FAILED", run.Out);
        Assert.Contains("[FAILURE] hash_mismatch seq=3", run.Out);
        Assert.Contains("seq_gap", run.Out);
        Assert.DoesNotContain("confidential-marker", run.All);
    }

    [PostgresFact]
    public async Task Missing_checkpoint_evidence_makes_the_tool_exit_seven_not_zero()
    {
        var (_, _, stream, service) = await Written();
        await using var _s = service;
        var empty = Path.Combine(Root, "empty-checkpoints");
        Directory.CreateDirectory(empty);

        var run = await Tool(null, "audit-verify", stream.Key, "--checkpoint-dir", empty);

        Assert.Equal(7, run.Exit);
        Assert.Contains("Verdict: INCOMPLETE", run.Out);
        Assert.Contains("no_checkpoints", run.Out);
    }

    [PostgresFact]
    public async Task A_missing_key_makes_the_tool_exit_seven_and_bad_usage_or_configuration_exit_two_or_three()
    {
        var (_, _, stream, service) = await Written();
        await using var _s = service;

        var noKey = Path.Combine(Root, "no-keys");
        Directory.CreateDirectory(noKey);
        Assert.Equal(7, (await Tool(new() { ["Hasm__Audit__KeyDirectory"] = noKey }, "audit-verify", stream.Key)).Exit);

        Assert.Equal(2, (await Tool(null, "audit-verify")).Exit);
        Assert.Equal(2, (await Tool(null, "audit-verify", "not-a-stream")).Exit);
        Assert.Equal(2, (await Tool(null, "audit-verify", stream.Key, "--bogus", "x")).Exit);
        var unconfigured = await Tool(new() { ["Hasm__Audit__KeyDirectory"] = null, ["Hasm__Audit__CheckpointDirectory"] = null }, "audit-verify", stream.Key);
        Assert.Equal(3, unconfigured.Exit);
        Assert.Contains("Hasm:Audit:KeyDirectory", unconfigured.Err);
    }

    [PostgresFact]
    public async Task Verification_never_modifies_the_database_or_the_checkpoints()
    {
        var (_, _, stream, service) = await Written();
        await using var _s = service;
        await Tamper($"UPDATE {Ev.Table} SET {Ev.Detail} = 'x' WHERE {Ev.StreamKey} = @s AND {Ev.Seq} = 2", ("s", stream.Key));
        var snapshot = $"SELECT md5(string_agg(t::text, '|' ORDER BY {Ev.StreamKey}, {Ev.Seq})) FROM {Ev.Table} t";
        var users = $"SELECT md5(string_agg(t::text, '|' ORDER BY {Us.Id})) FROM {Us.Table} t";
        var before = (await Scalar<string>(snapshot), await Scalar<string>(users), await File.ReadAllTextAsync(CheckpointFile(stream)));

        var run = await Tool(null, "audit-verify", stream.Key);

        Assert.Equal(6, run.Exit);
        Assert.Equal(before, (await Scalar<string>(snapshot), await Scalar<string>(users), await File.ReadAllTextAsync(CheckpointFile(stream))));
    }

    [PostgresFact]
    public async Task Anchoring_catches_up_a_sound_stream_but_refuses_a_damaged_one_and_key_generation_never_overwrites()
    {
        var (_, _, stream, service) = await Written();
        await using var _s = service;
        var file = CheckpointFile(stream);
        File.WriteAllLines(file, File.ReadAllLines(file).Take(2));                                          // newest checkpoints lost
        Assert.Equal(7, (await Tool(null, "audit-verify", stream.Key)).Exit);

        var anchor = await Tool(null, "audit-anchor", stream.Key);
        Assert.Equal(0, anchor.Exit);
        Assert.Contains("anchored at sequence 5", anchor.Out);
        Assert.Equal(0, (await Tool(null, "audit-verify", stream.Key)).Exit);

        await Tamper($"UPDATE {Ev.Table} SET {Ev.Detail} = 'x' WHERE {Ev.StreamKey} = @s AND {Ev.Seq} = 2", ("s", stream.Key));
        var linesBefore = await File.ReadAllLinesAsync(file);
        var refused = await Tool(null, "audit-anchor", stream.Key);
        Assert.Equal(6, refused.Exit);
        Assert.Equal(linesBefore, await File.ReadAllLinesAsync(file));                                      // a damaged chain is never blessed

        // With no checkpoint at all, anchoring needs the explicit flag: audit-anchor must not create a trust baseline on its own.
        File.Delete(file);
        await Tamper($"UPDATE {Ev.Table} SET {Ev.Detail} = 'restored' WHERE {Ev.StreamKey} = @s AND {Ev.Seq} = 2", ("s", stream.Key));
        Assert.Equal(6, (await Tool(null, "audit-anchor", stream.Key, "--establish-baseline")).Exit);       // still refused: the chain is damaged
        Assert.False(File.Exists(file));

        var keyFile = Path.Combine(KeyDir, "k1.hkey");
        var keyBefore = await File.ReadAllTextAsync(keyFile);
        var again = await Tool(null, "audit-keygen", "k1");
        Assert.Equal(1, again.Exit);
        Assert.Equal(keyBefore, await File.ReadAllTextAsync(keyFile));
        var fresh = await Tool(null, "audit-keygen", "k3");
        Assert.Equal(0, fresh.Exit);
        Assert.Contains("'k3'", fresh.Out);
        var newKey = (await File.ReadAllTextAsync(Path.Combine(KeyDir, "k3.hkey"))).Trim();
        Assert.DoesNotContain(newKey, fresh.All);                                                           // the secret is never printed
        Assert.True(Convert.FromBase64String(newKey).Length >= 32);
        Assert.Equal(2, (await Tool(null, "audit-keygen", "../bad")).Exit);
    }

    private Dictionary<string, string?> AdminEnv => new() { ["Hasm__Database__AdminUsername"] = Options.Username, ["Hasm__Database__AdminPassword"] = Options.Password };

    // ---- QA-01 (owner's manual Windows test): fresh provisioning left events and no checkpoints, so the first audited save failed with audit_baseline_missing ----

    [PostgresFact]
    public async Task A_fresh_install_anchors_every_audited_operation_and_stays_ready_after_a_restart()
    {
        await StartAccess();
        FileAuditKeyRing.Generate(KeyDir, "k1");                                                            // fresh install: a key, NO checkpoint directory yet
        var company = await NewCompany();
        var system = AuditStream.System;
        var access = AuditStream.ForCompany(company);

        var password = new Dictionary<string, string?>(AdminEnv) { ["HASM_BOOTSTRAP_ADMIN_PASSWORD"] = "Fresh-Install-Passphrase-1", ["Hasm__Encryption__KeyDirectory"] = Path.Combine(Root, "enc"), ["Hasm__Encryption__ActiveKeyId"] = "e1" };
        Assert.Equal(0, (await Tool(password, "encryption-keygen", "e1")).Exit);
        var boot = await Tool(password, "bootstrap-admin", "rootadmin", "Root Admin");                      // first audited operation of the system stream
        Assert.True(boot.Exit == 0, boot.All);
        Assert.True(File.Exists(CheckpointFile(system)), "the system stream must be anchored after bootstrap-admin");

        await SeedMembership(await Scalar<Guid>($"SELECT {Us.Id} FROM {Us.Table} WHERE {Us.Login} = 'rootadmin'"), company);
        var grant = await Tool(AdminEnv, "grant-commercial-document-closer", "rootadmin", company.ToString());          // first audited operation of the company stream (own process)
        Assert.True(grant.Exit == 0, grant.All);
        Assert.True(File.Exists(CheckpointFile(access)), "the first audited operation must anchor its stream");

        // "Restart": a new process, later audited operations, still anchored and verified.
        var later = await Tool(AdminEnv, "revoke-commercial-document-closer", "rootadmin", company.ToString());
        Assert.True(later.Exit == 0, later.All);
        var ready = await Tool(null, "audit-readiness");
        // The company has no runtime credential in this harness, so its business stream cannot be checked: readiness must say so and NOT claim completeness (exit 7, never 0).
        Assert.True(ready.Exit == 7, ready.All);
        Assert.Contains("Audit readiness: INCOMPLETE", ready.Out);
        Assert.Contains($"NOT VERIFIED: stream business:{company}", ready.Out);
        Assert.DoesNotContain("Audit readiness: COMPLETE", ready.Out);
        Assert.DoesNotContain("every expected stream verified", ready.Out);
        Assert.Contains("system: VERIFIED", ready.Out);
        Assert.Contains($"{access.Key}: VERIFIED", ready.Out);
        AssertVerified(await FileVerifier().VerifyAsync(access), await EventCount(access));
        AssertVerified(await FileVerifier().VerifyAsync(system), await EventCount(system));
    }

    [PostgresFact]
    public async Task A_checkpoint_directory_writable_by_others_stops_the_first_audited_operation_before_any_event_is_written()
    {
        if (OperatingSystem.IsWindows()) return;                                                            // the Windows ACL form of this check is covered by the windows-test-smoke workflow
        await StartAccess();
        FileAuditKeyRing.Generate(KeyDir, "k1");
        var company = await NewCompany();
        var user = await NewPerson("aclvictim");
        var access = AuditStream.ForCompany(company);
        Directory.CreateDirectory(CpDir);
        File.SetUnixFileMode(CpDir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupWrite | UnixFileMode.OtherWrite | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);   // an inherited broad grant (the Windows 'Authenticated Users: modify' of QA-01)

        await SeedMembership(user.Id, company);
        var refused = await Tool(AdminEnv, "grant-commercial-document-closer", user.Login, company.ToString());
        Assert.NotEqual(0, refused.Exit);
        Assert.Contains("audit_checkpoint_permissions", refused.Err);
        Assert.Contains("Fix:", refused.Err);                                                               // actionable
        Assert.Equal(0L, await EventCount(access));                                                         // nothing was written that could never be anchored
        Assert.Equal(0L, await ClosersOf(user.Id, company));                                                // and the business change (the delegation) was rolled back with it
        Assert.False(File.Exists(CheckpointFile(access)));
        Assert.NotEqual(0, (await Tool(null, "audit-readiness")).Exit);                                     // the readiness gate catches it before anything is declared ready

        File.SetUnixFileMode(CpDir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var ok = await Tool(AdminEnv, "grant-commercial-document-closer", user.Login, company.ToString());
        Assert.True(ok.Exit == 0, ok.All);
        Assert.Contains("was granted", ok.Out);                                                             // a real grant, not "already a closer": the refused attempt left nothing behind
        Assert.Equal(1L, await ClosersOf(user.Id, company));
        Assert.True(File.Exists(CheckpointFile(access)));
        var after = await Tool(null, "audit-readiness");                                                    // (the harness' own system records use another key: only the company stream is asserted)
        Assert.Contains($"{access.Key}: VERIFIED", after.Out);
    }

    [PostgresFact]
    public async Task Readiness_never_baselines_a_stream_that_has_events_and_no_checkpoint()
    {
        var (company, admin, stream, service) = await Written();
        await using var _s = service;
        File.Delete(CheckpointFile(stream));                                                                // the checkpoint store was lost or replaced: D-261..D-263 recovery territory
        var ready = await Tool(null, "audit-readiness");
        Assert.NotEqual(0, ready.Exit);                                                                     // (the harness' own system records use another key, so the exit code is not asserted exactly)
        Assert.Contains($"{stream.Key}: INCOMPLETE", ready.Out);
        Assert.Contains("NOT READY", ready.Out);
        Assert.False(File.Exists(CheckpointFile(stream)), "audit-readiness must never create a baseline");
        var refused = await Tool(AdminEnv, "grant-commercial-document-closer", admin.Login, company.ToString());
        Assert.NotEqual(0, refused.Exit);                                                                   // the audited operation stays refused (audit_baseline_missing) until an explicit, reviewed baseline
        Assert.False(File.Exists(CheckpointFile(stream)));
    }

    [PostgresFact]
    public async Task A_checkpoint_file_this_process_cannot_append_to_is_refused_before_commit_and_leaves_no_business_change()
    {
        await StartAccess();
        FileAuditKeyRing.Generate(KeyDir, "k1");
        var company = await NewCompany();
        var user = await NewPerson("blocked");
        var access = AuditStream.ForCompany(company);
        Directory.CreateDirectory(CpDir);
        Directory.CreateDirectory(CheckpointFile(access));                                                  // a directory stands where the stream's checkpoint file must be: no process can append (works for root too)

        await SeedMembership(user.Id, company);
        var refused = await Tool(AdminEnv, "grant-commercial-document-closer", user.Login, company.ToString());
        Assert.NotEqual(0, refused.Exit);
        Assert.Contains("audit_checkpoint_unavailable", refused.Err);
        Assert.Contains("Fix:", refused.Err);
        Assert.Equal(0L, await EventCount(access));
        Assert.Equal(0L, await ClosersOf(user.Id, company));                                                // the grant was rolled back, not just unaudited
        Assert.Empty(Directory.GetFiles(CpDir));                                                            // the write probe left no scratch file and created no checkpoint

        Directory.Delete(CheckpointFile(access));
        var ok = await Tool(AdminEnv, "grant-commercial-document-closer", user.Login, company.ToString());
        Assert.True(ok.Exit == 0, ok.All);
        Assert.Contains("was granted", ok.Out);
        Assert.True(File.Exists(CheckpointFile(access)));
    }
}
