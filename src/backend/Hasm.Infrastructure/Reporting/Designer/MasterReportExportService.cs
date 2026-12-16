using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Infrastructure.Reporting.Designer;

/// <summary>The existing report-document export contract as a port (adapter: <see cref="ReportExportServiceExporter"/> over <see cref="ReportExportService"/>, which owns the row limit, temp file, renderers and the export audit).</summary>
public interface IReportDocumentExporter
{
    Task<ConfigResult<ExportFile>> ExportAsync(ReportExportRequest request, CancellationToken ct);
}

public sealed class ReportExportServiceExporter(ReportExportService service) : IReportDocumentExporter
{
    public Task<ConfigResult<ExportFile>> ExportAsync(ReportExportRequest request, CancellationToken ct) => service.ExportAsync(request, ct);
}

/// <summary>A design run that was prepared for a given format: the authorized output, the neutral document, and (spreadsheet formats only) the neutral typed grid. The caller disposes it.</summary>
public sealed class PreparedDesignExport(DesignRunOutput run, ReportDocument document, ExportGrid? grid, string language) : IAsyncDisposable
{
    public DesignRunOutput Run { get; } = run;
    public ReportDocument Document { get; } = document;
    public ExportGrid? Grid { get; } = grid;
    public string Language { get; } = language;
    public ValueTask DisposeAsync() => Document.DisposeAsync();
}

/// <summary>
/// M-RPT-07: authorized export of a report-design run. The ONLY data path is <see cref="ReportDesignService.RunAsync"/> (run permission, visibility, disabled flag, base-report permission by the producer for the RUNNING user); the filter
/// overrides are the run's and are validated there, the result is exported as it is and the design is NEVER run a second time with other filters. The neutral grid of <see cref="ReportExportModel"/> (exact decimals, typed dates, AR/EN titles) is built for
/// the spreadsheet formats only: its text-cell neutralisation is a spreadsheet concern and is not applied to PDF.
/// F13 LIMIT (verified, not a functional defect): <see cref="ExportAsync"/> hands the neutral <see cref="ReportDocument"/> to the existing renderers; the grid is a VALIDATION artefact (cell-type support, row limit, exact decimals) that
/// <see cref="PrepareAsync"/> exposes to callers and that ExportAsync does not feed to a renderer. The shipped files therefore get their spreadsheet text-cell neutralisation from the existing renderers, not from the grid; no new renderer exists here. The bilingual "Total" label cell is resolved to the requested language. Files are produced by the existing renderers through
/// the existing export contract (no new renderer). Over <c>maxRows</c> the export is refused, never truncated. INERT: not registered, no route.
/// </summary>
public sealed class MasterReportExportService(ReportDesignService designs, IReportDocumentExporter exporter, int maxRows = ReportDesignEngine.DefaultMaxRows)
{
    public const string TooManyRows = ReportExportModel.TooManyRows;
    public const string UnsupportedFormat = "unsupported_format";
    public const string UnsupportedLanguage = "unsupported_language";
    private static readonly HashSet<string> Spreadsheet = new(StringComparer.Ordinal) { "csv", "xlsx" };
    private static readonly HashSet<string> Formats = new(StringComparer.Ordinal) { "csv", "xlsx", "pdf" };

    private static ConfigResult<T> Invalid<T>(string field, string code) => ConfigResult<T>.Invalid([new(field, code)]);

    /// <summary>Runs the design for the user and prepares the export; nothing is written anywhere.</summary>
    public async Task<ConfigResult<PreparedDesignExport>> PrepareAsync(Guid user, Guid company, Guid designId, int? version, IReadOnlyDictionary<string, string>? overrides, string? format, string? language, CancellationToken ct)
    {
        var fmt = (format ?? "").Trim().ToLowerInvariant();
        var lang = (language ?? "").Trim().ToLowerInvariant();
        if (!Formats.Contains(fmt)) return Invalid<PreparedDesignExport>("format", UnsupportedFormat);
        if (lang is not ("ar" or "en")) return Invalid<PreparedDesignExport>("language", UnsupportedLanguage);

        var run = await designs.RunAsync(user, company, designId, version, overrides, ct);
        if (!run.IsOk) return new(run.Status, run.Code, default, run.Fields, run.CurrentRevision);
        var output = run.Value!;
        try
        {
            if (output.Result.Rows.Count > maxRows || output.Result.Rows.Count > ReportDesignEngine.DefaultMaxRows) { await output.Source.DisposeAsync(); return ConfigResult<PreparedDesignExport>.Fail(ConfigStatus.Conflict, TooManyRows); }
            ExportGrid? grid = null;
            if (Spreadsheet.Contains(fmt))
            {
                var built = ReportExportModel.Build(Resolve(output.Result, lang == "ar"));
                if (built.Grid is null) { await output.Source.DisposeAsync(); return ConfigResult<PreparedDesignExport>.Fail(ConfigStatus.Conflict, built.Code ?? ReportExportModel.CellTypeUnsupported); }
                grid = built.Grid;
            }
            return ConfigResult<PreparedDesignExport>.Ok(new PreparedDesignExport(output, ReportDesignExport.ToDocument(output), grid, lang));
        }
        catch { await output.Source.DisposeAsync(); throw; }
    }

    /// <summary>Runs, prepares and exports through the existing export contract; the temporary document is always disposed.</summary>
    public async Task<ConfigResult<ExportFile>> ExportAsync(Guid user, Guid company, Guid designId, int? version, IReadOnlyDictionary<string, string>? overrides, string? format, string? language, IReadOnlyList<string>? columns, CancellationToken ct)
    {
        var prepared = await PrepareAsync(user, company, designId, version, overrides, format, language, ct);
        if (!prepared.IsOk) return new(prepared.Status, prepared.Code, default, prepared.Fields, prepared.CurrentRevision);
        await using var p = prepared.Value!;
        return await exporter.ExportAsync(new ReportExportRequest(company, user, p.Document, format!.Trim().ToLowerInvariant(), columns, "design-" + designId.ToString("N"), p.Language), ct);
    }

    /// <summary>The bilingual label cells ("Total") become the text of the requested language; every other cell is untouched.</summary>
    private static DesignResult Resolve(DesignResult r, bool ar) =>
        r with { Rows = [.. r.Rows.Select(row => row with { Cells = [.. row.Cells.Select(c => c is LocalizedText t ? t.For(ar) : c)] })] };
}
