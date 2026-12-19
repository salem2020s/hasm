using Hasm.Api.Hosting;
using Hasm.Infrastructure.Identity;
using Microsoft.AspNetCore.Http.Metadata;

namespace Hasm.Api.Auth;

public sealed record LoginRequest(string? Login, string? Password, string? Client);
public sealed record MfaVerifyRequest(string? Challenge, string? Code, string? Client);
public sealed record MfaEnrolBeginRequest(string? Challenge, string? EnrolmentCode, string? Password, string? Client);
public sealed record MfaStepUpRequest(string? Code);
public sealed record MfaEnrolConfirmRequest(string? Challenge, string? Code, string? Client);
public sealed record ChangePasswordRequest(string? CurrentPassword, string? NewPassword);
public sealed record CreateUserRequest(string? Login, string? DisplayName, string? Password, bool IsIdentityAdministrator);
// ApprovalRequestId (D-596 M-2): the Approved request consumed when re-activating a user whose reactivation would revive a privileged grant (`Hasm.Admin approval-request-access user-reactivation`); ignored otherwise.
public sealed record SetStateRequest(string? State, Guid? ApprovalRequestId = null);

public static class AuthEndpoints
{
    private const long MaxBodyBytes = 8 * 1024;
    private sealed class BodyLimit : IRequestSizeLimitMetadata { public long? MaxRequestBodySize => MaxBodyBytes; }

    public static void MapAuthEndpoints(this WebApplication app)
    {
        var auth = app.MapGroup("/api/v1/auth");
        auth.MapPost("/login", Login).WithMetadata(new BodyLimit());
        auth.MapPost("/mfa/verify", MfaVerify).WithMetadata(new BodyLimit());
        auth.MapPost("/mfa/enrol/begin", MfaEnrolBegin).WithMetadata(new BodyLimit());
        auth.MapPost("/mfa/enrol/confirm", MfaEnrolConfirm).WithMetadata(new BodyLimit());
        auth.MapPost("/mfa/step-up", MfaStepUp).RequireAuthorization(AuthDefaults.AuthenticatedPolicy).WithMetadata(new BodyLimit());
        auth.MapPost("/logout", Logout).WithMetadata(new BodyLimit());
        auth.MapGet("/status", Status);
        auth.MapPost("/change-password", ChangePassword).RequireAuthorization(AuthDefaults.AuthenticatedPolicy).WithMetadata(new BodyLimit());

        // identity administration is not company-scoped: it keeps MfaVerified/MfaFresh but is NOT gated by the SELECTED company's MFA policy (review L2 of PR 181), so an identity administrator
        // without an authenticator who has a requiring company selected does not lose identity administration
        var admin = app.MapGroup("/api/v1/admin/users").RequireAuthorization(AuthDefaults.AdministratorPolicy, AuthDefaults.AuthenticatedPolicy);
        admin.MapPost("", CreateUser).WithMetadata(new BodyLimit());
        admin.MapPost("/{id:guid}/state", SetState).RequireAuthorization(AuthDefaults.AuthenticatedFreshPolicy).WithMetadata(new BodyLimit());
    }

    private static IResult Error(int status, string code) => Results.Json(new { error = code }, statusCode: status);

    private static object UserView(string id, string login, string displayName, bool admin) =>
        new { id, login, displayName, isIdentityAdministrator = admin };

    private static SessionClient? ParseClient(string? client) => (client ?? "web").ToLowerInvariant() switch
    {
        "web" => SessionClient.Web,
        "desktop" => SessionClient.Desktop,
        _ => null,
    };

    /// <summary>The same answers for the password step and the second step; the shared frontend reads <c>status</c> (absent on a completed login).</summary>
    private static IResult LoginResult(LoginOutcome outcome, SessionClient client, HttpContext http)
    {
        switch (outcome)
        {
            case LoginOutcome.Throttled t:
                http.Response.Headers.RetryAfter = ((int)Math.Ceiling(t.RetryAfter.TotalSeconds)).ToString();
                return Error(429, "too_many_attempts");
            case LoginOutcome.MfaRequired m:
                return Results.Json(new { status = "mfa_required", challenge = m.Challenge, challengeExpiresAtUtc = m.ChallengeExpiresAtUtc });
            case LoginOutcome.MfaEnrolmentRequired e:
                return Results.Json(new { status = "mfa_enrolment_required", challenge = e.Challenge, challengeExpiresAtUtc = e.ChallengeExpiresAtUtc });
            case LoginOutcome.MfaRecoveryRequired:
                return Results.Json(new { status = "mfa_recovery_required" });
            case LoginOutcome.Success s:
                if (client == SessionClient.Web)
                {
                    // Web: the token only ever exists in an HttpOnly cookie; it is not placed in the response body.
                    http.Response.Cookies.Append(AuthDefaults.CookieName, s.Token, new CookieOptions
                    {
                        HttpOnly = true, Secure = true, SameSite = SameSiteMode.Strict, Path = "/", IsEssential = true,
                    });
                }
                return Results.Json(new
                {
                    user = UserView(s.User.Id.ToString(), s.User.Login, s.User.DisplayName, s.User.IsIdentityAdministrator),
                    idleExpiresAtUtc = s.IdleExpiresAtUtc,
                    absoluteExpiresAtUtc = s.AbsoluteExpiresAtUtc,
                    token = client == SessionClient.Desktop ? s.Token : null,
                });
            default:
                return Error(401, "invalid_credentials");
        }
    }

    private static async Task<IResult> Login(LoginRequest? body, HttpContext http, AuthService auth)
    {
        if (body is null || string.IsNullOrEmpty(body.Login) || string.IsNullOrEmpty(body.Password)) return Error(400, "invalid_request");
        if (ParseClient(body.Client) is not { } client) return Error(400, "invalid_request");
        return LoginResult(await auth.LoginAsync(body.Login, body.Password, client, http.ClientSource(), http.RequestAborted), client, http);
    }

    /// <summary>Completes a login that needs the second factor. Identical failure for every refusal; the client and the source must match those the challenge was issued for.</summary>
    private static async Task<IResult> MfaVerify(MfaVerifyRequest? body, HttpContext http, AuthService auth)
    {
        if (body is null || string.IsNullOrEmpty(body.Challenge) || string.IsNullOrEmpty(body.Code)) return Error(400, "invalid_request");
        if (ParseClient(body.Client) is not { } client) return Error(400, "invalid_request");
        return LoginResult(await auth.CompleteMfaLoginAsync(body.Challenge, body.Code, client, http.ClientSource(), http.RequestAborted), client, http);
    }

    private static IResult EnrolResult(MfaEnrolOutcome outcome, SessionClient client, HttpContext http)
    {
        switch (outcome)
        {
            case MfaEnrolOutcome.Started s:
                // shown once; never returned again. QA-009: "manualEntry" is the fallback for a device whose authenticator app does not handle the otpauth link and for a user who cannot scan a QR code.
                return Results.Json(new
                {
                    otpauthUri = s.OtpauthUri,
                    secret = s.SecretBase32,
                    manualEntry = s.Manual is null ? null : new { issuer = s.Manual.Issuer, account = s.Manual.Account, secret = s.Manual.SecretBase32, secretGrouped = s.Manual.SecretGrouped, type = s.Manual.Type, algorithm = s.Manual.Algorithm, digits = s.Manual.Digits, periodSeconds = s.Manual.PeriodSeconds },
                });
            case MfaEnrolOutcome.Confirmed { NewSession: { } session }:
                return LoginResult(session, client, http);                                                          // BOTH modes end in a NEW session exactly like a login (a new cookie or bearer token; the old token is revoked)
            case MfaEnrolOutcome.Throttled t:
                http.Response.Headers.RetryAfter = ((int)Math.Ceiling(t.RetryAfter.TotalSeconds)).ToString();
                return Error(429, "too_many_attempts");
            default:
                return Error(401, "invalid_credentials");                                                           // one refusal for every cause
        }
    }

    /// <summary>
    /// Begins an enrolment. With a <c>challenge</c> (issued after the password step to a user who must enrol) the one-time enrolment code is required; without one the caller must have a session and re-confirm the password (D-142).
    /// The route is anonymous because the challenge, not a cookie, is the credential of the first mode; the second mode refuses callers without a live session.
    /// </summary>
    private static async Task<IResult> MfaEnrolBegin(MfaEnrolBeginRequest? body, HttpContext http, AuthService auth)
    {
        if (body is null || ParseClient(body.Client) is not { } client) return Error(400, "invalid_request");
        if (!string.IsNullOrEmpty(body.Challenge))
            return EnrolResult(await auth.BeginEnrolmentWithChallengeAsync(body.Challenge, body.EnrolmentCode, client, http.ClientSource(), http.RequestAborted), client, http);
        if (http.Items[AuthDefaults.SessionItemKey] is not AuthenticatedSession session) return Error(401, "invalid_credentials");
        if (client != session.Client) return Error(400, "invalid_request");                                    // S2 review L1: the transport of the answer is the session's own client
        return EnrolResult(await auth.BeginEnrolmentWithSessionAsync(session, body.Password, http.ClientSource(), http.RequestAborted), client, http);
    }

    /// <summary>
    /// Re-proves the second factor on the caller's live session (Phase 4.1 S3a, D-160). The code goes through the same verifier, replay protection and throttling as login.
    /// A user without MFA gets 409 <c>mfa_not_enrolled</c> (nothing to prove; the operations that need freshness pass for them, D-161).
    /// </summary>
    private static async Task<IResult> MfaStepUp(MfaStepUpRequest? body, HttpContext http, AuthService auth)
    {
        if (http.Items[AuthDefaults.SessionItemKey] is not AuthenticatedSession session) return Error(401, "unauthenticated");
        if (body is null || string.IsNullOrEmpty(body.Code)) return Error(400, "invalid_request");
        switch (await auth.StepUpAsync(session, body.Code, http.ClientSource(), http.RequestAborted))
        {
            case StepUpOutcome.Verified v: return Results.Json(new { verifiedAtUtc = v.VerifiedAtUtc });
            case StepUpOutcome.Throttled t:
                http.Response.Headers.RetryAfter = ((int)Math.Ceiling(t.RetryAfter.TotalSeconds)).ToString();
                return Error(429, "too_many_attempts");
            case StepUpOutcome.NotApplicable: return Error(409, "mfa_not_enrolled");
            default: return Error(401, "invalid_code");
        }
    }

    private static async Task<IResult> MfaEnrolConfirm(MfaEnrolConfirmRequest? body, HttpContext http, AuthService auth)
    {
        if (body is null || string.IsNullOrEmpty(body.Code) || ParseClient(body.Client) is not { } client) return Error(400, "invalid_request");
        if (!string.IsNullOrEmpty(body.Challenge))
            return EnrolResult(await auth.ConfirmEnrolmentWithChallengeAsync(body.Challenge, body.Code, client, http.ClientSource(), http.RequestAborted), client, http);
        if (http.Items[AuthDefaults.SessionItemKey] is not AuthenticatedSession session) return Error(401, "invalid_credentials");
        if (client != session.Client) return Error(400, "invalid_request");                                    // S2 review L1
        return EnrolResult(await auth.ConfirmEnrolmentWithSessionAsync(session, body.Code, http.ClientSource(), http.RequestAborted), client, http);
    }

    private static async Task<IResult> Logout(HttpContext http, AuthService auth)
    {
        // Authentication middleware has already validated the token and stored the session.
        if (http.Items[AuthDefaults.SessionItemKey] is AuthenticatedSession session)
            await auth.LogoutAsync(session.SessionId, http.RequestAborted);
        http.Response.Cookies.Delete(AuthDefaults.CookieName, new CookieOptions { HttpOnly = true, Secure = true, SameSite = SameSiteMode.Strict, Path = "/" });
        return Results.NoContent();
    }

    private static async Task<IResult> Status(HttpContext http, IdentityStore identity)
    {
        if (http.Items[AuthDefaults.SessionItemKey] is not AuthenticatedSession s) return Results.Json(new { authenticated = false });
        var requirement = await identity.GetMfaRequirementAsync(s.UserId, http.RequestAborted);
        return Results.Json(new
        {
            authenticated = true,
            user = UserView(s.UserId.ToString(), s.Login, s.DisplayName, s.IsIdentityAdministrator),
            session = new { client = s.Client.ToString().ToLowerInvariant(), idleExpiresAtUtc = s.IdleExpiresAtUtc, absoluteExpiresAtUtc = s.AbsoluteExpiresAtUtc },
            // Phase 4.1: what the shared frontend needs to render the second-factor state (the server decides; the client only shows)
            mfa = new { state = s.MfaState.ToString().ToLowerInvariant(), verified = s.MfaVerifiedAtUtc is not null, verifiedAtUtc = s.MfaVerifiedAtUtc, required = requirement.Mandatory },
        });
    }

    private static async Task<IResult> ChangePassword(ChangePasswordRequest? body, HttpContext http, AuthService auth)
    {
        if (body is null || http.Items[AuthDefaults.SessionItemKey] is not AuthenticatedSession session) return Error(400, "invalid_request");
        var result = await auth.ChangePasswordAsync(session, body.CurrentPassword, body.NewPassword, http.RequestAborted);
        return result.Status switch
        {
            ChangePasswordStatus.Changed => Results.NoContent(),
            ChangePasswordStatus.InvalidCurrentPassword => Error(400, "invalid_current_password"),
            ChangePasswordStatus.Throttled => Error(429, "too_many_attempts"),
            _ => Results.Json(new { error = "weak_password", problems = result.PasswordProblems }, statusCode: 400),
        };
    }

    private static async Task<IResult> CreateUser(CreateUserRequest? body, AuthService auth, HttpContext http)
    {
        if (body is null) return Error(400, "invalid_request");
        var result = await auth.CreateUserAsync(body.Login, body.DisplayName, body.Password, body.IsIdentityAdministrator, http.RequestAborted,
            http.Items[AuthDefaults.SessionItemKey] is AuthenticatedSession actor ? actor.UserId : null);
        return result.Status switch
        {
            CreateUserStatus.Created => Results.Json(
                new { id = result.User!.Id, login = result.User.Login, displayName = result.User.DisplayName, state = "Active", isIdentityAdministrator = result.User.IsIdentityAdministrator },
                statusCode: 201),
            CreateUserStatus.ApprovalRequired => Error(403, "admin_approval_required"),   // H2: the identity-administrator flag is never accepted on creation (Phase 4.1 S4)
            CreateUserStatus.LoginTaken => Error(409, "login_taken"),
            CreateUserStatus.InvalidLogin => Error(400, "invalid_login"),
            CreateUserStatus.InvalidDisplayName => Error(400, "invalid_display_name"),
            _ => Results.Json(new { error = "weak_password", problems = result.PasswordProblems }, statusCode: 400),
        };
    }

    private static async Task<IResult> SetState(Guid id, SetStateRequest? body, HttpContext http, AuthService auth)
    {
        var state = body?.State?.ToLowerInvariant() switch
        {
            "active" => (UserState?)UserState.Active,
            "disabled" => UserState.Disabled,
            "locked" => UserState.Locked,
            _ => null,
        };
        if (state is null || http.Items[AuthDefaults.SessionItemKey] is not AuthenticatedSession actor) return Error(400, "invalid_request");
        // D-596 M-2: the claim names the signed-in user as executor (never the approver or the target). No approval service or no id: no claim (the store then refuses fail closed when an approval is needed).
        var claim = body?.ApprovalRequestId is { } requestId && requestId != Guid.Empty && http.RequestServices.GetService<Hasm.Infrastructure.Access.AccessService>()?.Approvals is { } approvals
            ? new Hasm.Infrastructure.Approvals.ApprovalClaim(approvals, requestId, $"user:{actor.UserId:D}") { ExecutorUserId = actor.UserId } : null;
        return await auth.SetUserStateAsync(actor.UserId, id, state.Value, http.RequestAborted, claim) switch
        {
            AuthService.SetStateStatus.Changed => Results.NoContent(),
            AuthService.SetStateStatus.OwnAccount => Error(409, "cannot_change_own_state"),
            AuthService.SetStateStatus.LastCompanyAdministrator => Error(409, "last_company_administrator"),
            AuthService.SetStateStatus.LastIdentityAdministrator => Error(409, "last_identity_administrator"),
            AuthService.SetStateStatus.ActorNotActive => Error(403, "forbidden"),
            // H2 (Phase 4.1 S4): re-activating an identity administrator is a sensitive grant. Until slice S4b adds the approval endpoints and the request id on this route, it is refused here (fail closed); see docs/PHASE-4.1-S4-PLAN.md section 7.
            AuthService.SetStateStatus.ApprovalRequired or AuthService.SetStateStatus.ApprovalRefused => Error(409, "admin_approval_required"),
            // review F-4: name the companies so the request can be filed (`Hasm.Admin approval-request-access user-reactivation <login> --executor <login> --companies <ids> --operator <login>`); the caller is an identity administrator
            AuthService.SetStateStatus.ReactivationApprovalRequired => Results.Json(new { error = "reactivation_approval_required", companies = await auth.PrivilegedReactivationCompaniesAsync(id, http.RequestAborted) }, statusCode: 403),
            AuthService.SetStateStatus.ReactivationApprovalRefused => Error(403, claim?.RefusalCode is { } refusal && RefusalCodes.Contains(refusal) ? refusal : "approval_refused"),
            _ => Error(404, "not_found"),
        };
    }

    // The stable refusal codes of the claim that may be relayed (all translated); anything else is the generic approval_refused.
    private static readonly HashSet<string> RefusalCodes = new(StringComparer.Ordinal)
    {
        "approval_not_found", "not_approved", "expired", "already_executed", "payload_mismatch", "executor_is_approver", "executor_is_target", "approver_no_longer_eligible", "requester_no_longer_eligible",
        "cooling_off", "epoch_mismatch", "operation_mismatch", "conflict", "approval_payload_too_large", "executor_required",
    };
}
