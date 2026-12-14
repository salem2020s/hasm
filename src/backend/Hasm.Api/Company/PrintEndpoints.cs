using Hasm.Api.Hosting;
using Hasm.Api.Access;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.PrintTemplates;
using Hasm.Infrastructure.PrintTemplates.Documents;
using Hasm.Infrastructure.Reporting;

namespace Hasm.Api.Company;

/// <summary>
/// POST /api/v1/company/print/documents/{documentType}/{documentId}/print?paper=a4|a5|thermal&amp;language=ar|en&amp;thermalWidthMm=58|80 (Phase 3.26 P3; contract <c>docs/api-contracts/print-templates.md</c>). Answers the PDF as an ATTACHMENT (never inline),
/// <c>no-store</c>, <c>X-Content-Type-Options: nosniff</c>. The first print seals the template version to the document; every later print uses the sealed version (see <see cref="DocumentPrintService"/>). It is a POST because the first call
/// writes the seal. Company and actor come ONLY from the session; unknown query parameters and any request body are refused; 501 <c>print_not_enabled</c> until the permissions are registered.
/// </summary>
public static class PrintEndpoints
{
    private static readonly string[] PrintParams = ["paper", "language", "thermalWidthMm"];

    public static void MapPrintEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/company/print/documents").RequireAuthorization();
        g.MapPost("/{documentType}/{documentId:guid}/print", Print).WithMetadata(RequestLimits.Action);
    }

    private static async Task<IResult> Print(string documentType, Guid documentId, HttpContext http, IPrintAccess access, HttpPrintPrincipalSource principals, DocumentPrintService service, ExportGate exportGate)
    {
        var (_, failure) = await PrintGate.Begin(http, access, principals);
        if (failure is not null) return failure;
        if (principals.Current is null || !principals.Current.Permissions.Contains(PrintTemplatePermissions.Print)) return PrintGate.Error(403, "forbidden");   // before any query, load, export slot or render
        if (PrintGate.Unknown(http.Request, PrintParams) is { } u) return PrintGate.Invalid(u);
        if (await PrintGate.HasBody(http)) return PrintGate.Invalid("body", "not_allowed");
        var q = http.Request.Query;
        PaperSize? paper = null;
        if (q.ContainsKey("paper") && (!PrintGate.TryPaper(q["paper"].ToString(), out paper) || paper is null)) return PrintGate.Invalid("paper");
        var language = q.ContainsKey("language") ? q["language"].ToString() : "en";
        if (language is not ("ar" or "en")) return PrintGate.Invalid("language");
        var thermal = 80;
        if (q.ContainsKey("thermalWidthMm") && (!int.TryParse(q["thermalWidthMm"].ToString(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out thermal) || thermal is not (58 or 80))) return PrintGate.Invalid("thermalWidthMm");
        if (!PrintDataDictionary.IsPath(documentType)) return PrintGate.Invalid("documentType");
        // review M-2 of LW-M12: the same admission control as the report exports (SA-06): bounded concurrent exports and a per-user rate; refused BEFORE anything is loaded or rendered
        var (admission, slot, retryAfter) = exportGate.TryEnter(principals.Current!.UserId);
        if (slot is null)
        {
            http.Response.Headers.RetryAfter = retryAfter.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return PrintGate.Error(429, admission == ExportAdmission.RateLimited ? "export_rate_limited" : "export_busy");
        }
        using var _ = slot;
        var r = await service.PrintAsync(documentType, documentId, paper, language, thermal, http.RequestAborted);
        if (!r.IsOk) return CompanyConfigurationEndpoints.Map(r, _ => new { });
        http.Response.Headers["X-Print-Template-Id"] = r.Value!.TemplateId.ToString("D");
        http.Response.Headers["X-Print-Template-Version"] = r.Value.Version.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (r.Value.DocumentStatus is { } ds) http.Response.Headers["X-Print-Document-Status"] = ds.Any(c => c > 0x7e) ? Uri.EscapeDataString(ds) : ds;
        http.Response.Headers["X-Print-First"] = r.Value.FirstPrint ? "true" : "false";
        return Results.File(r.Value.Pdf, "application/pdf", r.Value.FileName);   // a download name makes the disposition "attachment"
    }
}
