using Hasm.Api.Access;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CommercialAccounting;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Microsoft.AspNetCore.Http.Metadata;

namespace Hasm.Api.Company;

public static class CommercialAccountingSetup
{
    public static IServiceCollection AddHasmCommercialAccounting(this IServiceCollection services)
    {
        services.AddSingleton(sp => new CommercialAccountingService(sp.GetRequiredService<CompanyDatabaseResolver>(), sp.GetRequiredService<CompanyAuditedTransactions>(), sp.GetRequiredService<ICommercialDocumentTypeRegistry>(), sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton(sp => new CommercialAccountingManagementService(sp.GetRequiredService<AccessService>(), sp.GetRequiredService<CommercialAccountingService>()));
        services.AddSingleton(sp => new CogsReclassRecreateService(sp.GetRequiredService<CompanyAuditedTransactions>(), sp.GetRequiredService<Hasm.Infrastructure.Ledger.JournalService>(), new DbCogsReclassFactsReader(), sp.GetRequiredService<CommercialClearingOptions>()));
        services.AddSingleton(sp => new CogsReclassRecreateManagementService(sp.GetRequiredService<AccessService>(), sp.GetRequiredService<CogsReclassRecreateService>()));
        return services;
    }
}

/// <summary>
/// /api/v1/company/commercial-accounting: the commercial accounting mapping and recognition policies per document type (Phase 3.13 S4a, D-322). The company comes ONLY from the server-side session; every call is authorized inside
/// <see cref="CommercialAccountingManagementService"/> (company-scoped <c>company.commercialaccounting.view</c>, <c>.configure</c> and <c>.approve</c>, held by no preset role); changes use <c>If-Match</c> with the revision (428 missing, 412 stale).
/// Drafting and approving a mapping POSTS NOTHING and activates nothing: no application path reads it for a journal yet. There is no delete route.
/// </summary>
public static class CommercialAccountingEndpoints
{
    private const string Root = "/api/v1/company/commercial-accounting";
    private sealed class BodyLimit : IRequestSizeLimitMetadata { public long? MaxRequestBodySize => 64 * 1024; }
    public sealed record LineBody(string? DocType, int? RevenueTrigger, int? TaxTrigger, int? DiscountPresentation, Guid? RevenueAccountId, Guid? ReceivableAccountId, Guid? UnbilledReceivableAccountId, Guid? DiscountAccountId, Guid? TaxOutputAccountId, Guid? CogsAccountId);
    public sealed record DraftBody(string? Note, List<LineBody>? Lines);
    public sealed record ReasonBody(string? Reason);

    public static void MapCommercialAccountingEndpoints(this WebApplication app)
    {
        var g = app.MapGroup(Root).RequireAuthorization();
        g.MapGet("/versions", Versions);
        g.MapGet("/effective", Effective);
        g.MapGet("/drafts", Drafts);
        g.MapPost("/drafts", Create).WithMetadata(new BodyLimit());
        g.MapGet("/drafts/{id:guid}", Get);
        g.MapPut("/drafts/{id:guid}", Update).WithMetadata(new BodyLimit());
        g.MapPost("/drafts/{id:guid}/submit", Submit).WithMetadata(Hasm.Api.Hosting.RequestLimits.Action);
        g.MapPost("/drafts/{id:guid}/approve", Approve).WithMetadata(Hasm.Api.Hosting.RequestLimits.Action);
        g.MapPost("/drafts/{id:guid}/reject", Reject).WithMetadata(Hasm.Api.Hosting.RequestLimits.Action);
        g.MapPost("/drafts/{id:guid}/cancel", Cancel).WithMetadata(Hasm.Api.Hosting.RequestLimits.Action);
        // S4d3-5j (D-473): manual re-creation of a cancelled cost of goods sold reclassification journal; only company.commercialaccounting.recreate; If-Match = the attempt number the caller saw (428 missing, 412 stale)
        g.MapPost("/documents/{id:guid}/cogs-reclass/recreate", RecreateCogsReclass).WithMetadata(Hasm.Api.Hosting.RequestLimits.Action);
    }

    private static string StatusName(MappingDraftStatus s) => s switch { MappingDraftStatus.Draft => "draft", MappingDraftStatus.Submitted => "submitted", MappingDraftStatus.Approved => "approved", MappingDraftStatus.Rejected => "rejected", _ => "cancelled" };

    private static MappingDraftInput Input(DraftBody? b) => new(b?.Note, b?.Lines?.Select(l => new MappingLineInput(l.DocType, l.RevenueTrigger ?? 0, l.TaxTrigger ?? -1, l.DiscountPresentation ?? 0, l.RevenueAccountId, l.ReceivableAccountId, l.UnbilledReceivableAccountId, l.DiscountAccountId, l.TaxOutputAccountId, l.CogsAccountId)).ToList());

    private static object LineJson(MappingLineView l) => new { docType = l.DocType, revenueTrigger = l.RevenueTrigger, taxTrigger = l.TaxTrigger, discountPresentation = l.DiscountPresentation, revenueAccountId = l.RevenueAccountId, receivableAccountId = l.ReceivableAccountId,
        unbilledReceivableAccountId = l.UnbilledReceivableAccountId, discountAccountId = l.DiscountAccountId, taxOutputAccountId = l.TaxOutputAccountId, cogsAccountId = l.CogsAccountId };

    private static object DraftJson(MappingDraftView v) => new
    {
        id = v.Id, status = StatusName(v.Status), revision = v.Revision, note = v.Note, createdBy = v.CreatedBy, createdAtUtc = v.CreatedAtUtc, lastEditedBy = v.LastEditedBy, updatedAtUtc = v.UpdatedAtUtc, submittedBy = v.SubmittedBy,
        submittedAtUtc = v.SubmittedAtUtc, decidedBy = v.DecidedBy, decidedAtUtc = v.DecidedAtUtc, decisionReason = v.DecisionReason, lines = v.Lines.Select(LineJson),
    };

    private static object VersionJson(MappingVersionView v) => new
    {
        id = v.Id, version = v.Version, draftId = v.DraftId, note = v.Note, createdBy = v.CreatedBy, lastEditedBy = v.LastEditedBy, submittedBy = v.SubmittedBy, submittedAtUtc = v.SubmittedAtUtc, approvedBy = v.ApprovedBy,
        approvedAtUtc = v.ApprovedAtUtc, contentHash = v.ContentHash, lines = v.Lines.Select(LineJson),
    };

    private static async Task<IResult> RunDraft(HttpContext http, AccessService access, bool needsRevision, Func<Guid, Guid, long?, Task<ConfigResult<MappingDraftView>>> call)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        long? expected = null;
        if (needsRevision && !CompanyConfigurationEndpoints.TryReadIfMatch(http, out expected)) return CompanyConfigurationEndpoints.Error(400, "invalid_if_match");
        return CompanyConfigurationEndpoints.Map(await call(actor!.UserId, actor.CompanyId, expected), DraftJson, v => v.Revision);
    }

    private static async Task<IResult> Drafts(HttpContext http, AccessService access, CommercialAccountingManagementService svc, string? status)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        return CompanyConfigurationEndpoints.Map(await svc.ListDraftsAsync(actor!.UserId, actor.CompanyId, status, http.RequestAborted), v => new { drafts = v.Select(DraftJson) });   // the permission is judged before the filter
    }

    private static async Task<IResult> Versions(HttpContext http, AccessService access, CommercialAccountingManagementService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        return CompanyConfigurationEndpoints.Map(await svc.ListVersionsAsync(actor!.UserId, actor.CompanyId, http.RequestAborted), v => new { versions = v.Select(VersionJson) });
    }

    private static async Task<IResult> Effective(HttpContext http, AccessService access, CommercialAccountingManagementService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        return CompanyConfigurationEndpoints.Map(await svc.EffectiveAsync(actor!.UserId, actor.CompanyId, http.RequestAborted), VersionJson);
    }

    private static Task<IResult> Get(Guid id, HttpContext http, AccessService access, CommercialAccountingManagementService svc) => RunDraft(http, access, false, (u, c, _) => svc.GetDraftAsync(u, c, id, http.RequestAborted));

    private static async Task<IResult> Create(DraftBody? body, HttpContext http, AccessService access, CommercialAccountingManagementService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        var r = await svc.CreateDraftAsync(actor!.UserId, actor.CompanyId, body is null ? null : Input(body), http.RequestAborted);
        return r.IsOk ? new CreatedEtag(r.Value!.Id, r.Value.Revision, DraftJson(r.Value)) : CompanyConfigurationEndpoints.Map(r, DraftJson, v => v.Revision);
    }

    private static Task<IResult> Update(Guid id, DraftBody? body, HttpContext http, AccessService access, CommercialAccountingManagementService svc) =>
        RunDraft(http, access, true, (u, c, rev) => svc.UpdateDraftAsync(u, c, id, rev, body is null ? null : Input(body), http.RequestAborted));
    private static Task<IResult> Submit(Guid id, HttpContext http, AccessService access, CommercialAccountingManagementService svc) => RunDraft(http, access, true, (u, c, rev) => svc.SubmitAsync(u, c, id, rev, http.RequestAborted));
    private static Task<IResult> Cancel(Guid id, HttpContext http, AccessService access, CommercialAccountingManagementService svc) => RunDraft(http, access, true, (u, c, rev) => svc.CancelAsync(u, c, id, rev, http.RequestAborted));
    private static Task<IResult> Reject(Guid id, ReasonBody? body, HttpContext http, AccessService access, CommercialAccountingManagementService svc) => RunDraft(http, access, true, (u, c, rev) => svc.RejectAsync(u, c, id, rev, body?.Reason, http.RequestAborted));

    private static async Task<IResult> Approve(Guid id, HttpContext http, AccessService access, CommercialAccountingManagementService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        if (!CompanyConfigurationEndpoints.TryReadIfMatch(http, out var expected)) return CompanyConfigurationEndpoints.Error(400, "invalid_if_match");
        return CompanyConfigurationEndpoints.Map(await svc.ApproveAsync(actor!.UserId, actor.CompanyId, id, expected, http.RequestAborted), VersionJson);
    }

    private static async Task<IResult> RecreateCogsReclass(Guid id, HttpContext http, AccessService access, CogsReclassRecreateManagementService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        if (!CompanyConfigurationEndpoints.TryReadIfMatch(http, out var expected)) return CompanyConfigurationEndpoints.Error(400, "invalid_if_match");
        return CompanyConfigurationEndpoints.Map(await svc.RecreateAsync(actor!.UserId, actor.CompanyId, id, expected, http.RequestAborted), v => new { documentId = v.DocumentId, attempt = v.Attempt, journalEntryId = v.JournalEntryId, previousJournalEntryId = v.PreviousJournalEntryId }, v => v.Attempt);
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
