using System.Globalization;
using System.Text.Json;
using Hasm.Api.Access;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Pricing;
using Hasm.Infrastructure.Purchasing;

namespace Hasm.Api.Company;

/// <summary>
/// /api/v1/company/purchase-documents (Phase 3.15 S1 side table; contract <c>docs/api-contracts/purchase-documents.md</c>): the purchase HEADER (supplier document number, date, reference) and the ENTERED PRICES of a purchase document. The document itself is
/// created and moved through its life by the existing commercial-documents routes (<c>purchase_order</c>); nothing here creates, submits, approves, numbers or posts a document, and the client never sends a net, total, tax or cost (any
/// extra field is refused). The company comes ONLY from the session; every call is authorized inside <see cref="PurchaseDocumentManagementService"/> (BRANCH-scoped <c>company.purchasing.view</c>, <c>.update</c>, and for prices also <c>.pricing.update</c>, held by no preset role).
/// A document of another branch, of another type or an unknown id all answer <c>404 purchase_document_not_found</c>. Changes use <c>If-Match</c> with the HEADER revision (0 = no header yet): 428 missing, 400 malformed, 412 stale.
/// Strict JSON reading is shared (see the shared helper of the reconciliation endpoint file).
/// </summary>
public static class PurchaseDocumentEndpoints
{
    public const string Root = "/api/v1/company/purchase-documents";

    public static IServiceCollection AddHasmPurchaseDocuments(this IServiceCollection services)
    {
        services.AddSingleton(sp => new PurchaseDocumentService(sp.GetRequiredService<CompanyDatabaseResolver>(), sp.GetRequiredService<CompanyAuditedTransactions>(), sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ICommercialDocumentTypeRegistry>(), sp.GetRequiredService<PricingConfigService>()));
        services.AddSingleton(sp => new PurchaseDocumentManagementService(sp.GetRequiredService<AccessService>(), sp.GetRequiredService<PurchaseDocumentService>()));
        return services;
    }

    public static void MapPurchaseDocumentEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup(Root).RequireAuthorization();
        g.AddEndpointFilter(StrictJson.CanonicalIdFilter);
        g.MapGet("/{id:guid}", Get);
        g.MapPut("/{id:guid}/header", SaveHeader).WithMetadata(Hasm.Api.Hosting.RequestLimits.Action);
        g.MapPut("/{id:guid}/prices", SetPrices).WithMetadata(new StrictJson.BodyLimit());
    }

    private static string Dec(decimal d) => d.ToString("0.0###################", CultureInfo.InvariantCulture);
    private static string D(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>The details body. Decimals are exact strings; <c>stale</c> and <c>verified</c> are the service's flags (a stale price is never evidence).</summary>
    public static object Body(PurchaseDetailsView v) => new
    {
        documentId = v.DocumentId, docType = v.DocType, branchId = v.BranchId, partyId = v.PartyId, currency = v.Currency, status = (short)v.Status,
        header = v.Header is null ? null : new
        {
            supplierDocumentNumber = v.Header.SupplierDocumentNumber, supplierDocumentDate = v.Header.SupplierDocumentDate is { } d ? D(d) : null, reference = v.Header.Reference, revision = v.Header.Revision,
            createdBy = v.Header.CreatedBy, createdAtUtc = v.Header.CreatedAtUtc, updatedBy = v.Header.UpdatedBy, updatedAtUtc = v.Header.UpdatedAtUtc,
        },
        lines = v.Lines.Select(l => new
        {
            lineNo = l.LineNo, itemId = l.ItemId, unitId = l.UnitId, quantity = Dec(l.Quantity), currency = l.Currency, unitPrice = Dec(l.UnitPrice), discountPercent = Dec(l.DiscountPercent), expectedDate = l.ExpectedDate is { } e ? D(e) : null,
            netUnitPrice = Dec(l.NetUnitPrice), lineNet = Dec(l.LineNet), priceSource = l.PriceSource, evidenceReference = l.EvidenceReference, snapshotVersion = l.SnapshotVersion, snapshotHash = l.SnapshotHash,
            sealedBy = l.SealedBy, sealedAtUtc = l.SealedAtUtc, verified = l.Verified, stale = l.Stale,
        }),
    };

    private static long? Revision(PurchaseDetailsView v) => v.Header?.Revision ?? 0L;

    /// <summary>Strict header body: exactly the fields of <see cref="PurchaseHeaderInput"/> (all optional; null clears).</summary>
    public static (PurchaseHeaderInput? Input, StrictJson.Failure? Failure) ParseHeader(JsonElement root)
    {
        if (StrictJson.CheckProperties(root, "", "supplierDocumentNumber", "supplierDocumentDate", "reference") is { } f) return (null, f);
        if (!StrictJson.TryString(root, "supplierDocumentNumber", "", out var number, out var fail)) return (null, fail);
        if (!StrictJson.TryDate(root, "supplierDocumentDate", "", out var date, out fail)) return (null, fail);
        if (!StrictJson.TryString(root, "reference", "", out var reference, out fail)) return (null, fail);
        return (new PurchaseHeaderInput(number, date, reference), null);
    }

    /// <summary>Strict prices body: <c>lines[]</c> with ONLY <c>lineNo</c>, <c>unitPrice</c>, <c>discountPercent</c>, <c>expectedDate</c>, <c>evidenceReference</c>; a net, total, tax, cost or any other field is refused.</summary>
    public static (PurchasePricesInput? Input, StrictJson.Failure? Failure) ParsePrices(JsonElement root)
    {
        if (StrictJson.CheckProperties(root, "", "lines") is { } f) return (null, f);
        if (!root.TryGetProperty("lines", out var lines) || lines.ValueKind == JsonValueKind.Null) return (new PurchasePricesInput(null), null);
        if (lines.ValueKind != JsonValueKind.Array) return (null, new StrictJson.Failure("lines", "invalid"));
        if (lines.GetArrayLength() > 500) return (null, new StrictJson.Failure("lines", "too_many"));
        var list = new List<PurchaseLinePriceInput>();
        var i = 0;
        foreach (var l in lines.EnumerateArray())
        {
            var path = $"lines[{i}].";
            if (l.ValueKind != JsonValueKind.Object) return (null, new StrictJson.Failure($"lines[{i}]", "invalid"));
            if (StrictJson.CheckProperties(l, path, "lineNo", "unitPrice", "discountPercent", "expectedDate", "evidenceReference") is { } pf) return (null, pf);
            if (!StrictJson.TryInt(l, "lineNo", path, out var no, out var fail)) return (null, fail);
            if (!StrictJson.TryDecimal(l, "unitPrice", path, out var price, out fail)) return (null, fail);
            if (!StrictJson.TryDecimal(l, "discountPercent", path, out var disc, out fail)) return (null, fail);
            if (!StrictJson.TryDate(l, "expectedDate", path, out var exp, out fail)) return (null, fail);
            if (!StrictJson.TryString(l, "evidenceReference", path, out var ev, out fail)) return (null, fail);
            list.Add(new PurchaseLinePriceInput(no, price, disc, exp, ev));
            i++;
        }
        return (new PurchasePricesInput(list), null);
    }

    private static async Task<IResult> Get(Guid id, HttpContext http, AccessService access, PurchaseDocumentManagementService svc)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        return CompanyConfigurationEndpoints.Map(await svc.GetAsync(actor!.UserId, actor.CompanyId, id, http.RequestAborted), Body, Revision);
    }

    private static async Task<IResult> Write(Guid id, HttpContext http, AccessService access, PurchaseDocumentManagementService svc,
        Func<JsonElement, (object? Input, StrictJson.Failure? Failure)> parse, Func<Guid, Guid, long?, object, Task<ConfigResult<PurchaseDetailsView>>> call)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        if (!StrictJson.TryIfMatch(http, out var expected)) return CompanyConfigurationEndpoints.Error(400, "invalid_if_match");
        var (root, bad) = await StrictJson.ReadObjectAsync(http.Request, http.RequestAborted);
        if (root is null)
        {
            // a caller who holds the permission nowhere learns nothing about the body: the service answers 403 first for an unreadable body too
            var probe = await call(actor!.UserId, actor.CompanyId, expected, null!);
            return probe.Status == ConfigStatus.Forbidden || probe.Status == ConfigStatus.NotFound ? CompanyConfigurationEndpoints.Map(probe, Body, Revision) : StrictJson.ToResult(bad!);
        }
        var (input, f) = parse(root.Value);
        if (input is null)
        {
            var probe = await call(actor!.UserId, actor.CompanyId, expected, null!);
            return probe.Status == ConfigStatus.Forbidden || probe.Status == ConfigStatus.NotFound ? CompanyConfigurationEndpoints.Map(probe, Body, Revision) : StrictJson.ToResult(f!);
        }
        return CompanyConfigurationEndpoints.Map(await call(actor!.UserId, actor.CompanyId, expected, input), Body, Revision);
    }

    private static Task<IResult> SaveHeader(Guid id, HttpContext http, AccessService access, PurchaseDocumentManagementService svc) =>
        Write(id, http, access, svc, root => { var (i, f) = ParseHeader(root); return (i, f); },
            (u, c, rev, input) => svc.SaveHeaderAsync(u, c, id, rev, input as PurchaseHeaderInput, http.RequestAborted));

    private static Task<IResult> SetPrices(Guid id, HttpContext http, AccessService access, PurchaseDocumentManagementService svc) =>
        Write(id, http, access, svc, root => { var (i, f) = ParsePrices(root); return (i, f); },
            (u, c, rev, input) => svc.SetPricesAsync(u, c, id, rev, input as PurchasePricesInput, http.RequestAborted));
}
