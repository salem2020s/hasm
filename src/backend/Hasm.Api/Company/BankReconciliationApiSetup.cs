using System.Text.Json;
using Hasm.Api.Access;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.BankReconciliation;
using Hasm.Infrastructure.BankReconciliation.Api;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;

namespace Hasm.Api.Company;

/// <summary>
/// Phase 3.20 setup (<c>AddHasmBankReconciliationApi</c>, <c>MapHasmBankReconciliationApi</c>). INERT until Cloud calls both from Program.cs (see WIRING-REQUEST.md). Even when wired, every endpoint answers
/// <c>501 reconciliation_not_enabled</c> while one of the new permission codes is not in the <see cref="PermissionCatalog"/>, and statement import answers <c>501 statement_source_store_not_configured</c> because
/// no <see cref="IStatementSourceStore"/> is registered here (N-320-4). There is NO close and NO decide-line route, and the permission set built from the session never contains those codes.
/// </summary>
public static class BankReconciliationApiSetup
{
    public static IServiceCollection AddHasmBankReconciliationApi(this IServiceCollection services)
    {
        services.AddSingleton(sp => new BankReconciliationService(sp.GetRequiredService<CompanyDatabaseResolver>(), sp.GetRequiredService<CompanyAuditedTransactions>(), sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton<IReconciliationPort>(sp => new BankReconciliationServicePort(sp.GetRequiredService<BankReconciliationService>()));
        services.AddSingleton<IReconciliationAccess>(sp => new SessionReconciliationAccess(sp.GetRequiredService<AccessService>()));
        services.AddScoped<HttpReconciliationPrincipalSource>();
        services.AddScoped<IReconciliationPrincipalSource>(sp => sp.GetRequiredService<HttpReconciliationPrincipalSource>());
        // No IStatementSourceStore is registered here on purpose: the manager gets NoStatementSourceStore and import answers 501.
        services.AddScoped(sp => new ReconciliationSessionManager(sp.GetRequiredService<IReconciliationPort>(), sp.GetRequiredService<IReconciliationPrincipalSource>(),
            sp.GetService<IStatementSourceStore>() ?? new NoStatementSourceStore()));
        return services;
    }

    public static void MapHasmBankReconciliationApi(this IEndpointRouteBuilder app) => app.MapBankReconciliationEndpoints();
}

/// <summary>How the endpoints learn who is calling and whether the feature is enabled. Production: <see cref="SessionReconciliationAccess"/>; tests may supply another implementation.</summary>
public interface IReconciliationAccess
{
    bool Enabled { get; }
    Task<(ReconciliationPrincipal? Principal, IResult? Failure)> ResolveAsync(HttpContext http);
}

public sealed class SessionReconciliationAccess(AccessService access, PermissionCatalog? catalog = null) : IReconciliationAccess
{
    private readonly PermissionCatalog _catalog = catalog ?? PermissionCatalog.Default;

    public bool Enabled => ReconciliationApiPermissions.MustBeRegistered.All(p => _catalog.TryGet(p, out _));

    public async Task<(ReconciliationPrincipal? Principal, IResult? Failure)> ResolveAsync(HttpContext http)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return (null, failure);
        var effective = await access.GetEffectivePermissionsAsync(actor!.UserId, actor.CompanyId, http.RequestAborted);
        return (new ReconciliationPrincipal(actor.UserId, actor.CompanyId, HeldFrom(effective)), null);
    }

    /// <summary>The permission code of the bank reconciliation report export (D-636, C1b M-3): outside <see cref="ReconciliationApiPermissions.Served"/> (which the session manager pins), added here so the report export gate can ever succeed.</summary>
    public const string ReportExport = "company.reconciliation.export";

    /// <summary>The held-permission set of a principal: the served codes held company-wide plus the report export code when held company-wide.</summary>
    public static HashSet<string> HeldFrom(EffectivePermissions effective) =>
        ReconciliationApiPermissions.Served.Append(ReportExport).Where(p => effective.Has(p, ScopeTarget.Company)).ToHashSet(StringComparer.Ordinal);
}

/// <summary>Request-level helpers shared by the reconciliation endpoints.</summary>
internal static class ReconGate
{
    internal const int MaxJsonBytes = 64 * 1024;

    internal static IResult Error(int status, string code) => Results.Json(new { error = code }, statusCode: status);

    internal static IResult Invalid(string field, string code = "invalid") => Results.Json(new { error = "invalid_request", fields = new[] { new { field, code } } }, statusCode: 400);

    /// <summary>501 while not enabled; 401/409 from the session; otherwise fills the scoped principal source (user and company from the server session only).</summary>
    internal static async Task<(ReconciliationPrincipal? Actor, IResult? Failure)> Begin(HttpContext http, IReconciliationAccess access, HttpReconciliationPrincipalSource principals)
    {
        http.Response.Headers.CacheControl = "no-store";
        http.Response.Headers["X-Content-Type-Options"] = "nosniff";
        if (!access.Enabled) return (null, Error(501, "reconciliation_not_enabled"));
        var (principal, failure) = await access.ResolveAsync(http);
        if (failure is not null || principal is null) return (null, failure ?? Error(401, "unauthenticated"));
        principals.Current = principal;
        return (principal, null);
    }

    internal static string? Unknown(HttpRequest r, string[] allowed) => r.Query.Keys.FirstOrDefault(k => !allowed.Contains(k, StringComparer.Ordinal));

    internal static IResult? Require(ReconciliationPrincipal p, string permission) => p.Permissions.Contains(permission) ? null : Error(403, "forbidden");

    /// <summary>Reads at most <paramref name="max"/> bytes; null when the body is larger (413 for the caller).</summary>
    internal static async Task<byte[]?> ReadBounded(HttpContext http, int max)
    {
        if (http.Request.ContentLength is { } len && len > max) return null;
        using var ms = new MemoryStream();
        var buf = new byte[16 * 1024];
        int n;
        while ((n = await http.Request.Body.ReadAsync(buf, http.RequestAborted)) > 0)
        {
            if (ms.Length + n > max) return null;
            ms.Write(buf, 0, n);
        }
        return ms.ToArray();
    }

    /// <summary>Reads a JSON object body that may carry ONLY the listed properties (anything else, duplicates, a non-object or malformed JSON is 400, an oversized body 413).</summary>
    internal static async Task<(JsonDocument? Doc, IResult? Failure)> ReadObject(HttpContext http, string[] allowed)
    {
        var bytes = await ReadBounded(http, MaxJsonBytes);
        if (bytes is null) return (null, Error(413, "payload_too_large"));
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

    /// <summary>True when the request carries any body byte (Content-Length is not trusted: chunked bodies have none).</summary>
    internal static async Task<bool> HasBody(HttpContext http)
    {
        var one = new byte[1];
        return await http.Request.Body.ReadAsync(one, http.RequestAborted) > 0;
    }

    internal static bool TryGuid(JsonElement o, string name, out Guid id)
    {
        id = Guid.Empty;
        return o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && Guid.TryParse(v.GetString(), out id) && id != Guid.Empty;
    }
}
