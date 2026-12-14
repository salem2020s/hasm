using System.Text.Json;
using Hasm.Api.Access;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Sales;
using Microsoft.AspNetCore.Http.Metadata;

namespace Hasm.Api.Company;

public static class SalesDocumentSetup
{
    public static IServiceCollection AddHasmSalesDocuments(this IServiceCollection services)
    {
        services.AddSingleton(sp => new SalesDocumentService(sp.GetRequiredService<CompanyDatabaseResolver>(), sp.GetRequiredService<CompanyAuditedTransactions>(), sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ICommercialDocumentTypeRegistry>()));
        services.AddSingleton(sp => new SalesDocumentManagementService(sp.GetRequiredService<AccessService>(), sp.GetRequiredService<SalesDocumentService>()));
        return services;
    }
}

/// <summary>
/// /api/v1/company/sales-documents (Phase 3.16 S1 side table; contract <c>docs/api-contracts/sales-documents.md</c>): the sales HEADER (reference, customer reference, representative) of a sales document. <b>INERT today: production registers NO sales
/// document type, so every id answers <c>404 sales_document_not_found</c>; activation is a later slice.</b> The document itself is created by the commercial-documents routes; nothing here creates, approves, numbers, prices or posts. The company
/// comes ONLY from the session; every call is authorized inside <see cref="SalesDocumentManagementService"/> (BRANCH-scoped <c>company.sales.view</c> and <c>.update</c>, held by no preset role). A document of another branch, of another type or an
/// unknown id all answer 404. Changes use <c>If-Match</c> with the HEADER revision (0 = no header yet): 428 missing, 400 malformed, 412 stale. Bodies are STRICT (unknown, duplicate or mistyped fields are refused).
/// </summary>
public static class SalesDocumentEndpoints
{
    public const string Root = "/api/v1/company/sales-documents";
    private sealed class BodyLimit : IRequestSizeLimitMetadata { public long? MaxRequestBodySize => StrictJson.MaxBytes; }

    public static void MapSalesDocumentEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup(Root).RequireAuthorization();
        g.AddEndpointFilter(StrictJson.CanonicalIdFilter);
        g.MapGet("/{id:guid}", Get);
        g.MapPut("/{id:guid}/header", SaveHeader).WithMetadata(new BodyLimit());
    }

    public static object Body(SalesDetailsView v) => new
    {
        documentId = v.DocumentId, docType = v.DocType, branchId = v.BranchId, partyId = v.PartyId, currency = v.Currency, status = (short)v.Status,
        header = v.Header is null ? null : new
        {
            reference = v.Header.Reference, customerReference = v.Header.CustomerReference, representativeId = v.Header.RepresentativeId, revision = v.Header.Revision,
            createdBy = v.Header.CreatedBy, createdAtUtc = v.Header.CreatedAtUtc, updatedBy = v.Header.UpdatedBy, updatedAtUtc = v.Header.UpdatedAtUtc,
        },
    };

    private static long? Revision(SalesDetailsView v) => v.Header?.Revision ?? 0L;

    /// <summary>Strict header body: exactly the fields of <see cref="SalesHeaderInput"/> (all optional; null clears).</summary>
    public static (SalesHeaderInput? Input, StrictJson.Failure? Failure) ParseHeader(JsonElement root)
    {
        if (StrictJson.CheckProperties(root, "", "reference", "customerReference", "representativeId") is { } f) return (null, f);
        if (!StrictJson.TryString(root, "reference", "", out var reference, out var fail)) return (null, fail);
        if (!StrictJson.TryString(root, "customerReference", "", out var customer, out fail)) return (null, fail);
        Guid? rep = null;
        if (root.TryGetProperty("representativeId", out var e) && e.ValueKind != JsonValueKind.Null)
        {
            if (e.ValueKind == JsonValueKind.String && e.GetString() is { Length: 36 } s && Guid.TryParseExact(s, "D", out var g)) rep = g;
            else return (null, new StrictJson.Failure("representativeId", "invalid"));
        }
        return (new SalesHeaderInput(reference, customer, rep), null);
    }

    private static async Task<IResult> Get(Guid id, HttpContext http, AccessService access, SalesDocumentManagementService svc, ICommercialDocumentTypeRegistry types)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        var result = await svc.GetAsync(actor!.UserId, actor.CompanyId, id, http.RequestAborted);
        // fail closed (INERT until activation): a document whose type the host's registry does not register is not served as a sales document, exactly like the write path (the service reads by the type list, not the registry)
        if (result.Status == ConfigStatus.Ok && !types.IsRegistered(result.Value!.DocType)) return CompanyConfigurationEndpoints.Error(404, "sales_document_not_found");
        return CompanyConfigurationEndpoints.Map(result, Body, Revision);
    }

    private static async Task<IResult> SaveHeader(Guid id, HttpContext http, AccessService access, SalesDocumentManagementService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        if (!StrictJson.TryIfMatch(http, out var expected)) return CompanyConfigurationEndpoints.Error(400, "invalid_if_match");
        var (root, bad) = await StrictJson.ReadObjectAsync(http.Request, http.RequestAborted);
        StrictJson.Failure? f = bad;
        SalesHeaderInput? input = null;
        if (root is not null) (input, f) = ParseHeader(root.Value);
        if (input is null)
        {
            // a caller who may not see the document learns nothing about the body: the service answers 403/404 first, and a null input writes nothing
            var probe = await svc.SaveHeaderAsync(actor!.UserId, actor.CompanyId, id, expected, null, http.RequestAborted);
            return probe.Status is ConfigStatus.Forbidden or ConfigStatus.NotFound ? CompanyConfigurationEndpoints.Map(probe, Body, Revision) : StrictJson.ToResult(f!);
        }
        return CompanyConfigurationEndpoints.Map(await svc.SaveHeaderAsync(actor!.UserId, actor.CompanyId, id, expected, input, http.RequestAborted), Body, Revision);
    }
}
