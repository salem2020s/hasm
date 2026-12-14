using System.Net;
using System.Net.Http.Json;
using Hasm.Infrastructure.Access;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

// The namespace is the project namespace (not .Lw13): the local PostgreSQL gate selects classes by the FQN prefix Hasm.Database.IntegrationTests.<Class>.
namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Mounts the LW-M13 routes in the test host WITHOUT touching Program.cs (the wiring is Cloud's, see docs/evidence/lw-m13/WIRING-REQUEST.md): an <see cref="IStartupFilter"/> calls UseRouting first and maps the routes on the
/// global route builder, so the host's own authentication and authorization middleware (registered later by Program) run between routing and the endpoint exactly as for a wired route.
/// </summary>
internal sealed class Lw13MountFilter(Action<IEndpointRouteBuilder> map) : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.UseRouting();
        map((IEndpointRouteBuilder)app.Properties["__EndpointRouteBuilder"]!);
        next(app);
    };
}

/// <summary>A host WITHOUT any database for the plain route tests: anonymous calls are refused before any database access, so routing, method and authentication behaviour is testable with `dotnet test`.</summary>
internal static class Lw13NoDb
{
    public static Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> Factory(Action<IServiceCollection> services, Action<IEndpointRouteBuilder> map) =>
        new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("Hasm:Database:Password", "x-not-a-real-password");
            b.UseSetting("Hasm:Database:Host", "no-such-host.invalid");
            b.ConfigureServices(s => { services(s); s.AddTransient<IStartupFilter>(_ => new Lw13MountFilter(map)); });
        });

    public static HttpClient Client(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> f) =>
        f.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    public static HttpRequestMessage Request(HttpMethod method, string path, string? body = null, string contentType = "application/json", string? cookie = null, bool header = true)
    {
        var r = new HttpRequestMessage(method, path);
        if (body is not null) { r.Content = new StringContent(body, System.Text.Encoding.UTF8); r.Content.Headers.Remove("Content-Type"); r.Content.Headers.TryAddWithoutValidation("Content-Type", contentType); }
        if (header) r.Headers.Add("X-Hasm-Request", "1");
        if (cookie is not null) r.Headers.Add("Cookie", "__Host-hasm_session=" + cookie);
        return r;
    }
}

/// <summary>A response with the content headers and the raw bytes (the shared ApiResponse keeps only text and the response headers).</summary>
public sealed record RawResponse(HttpStatusCode Status, System.Net.Http.Headers.HttpResponseHeaders Headers, System.Net.Http.Headers.HttpContentHeaders ContentHeaders, byte[] Bytes)
{
    public string Body => System.Text.Encoding.UTF8.GetString(Bytes);
    public System.Text.Json.JsonElement Json => System.Text.Json.JsonDocument.Parse(Bytes).RootElement;
    public string? Error => Json.TryGetProperty("error", out var e) ? e.GetString() : null;
    public string? CacheControl => Headers.CacheControl?.ToString();
}

internal static class Lw13Http
{
    public static async Task<RawResponse> SendRaw(HttpClient client, HttpMethod method, string path, string? raw, string? contentType, string? cookie, string? ifMatch, bool header)
    {
        using var request = new HttpRequestMessage(method, path);
        if (raw is not null)
        {
            request.Content = new StringContent(raw, System.Text.Encoding.UTF8);
            request.Content.Headers.Remove("Content-Type");
            if (contentType is not null) request.Content.Headers.TryAddWithoutValidation("Content-Type", contentType);
        }
        if (header) request.Headers.Add("X-Hasm-Request", "1");
        if (cookie is not null) request.Headers.Add("Cookie", $"__Host-hasm_session={cookie}");
        if (ifMatch is not null) request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        using var response = await client.SendAsync(request);
        var bytes = await response.Content.ReadAsByteArrayAsync();
        return new RawResponse(response.StatusCode, response.Headers, response.Content.Headers, bytes);
    }

    public const string FootprintSql = "SELECT string_agg(c.relname || ':' || (xpath('/row/n/text()', query_to_xml(format('SELECT count(*) AS n FROM %I', c.relname), false, true, '')))[1]::text, ',' ORDER BY c.relname) FROM pg_class c JOIN pg_namespace s ON s.oid = c.relnamespace WHERE s.nspname = 'public' AND c.relkind = 'r'";

    public static void NoLeak(string body)
    {
        Assert.DoesNotContain("   at ", body);
        Assert.DoesNotContain("Exception", body);
        Assert.DoesNotContain("Npgsql", body);
        Assert.DoesNotContain("SELECT ", body);
        Assert.DoesNotContain("42P01", body);
    }
}

/// <summary>The same fixtures on the JOURNAL test base (accounts, branches, posted entries): used by the clearing balance tests.</summary>
public abstract class Lw13JournalHttpTestBase : JournalTestBase
{
    /// <summary>Starts the API with the routes mounted, then prepares the journal fixtures on that host (the pattern of JournalAccessTests): base JOD and USD, fiscal year 2026, a chart, two branches (Main, B2).</summary>
    protected async Task StartLw13Journal(Action<IServiceCollection> services, Action<IEndpointRouteBuilder> map)
    {
        await StartApi(configure: b => b.ConfigureServices(s => { services(s); s.AddTransient<IStartupFilter>(_ => new Lw13MountFilter(map)); }));
        BuildChartFacade();
        BuildJournalFacade();
        Ok(await Svc.PutSettingsAsync(Admin.Id, Company.Id, 0, new Hasm.Infrastructure.CompanyConfiguration.SettingsInput("en", "yyyy-MM-dd", "latin", "UTC")));
        foreach (var (code, isBase, enabled) in new[] { ("JOD", true, true), ("USD", false, true) })
            await Sql($"INSERT INTO {Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompanyCurrency.Table} ({Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompanyCurrency.Code}, {Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompanyCurrency.IsBase}, {Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompanyCurrency.Enabled}, {Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompanyCurrency.Revision}, {Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompanyCurrency.UpdatedAtUtc}) VALUES ('{code}', {(isBase ? "true" : "false")}, {(enabled ? "true" : "false")}, 1, now())");
        Year = Ok(await Cal.CreateYearAsync(Admin.Id, Company.Id, new Hasm.Infrastructure.CompanyConfiguration.FiscalYearInput("FY2026", new DateOnly(2026, 1, 1), "monthly")));
        Cash = await NewAccount("1101", "asset"); Sales = await NewAccount("4101", "revenue");
        Ok(await RateSvc.EnterAsync(Admin.Id, Company.Id, 0, new Hasm.Infrastructure.Ledger.ExchangeRateInput("USD", 0.71m, new DateOnly(2026, 1, 1), null)));
        Main = await MainBranch();
        B2 = Guid.NewGuid();
        await Sql($"INSERT INTO {Hasm.Infrastructure.CompanyDatabase.CompanySchema.Branch.Table} ({Hasm.Infrastructure.CompanyDatabase.CompanySchema.Branch.Id}, {Hasm.Infrastructure.CompanyDatabase.CompanySchema.Branch.Code}, {Hasm.Infrastructure.CompanyDatabase.CompanySchema.Branch.NameEn}, {Hasm.Infrastructure.CompanyDatabase.CompanySchema.Branch.IsActive}, {Hasm.Infrastructure.CompanyDatabase.CompanySchema.Branch.IsMain}, {Hasm.Infrastructure.CompanyDatabase.CompanySchema.Branch.ActivationEpoch}, {Hasm.Infrastructure.CompanyDatabase.CompanySchema.Branch.Revision}, {Hasm.Infrastructure.CompanyDatabase.CompanySchema.Branch.CreatedAtUtc}, {Hasm.Infrastructure.CompanyDatabase.CompanySchema.Branch.UpdatedAtUtc}) VALUES ('{B2}', 'B2', 'Second', true, false, 1, 1, now(), now())");
    }

    protected async Task<string> CookieOf(string[] permissions, ScopeKind scope = ScopeKind.Company, Guid? scopeId = null)
    {
        var (user, _) = await Member(permissions, scope, scopeId);
        return await SignIn(user);
    }

    protected Task<RawResponse> SendRaw(HttpMethod method, string path, string? raw, string? contentType = "application/json", string? cookie = null, string? ifMatch = null, bool header = true) =>
        Lw13Http.SendRaw(client, method, path, raw, contentType, cookie, ifMatch, header);

    protected Task<string> Footprint() => Sql<string>(Lw13Http.FootprintSql);
    protected static void NoLeak(string body) => Lw13Http.NoLeak(body);
}

/// <summary>The purchase fixtures (PurchaseTestBase: supplier, branch, item, purchase documents, permission holders by direct role rows) on a started API host with the routes mounted.</summary>
public abstract class Lw13PurchaseHttpTestBase : PurchaseTestBase
{
    protected async Task StartPurchaseApi(Action<IServiceCollection> services, Action<IEndpointRouteBuilder> map)
    {
        await StartApi(configure: b => b.ConfigureServices(s => { services(s); s.AddTransient<IStartupFilter>(_ => new Lw13MountFilter(map)); }));
        await ComposeAsync();
        var tx = new Hasm.Infrastructure.CompanyDatabase.CompanyAuditedTransactions(Resolver, Audit, Clock);
        var registry = new Hasm.Infrastructure.Commercial.CommercialDocumentTypeRegistry([.. Hasm.Infrastructure.Purchasing.PurchaseDocumentTypes.All]);   // the TEST side may create any purchase type; the HTTP host keeps the production registry (purchase_order only)
        PDocs = new Hasm.Infrastructure.Commercial.CommercialDocumentService(Resolver, tx, Clock, registry, Pricing, Tax);
        Purchases = new Hasm.Infrastructure.Purchasing.PurchaseDocumentService(Resolver, tx, Clock, registry, Pricing);
        PurchaseMgmt = new Hasm.Infrastructure.Purchasing.PurchaseDocumentManagementService(Rbac, Purchases);
        Branch = await NewBranchId("PB1");
        Supplier = await NewSupplierId("S1");
        (Item, Unit) = await NewItemAndUnit("PU1");
    }

    protected async Task<string> CookieOfHolder(string[] permissions, ScopeKind scope = ScopeKind.Company, Guid? scopeId = null) => await SignIn(await PHolder(permissions, scope, scopeId));

    protected Task<RawResponse> SendRaw(HttpMethod method, string path, string? raw, string? contentType = "application/json", string? cookie = null, string? ifMatch = null, bool header = true) =>
        Lw13Http.SendRaw(client, method, path, raw, contentType, cookie, ifMatch, header);

    protected Task<string> Footprint() => Sql<string>(Lw13Http.FootprintSql);
    protected static void NoLeak(string body) => Lw13Http.NoLeak(body);
}

/// <summary>Shared fixtures of the LW-M13 endpoint tests (no tests here): the production composition plus the routes of the package, holders of permissions that are in no preset, raw requests and a table footprint.</summary>
public abstract class Lw13HttpTestBase : CommercialTestBase
{
    /// <summary>Starts the API (production composition, optionally with the test document types) and mounts the given routes.</summary>
    protected async Task StartLw13(Action<IServiceCollection> services, Action<IEndpointRouteBuilder> map, bool testTypes = false)
    {
        await StartApi(configure: b => b.ConfigureServices(s =>
        {
            if (testTypes) RegisterTestType(s);
            services(s);
            s.AddTransient<IStartupFilter>(_ => new Lw13MountFilter(map));
        }));
        await ComposeAsync();
    }

    /// <summary>A sign-in cookie of a company member holding exactly the given permissions (custom role, scope as given).</summary>
    protected async Task<string> CookieOf(string[] permissions, ScopeKind scope = ScopeKind.Company, Guid? scopeId = null)
    {
        var (user, _) = await Member(permissions, scope, scopeId);
        return await SignIn(user);
    }

    private int directHolders;

    /// <summary>A holder of permissions that sit in no preset role: a minimal role plus the permission rows inserted directly (the pattern of PHolder and SHolder), any scope.</summary>
    protected async Task<Hasm.Infrastructure.Identity.UserRecord> DirectHolder(string[] permissions, ScopeKind scope = ScopeKind.Company, Guid? scopeId = null)
    {
        var n = Interlocked.Increment(ref directHolders);
        var user = await NewUser($"lw13holder{n}");
        Assert.True((await Rbac.GrantMembershipAsync(Admin.Id, Company.Id, user.Login)).IsOk);
        var role = await Rbac.CreateRoleAsync(Admin.Id, Company.Id, $"lw13role{n}", [PermissionCatalog.Codes.ConfigView]);
        Assert.True(role.IsOk, role.Code);
        await using var conn = new Npgsql.NpgsqlConnection(Options.BuildSystemConnectionString(admin: true));
        await conn.OpenAsync();
        foreach (var code in permissions)
        {
            await using var rp = new Npgsql.NpgsqlCommand($"INSERT INTO {Hasm.Infrastructure.SystemDatabase.SystemSchema.RolePermission.Table} ({Hasm.Infrastructure.SystemDatabase.SystemSchema.RolePermission.RoleId}, {Hasm.Infrastructure.SystemDatabase.SystemSchema.RolePermission.Permission}) VALUES (@r, @p)", conn);
            rp.Parameters.AddWithValue("r", role.Value!.Id); rp.Parameters.AddWithValue("p", code);
            await rp.ExecuteNonQueryAsync();
        }
        var A = Hasm.Infrastructure.SystemDatabase.SystemSchema.RoleAssignment.Table;
        await using var ins = new Npgsql.NpgsqlCommand(
            $"INSERT INTO {A} ({Hasm.Infrastructure.SystemDatabase.SystemSchema.RoleAssignment.Id}, {Hasm.Infrastructure.SystemDatabase.SystemSchema.RoleAssignment.UserId}, {Hasm.Infrastructure.SystemDatabase.SystemSchema.RoleAssignment.CompanyId}, {Hasm.Infrastructure.SystemDatabase.SystemSchema.RoleAssignment.RoleId}, {Hasm.Infrastructure.SystemDatabase.SystemSchema.RoleAssignment.ScopeKind}, {Hasm.Infrastructure.SystemDatabase.SystemSchema.RoleAssignment.ScopeId}, " +
            $"{Hasm.Infrastructure.SystemDatabase.SystemSchema.RoleAssignment.ScopeEpoch}, {Hasm.Infrastructure.SystemDatabase.SystemSchema.RoleAssignment.GrantedAtUtc}, {Hasm.Infrastructure.SystemDatabase.SystemSchema.RoleAssignment.GrantedBy}) VALUES (@i, @u, @c, @r, @k, @s, @e, now(), @g)", conn);
        ins.Parameters.AddWithValue("i", Guid.NewGuid()); ins.Parameters.AddWithValue("u", user.Id); ins.Parameters.AddWithValue("c", Company.Id); ins.Parameters.AddWithValue("r", role.Value!.Id);
        ins.Parameters.AddWithValue("k", (short)scope); ins.Parameters.AddWithValue("s", (object?)scopeId ?? DBNull.Value); ins.Parameters.AddWithValue("e", scope == ScopeKind.Branch ? 1L : DBNull.Value); ins.Parameters.AddWithValue("g", Admin.Id);
        await ins.ExecuteNonQueryAsync();
        return user;
    }

    protected async Task<string> CookieOfDirect(string[] permissions, ScopeKind scope = ScopeKind.Company, Guid? scopeId = null) => await SignIn(await DirectHolder(permissions, scope, scopeId));

    /// <summary>Sends any method with a raw body and content type (hostile-input tests).</summary>
    protected Task<RawResponse> SendRaw(HttpMethod method, string path, string? raw, string? contentType = "application/json", string? cookie = null, string? ifMatch = null, bool header = true) =>
        Lw13Http.SendRaw(client, method, path, raw, contentType, cookie, ifMatch, header);

    /// <summary>Row counts of every table of the company database: a read route must leave this string unchanged.</summary>
    protected Task<string> Footprint() => Sql<string>(Lw13Http.FootprintSql);

    protected static void NoLeak(string body) => Lw13Http.NoLeak(body);
}
