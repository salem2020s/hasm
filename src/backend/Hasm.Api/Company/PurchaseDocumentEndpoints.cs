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
using Microsoft.AspNetCore.Http.Metadata;

namespace Hasm.Api.Company;

/// <summary>
/// STRICT JSON body reading shared by the LW-M13 write routes (purchase documents, purchase accounting, sales documents): the content type must be JSON (415 otherwise), the body is bounded, the root must be an object, every property name
/// must be one of the allowed names (ordinal, case-sensitive; an unknown or computed field is REFUSED, never ignored), a property may appear only once, and every value must have the expected JSON type. A failure is a
/// <see cref="Failure"/> that the caller turns into <c>400 validation_failed</c> with the field and a stable code (<c>unknown_field</c>, <c>duplicate_field</c>, <c>invalid</c>, <c>required</c>, <c>invalid_json</c>).
/// </summary>
public static class StrictJson
{
    public const int MaxBytes = 64 * 1024;
    public sealed record Failure(string Field, string Code);

    /// <summary>
    /// Endpoint filter for every route with an <c>{id}</c> segment: the id must be the canonical 36-character "D" form. The framework's <c>:guid</c> constraint also accepts braces, parentheses and the 32-digit form, which a
    /// strict API must not; those answer <c>400 validation_failed</c> field <c>id</c> before any service call.
    /// </summary>
    public static ValueTask<object?> CanonicalIdFilter(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        if (http.Request.RouteValues.TryGetValue("id", out var raw) && !(Convert.ToString(raw, CultureInfo.InvariantCulture) is { Length: 36 } s && Guid.TryParseExact(s, "D", out _)))
        {
            http.Response.Headers.CacheControl = "no-store";
            return ValueTask.FromResult<object?>(Results.Json(new { error = "validation_failed", fields = new[] { new { field = "id", code = "invalid" } } }, statusCode: 400));
        }
        return next(context);
    }

    /// <summary>A field name that is safe to put in a response (short, ASCII letters, digits, dot, brackets, underscore); anything else is reported as <c>body</c>.</summary>
    public static string SafeField(string name) => name.Length is > 0 and <= 64 && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '[' or ']') ? name : "body";

    /// <summary>Reads and parses the request body as one JSON object. 415 is reported as the failure code <c>unsupported_media_type</c>.</summary>
    public static async Task<(JsonElement? Root, Failure? Failure)> ReadObjectAsync(HttpRequest request, CancellationToken ct)
    {
        if (!request.HasJsonContentType()) return (null, new Failure("body", "unsupported_media_type"));
        using var ms = new MemoryStream();
        var buffer = new byte[8192];
        int n;
        while ((n = await request.Body.ReadAsync(buffer, ct)) > 0)
        {
            if (ms.Length + n > MaxBytes) return (null, new Failure("body", "too_large"));
            ms.Write(buffer, 0, n);
        }
        return Parse(ms.ToArray());
    }

    public static (JsonElement? Root, Failure? Failure) Parse(byte[] bytes)
    {
        if (bytes.Length == 0) return (null, new Failure("body", "required"));
        try
        {
            var doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow, MaxDepth = 8 });
            return doc.RootElement.ValueKind == JsonValueKind.Object ? (doc.RootElement.Clone(), null) : (null, new Failure("body", "invalid"));
        }
        catch (JsonException) { return (null, new Failure("body", "invalid_json")); }
    }

    /// <summary>Every property must be allowed and unique. <paramref name="path"/> prefixes the field name (for example <c>lines[0].</c>).</summary>
    public static Failure? CheckProperties(JsonElement obj, string path, params string[] allowed)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in obj.EnumerateObject())
        {
            if (!allowed.Contains(p.Name, StringComparer.Ordinal)) return new Failure(SafeField(path + p.Name), "unknown_field");
            if (!seen.Add(p.Name)) return new Failure(SafeField(path + p.Name), "duplicate_field");
        }
        return null;
    }

    /// <summary>An optional string: absent or null = null; any other JSON type is refused.</summary>
    public static bool TryString(JsonElement obj, string name, string path, out string? value, out Failure? failure)
    {
        value = null; failure = null;
        if (!obj.TryGetProperty(name, out var e) || e.ValueKind == JsonValueKind.Null) return true;
        if (e.ValueKind != JsonValueKind.String) { failure = new Failure(SafeField(path + name), "invalid"); return false; }
        value = e.GetString(); return true;
    }

    /// <summary>An optional ISO date (<c>yyyy-MM-dd</c>) given as a JSON string.</summary>
    public static bool TryDate(JsonElement obj, string name, string path, out DateOnly? value, out Failure? failure)
    {
        value = null;
        if (!TryString(obj, name, path, out var s, out failure)) return false;
        if (s is null) return true;
        if (!DateOnly.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) { failure = new Failure(SafeField(path + name), "invalid"); return false; }
        value = d; return true;
    }

    /// <summary>An optional exact decimal: a JSON number or a plain decimal string (digits, one point, optional sign; no exponent, no thousands separator).</summary>
    public static bool TryDecimal(JsonElement obj, string name, string path, out decimal? value, out Failure? failure)
    {
        value = null; failure = null;
        if (!obj.TryGetProperty(name, out var e) || e.ValueKind == JsonValueKind.Null) return true;
        if (e.ValueKind == JsonValueKind.Number && e.TryGetDecimal(out var n) && !e.GetRawText().Contains('e', StringComparison.OrdinalIgnoreCase)) { value = n; return true; }
        if (e.ValueKind == JsonValueKind.String && e.GetString() is { Length: > 0 and <= 40 } s && s.All(c => char.IsAsciiDigit(c) || c is '.' or '-' or '+') && decimal.TryParse(s, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var d)) { value = d; return true; }
        failure = new Failure(SafeField(path + name), "invalid"); return false;
    }

    public static bool TryInt(JsonElement obj, string name, string path, out int? value, out Failure? failure)
    {
        value = null; failure = null;
        if (!obj.TryGetProperty(name, out var e) || e.ValueKind == JsonValueKind.Null) return true;
        if (e.ValueKind == JsonValueKind.Number && e.TryGetInt32(out var i)) { value = i; return true; }
        failure = new Failure(SafeField(path + name), "invalid"); return false;
    }

    /// <summary>The response of a body failure: 415 for the content type, 413 for an over-long body, otherwise <c>400 validation_failed</c> with the field and code.</summary>
    public static IResult ToResult(Failure f) => f.Code switch
    {
        "unsupported_media_type" => Results.Json(new { error = "unsupported_media_type" }, statusCode: 415),
        "too_large" => Results.Json(new { error = "payload_too_large" }, statusCode: 413),
        _ => Results.Json(new { error = "validation_failed", fields = new[] { new { field = f.Field, code = f.Code } } }, statusCode: 400),
    };

    /// <summary>The <c>If-Match</c> revision: absent = null (the service answers 428), malformed = false (the caller answers 400 <c>invalid_if_match</c>).</summary>
    public static bool TryIfMatch(HttpContext http, out long? revision) => CompanyConfigurationEndpoints.TryReadIfMatch(http, out revision);
}

public static class PurchaseDocumentSetup
{
    public static IServiceCollection AddHasmPurchaseDocuments(this IServiceCollection services)
    {
        services.AddSingleton(sp => new PurchaseDocumentService(sp.GetRequiredService<CompanyDatabaseResolver>(), sp.GetRequiredService<CompanyAuditedTransactions>(), sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ICommercialDocumentTypeRegistry>(), sp.GetRequiredService<PricingConfigService>()));
        services.AddSingleton(sp => new PurchaseDocumentManagementService(sp.GetRequiredService<AccessService>(), sp.GetRequiredService<PurchaseDocumentService>()));
        return services;
    }
}

/// <summary>
/// /api/v1/company/purchase-documents (Phase 3.15 S1 side table; contract <c>docs/api-contracts/purchase-documents.md</c>): the purchase HEADER (supplier document number, date, reference) and the ENTERED PRICES of a purchase document. The document itself is
/// created and moved through its life by the existing commercial-documents routes (<c>purchase_order</c>); nothing here creates, submits, approves, numbers or posts a document, and the client never sends a net, total, tax or cost (any
/// extra field is refused). The company comes ONLY from the session; every call is authorized inside <see cref="PurchaseDocumentManagementService"/> (BRANCH-scoped <c>company.purchasing.view</c>, <c>.update</c>, and for prices also <c>.pricing.update</c>, held by no preset role).
/// A document of another branch, of another type or an unknown id all answer <c>404 purchase_document_not_found</c>. Changes use <c>If-Match</c> with the HEADER revision (0 = no header yet): 428 missing, 400 malformed, 412 stale.
/// </summary>
public static class PurchaseDocumentEndpoints
{
    public const string Root = "/api/v1/company/purchase-documents";
    private sealed class BodyLimit : IRequestSizeLimitMetadata { public long? MaxRequestBodySize => StrictJson.MaxBytes; }

    public static void MapPurchaseDocumentEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup(Root).RequireAuthorization();
        g.AddEndpointFilter(StrictJson.CanonicalIdFilter);
        g.MapGet("/{id:guid}", Get);
        g.MapPut("/{id:guid}/header", SaveHeader).WithMetadata(new BodyLimit());
        g.MapPut("/{id:guid}/prices", SetPrices).WithMetadata(new BodyLimit());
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
