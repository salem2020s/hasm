using System.Globalization;
using Hasm.Api.Access;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.DataMigration;

namespace Hasm.Api.Company;

/// <summary>
/// /api/v1/company/data-migration/templates (Phase 3.27 slice M3 download; contract <c>docs/api-contracts/data-migration-templates.md</c>). Serves the STATIC canonical v1 templates (header only): no data of the company is read at all.
/// Permission (D-048 default of LW-M13, see PERMISSION-NOTES.md): the existing <c>company.imports.upload</c> at company scope, because the proposed <c>company.migration.*</c> codes are not in the catalog until slice M4.
/// The file name is built only from the template code and version of the catalog (never from the request); the template code and the format are matched exactly against fixed lists, anything else is refused and never echoed.
/// </summary>
public static class MigrationTemplateEndpoints
{
    public const string Root = "/api/v1/company/data-migration/templates";
    public const string CsvType = "text/csv; charset=utf-8";
    public const string XlsxType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public static void MapMigrationTemplateEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup(Root).RequireAuthorization();
        g.MapGet("", List);
        g.MapGet("/{code}", Download);
    }

    private static string KindName(MigrationTemplateKind k) => k switch
    {
        MigrationTemplateKind.OpeningTrialBalance => "opening_trial_balance", MigrationTemplateKind.OpeningReceivables => "opening_receivables",
        MigrationTemplateKind.OpeningPayables => "opening_payables", _ => "opening_stock",
    };

    /// <summary>The list body: code, version, kind, columns (name, type, required, bilingual help) and the formats, straight from <see cref="MigrationTemplates"/> and <see cref="MigrationTemplateWriter.Help"/>.</summary>
    public static object ListBody() => new
    {
        templates = MigrationTemplates.All.Select(t =>
        {
            var help = MigrationTemplateWriter.Help(t);
            return new
            {
                code = t.Code, version = t.Version, kind = KindName(t.Kind), formats = new[] { "csv", "xlsx" },
                columns = t.Columns.Select((c, i) => new { name = c.Name, type = c.Type.ToString().ToLowerInvariant(), required = c.Required, help = new { en = help[i].En, ar = help[i].Ar } }),
            };
        }),
    };

    /// <summary>The template of an exact (ordinal, case-sensitive) code, or null.</summary>
    public static MigrationTemplate? FindTemplate(string? code) => code is null ? null : MigrationTemplates.All.FirstOrDefault(t => string.Equals(t.Code, code, StringComparison.Ordinal));

    /// <summary>The fixed file name: ASCII only, built from the catalog code and version, e.g. <c>opening_stock-v1.csv</c>.</summary>
    public static string FileName(MigrationTemplate t, string format) => $"{t.Code}-v{t.Version.ToString(CultureInfo.InvariantCulture)}.{format}";

    /// <summary>Parses the query of the download route: only a single <c>format</c> of exactly <c>csv</c> or <c>xlsx</c> (absent = csv). Returns the offending field on failure.</summary>
    public static (string? Format, string? BadField) ParseDownloadQuery(IQueryCollection q)
    {
        foreach (var key in q.Keys) if (!string.Equals(key, "format", StringComparison.Ordinal)) return (null, "query");
        if (!q.TryGetValue("format", out var v)) return ("csv", null);
        if (v.Count != 1 || v[0] is not ("csv" or "xlsx")) return (null, "format");
        return (v[0], null);
    }

    private static IResult Invalid(string field) => Results.Json(new { error = "validation_failed", fields = new[] { new { field, code = "invalid" } } }, statusCode: 400);

    private static async Task<IResult?> Gate(HttpContext http, AccessService access)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        http.Response.Headers["X-Content-Type-Options"] = "nosniff";
        return await access.IsAllowedAsync(actor!.UserId, actor.CompanyId, PermissionCatalog.Codes.ImportsUpload, ScopeTarget.Company, http.RequestAborted) ? null : CompanyConfigurationEndpoints.Error(403, "forbidden");
    }

    private static async Task<IResult> List(HttpContext http, AccessService access)
    {
        if (await Gate(http, access) is { } refused) return refused;
        if (http.Request.Query.Count > 0) return Invalid("query");
        return Results.Json(ListBody());
    }

    private static async Task<IResult> Download(string code, HttpContext http, AccessService access)
    {
        if (await Gate(http, access) is { } refused) return refused;
        if (FindTemplate(code) is not { } template) return CompanyConfigurationEndpoints.Error(404, "template_not_found");
        var (format, bad) = ParseDownloadQuery(http.Request.Query);
        if (format is null) return Invalid(bad!);
        var xlsx = format == "xlsx";
        http.Response.Headers.ContentDisposition = $"attachment; filename=\"{FileName(template, format)}\"";
        return Results.Bytes(xlsx ? MigrationTemplateWriter.TemplateXlsx(template) : MigrationTemplateWriter.TemplateCsv(template), xlsx ? XlsxType : CsvType);
    }
}
