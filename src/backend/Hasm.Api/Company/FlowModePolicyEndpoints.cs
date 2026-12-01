using Hasm.Api.Access;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.FlowMode;
using Microsoft.AspNetCore.Http.Metadata;

namespace Hasm.Api.Company;

public static class FlowModePolicySetup
{
    public static IServiceCollection AddHasmFlowModePolicy(this IServiceCollection services)
    {
        services.AddSingleton(sp => new FlowModePolicyService(sp.GetRequiredService<CompanyDatabaseResolver>(), sp.GetRequiredService<CompanyAuditedTransactions>(), sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton(sp => new FlowModePolicyManagementService(sp.GetRequiredService<AccessService>(), sp.GetRequiredService<FlowModePolicyService>()));
        return services;
    }
}

/// <summary>
/// /api/v1/company/flow-mode: the company mode policy per business flow (Phase 3.13 G7, D-273, D-313, D-314, D-317). The company comes ONLY from the server-side session; every call is authorized inside
/// <see cref="FlowModePolicyManagementService"/> (company-scoped <c>company.flowmode.view</c>, <c>.configure</c> and <c>.approve</c>, held by no preset role); changes use <c>If-Match</c> with the revision (428 missing, 412 stale).
/// Drafting and approving a policy activates NOTHING: no document type has a flow yet, so documents behave exactly as before. There is no delete route and no route that writes a type's flow.
/// </summary>
public static class FlowModePolicyEndpoints
{
    private const string Root = "/api/v1/company/flow-mode";
    private sealed class BodyLimit : IRequestSizeLimitMetadata { public long? MaxRequestBodySize => 16 * 1024; }
    public sealed record DraftBody(string? Flow, bool? AllowDirect, bool? AllowSeparate, string? Reason, string? AcknowledgementText);
    public sealed record ReasonBody(string? Reason);

    public static void MapFlowModePolicyEndpoints(this WebApplication app)
    {
        var g = app.MapGroup(Root).RequireAuthorization();
        g.MapGet("/policies", Policies);
        g.MapGet("/effective", Effective);
        g.MapGet("/drafts", Drafts);
        g.MapPost("/drafts", Create).WithMetadata(new BodyLimit());
        g.MapGet("/drafts/{id:guid}", Get);
        g.MapPut("/drafts/{id:guid}", Update).WithMetadata(new BodyLimit());
        g.MapPost("/drafts/{id:guid}/submit", Submit).WithMetadata(Hasm.Api.Hosting.RequestLimits.Action);
        g.MapPost("/drafts/{id:guid}/approve", Approve).WithMetadata(Hasm.Api.Hosting.RequestLimits.Action);
        g.MapPost("/drafts/{id:guid}/reject", Reject).WithMetadata(new BodyLimit());
        g.MapPost("/drafts/{id:guid}/cancel", Cancel).WithMetadata(Hasm.Api.Hosting.RequestLimits.Action);
    }

    private static string StatusName(FlowModeDraftStatus s) => s switch { FlowModeDraftStatus.Draft => "draft", FlowModeDraftStatus.Submitted => "submitted", FlowModeDraftStatus.Approved => "approved", FlowModeDraftStatus.Rejected => "rejected", _ => "cancelled" };

    private static FlowModeDraftInput Input(DraftBody? b) => new(b?.Flow, b?.AllowDirect ?? false, b?.AllowSeparate ?? false, b?.Reason, b?.AcknowledgementText);

    private static object DraftJson(FlowModeDraftView v) => new
    {
        id = v.Id, flow = v.Flow, allowDirect = v.AllowDirect, allowSeparate = v.AllowSeparate, reason = v.Reason, acknowledgementText = v.AcknowledgementText, status = StatusName(v.Status), revision = v.Revision,
        createdBy = v.CreatedBy, createdAtUtc = v.CreatedAtUtc, lastEditedBy = v.LastEditedBy, updatedAtUtc = v.UpdatedAtUtc, submittedBy = v.SubmittedBy, submittedAtUtc = v.SubmittedAtUtc,
        decidedBy = v.DecidedBy, decidedAtUtc = v.DecidedAtUtc, decisionReason = v.DecisionReason,
    };

    private static object PolicyJson(FlowModePolicyView v) => new
    {
        id = v.Id, flow = v.Flow, version = v.Version, allowDirect = v.AllowDirect, allowSeparate = v.AllowSeparate, reason = v.Reason, acknowledgementText = v.AcknowledgementText, createdBy = v.CreatedBy,
        lastEditedBy = v.LastEditedBy, submittedBy = v.SubmittedBy, submittedAtUtc = v.SubmittedAtUtc, approvedBy = v.ApprovedBy, approvedAtUtc = v.ApprovedAtUtc, draftId = v.DraftId, contentHash = v.ContentHash,
    };

    private static async Task<IResult> RunDraft(HttpContext http, AccessService access, bool needsRevision, Func<Guid, Guid, long?, Task<ConfigResult<FlowModeDraftView>>> call)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        long? expected = null;
        if (needsRevision && !CompanyConfigurationEndpoints.TryReadIfMatch(http, out expected)) return CompanyConfigurationEndpoints.Error(400, "invalid_if_match");
        return CompanyConfigurationEndpoints.Map(await call(actor!.UserId, actor.CompanyId, expected), DraftJson, v => v.Revision);
    }

    private static async Task<IResult> Drafts(HttpContext http, AccessService access, FlowModePolicyManagementService svc, string? flow, string? status)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        FlowModeDraftStatus? st = status switch { "draft" => FlowModeDraftStatus.Draft, "submitted" => FlowModeDraftStatus.Submitted, "approved" => FlowModeDraftStatus.Approved, "rejected" => FlowModeDraftStatus.Rejected, "cancelled" => FlowModeDraftStatus.Cancelled, _ => null };
        if ((status is not null && st is null) || (flow is not null && !BusinessFlows.IsKnown(flow))) return CompanyConfigurationEndpoints.Error(400, "invalid_request");
        return CompanyConfigurationEndpoints.Map(await svc.ListDraftsAsync(actor!.UserId, actor.CompanyId, flow, st, http.RequestAborted), v => new { drafts = v.Select(DraftJson) });
    }

    private static async Task<IResult> Policies(HttpContext http, AccessService access, FlowModePolicyManagementService svc, string? flow)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        if (flow is not null && !BusinessFlows.IsKnown(flow)) return CompanyConfigurationEndpoints.Error(400, "invalid_request");
        return CompanyConfigurationEndpoints.Map(await svc.ListPoliciesAsync(actor!.UserId, actor.CompanyId, flow, http.RequestAborted), v => new { policies = v.Select(PolicyJson) });
    }

    private static async Task<IResult> Effective(HttpContext http, AccessService access, FlowModePolicyManagementService svc, string? flow)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        return CompanyConfigurationEndpoints.Map(await svc.EffectiveAsync(actor!.UserId, actor.CompanyId, flow ?? "", http.RequestAborted), PolicyJson);
    }

    private static Task<IResult> Get(Guid id, HttpContext http, AccessService access, FlowModePolicyManagementService svc) => RunDraft(http, access, false, (u, c, _) => svc.GetDraftAsync(u, c, id, http.RequestAborted));

    private static async Task<IResult> Create(DraftBody? body, HttpContext http, AccessService access, FlowModePolicyManagementService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        var r = await svc.CreateDraftAsync(actor!.UserId, actor.CompanyId, body is null ? null : Input(body), http.RequestAborted);
        return r.IsOk ? new CreatedEtag(r.Value!.Id, r.Value.Revision, DraftJson(r.Value)) : CompanyConfigurationEndpoints.Map(r, DraftJson, v => v.Revision);
    }

    private static Task<IResult> Update(Guid id, DraftBody? body, HttpContext http, AccessService access, FlowModePolicyManagementService svc) =>
        RunDraft(http, access, true, (u, c, rev) => svc.UpdateDraftAsync(u, c, id, rev, body is null ? null : Input(body), http.RequestAborted));
    private static Task<IResult> Submit(Guid id, HttpContext http, AccessService access, FlowModePolicyManagementService svc) => RunDraft(http, access, true, (u, c, rev) => svc.SubmitAsync(u, c, id, rev, http.RequestAborted));
    private static Task<IResult> Cancel(Guid id, HttpContext http, AccessService access, FlowModePolicyManagementService svc) => RunDraft(http, access, true, (u, c, rev) => svc.CancelAsync(u, c, id, rev, http.RequestAborted));
    private static Task<IResult> Reject(Guid id, ReasonBody? body, HttpContext http, AccessService access, FlowModePolicyManagementService svc) => RunDraft(http, access, true, (u, c, rev) => svc.RejectAsync(u, c, id, rev, body?.Reason, http.RequestAborted));

    private static async Task<IResult> Approve(Guid id, HttpContext http, AccessService access, FlowModePolicyManagementService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        if (!CompanyConfigurationEndpoints.TryReadIfMatch(http, out var expected)) return CompanyConfigurationEndpoints.Error(400, "invalid_if_match");
        return CompanyConfigurationEndpoints.Map(await svc.ApproveAsync(actor!.UserId, actor.CompanyId, id, expected, http.RequestAborted), PolicyJson);
    }

    private sealed class CreatedEtag(Guid id, long revision, object body) : IResult
    {
        public Task ExecuteAsync(HttpContext httpContext)
        {
            httpContext.Response.Headers.ETag = $"\"{revision}\"";
            httpContext.Response.Headers.Location = $"{Root}/drafts/{id}";
            httpContext.Response.StatusCode = StatusCodes.Status201Created;
            return httpContext.Response.WriteAsJsonAsync(body);
        }
    }
}
