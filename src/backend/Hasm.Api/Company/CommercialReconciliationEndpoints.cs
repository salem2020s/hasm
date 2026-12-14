using System.Globalization;
using System.Text.Json;
using Hasm.Api.Access;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Microsoft.AspNetCore.Http.Metadata;

namespace Hasm.Api.Company;

/// <summary>
/// STRICT JSON body reading shared by the LW-M13 write routes: the content type must be JSON (415 otherwise), the body is bounded, the root must be an object, every property name
/// must be one of the allowed names (ordinal, case-sensitive; an unknown or computed field is REFUSED, never ignored), a property may appear only once, and every value must have the expected JSON type. A failure is a
/// <see cref="Failure"/> that the caller turns into <c>400 validation_failed</c> with the field and a stable code (<c>unknown_field</c>, <c>duplicate_field</c>, <c>invalid</c>, <c>required</c>, <c>invalid_json</c>).
/// </summary>
public static class StrictJson
{
    public const int MaxBytes = 64 * 1024;
    /// <summary>Request-size metadata (64 KB) for the LW-M13 write routes.</summary>
    public sealed class BodyLimit : IRequestSizeLimitMetadata { public long? MaxRequestBodySize => MaxBytes; }
    public sealed record Failure(string Field, string Code);

    /// <summary>
    /// Endpoint filter for every route with an <c>{id}</c> segment: the id must be the canonical 36-character "D" form. The framework's <c>:guid</c> constraint also accepts braces, parentheses and the 32-digit form, which a
    /// strict API must not; those answer <c>400 validation_failed</c> field <c>id</c> before any service call.
    /// </summary>
    public static ValueTask<object?> CanonicalIdFilter(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        if (http.Request.RouteValues.TryGetValue("id", out var raw) && !(Convert.ToString(raw, CultureInfo.InvariantCulture) is { Length: 36 } s && Guid.TryParseExact(s, "D", out _)))
        {
            http.Response.Headers.CacheControl = "no-store";
            return ValueTask.FromResult<object?>(Results.Json(new { error = "validation_failed", fields = new[] { new { field = "id", code = "invalid" } } }, statusCode: 400));
        }
        return next(context);
    }

    /// <summary>A field name that is safe to put in a response (short, ASCII letters, digits, dot, brackets, underscore); anything else is reported as <c>body</c>.</summary>
    public static string SafeField(string name) => name.Length is > 0 and <= 64 && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '[' or ']') ? name : "body";

    /// <summary>Reads and parses the request body as one JSON object. 415 is reported as the failure code <c>unsupported_media_type</c>.</summary>
    public static async Task<(JsonElement? Root, Failure? Failure)> ReadObjectAsync(HttpRequest request, CancellationToken ct)
    {
        if (!request.HasJsonContentType()) return (null, new Failure("body", "unsupported_media_type"));
        using var ms = new MemoryStream();
        var buffer = new byte[8192];
        int n;
        while ((n = await request.Body.ReadAsync(buffer, ct)) > 0)
        {
            if (ms.Length + n > MaxBytes) return (null, new Failure("body", "too_large"));
            ms.Write(buffer, 0, n);
        }
        return Parse(ms.ToArray());
    }

    public static (JsonElement? Root, Failure? Failure) Parse(byte[] bytes)
    {
        if (bytes.Length == 0) return (null, new Failure("body", "required"));
        try
        {
            var doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow, MaxDepth = 8 });
            return doc.RootElement.ValueKind == JsonValueKind.Object ? (doc.RootElement.Clone(), null) : (null, new Failure("body", "invalid"));
        }
        catch (JsonException) { return (null, new Failure("body", "invalid_json")); }
    }

    /// <summary>Every property must be allowed and unique. <paramref name="path"/> prefixes the field name (for example <c>lines[0].</c>).</summary>
    public static Failure? CheckProperties(JsonElement obj, string path, params string[] allowed)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in obj.EnumerateObject())
        {
            if (!allowed.Contains(p.Name, StringComparer.Ordinal)) return new Failure(SafeField(path + p.Name), "unknown_field");
            if (!seen.Add(p.Name)) return new Failure(SafeField(path + p.Name), "duplicate_field");
        }
        return null;
    }

    /// <summary>An optional string: absent or null = null; any other JSON type is refused.</summary>
    public static bool TryString(JsonElement obj, string name, string path, out string? value, out Failure? failure)
    {
        value = null; failure = null;
        if (!obj.TryGetProperty(name, out var e) || e.ValueKind == JsonValueKind.Null) return true;
        if (e.ValueKind != JsonValueKind.String) { failure = new Failure(SafeField(path + name), "invalid"); return false; }
        value = e.GetString(); return true;
    }

    /// <summary>An optional ISO date (<c>yyyy-MM-dd</c>) given as a JSON string.</summary>
    public static bool TryDate(JsonElement obj, string name, string path, out DateOnly? value, out Failure? failure)
    {
        value = null;
        if (!TryString(obj, name, path, out var s, out failure)) return false;
        if (s is null) return true;
        if (!DateOnly.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) { failure = new Failure(SafeField(path + name), "invalid"); return false; }
        value = d; return true;
    }

    /// <summary>An optional exact decimal: a JSON number or a plain decimal string (digits, one point, optional sign; no exponent, no thousands separator).</summary>
    public static bool TryDecimal(JsonElement obj, string name, string path, out decimal? value, out Failure? failure)
    {
        value = null; failure = null;
        if (!obj.TryGetProperty(name, out var e) || e.ValueKind == JsonValueKind.Null) return true;
        if (e.ValueKind == JsonValueKind.Number && e.TryGetDecimal(out var n) && !e.GetRawText().Contains('e', StringComparison.OrdinalIgnoreCase)) { value = n; return true; }
        if (e.ValueKind == JsonValueKind.String && e.GetString() is { Length: > 0 and <= 40 } s && s.All(c => char.IsAsciiDigit(c) || c is '.' or '-' or '+') && decimal.TryParse(s, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var d)) { value = d; return true; }
        failure = new Failure(SafeField(path + name), "invalid"); return false;
    }

    public static bool TryInt(JsonElement obj, string name, string path, out int? value, out Failure? failure)
    {
        value = null; failure = null;
        if (!obj.TryGetProperty(name, out var e) || e.ValueKind == JsonValueKind.Null) return true;
        if (e.ValueKind == JsonValueKind.Number && e.TryGetInt32(out var i)) { value = i; return true; }
        failure = new Failure(SafeField(path + name), "invalid"); return false;
    }

    /// <summary>The response of a body failure: 415 for the content type, 413 for an over-long body, otherwise <c>400 validation_failed</c> with the field and code.</summary>
    public static IResult ToResult(Failure f) => f.Code switch
    {
        "unsupported_media_type" => Results.Json(new { error = "unsupported_media_type" }, statusCode: 415),
        "too_large" => Results.Json(new { error = "payload_too_large" }, statusCode: 413),
        _ => Results.Json(new { error = "validation_failed", fields = new[] { new { field = f.Field, code = f.Code } } }, statusCode: 400),
    };

    /// <summary>The <c>If-Match</c> revision: absent = null (the service answers 428), malformed = false (the caller answers 400 <c>invalid_if_match</c>).</summary>
    public static bool TryIfMatch(HttpContext http, out long? revision) => CompanyConfigurationEndpoints.TryReadIfMatch(http, out revision);
}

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
