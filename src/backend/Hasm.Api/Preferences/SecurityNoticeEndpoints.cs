using System.Globalization;
using Hasm.Api.Auth;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Identity;
using Hasm.Infrastructure.Security;

namespace Hasm.Api.Preferences;

/// <summary>
/// /api/v1/me/security-notices (Phase 4.1 S5a read side, D-102/D-575; contract <c>docs/api-contracts/security-notices.md</c>): the in-app security notices of the authenticated user. The user is ALWAYS the session's user
/// (never a parameter, header or body field); the audience (own notices, plus the administrator audience only for a verified, active, non-emergency identity administrator) is decided by <see cref="SecurityNoticeService"/>
/// from a user row whose integrity tag verifies. READ ONLY: marking a notice read needs a runtime GRANT that is not authorized yet (D-597, V-40), so no mark-read route exists. Responses are no-store (global).
/// </summary>
public static class SecurityNoticeEndpoints
{
    public static void MapSecurityNoticeEndpoints(this WebApplication app)
    {
        var g = app.MapGroup("/api/v1/me/security-notices").RequireAuthorization();
        g.MapGet("", List);
        g.MapGet("/unread-count", UnreadCount);
    }

    private static IResult Bad(string field, string code) => Results.Json(new { error = "validation_failed", fields = new[] { new { field, code } } }, statusCode: 400);

    private static bool TryUser(HttpContext http, out Guid userId)
    {
        userId = http.Items[AuthDefaults.SessionItemKey] is AuthenticatedSession s ? s.UserId : Guid.Empty;
        return userId != Guid.Empty;
    }

    private static IResult Refused<T>(AccessResult<T> r) => Results.Json(new { error = r.Code ?? "forbidden" }, statusCode: r.Status == AccessStatus.Forbidden ? 403 : 409);

    private static async Task<IResult> List(HttpContext http, SecurityNoticeService svc)
    {
        if (!TryUser(http, out var userId)) return Results.Json(new { error = "unauthenticated" }, statusCode: 401);
        var q = http.Request.Query;
        if (q.Keys.Any(k => k is not ("unread" or "take"))) return Bad("query", "invalid_value");
        var unread = false;
        if (q.TryGetValue("unread", out var u) && (u.Count != 1 || !bool.TryParse(u[0], out unread))) return Bad("unread", "invalid_value");
        var take = SecurityNoticeService.DefaultPageSize;
        if (q.TryGetValue("take", out var t))
        {
            if (t.Count != 1 || !int.TryParse(t[0], NumberStyles.None, CultureInfo.InvariantCulture, out take)) return Bad("take", "invalid_value");
            if (take < 1 || take > SecurityNoticeService.MaxPageSize) return Bad("take", "out_of_range");
        }
        var r = await svc.ListAsync(userId, unread, take, http.RequestAborted);
        return !r.IsOk ? Refused(r) : Results.Json(new
        {
            items = r.Value!.Select(n => new { id = n.Id, createdAtUtc = n.CreatedAtUtc, code = n.Code, textAr = n.TextAr, textEn = n.TextEn, forAdministrators = n.ForAdministrators, aboutYou = n.AboutYou, isRead = n.IsRead, auditEventId = n.AuditEventId }),
        });
    }

    private static async Task<IResult> UnreadCount(HttpContext http, SecurityNoticeService svc)
    {
        if (!TryUser(http, out var userId)) return Results.Json(new { error = "unauthenticated" }, statusCode: 401);
        var r = await svc.UnreadCountAsync(userId, http.RequestAborted);
        return !r.IsOk ? Refused(r) : Results.Json(new { count = r.Value, capped = r.Value >= SecurityNoticeService.MaxPageSize });
    }
}
