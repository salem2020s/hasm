using System.Text.Json;
using Hasm.Api.Access;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.PurchaseAccounting;
using Microsoft.AspNetCore.Http.Metadata;

namespace Hasm.Api.Company;

public static class PurchaseAccountingSetup
{
    public static IServiceCollection AddHasmPurchaseAccounting(this IServiceCollection services)
    {
        services.AddSingleton(sp => new PurchaseAccountingService(sp.GetRequiredService<CompanyDatabaseResolver>(), sp.GetRequiredService<CompanyAuditedTransactions>(), sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton(sp => new PurchaseAccountingManagementService(sp.GetRequiredService<AccessService>(), sp.GetRequiredService<PurchaseAccountingService>()));
        return services;
    }
}

/// <summary>
/// /api/v1/company/purchase-accounting (Phase 3.15 S4a-2; contract <c>docs/api-contracts/purchase-accounting.md</c>): the purchase accounting MAPPING (goods-received-not-invoiced, return and charge clearing accounts, tax declarations) as
/// drafts that are submitted and approved by a second person (D-206) into immutable versions. The company comes ONLY from the session; every call is authorized inside <see cref="PurchaseAccountingManagementService"/> (company-scoped
/// <c>company.purchasemappings.view</c>, <c>.configure</c>, <c>.approve</c>, held by no preset role); changes use <c>If-Match</c> with the revision (428 missing, 400 malformed, 412 stale). <b>INERT: drafting or approving a mapping posts
/// nothing and activates nothing; no application path reads it for a journal, a stock movement or an approval.</b> There is no delete route. Bodies are STRICT: an unknown, duplicate or mistyped field is refused.
/// </summary>
public static class PurchaseAccountingEndpoints
{
    public const string Root = "/api/v1/company/purchase-accounting";
    private sealed class BodyLimit : IRequestSizeLimitMetadata { public long? MaxRequestBodySize => StrictJson.MaxBytes; }

    public static void MapPurchaseAccountingEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup(Root).RequireAuthorization();
        g.AddEndpointFilter(StrictJson.CanonicalIdFilter);
        g.MapGet("/versions", Versions);
        g.MapGet("/effective", Effective);
        g.MapGet("/drafts", Drafts);
        g.MapPost("/drafts", Create).WithMetadata(new BodyLimit());
        g.MapGet("/drafts/{id:guid}", Get);
        g.MapPut("/drafts/{id:guid}", Update).WithMetadata(new BodyLimit());
        g.MapPost("/drafts/{id:guid}/submit", Submit).WithMetadata(Hasm.Api.Hosting.RequestLimits.Action);
        g.MapPost("/drafts/{id:guid}/cancel", Cancel).WithMetadata(Hasm.Api.Hosting.RequestLimits.Action);
        g.MapPost("/drafts/{id:guid}/approve", Approve).WithMetadata(Hasm.Api.Hosting.RequestLimits.Action);
        g.MapPost("/drafts/{id:guid}/reject", Reject).WithMetadata(Hasm.Api.Hosting.RequestLimits.Action);
    }

    public static string StatusName(PurchaseMappingDraftStatus s) => s switch
    {
        PurchaseMappingDraftStatus.Draft => "draft", PurchaseMappingDraftStatus.Submitted => "submitted", PurchaseMappingDraftStatus.Approved => "approved", PurchaseMappingDraftStatus.Rejected => "rejected", _ => "cancelled",
    };

    private static object TaxJson(PurchaseTaxDeclarationView t) => new { taxId = t.TaxId, recoverability = t.Recoverability, inputTaxAccountId = t.InputTaxAccountId };

    public static object DraftJson(PurchaseMappingDraftView v) => new
    {
        id = v.Id, status = StatusName(v.Status), revision = v.Revision, note = v.Note, grniAccountId = v.GrniAccountId, returnClearingAccountId = v.ReturnClearingAccountId, chargeClearingAccountId = v.ChargeClearingAccountId,
        createdBy = v.CreatedBy, createdAtUtc = v.CreatedAtUtc, lastEditedBy = v.LastEditedBy, updatedAtUtc = v.UpdatedAtUtc, submittedBy = v.SubmittedBy, submittedAtUtc = v.SubmittedAtUtc, decidedBy = v.DecidedBy,
        decidedAtUtc = v.DecidedAtUtc, decisionReason = v.DecisionReason, taxes = v.Taxes.Select(TaxJson),
    };

    public static object VersionJson(PurchaseMappingVersionView v) => new
    {
        id = v.Id, version = v.Version, draftId = v.DraftId, note = v.Note, grniAccountId = v.GrniAccountId, returnClearingAccountId = v.ReturnClearingAccountId, chargeClearingAccountId = v.ChargeClearingAccountId,
        createdBy = v.CreatedBy, lastEditedBy = v.LastEditedBy, submittedBy = v.SubmittedBy, submittedAtUtc = v.SubmittedAtUtc, approvedBy = v.ApprovedBy, approvedAtUtc = v.ApprovedAtUtc, contentHash = v.ContentHash,
        taxes = v.Taxes.Select(TaxJson),
    };

    private static bool TryGuid(JsonElement obj, string name, string path, out Guid? value, out StrictJson.Failure? failure)
    {
        value = null; failure = null;
        if (!obj.TryGetProperty(name, out var e) || e.ValueKind == JsonValueKind.Null) return true;
        if (e.ValueKind == JsonValueKind.String && e.GetString() is { Length: 36 } s && Guid.TryParseExact(s, "D", out var g)) { value = g; return true; }
        failure = new StrictJson.Failure(StrictJson.SafeField(path + name), "invalid"); return false;
    }

    /// <summary>Strict draft body: <c>note</c>, the three account ids and <c>taxes[]</c> of <c>taxId</c>, <c>recoverability</c>, <c>inputTaxAccountId</c>; nothing else (the service re-judges every account and tax against the live chart).</summary>
    public static (PurchaseMappingDraftInput? Input, StrictJson.Failure? Failure) ParseDraft(JsonElement root)
    {
        if (StrictJson.CheckProperties(root, "", "note", "grniAccountId", "returnClearingAccountId", "chargeClearingAccountId", "taxes") is { } f) return (null, f);
        if (!StrictJson.TryString(root, "note", "", out var note, out var fail)) return (null, fail);
        if (!TryGuid(root, "grniAccountId", "", out var grni, out fail)) return (null, fail);
        if (!TryGuid(root, "returnClearingAccountId", "", out var ret, out fail)) return (null, fail);
        if (!TryGuid(root, "chargeClearingAccountId", "", out var chg, out fail)) return (null, fail);
        List<PurchaseTaxDeclarationInput>? taxes = null;
        if (root.TryGetProperty("taxes", out var arr) && arr.ValueKind != JsonValueKind.Null)
        {
            if (arr.ValueKind != JsonValueKind.Array) return (null, new StrictJson.Failure("taxes", "invalid"));
            if (arr.GetArrayLength() > PurchaseAccountingService.MaxTaxes) return (null, new StrictJson.Failure("taxes", "too_many"));
            taxes = [];
            var i = 0;
            foreach (var t in arr.EnumerateArray())
            {
                var path = $"taxes[{i}].";
                if (t.ValueKind != JsonValueKind.Object) return (null, new StrictJson.Failure($"taxes[{i}]", "invalid"));
                if (StrictJson.CheckProperties(t, path, "taxId", "recoverability", "inputTaxAccountId") is { } tf) return (null, tf);
                if (!TryGuid(t, "taxId", path, out var taxId, out fail)) return (null, fail);
                if (!StrictJson.TryInt(t, "recoverability", path, out var rec, out fail)) return (null, fail);
                if (!TryGuid(t, "inputTaxAccountId", path, out var acct, out fail)) return (null, fail);
                taxes.Add(new PurchaseTaxDeclarationInput(taxId, rec ?? 0, acct));
                i++;
            }
        }
        return (new PurchaseMappingDraftInput(note, grni, ret, chg, taxes), null);
    }

    /// <summary>Strict reject body: only <c>reason</c> (a string).</summary>
    public static (string? Reason, StrictJson.Failure? Failure) ParseReason(JsonElement root)
    {
        if (StrictJson.CheckProperties(root, "", "reason") is { } f) return (null, f);
        return StrictJson.TryString(root, "reason", "", out var reason, out var fail) ? (reason, null) : (null, fail);
    }

    private static async Task<IResult> Versions(HttpContext http, AccessService access, PurchaseAccountingManagementService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        return CompanyConfigurationEndpoints.Map(await svc.ListVersionsAsync(actor!.UserId, actor.CompanyId, http.RequestAborted), v => new { versions = v.Select(VersionJson) });
    }

    private static async Task<IResult> Effective(HttpContext http, AccessService access, PurchaseAccountingManagementService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        return CompanyConfigurationEndpoints.Map(await svc.EffectiveAsync(actor!.UserId, actor.CompanyId, http.RequestAborted), VersionJson);
    }

    private static async Task<IResult> Drafts(HttpContext http, AccessService access, PurchaseAccountingManagementService svc, string? status)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        // a repeated status key is bound as one joined value the service refuses (never silently dropped); the permission is judged before the filter
        return CompanyConfigurationEndpoints.Map(await svc.ListDraftsAsync(actor!.UserId, actor.CompanyId, status, http.RequestAborted), v => new { drafts = v.Select(DraftJson) });
    }

    private static async Task<IResult> RunDraft(HttpContext http, AccessService access, bool needsRevision, Func<Guid, Guid, long?, Task<ConfigResult<PurchaseMappingDraftView>>> call)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        long? expected = null;
        if (needsRevision && !StrictJson.TryIfMatch(http, out expected)) return CompanyConfigurationEndpoints.Error(400, "invalid_if_match");
        return CompanyConfigurationEndpoints.Map(await call(actor!.UserId, actor.CompanyId, expected), DraftJson, v => v.Revision);
    }

    private static Task<IResult> Get(Guid id, HttpContext http, AccessService access, PurchaseAccountingManagementService svc) => RunDraft(http, access, false, (u, c, _) => svc.GetDraftAsync(u, c, id, http.RequestAborted));
    private static Task<IResult> Submit(Guid id, HttpContext http, AccessService access, PurchaseAccountingManagementService svc) => RunDraft(http, access, true, (u, c, rev) => svc.SubmitAsync(u, c, id, rev, http.RequestAborted));
    private static Task<IResult> Cancel(Guid id, HttpContext http, AccessService access, PurchaseAccountingManagementService svc) => RunDraft(http, access, true, (u, c, rev) => svc.CancelAsync(u, c, id, rev, http.RequestAborted));

    /// <summary>Reads and parses a body; on a body failure a caller without the permission still gets 403 (the service judges the permission first and a null input writes nothing).</summary>
    private static async Task<IResult?> BodyFailure<T>(HttpContext http, Func<Task<ConfigResult<T>>> probe, StrictJson.Failure bad) where T : class
    {
        var r = await probe();
        return r.Status == ConfigStatus.Forbidden ? CompanyConfigurationEndpoints.Map(r, _ => new { }) : StrictJson.ToResult(bad);
    }

    private static async Task<IResult> Create(HttpContext http, AccessService access, PurchaseAccountingManagementService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        var (root, bad) = await StrictJson.ReadObjectAsync(http.Request, http.RequestAborted);
        StrictJson.Failure? f = bad;
        PurchaseMappingDraftInput? input = null;
        if (root is not null) (input, f) = ParseDraft(root.Value);
        if (input is null) return (await BodyFailure(http, () => svc.CreateDraftAsync(actor!.UserId, actor.CompanyId, null, http.RequestAborted), f!))!;
        var r = await svc.CreateDraftAsync(actor!.UserId, actor.CompanyId, input, http.RequestAborted);
        return r.IsOk ? new CreatedEtag(r.Value!.Id, r.Value.Revision, DraftJson(r.Value)) : CompanyConfigurationEndpoints.Map(r, DraftJson, v => v.Revision);
    }

    private static async Task<IResult> Update(Guid id, HttpContext http, AccessService access, PurchaseAccountingManagementService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        if (!StrictJson.TryIfMatch(http, out var expected)) return CompanyConfigurationEndpoints.Error(400, "invalid_if_match");
        var (root, bad) = await StrictJson.ReadObjectAsync(http.Request, http.RequestAborted);
        StrictJson.Failure? f = bad;
        PurchaseMappingDraftInput? input = null;
        if (root is not null) (input, f) = ParseDraft(root.Value);
        if (input is null) return (await BodyFailure(http, () => svc.UpdateDraftAsync(actor!.UserId, actor.CompanyId, id, expected, null, http.RequestAborted), f!))!;
        return CompanyConfigurationEndpoints.Map(await svc.UpdateDraftAsync(actor!.UserId, actor.CompanyId, id, expected, input, http.RequestAborted), DraftJson, v => v.Revision);
    }

    private static async Task<IResult> Reject(Guid id, HttpContext http, AccessService access, PurchaseAccountingManagementService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        if (!StrictJson.TryIfMatch(http, out var expected)) return CompanyConfigurationEndpoints.Error(400, "invalid_if_match");
        var (root, bad) = await StrictJson.ReadObjectAsync(http.Request, http.RequestAborted);
        StrictJson.Failure? f = bad;
        string? reason = null;
        if (root is not null) (reason, f) = ParseReason(root.Value);
        if (f is not null)
        {
            var probe = await svc.RejectAsync(actor!.UserId, actor.CompanyId, id, null, null, http.RequestAborted);   // no revision: nothing can be written; 403 is judged first
            return probe.Status == ConfigStatus.Forbidden ? CompanyConfigurationEndpoints.Map(probe, DraftJson) : StrictJson.ToResult(f);
        }
        return CompanyConfigurationEndpoints.Map(await svc.RejectAsync(actor!.UserId, actor.CompanyId, id, expected, reason, http.RequestAborted), DraftJson, v => v.Revision);
    }

    private static async Task<IResult> Approve(Guid id, HttpContext http, AccessService access, PurchaseAccountingManagementService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        if (!StrictJson.TryIfMatch(http, out var expected)) return CompanyConfigurationEndpoints.Error(400, "invalid_if_match");
        return CompanyConfigurationEndpoints.Map(await svc.ApproveAsync(actor!.UserId, actor.CompanyId, id, expected, http.RequestAborted), VersionJson);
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
