using System.Globalization;
using Hasm.Api.Access;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;

namespace Hasm.Api.Company;

public static class CommercialReconciliationSetup
{
    public static IServiceCollection AddHasmCommercialReconciliation(this IServiceCollection services)
    {
        services.AddSingleton(sp => new CommercialReconciliationService(sp.GetRequiredService<AccessService>(), sp.GetRequiredService<CompanyDatabaseResolver>(), sp.GetRequiredService<ICommercialPhysicalEffectRegistry>(), sp.GetRequiredService<ICommercialDocumentTypeRegistry>()));
        return services;
    }
}

/// <summary>
/// /api/v1/company/commercial-reconciliation (Phase 3.13 S4-R1 report; contract <c>docs/api-contracts/commercial-reconciliation.md</c>). READ-ONLY, NOT a posting (D-214): the report runs in one repeatable-read, read-only transaction and writes nothing.
/// The company comes ONLY from the session; the permission <c>company.reconciliation.view</c> (company scope, a branch grant is never enough) is judged inside <see cref="CommercialReconciliationService"/>. Responses are <c>no-store</c>.
/// <c>asOf</c> dates only the stock valuation section (see the report contract); an invalid, repeated or unknown query value is <c>400 validation_failed</c>, never dropped.
/// </summary>
public static class CommercialReconciliationEndpoints
{
    public const string Root = "/api/v1/company/commercial-reconciliation";

    public static void MapCommercialReconciliationEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup(Root).RequireAuthorization();
        g.MapGet("", Report);
    }

    /// <summary>The body, field by field from the domain records (names unchanged; dates ISO-8601).</summary>
    public static object Body(CommercialReconciliationReport r) => new
    {
        asOf = r.AsOf.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        complete = r.Complete,
        clean = r.Clean,
        sections = r.Sections.Select(s => new
        {
            name = s.Name,
            implemented = s.Implemented,
            unavailableReason = s.UnavailableReason,
            isEmpty = s.IsEmpty,
            findings = s.Findings.Select(f => new { check = f.Check, count = f.Count, sample = f.Sample }),
        }),
    };

    private static IResult Invalid(string field, string code = "invalid") => Results.Json(new { error = "validation_failed", fields = new[] { new { field, code } } }, statusCode: 400);

    /// <summary>Parses the query: no key other than a single <c>asOf</c>, which must be an ISO date; absent = <paramref name="today"/>. Returns the offending field on failure.</summary>
    public static (DateOnly? AsOf, string? BadField) ParseQuery(IQueryCollection q, DateOnly today)
    {
        foreach (var key in q.Keys) if (!string.Equals(key, "asOf", StringComparison.Ordinal)) return (null, key.Length is > 0 and <= 64 && key.All(char.IsAsciiLetterOrDigit) ? key : "query");
        if (!q.TryGetValue("asOf", out var v)) return (today, null);
        if (v.Count != 1 || v[0] is not { } s || !DateOnly.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) return (null, "asOf");
        return (d, null);
    }

    private static async Task<IResult> Report(HttpContext http, AccessService access, CommercialReconciliationService svc, TimeProvider clock)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        var (asOf, bad) = ParseQuery(http.Request.Query, DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime));
        if (asOf is null)
        {
            // the permission is judged before the parameter: a caller without it learns nothing about the validation (403, never 400)
            if (!await access.IsAllowedAsync(actor!.UserId, actor.CompanyId, PermissionCatalog.Codes.ReconciliationView, ScopeTarget.Company, http.RequestAborted)) return CompanyConfigurationEndpoints.Error(403, "forbidden");
            return Invalid(bad!);
        }
        return CompanyConfigurationEndpoints.Map(await svc.ReportAsync(actor!.UserId, actor.CompanyId, asOf.Value, http.RequestAborted), Body);
    }
}
