using System.Globalization;
using System.Text.Json;
using Hasm.Api.Access;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.PrintTemplates;
using Hasm.Infrastructure.PrintTemplates.Documents;
using Microsoft.AspNetCore.Http.Metadata;

namespace Hasm.Api.Company;

/// <summary>
/// /api/v1/company/print/templates (Phase 3.26 P3; contract <c>docs/api-contracts/print-templates.md</c>): list and read templates and versions, create a template, check a draft body (pure, nothing persisted), publish a version
/// (validated against the allow-listed dictionary, immutable afterwards), retire and reactivate. Company and actor come ONLY from the server session; permissions <c>company.printtemplates.design|publish|retire|print</c>; 501 <c>print_not_enabled</c> until
/// they are registered; <c>no-store</c>; unknown query or body properties are 400. The lifecycle rules live in <see cref="PrintTemplateLifecycle"/>, not here.
/// </summary>
public static class PrintTemplateEndpoints
{
    internal const long MaxBodyBytes = 1_300_000;   // PrintTemplateService.MaxBodyChars (1 MiB of body) plus the envelope
    private sealed class BodyLimit : IRequestSizeLimitMetadata { public long? MaxRequestBodySize => MaxBodyBytes; }
    private sealed class SmallBodyLimit : IRequestSizeLimitMetadata { public long? MaxRequestBodySize => 8192; }

    private static readonly string[] ListParams = ["documentType"];

    public static void MapPrintTemplateEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/company/print/templates").RequireAuthorization();
        g.MapGet("", List);
        g.MapPost("", Create).WithMetadata(new SmallBodyLimit());
        g.MapGet("/{id:guid}", Get);
        g.MapGet("/{id:guid}/versions/{version:int}", GetVersion);
        g.MapPost("/{id:guid}/check", Check).WithMetadata(new BodyLimit());
        g.MapPost("/{id:guid}/versions", Publish).WithMetadata(new BodyLimit());
        g.MapPost("/{id:guid}/retire", Retire).WithMetadata(new SmallBodyLimit());
        g.MapPost("/{id:guid}/reactivate", Reactivate).WithMetadata(new SmallBodyLimit());
    }

    private static object View(PrintTemplateView t) => new { id = t.Id, code = t.Code, documentType = t.DocumentType, paper = PrintGate.PaperName(t.Paper), nameAr = t.NameAr, nameEn = t.NameEn, isActive = t.IsActive, revision = t.Revision, latestVersion = t.LatestVersion };

    private static object VersionBody(PrintTemplateVersionView v)
    {
        using var doc = JsonDocument.Parse(v.Body);
        return new { templateId = v.TemplateId, version = v.Version, body = doc.RootElement.Clone(), bodySha256 = v.BodySha256, createdBy = v.CreatedBy, createdAtUtc = v.CreatedAtUtc };
    }

    private static bool CanSee(HttpPrintPrincipalSource p) => p.Current is { } c && PrintGate.AllPermissions.Any(c.Permissions.Contains);

    private static async Task<IResult> List(HttpContext http, IPrintAccess access, HttpPrintPrincipalSource principals, IPrintTemplateCatalog catalog)
    {
        var (actor, failure) = await PrintGate.Begin(http, access, principals);
        if (failure is not null) return failure;
        if (!CanSee(principals)) return PrintGate.Error(403, "forbidden");
        if (PrintGate.Unknown(http.Request, ListParams) is { } u) return PrintGate.Invalid(u);
        var dt = http.Request.Query["documentType"].ToString();
        if (http.Request.Query.ContainsKey("documentType") && !PrintDataDictionary.IsPath(dt)) return PrintGate.Invalid("documentType");
        var items = await catalog.ListAsync(actor!.CompanyId, http.Request.Query.ContainsKey("documentType") ? dt : null, http.RequestAborted);
        return Results.Json(new { items = items.Select(View) });
    }

    private static async Task<IResult> Get(Guid id, HttpContext http, IPrintAccess access, HttpPrintPrincipalSource principals, IPrintTemplatePort port)
    {
        var (actor, failure) = await PrintGate.Begin(http, access, principals);
        if (failure is not null) return failure;
        if (!CanSee(principals)) return PrintGate.Error(403, "forbidden");
        if (http.Request.Query.Count > 0) return PrintGate.Invalid(http.Request.Query.Keys.First());
        var t = await port.GetAsync(actor!.CompanyId, id, http.RequestAborted);
        return t is null ? PrintGate.Error(404, "print_template_not_found") : Results.Json(View(t));
    }

    private static async Task<IResult> GetVersion(Guid id, int version, HttpContext http, IPrintAccess access, HttpPrintPrincipalSource principals, IPrintTemplatePort port)
    {
        var (actor, failure) = await PrintGate.Begin(http, access, principals);
        if (failure is not null) return failure;
        if (!CanSee(principals)) return PrintGate.Error(403, "forbidden");
        if (http.Request.Query.Count > 0) return PrintGate.Invalid(http.Request.Query.Keys.First());
        if (version < 1) return PrintGate.Invalid("version");
        var v = await port.GetVersionAsync(actor!.CompanyId, id, version, http.RequestAborted);
        return v is null ? PrintGate.Error(404, "print_template_version_not_found") : Results.Json(VersionBody(v));
    }

    private static async Task<IResult> Create(HttpContext http, IPrintAccess access, HttpPrintPrincipalSource principals, PrintTemplateService service)
    {
        var (actor, failure) = await PrintGate.Begin(http, access, principals);
        if (failure is not null) return failure;
        if (principals.Current is null || !principals.Current.Permissions.Contains(PrintTemplatePermissions.Design)) return PrintGate.Error(403, "forbidden");
        if (http.Request.Query.Count > 0) return PrintGate.Invalid(http.Request.Query.Keys.First());
        var (doc, bad) = await PrintGate.ReadObject(http, ["code", "documentType", "paper", "nameAr", "nameEn"]);
        if (bad is not null) return bad;
        using (doc)
        {
            var r = doc!.RootElement;
            string? Str(string name, out bool ok) { ok = true; if (!r.TryGetProperty(name, out var e) || e.ValueKind == JsonValueKind.Null) return null; if (e.ValueKind != JsonValueKind.String) { ok = false; return null; } return e.GetString(); }
            var code = Str("code", out var o1); var dt = Str("documentType", out var o2); var paper = Str("paper", out var o3); var ar = Str("nameAr", out var o4); var en = Str("nameEn", out var o5);
            if (!(o1 && o2 && o3 && o4 && o5)) return PrintGate.Invalid("body", "type");
            if (!PrintGate.TryPaper(paper, out var p) || p is null) return PrintGate.Invalid("paper");
            var result = await service.CreateAsync(actor!.UserId, actor.CompanyId, new PrintTemplateInput(code ?? "", dt ?? "", p.Value, ar, en), http.RequestAborted);
            if (!result.IsOk) return CompanyConfigurationEndpoints.Map(result, View);
            http.Response.Headers.Location = $"/api/v1/company/print/templates/{result.Value!.Id}";
            return Results.Json(View(result.Value), statusCode: 201);
        }
    }

    /// <summary>The template body travels as a JSON OBJECT (<c>{"body":{"v":1,"nodes":[...]}}</c>); its exact text is what is validated, hashed and stored.</summary>
    private static async Task<(string? Body, IResult? Failure)> ReadTemplateBody(HttpContext http)
    {
        var (doc, bad) = await PrintGate.ReadObject(http, ["body"]);
        if (bad is not null) return (null, bad);
        using (doc)
        {
            if (!doc!.RootElement.TryGetProperty("body", out var b) || b.ValueKind != JsonValueKind.Object) return (null, PrintGate.Invalid("body", "required_object"));
            var text = b.GetRawText();
            return text.Length > PrintTemplateService.MaxBodyChars ? (null, PrintGate.Invalid("body", "too_large")) : (text, null);
        }
    }

    private static async Task<IResult> Check(Guid id, HttpContext http, IPrintAccess access, HttpPrintPrincipalSource principals, IPrintTemplatePort port, PrintTemplateLifecycle lifecycle)
    {
        var (actor, failure) = await PrintGate.Begin(http, access, principals);
        if (failure is not null) return failure;
        if (principals.Current is null || !principals.Current.Permissions.Contains(PrintTemplatePermissions.Design)) return PrintGate.Error(403, "forbidden");
        if (http.Request.Query.Count > 0) return PrintGate.Invalid(http.Request.Query.Keys.First());
        var (body, bad) = await ReadTemplateBody(http);
        if (bad is not null) return bad;
        var t = await port.GetAsync(actor!.CompanyId, id, http.RequestAborted);
        if (t is null) return PrintGate.Error(404, "print_template_not_found");
        var issues = lifecycle.Check(t.DocumentType, body);
        return Results.Json(new { valid = issues.Count == 0, issues = issues.Select(i => new { code = i.Code, where = i.Where }) });
    }

    private static async Task<IResult> Publish(Guid id, HttpContext http, IPrintAccess access, HttpPrintPrincipalSource principals, PrintTemplateLifecycle lifecycle)
    {
        var (actor, failure) = await PrintGate.Begin(http, access, principals);
        if (failure is not null) return failure;
        if (principals.Current is null || !principals.Current.Permissions.Contains(PrintTemplatePermissions.Publish)) return PrintGate.Error(403, "forbidden");   // before the (up to 1.3 MB) body is read
        if (http.Request.Query.Count > 0) return PrintGate.Invalid(http.Request.Query.Keys.First());
        var (body, bad) = await ReadTemplateBody(http);
        if (bad is not null) return bad;
        var r = await lifecycle.PublishAsync(id, body!, http.RequestAborted);
        if (!r.IsOk) return CompanyConfigurationEndpoints.Map(r, VersionBody);
        http.Response.Headers.Location = $"/api/v1/company/print/templates/{id}/versions/{r.Value!.Version}";
        return Results.Json(VersionBody(r.Value), statusCode: 201);
    }

    private static async Task<IResult> Retire(Guid id, HttpContext http, IPrintAccess access, HttpPrintPrincipalSource principals, PrintTemplateLifecycle lifecycle) => await SetActive(id, http, access, principals, lifecycle, false);
    private static async Task<IResult> Reactivate(Guid id, HttpContext http, IPrintAccess access, HttpPrintPrincipalSource principals, PrintTemplateLifecycle lifecycle) => await SetActive(id, http, access, principals, lifecycle, true);

    private static async Task<IResult> SetActive(Guid id, HttpContext http, IPrintAccess access, HttpPrintPrincipalSource principals, PrintTemplateLifecycle lifecycle, bool active)
    {
        var (_, failure) = await PrintGate.Begin(http, access, principals);
        if (failure is not null) return failure;
        if (principals.Current is null || !principals.Current.Permissions.Contains(PrintTemplatePermissions.Retire)) return PrintGate.Error(403, "forbidden");
        if (http.Request.Query.Count > 0) return PrintGate.Invalid(http.Request.Query.Keys.First());
        if (!CompanyConfigurationEndpoints.TryReadIfMatch(http, out var rev)) return PrintGate.Error(400, "invalid_if_match");
        if (rev is null) return PrintGate.Error(428, "precondition_required");
        if (await PrintGate.HasBody(http)) return PrintGate.Invalid("body", "not_allowed");   // retire and reactivate take their revision from If-Match only
        var r = active ? await lifecycle.ReactivateAsync(id, rev.Value, http.RequestAborted) : await lifecycle.RetireAsync(id, rev.Value, http.RequestAborted);
        return CompanyConfigurationEndpoints.Map(r, View);
    }
}
