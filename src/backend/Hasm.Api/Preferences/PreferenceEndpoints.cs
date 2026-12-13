using System.Text.Json;
using Hasm.Api.Access;
using Hasm.Api.Auth;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Configuration;
using Hasm.Infrastructure.Identity;
using Hasm.Infrastructure.Preferences;
using Microsoft.AspNetCore.Http.Metadata;

namespace Hasm.Api.Preferences;

public sealed record PutPreferenceRequest(JsonElement? Value);

public static class PreferenceSetup
{
    public static IServiceCollection AddHasmPreferences(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(sp => new UserPreferenceService(
            () =>
            {
                var options = HasmDatabaseOptions.FromConfiguration(configuration);
                options.EnsureValid(requireAdmin: false);
                return options.BuildSystemConnectionString(admin: false);
            },
            sp.GetRequiredService<TimeProvider>()));
        // Phase 4.1 S5a (user-owned /api/v1/me routes): the READ side of the security notices; the audience comes from a user row verified under the identity keys (wiring gate M-1, D-575)
        services.AddSingleton(sp => new Hasm.Infrastructure.Security.SecurityNoticeService(
            () => { var o = HasmDatabaseOptions.FromConfiguration(configuration); o.EnsureValid(requireAdmin: false); return o.BuildSystemConnectionString(admin: false); },
            sp.GetRequiredService<Hasm.Infrastructure.Security.IdentityKeys>()));
        return services;
    }
}

/// <summary>
/// Per-user preferences, <c>/api/v1/me/preferences</c> (D-297). The user is ALWAYS the authenticated session's user (never a parameter, header or body field), so one user can only ever read or change their own rows.
/// Authenticated (default policy: MFA proof where MFA applies and the selected company's MFA policy) for cookie (Web) and bearer (Tauri) sessions alike; no company needs to be selected (the optional <c>companyId</c> names the preference's scope and is checked against the user's active membership).
/// Optimistic concurrency per row: the revision is the strong ETag; PUT and DELETE require <c>If-Match</c> ("0" = create).
/// </summary>
public static class PreferenceEndpoints
{
    private const long MaxBodyBytes = 20 * 1024;
    private sealed class BodyLimit : IRequestSizeLimitMetadata { public long? MaxRequestBodySize => MaxBodyBytes; }

    public static void MapPreferenceEndpoints(this WebApplication app)
    {
        var g = app.MapGroup("/api/v1/me/preferences").RequireAuthorization();
        g.MapGet("", List);
        g.MapDelete("", Reset);
        g.MapGet("/{key}", Get);
        g.MapPut("/{key}", Put).WithMetadata(new BodyLimit());
        g.MapDelete("/{key}", Delete);
        app.MapSecurityNoticeEndpoints();   // Phase 4.1 S5a (read side), same user-owned /api/v1/me family and authentication
    }

    private static IResult Error(int status, string code) => Results.Json(new { error = code }, statusCode: status);

    private static IResult Map<T>(AccessResult<T> r, Func<T, IResult> ok) => r.Status switch
    {
        AccessStatus.Ok => ok(r.Value!),
        AccessStatus.Forbidden => Error(403, r.Code ?? "forbidden"),
        AccessStatus.NotFound => Error(404, r.Code ?? "not_found"),
        AccessStatus.Invalid => Error(400, r.Code ?? "invalid_request"),
        AccessStatus.PreconditionRequired => Error(428, "precondition_required"),
        AccessStatus.PreconditionFailed => Results.Json(new { error = "revision_conflict", currentRevision = r.CurrentRevision }, statusCode: 412),
        _ => Error(409, r.Code ?? "conflict"),
    };

    private static object View(PreferenceView v) => new { key = v.Key, companyId = v.CompanyId, screen = v.Screen.Length == 0 ? null : v.Screen, value = v.Value, revision = v.Revision, updatedAtUtc = v.UpdatedAtUtc };

    private static IResult One(PreferenceView v) => new Hasm.Api.Company.CompanyConfigurationEndpoints.EtagResult(v.Revision, View(v));

    /// <summary>The user of the live session, from the session item set by authentication; nothing in the request names a user.</summary>
    private static bool TryUser(HttpContext http, out Guid userId)
    {
        userId = http.Items[AuthDefaults.SessionItemKey] is AuthenticatedSession s ? s.UserId : Guid.Empty;
        return userId != Guid.Empty;
    }

    /// <summary>Reads the scope query parameters: <c>companyId</c> (guid), <c>screen</c>, <c>global</c> (true). A malformed value is a client error; a repeated parameter is refused.</summary>
    private static bool TryScope(HttpContext http, out Guid? companyId, out string? screen, out bool globalOnly)
    {
        companyId = null; screen = null; globalOnly = false;
        var q = http.Request.Query;
        if (q.Keys.Any(k => k is not ("companyId" or "screen" or "global"))) return false;
        if (q.TryGetValue("companyId", out var c))
        {
            if (c.Count != 1 || !Guid.TryParse(c[0], out var id) || id == Guid.Empty) return false;
            companyId = id;
        }
        if (q.TryGetValue("screen", out var s))
        {
            if (s.Count != 1 || string.IsNullOrEmpty(s[0])) return false;
            screen = s[0];
        }
        if (q.TryGetValue("global", out var g))
        {
            if (g.Count != 1 || !bool.TryParse(g[0], out globalOnly)) return false;
        }
        return true;
    }

    private static async Task<IResult> List(HttpContext http, UserPreferenceService svc)
    {
        if (!TryUser(http, out var userId)) return Error(401, "unauthenticated");
        if (!TryScope(http, out var companyId, out var screen, out var globalOnly)) return Error(400, "invalid_scope");
        if (await Hasm.Api.Auth.MfaEnforcement.RefuseNamedCompanyAsync(http, companyId) is { } mfaRefusal) return mfaRefusal;
        return Map(await svc.ListAsync(userId, new PreferenceFilter(companyId, screen, globalOnly, await Hasm.Api.Auth.MfaEnforcement.HiddenCompaniesAsync(http)), http.RequestAborted),
            list => Results.Json(new { preferences = list.Select(View) }));
    }

    private static async Task<IResult> Get(string key, HttpContext http, UserPreferenceService svc)
    {
        if (!TryUser(http, out var userId)) return Error(401, "unauthenticated");
        if (!TryScope(http, out var companyId, out var screen, out var globalOnly) || globalOnly) return Error(400, "invalid_scope");
        if (await Hasm.Api.Auth.MfaEnforcement.RefuseNamedCompanyAsync(http, companyId) is { } mfaRefusal) return mfaRefusal;
        return Map(await svc.GetAsync(userId, key, companyId, screen, http.RequestAborted), One);
    }

    private static async Task<IResult> Put(string key, PutPreferenceRequest? body, HttpContext http, UserPreferenceService svc)
    {
        if (!TryUser(http, out var userId)) return Error(401, "unauthenticated");
        if (!TryScope(http, out var companyId, out var screen, out var globalOnly) || globalOnly) return Error(400, "invalid_scope");
        if (await Hasm.Api.Auth.MfaEnforcement.RefuseNamedCompanyAsync(http, companyId) is { } mfaRefusal) return mfaRefusal;
        if (body?.Value is not { } value) return Error(400, "invalid_value");
        if (!Hasm.Api.Company.CompanyConfigurationEndpoints.TryReadIfMatch(http, out var expected)) return Error(400, "invalid_if_match");
        return Map(await svc.PutAsync(userId, key, companyId, screen, expected, value, http.RequestAborted), One);
    }

    private static async Task<IResult> Delete(string key, HttpContext http, UserPreferenceService svc)
    {
        if (!TryUser(http, out var userId)) return Error(401, "unauthenticated");
        if (!TryScope(http, out var companyId, out var screen, out var globalOnly) || globalOnly) return Error(400, "invalid_scope");
        if (await Hasm.Api.Auth.MfaEnforcement.RefuseNamedCompanyAsync(http, companyId) is { } mfaRefusal) return mfaRefusal;
        if (!Hasm.Api.Company.CompanyConfigurationEndpoints.TryReadIfMatch(http, out var expected)) return Error(400, "invalid_if_match");
        return Map(await svc.DeleteAsync(userId, key, companyId, screen, expected, http.RequestAborted), _ => Results.NoContent());
    }

    private static async Task<IResult> Reset(HttpContext http, UserPreferenceService svc)
    {
        if (!TryUser(http, out var userId)) return Error(401, "unauthenticated");
        if (!TryScope(http, out var companyId, out var screen, out var globalOnly)) return Error(400, "invalid_scope");
        if (await Hasm.Api.Auth.MfaEnforcement.RefuseNamedCompanyAsync(http, companyId) is { } mfaRefusal) return mfaRefusal;
        return Map(await svc.ResetAsync(userId, new PreferenceFilter(companyId, screen, globalOnly, await Hasm.Api.Auth.MfaEnforcement.HiddenCompaniesAsync(http)), http.RequestAborted), n => Results.Json(new { deleted = n }));
    }
}
