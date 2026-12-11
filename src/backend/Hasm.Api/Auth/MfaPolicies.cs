using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;

namespace Hasm.Api.Auth;

/// <summary>The session carries a second-factor proof, unless MFA is not required of its user (state None passes: D-161). Phase 4.1 S3a, D-160.</summary>
public sealed class MfaVerifiedRequirement : IAuthorizationRequirement { }

/// <summary>The session's second-factor proof is within the freshness window (<see cref="AuthOptions.MfaFreshness"/>), unless MFA is not required of its user (D-161).</summary>
public sealed class MfaFreshRequirement : IAuthorizationRequirement { }

/// <summary>The selected company's MFA policy is satisfied for this session (S3b-1b, D-167): a session whose user is subject to the policy must carry MFA; a user without an authenticator never does, so the answer is 403 <c>mfa_enrolment_required</c>.</summary>
public sealed class MfaCompanyPolicyRequirement : IAuthorizationRequirement { }

/// <summary>Both handlers read the session the authentication handler validated against the database on THIS request (never a client-supplied value).</summary>
public sealed class MfaVerifiedHandler : AuthorizationHandler<MfaVerifiedRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, MfaVerifiedRequirement requirement)
    {
        if (context.Resource is HttpContext http && http.Items[AuthDefaults.SessionItemKey] is AuthenticatedSession s
            && MfaFreshness.RequireVerified(s.MfaState, s.MfaVerifiedAtUtc) == MfaRequirementOutcome.Satisfied)
            context.Succeed(requirement);
        return Task.CompletedTask;
    }
}

public sealed class MfaCompanyPolicyHandler(ICompanyMfaPolicyEvaluator policies) : AuthorizationHandler<MfaCompanyPolicyRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, MfaCompanyPolicyRequirement requirement)
    {
        if (context.Resource is not HttpContext http || http.Items[AuthDefaults.SessionItemKey] is not AuthenticatedSession s) return;
        if (s.MfaState != MfaState.None && s.MfaVerifiedAtUtc is not null) { context.Succeed(requirement); return; }  // carries the proof: satisfied whatever the policy says, so no query
        // the decision below holds for THIS company only (possibly none): the endpoint must not serve another one (AccessEndpoints.ResolveActor compares; review H1 of PR 181)
        http.Items[MfaEnforcement.EvaluatedCompanyItemKey] = new MfaEnforcement.EvaluatedCompany(s.SelectedCompanyId);
        if (s.SelectedCompanyId is not { } company) { context.Succeed(requirement); return; }                         // no company selected: no company policy applies
        if (!await policies.RequiresMfaAsync(s.UserId, company, http.RequestAborted)) { context.Succeed(requirement); return; }
        // required: the session must carry the proof (a user with an authenticator always does, S2; a user without one cannot)
        if (s.MfaState != MfaState.None && s.MfaVerifiedAtUtc is not null) context.Succeed(requirement);
    }
}

public sealed class MfaFreshHandler(AuthOptions options, TimeProvider clock) : AuthorizationHandler<MfaFreshRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, MfaFreshRequirement requirement)
    {
        if (context.Resource is HttpContext http && http.Items[AuthDefaults.SessionItemKey] is AuthenticatedSession s
            && MfaFreshness.RequireFresh(s.MfaState, s.MfaVerifiedAtUtc, clock.GetUtcNow(), options.MfaFreshness) == MfaRequirementOutcome.Satisfied)
            context.Succeed(requirement);
        return Task.CompletedTask;
    }
}

/// <summary>An authenticated caller refused only because of an MFA requirement gets the stable answer 401 <c>mfa_step_up_required</c> (the client then calls the step-up endpoint); everything else keeps the default behaviour.</summary>
public sealed class MfaAuthorizationResultHandler : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler fallback = new();

    public Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult result)
    {
        if (!result.Succeeded && context.User.Identity?.IsAuthenticated == true && result.AuthorizationFailure is { } companyFailure
            && companyFailure.FailedRequirements.Any(r => r is MfaCompanyPolicyRequirement)
            && companyFailure.FailedRequirements.All(r => r is MfaCompanyPolicyRequirement or MfaVerifiedRequirement or MfaFreshRequirement))
        {
            // a user WITH an authenticator whose session carries no proof (a session issued before the user enrolled on another device) steps up; only a user without one must enrol (review L1 of PR 181)
            if (context.Items[AuthDefaults.SessionItemKey] is AuthenticatedSession { MfaState: not MfaState.None })
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return context.Response.WriteAsJsonAsync(new { error = "mfa_step_up_required" });
            }
            context.Response.StatusCode = StatusCodes.Status403Forbidden;                                              // the company requires MFA of this user and the user has no authenticator
            return context.Response.WriteAsJsonAsync(new { error = "mfa_enrolment_required" });
        }
        if (!result.Succeeded && context.User.Identity?.IsAuthenticated == true
            && result.AuthorizationFailure is { } failure
            && failure.FailedRequirements.Any() && failure.FailedRequirements.All(r => r is MfaVerifiedRequirement or MfaFreshRequirement))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return context.Response.WriteAsJsonAsync(new { error = "mfa_step_up_required" });
        }
        return fallback.HandleAsync(next, context, policy, result);
    }
}

/// <summary>
/// The explicit privileged endpoint set of Phase 4.1 S3a (D-162), taken ONLY from the approved plan (section 3 "Enforcement points" and "Step-up"): the access administration
/// and user administration groups carry <see cref="AuthDefaults.MfaVerifiedPolicy"/>; the named operations (role grant, state change of an identity administrator) carry
/// <see cref="AuthDefaults.MfaFreshPolicy"/>. The candidates below are NOT enforced here (the plan names the group but this slice does not invent its member routes); they are listed
/// so an endpoint-table test fails when a new route appears under an admin prefix without being classified.
/// </summary>
public static class MfaEnforcement
{
    /// <summary>The company for which <see cref="MfaCompanyPolicyHandler"/> judged the company MFA policy on this request (null = no company was selected). Set only when the decision depended on the
    /// company (a session that carries the proof satisfies every company's policy).</summary>
    public const string EvaluatedCompanyItemKey = "hasm.mfa.evaluated-company";
    public sealed record EvaluatedCompany(Guid? CompanyId);

    /// <summary>
    /// C-1 (audit F-240): the policy of a company NAMED in the scope of a user-owned route (<c>/api/v1/me/notes</c>, <c>/api/v1/me/preferences</c>) when it is not the selected company, which the pipeline judged. The same
    /// decision as <see cref="MfaCompanyPolicyHandler"/>: a session that carries the proof is served; otherwise, if the company's policy requires MFA of this user, null is returned for "serve" and a refusal
    /// (403 mfa_enrolment_required, or 401 mfa_step_up_required for a user who has an authenticator) otherwise. Asked only for a company the user is an active member of, so a company the caller cannot enter reveals nothing about
    /// its policy (the service then answers as before).
    /// </summary>
    public static async Task<IResult?> RefuseNamedCompanyAsync(HttpContext http, Guid? companyId)
    {
        if (companyId is not { } company || http.Items[AuthDefaults.SessionItemKey] is not AuthenticatedSession s) return null;
        if (s.MfaState != MfaState.None && s.MfaVerifiedAtUtc is not null) return null;
        if (s.SelectedCompanyId == company) return null;                                                      // judged by the pipeline for this request
        var ct = http.RequestAborted;
        var access = http.RequestServices.GetRequiredService<AccessService>();
        if (!(await access.ListAccessibleCompanySummariesAsync(s.UserId, ct)).Any(c => c.Id == company)) return null;
        if (!await http.RequestServices.GetRequiredService<ICompanyMfaPolicyEvaluator>().RequiresMfaAsync(s.UserId, company, ct)) return null;
        return s.MfaState != MfaState.None
            ? Results.Json(new { error = "mfa_step_up_required" }, statusCode: StatusCodes.Status401Unauthorized)
            : Results.Json(new { error = "mfa_enrolment_required" }, statusCode: StatusCodes.Status403Forbidden);
    }

    /// <summary>
    /// C-1 (review F1 of PR 670): the companies whose rows a user-owned route must NOT serve on this request, because the company's MFA policy requires MFA of this user and the session carries no proof: every
    /// company the user is an active member of, asked through the same evaluator as the pipeline. Null when the session carries the proof or nothing is hidden (no policy information about any other company is revealed:
    /// the set only ever contains companies the caller belongs to, and is only used to omit rows).
    /// </summary>
    public static async Task<IReadOnlyCollection<Guid>?> HiddenCompaniesAsync(HttpContext http)
    {
        if (http.Items[AuthDefaults.SessionItemKey] is not AuthenticatedSession s || (s.MfaState != MfaState.None && s.MfaVerifiedAtUtc is not null)) return null;
        var ct = http.RequestAborted;
        var policies = http.RequestServices.GetRequiredService<ICompanyMfaPolicyEvaluator>();
        var hidden = new List<Guid>();
        foreach (var c in await http.RequestServices.GetRequiredService<AccessService>().ListAccessibleCompanySummariesAsync(s.UserId, ct))
            if (await policies.RequiresMfaAsync(s.UserId, c.Id, ct)) hidden.Add(c.Id);
        return hidden.Count == 0 ? null : hidden;
    }

    /// <summary>Every route under these prefixes must carry the MfaVerified requirement.</summary>
    public static readonly string[] PrivilegedPrefixes = ["/api/v1/access", "/api/v1/admin/users", "/api/v1/admin/parties"];

    /// <summary>The privileged prefixes of IDENTITY administration: not company-scoped, so their routes carry the MFA requirements WITHOUT the selected company's policy
    /// (<see cref="AuthDefaults.AuthenticatedPolicy"/>, <see cref="AuthDefaults.AuthenticatedFreshPolicy"/>; review L2 of PR 181). Every other privileged prefix is company-scoped and carries the company policy too.</summary>
    public static readonly string[] IdentityAdministrationPrefixes = ["/api/v1/admin/users", "/api/v1/admin/parties"];

    /// <summary>Every one of these operations (method, route pattern as mapped) must carry the MfaFresh policy.</summary>
    public static readonly (string Method, string Pattern)[] FreshOperations =
    [
        ("POST", "/api/v1/access/assignments"),
        ("POST", "/api/v1/admin/users/{id:guid}/state"),
        ("PUT", "/api/v1/access/mfa-policy"),                                                        // S3b-1b: changing a company's MFA policy
        // audit 5.2 SA-02 (owner option A, D-571): widening an assigned role grants its new permissions to every holder at once, exactly like a new assignment; creating a role and granting membership are the other
        // privilege-granting routes of the access administration (SA-01). All three now need the same fresh proof as an assignment.
        ("POST", "/api/v1/access/roles"),
        ("PUT", "/api/v1/access/roles/{id:guid}/permissions"),
        ("POST", "/api/v1/access/members"),
    ];

    /// <summary>Admin-style prefixes that are candidates for a later slice (decided with S4's routing of privilege-granting paths); documented, not enforced.</summary>
    public static readonly string[] UnclassifiedCandidatePrefixes = [];
}
