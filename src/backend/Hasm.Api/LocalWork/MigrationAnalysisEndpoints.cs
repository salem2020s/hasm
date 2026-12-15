using Hasm.Api.Access;
using Hasm.Api.Company;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.DataMigration.Analysis;
using Hasm.Infrastructure.DataMigration.Reader;
using Hasm.Infrastructure.Imports;

namespace Hasm.Api.LocalWork;

/// <summary>
/// LW-M19 M-A (inert, UNMAPPED, fail closed; Cloud wires it, see docs/evidence/lw-batch1/lw-m19/WIRING-REQUEST.md): POST /api/v1/company/data-migration/analysis, multipart form with the optional files
/// <c>trialBalance</c>, <c>receivables</c>, <c>payables</c>, <c>stock</c> and the query <c>cutover</c> (yyyy-MM-dd, required). Order: 401, 409 company_not_selected, 403 forbidden BEFORE any input is read, 400 for a malformed
/// cutover or an unknown form part, then <see cref="MigrationAnalysisRunner"/>: 409 <c>migration_analysis_not_enabled</c> (the gate defaults OFF) and 409 <c>migration_context_not_available</c> are the production answers today.
/// The boundary is the final catalogue code <c>company.migration.analyze</c> (D-639, company scope, privileged, in no preset: PERMISSION-NOTES.md). Read-only: nothing is written, applied or audited by this route (the analysis audit event of pilot P1 is a wiring item). The answer never contains file content, only codes, rows, fields and totals.
/// </summary>
public static class MigrationAnalysisEndpoints
{
    /// <summary>Final catalogue code (D-639; privileged, in no preset, so nobody holds it until the owner authorizes a grant: the route stays closed to everyone).</summary>
    public const string AnalyzeCode = "company.migration.analyze";

    private static readonly string[] Parts = ["trialBalance", "receivables", "payables", "stock"];

    public static void MapMigrationAnalysisEndpoints(this WebApplication app)
    {
        var g = app.MapGroup("/api/v1/company/data-migration").RequireAuthorization();
        g.MapPost("/analysis", Analyze).DisableAntiforgery();
    }

    private static IResult Invalid(string field) => Results.Json(new { error = "invalid_request", fields = new[] { new { field, code = "invalid" } } }, statusCode: 400);

    private static async Task<AnalysisFile?> Part(IFormFileCollection files, string name, long maxBytes)
    {
        var f = files.GetFile(name);
        if (f is null) return null;
        if (f.Length is 0 or > int.MaxValue || f.Length > maxBytes) return new AnalysisFile(Path.GetFileName(f.FileName ?? name), []);   // an empty or oversize file is refused by the reader, never truncated
        await using var s = f.OpenReadStream();
        using var ms = new MemoryStream((int)f.Length);
        await s.CopyToAsync(ms);
        return new AnalysisFile(Path.GetFileName(f.FileName ?? name), ms.ToArray());
    }

    private static async Task<IResult> Analyze(HttpContext http, AccessService access, MigrationAnalysisRunner runner, ImportOptions limits)
    {
        var (actor, failure) = await AccessEndpoints.ResolveActor(http, access);
        if (failure is not null) return failure;
        http.Response.Headers.CacheControl = "no-store";
        if (!await access.IsAllowedAsync(actor!.UserId, actor.CompanyId, AnalyzeCode, ScopeTarget.Company, http.RequestAborted)) return CompanyConfigurationEndpoints.Error(403, "forbidden");
        if (ChequeReadEndpoints.Unknown(http.Request, ["cutover"]) is { } u) return Invalid(u);
        if (!ChequeReadEndpoints.TryDate(http.Request.Query["cutover"].ToString(), out var cutover) || cutover is null) return Invalid("cutover");
        if (!http.Request.HasFormContentType) return Invalid("body");
        var form = await http.Request.ReadFormAsync(http.RequestAborted);
        if (form.Files.Any(f => !Parts.Contains(f.Name, StringComparer.Ordinal)) || form.Count > 0) return Invalid("parts");
        var files = new AnalysisFiles(await Part(form.Files, "trialBalance", limits.MaxFileBytes), await Part(form.Files, "receivables", limits.MaxFileBytes),
            await Part(form.Files, "payables", limits.MaxFileBytes), await Part(form.Files, "stock", limits.MaxFileBytes));
        var r = await runner.RunAsync(actor.CompanyId, cutover.Value, null, files, http.RequestAborted);
        return CompanyConfigurationEndpoints.Map(r, v => new
        {
            passed = v.Passed, applyAuthorized = v.ApplyAuthorized, planHash = v.PlanHash, evidenceDigest = v.EvidenceDigest,
            files = v.Files.Select(f => new { template = f.Template, sha256 = f.FileSha256 }),
            issues = v.Issues.Select(i => new { template = i.Template, code = i.Issue.Code, row = i.Issue.RowNo, field = i.Issue.Column, detail = i.Issue.Detail }),
            partyTotals = v.PartyTotals.Select(t => new { kind = t.Kind.ToString(), account = t.AccountCode, party = t.PartyCode, currency = t.Currency, lines = t.LineCount, fileFc = t.FileFc.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture), fileBase = t.FileBase.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture) }),
        });
    }
}
