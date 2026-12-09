using Hasm.Api.Auth;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Configuration;
using Hasm.Infrastructure.Identity;
using Hasm.Infrastructure.Notes;
using Microsoft.AspNetCore.Http.Metadata;

namespace Hasm.Api.Notes;

public sealed record CreateNoteRequest(string? Title, string? Body, Guid? CompanyId);
public sealed record UpdateNoteRequest(string? Title, string? Body);

public static class PersonalNoteSetup
{
    public static IServiceCollection AddHasmPersonalNotes(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(sp => new PersonalNoteService(
            () =>
            {
                var options = HasmDatabaseOptions.FromConfiguration(configuration);
                options.EnsureValid(requireAdmin: false);
                return options.BuildSystemConnectionString(admin: false);
            },
            sp.GetRequiredService<TimeProvider>(),
            new PersonalNoteLimits(
                configuration.GetValue("Hasm:Notes:MaxNotesPerUser", PersonalNoteLimits.DefaultMaxNotes),
                configuration.GetValue("Hasm:Notes:MaxBodyChars", PersonalNoteLimits.HardMaxBodyChars))));
        return services;
    }
}

/// <summary>
/// Personal notes, <c>/api/v1/me/notes</c> (owner decision D-296 P2, design D-306). The owner is ALWAYS the authenticated session's user (never a parameter, header or body field), so one user can only ever read or change their own notes;
/// another user's note and an unknown id are the same 404. Authenticated (default policy: MFA proof where MFA applies) for cookie (Web) and bearer (Tauri) sessions alike. Every response is <c>no-store</c> (the whole <c>/api/v1/me</c> prefix).
/// Optimistic concurrency per note: the revision is the strong ETag; PUT and DELETE require <c>If-Match</c>. Notes are not accounting records: no permission code, no audit event, nothing posted. The text is never logged.
/// </summary>
public static class PersonalNoteEndpoints
{
    private const long MaxBodyBytes = 64 * 1024;   // 15000 characters of 4 bytes at most = 60000 bytes, plus the title and the JSON frame; the ceiling of a body without a collection
    private sealed class BodyLimit : IRequestSizeLimitMetadata { public long? MaxRequestBodySize => MaxBodyBytes; }

    public static void MapPersonalNoteEndpoints(this WebApplication app)
    {
        var g = app.MapGroup("/api/v1/me/notes").RequireAuthorization();
        g.MapGet("", List);
        g.MapPost("", Create).WithMetadata(new BodyLimit());
        g.MapGet("/{id:guid}", Get);
        g.MapPut("/{id:guid}", Update).WithMetadata(new BodyLimit());
        g.MapDelete("/{id:guid}", Delete);
    }

    private static IResult Error(int status, string code) => Results.Json(new { error = code }, statusCode: status);

    private static IResult Map<T>(AccessResult<T> r, Func<T, IResult> ok) => r.Status switch
    {
        AccessStatus.Ok => ok(r.Value!),
        AccessStatus.Forbidden => Error(403, r.Code ?? "forbidden"),
        AccessStatus.NotFound => Error(404, r.Code ?? "note_not_found"),
        AccessStatus.Invalid => Error(400, r.Code ?? "invalid_request"),
        AccessStatus.PreconditionRequired => Error(428, "precondition_required"),
        AccessStatus.PreconditionFailed => Results.Json(new { error = "revision_conflict", currentRevision = r.CurrentRevision }, statusCode: 412),
        _ => Error(409, r.Code ?? "conflict"),
    };

    private static object Summary(PersonalNoteSummary n) => new { id = n.Id, title = n.Title, companyId = n.CompanyId, bodyLength = n.BodyLength, revision = n.Revision, createdAtUtc = n.CreatedAtUtc, updatedAtUtc = n.UpdatedAtUtc };
    private static object View(PersonalNoteView n) => new { id = n.Id, title = n.Title, body = n.Body, companyId = n.CompanyId, revision = n.Revision, createdAtUtc = n.CreatedAtUtc, updatedAtUtc = n.UpdatedAtUtc };
    private static IResult One(PersonalNoteView n) => new Hasm.Api.Company.CompanyConfigurationEndpoints.EtagResult(n.Revision, View(n));

    /// <summary>The user of the live session, from the session item set by authentication; nothing in the request names a user.</summary>
    private static bool TryUser(HttpContext http, out Guid userId)
    {
        userId = http.Items[AuthDefaults.SessionItemKey] is AuthenticatedSession s ? s.UserId : Guid.Empty;
        return userId != Guid.Empty;
    }

    private static bool TryScope(HttpContext http, out Guid? companyId, out bool globalOnly)
    {
        companyId = null; globalOnly = false;
        var q = http.Request.Query;
        if (q.Keys.Any(k => k is not ("companyId" or "global"))) return false;
        if (q.TryGetValue("companyId", out var c))
        {
            if (c.Count != 1 || !Guid.TryParse(c[0], out var id) || id == Guid.Empty) return false;
            companyId = id;
        }
        if (q.TryGetValue("global", out var g) && (g.Count != 1 || !bool.TryParse(g[0], out globalOnly))) return false;
        return true;
    }

    private static async Task<IResult> List(HttpContext http, PersonalNoteService svc)
    {
        if (!TryUser(http, out var userId)) return Error(401, "unauthenticated");
        if (!TryScope(http, out var companyId, out var globalOnly)) return Error(400, "invalid_scope");
        if (await Hasm.Api.Auth.MfaEnforcement.RefuseNamedCompanyAsync(http, companyId) is { } mfaRefusal) return mfaRefusal;
        return Map(await svc.ListAsync(userId, new PersonalNoteFilter(companyId, globalOnly, await Hasm.Api.Auth.MfaEnforcement.HiddenCompaniesAsync(http)), http.RequestAborted), list => Results.Json(new { notes = list.Select(Summary) }));
    }

    private static async Task<IResult> Get(Guid id, HttpContext http, PersonalNoteService svc)
    {
        if (!TryUser(http, out var userId)) return Error(401, "unauthenticated");
        return Map(await svc.GetAsync(userId, id, await Hasm.Api.Auth.MfaEnforcement.HiddenCompaniesAsync(http), http.RequestAborted), One);
    }

    private static async Task<IResult> Create(CreateNoteRequest? body, HttpContext http, PersonalNoteService svc)
    {
        if (!TryUser(http, out var userId)) return Error(401, "unauthenticated");
        if (body is null) return Error(400, "invalid_body");
        if (await Hasm.Api.Auth.MfaEnforcement.RefuseNamedCompanyAsync(http, body.CompanyId) is { } mfaRefusal) return mfaRefusal;
        return Map(await svc.CreateAsync(userId, body.CompanyId, body.Title, body.Body, http.RequestAborted), n =>
        {
            http.Response.Headers.Location = $"/api/v1/me/notes/{n.Id}";
            http.Response.StatusCode = 201;
            return One(n);
        });
    }

    private static async Task<IResult> Update(Guid id, UpdateNoteRequest? body, HttpContext http, PersonalNoteService svc)
    {
        if (!TryUser(http, out var userId)) return Error(401, "unauthenticated");
        if (body is null) return Error(400, "invalid_body");
        if (!Hasm.Api.Company.CompanyConfigurationEndpoints.TryReadIfMatch(http, out var expected)) return Error(400, "invalid_if_match");
        return Map(await svc.UpdateAsync(userId, id, expected, body.Title, body.Body, http.RequestAborted, await Hasm.Api.Auth.MfaEnforcement.HiddenCompaniesAsync(http)), One);
    }

    private static async Task<IResult> Delete(Guid id, HttpContext http, PersonalNoteService svc)
    {
        if (!TryUser(http, out var userId)) return Error(401, "unauthenticated");
        if (!Hasm.Api.Company.CompanyConfigurationEndpoints.TryReadIfMatch(http, out var expected)) return Error(400, "invalid_if_match");
        return Map(await svc.DeleteAsync(userId, id, expected, http.RequestAborted, await Hasm.Api.Auth.MfaEnforcement.HiddenCompaniesAsync(http)), _ => Results.NoContent());
    }
}
