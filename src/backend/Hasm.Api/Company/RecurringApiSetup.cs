using System.Text.Json;
using Hasm.Api.Access;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Recurring;
using Hasm.Infrastructure.Recurring.Api;

namespace Hasm.Api.Company;

/// <summary>
/// Phase 3.21 setup (<c>AddHasmRecurringApi</c>, <c>MapHasmRecurringApi</c>). INERT until Cloud wires both in Program.cs (WIRING-REQUEST.md); answers <c>501 recurring_not_enabled</c> while <c>company.recurring.view|retry</c> are not in the
/// <see cref="PermissionCatalog"/>. It offers NO route that claims a cycle, produces a document or posts anything.
/// </summary>
public static class RecurringApiSetup
{
    public static IServiceCollection AddHasmRecurringApi(this IServiceCollection services)
    {
        services.AddSingleton(sp => new RecurringRunLedgerService(sp.GetRequiredService<CompanyDatabaseResolver>(), sp.GetRequiredService<CompanyAuditedTransactions>(), sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton<IRecurringAccess>(sp => new SessionRecurringAccess(sp.GetRequiredService<AccessService>()));
        services.AddScoped<HttpRecurringPrincipalSource>();
        return services;
    }

    public static void MapHasmRecurringApi(this IEndpointRouteBuilder app) => app.MapRecurringEndpoints();
}

public interface IRecurringAccess
{
    bool Enabled { get; }
    Task<(RecurringApiPrincipal? Principal, IResult? Failure)> ResolveAsync(HttpContext http);
}

public sealed class SessionRecurringAccess(AccessService access, PermissionCatalog? catalog = null) : IRecurringAccess
{
    private readonly PermissionCatalog _catalog = catalog ?? PermissionCatalog.Default;

    public bool Enabled => RecurringApiPermissions.All.All(p => _catalog.TryGet(p, out _));

    public async Task<(RecurringApiPrincipal? Principal, IResult? Failure)> ResolveAsync(HttpContext http)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return (null, failure);
        var effective = await access.GetEffectivePermissionsAsync(actor!.UserId, actor.CompanyId, http.RequestAborted);
        var held = RecurringApiPermissions.All.Where(p => effective.Has(p, ScopeTarget.Company)).ToHashSet(StringComparer.Ordinal);
        return (new RecurringApiPrincipal(actor.UserId, actor.CompanyId, held), null);
    }
}

internal static class RecurringGate
{
    internal const int MaxJsonBytes = 16 * 1024;

    internal static IResult Error(int status, string code) => Results.Json(new { error = code }, statusCode: status);
    internal static IResult Invalid(string field, string code = "invalid") => Results.Json(new { error = "invalid_request", fields = new[] { new { field, code } } }, statusCode: 400);

    internal static async Task<(RecurringApiPrincipal? Actor, IResult? Failure)> Begin(HttpContext http, IRecurringAccess access, HttpRecurringPrincipalSource principals, string permission)
    {
        http.Response.Headers.CacheControl = "no-store";
        http.Response.Headers["X-Content-Type-Options"] = "nosniff";
        if (!access.Enabled) return (null, Error(501, "recurring_not_enabled"));
        var (p, failure) = await access.ResolveAsync(http);
        if (failure is not null || p is null) return (null, failure ?? Error(401, "unauthenticated"));
        principals.Current = p;
        if (!p.Permissions.Contains(permission)) return (null, Error(403, "forbidden"));
        return (p, null);
    }

    internal static string? Unknown(HttpRequest r, string[] allowed) => r.Query.Keys.FirstOrDefault(k => !allowed.Contains(k, StringComparer.Ordinal));

    internal static async Task<bool> HasBody(HttpContext http)
    {
        var one = new byte[1];
        return await http.Request.Body.ReadAsync(one, http.RequestAborted) > 0;
    }

    /// <summary>Parses a JSON object with ONLY the allowed properties (unknown, duplicate, non-object, malformed: 400; oversized: 413).</summary>
    internal static async Task<(JsonDocument? Doc, IResult? Failure)> ReadObject(HttpContext http, string[] allowed)
    {
        using var ms = new MemoryStream();
        var buf = new byte[4096];
        int n;
        while ((n = await http.Request.Body.ReadAsync(buf, http.RequestAborted)) > 0)
        {
            if (ms.Length + n > MaxJsonBytes) return (null, Error(413, "payload_too_large"));
            ms.Write(buf, 0, n);
        }
        return Parse(ms.ToArray(), allowed);
    }

    internal static (JsonDocument? Doc, IResult? Failure) Parse(byte[] bytes, string[] allowed)
    {
        JsonDocument doc;
        try { doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 8, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow }); }
        catch (JsonException) { return (null, Invalid("body", "malformed")); }
        if (doc.RootElement.ValueKind != JsonValueKind.Object) { doc.Dispose(); return (null, Invalid("body", "not_object")); }
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in doc.RootElement.EnumerateObject())
        {
            var name = p.Name;
            if (!seen.Add(name)) { doc.Dispose(); return (null, Invalid(name, "duplicate")); }
            if (!allowed.Contains(name, StringComparer.Ordinal)) { doc.Dispose(); return (null, Invalid(name, "unknown_property")); }
        }
        return (doc, null);
    }
}
