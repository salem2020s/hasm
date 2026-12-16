using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.DataMigration.Analysis;
using Hasm.Infrastructure.Imports;

namespace Hasm.Infrastructure.DataMigration.Reader;

/// <summary>Port: the configuration snapshot of the control-account analysis (read-only).</summary>
public interface IControlConfigurationSource { Task<ControlConfigurationSnapshot> ReadAsync(Guid companyId, CancellationToken ct = default); }

/// <summary>Port: the reference data (codes) of the analysis (read-only).</summary>
public interface IReferenceDataSource { Task<MigrationReferenceData> ReadAsync(Guid companyId, CancellationToken ct = default); }

/// <summary>
/// Port: the company facts of the analysis context (base currency, minor units per currency, multi-currency entitlement, duty profile). NO production implementation exists (the entitlement source and the currency
/// minor-unit source are not assembled anywhere yet: NEEDS N-8), so the runner answers <c>migration_context_not_available</c> in production. Returns null when any fact cannot be determined (fail closed).
/// </summary>
public interface IMigrationContextProvider { Task<MigrationContext?> GetAsync(Guid companyId, DateOnly cutover, CancellationToken ct = default); }

/// <summary>One uploaded file: its name (for the audit and the refusal) and its exact bytes.</summary>
public sealed record AnalysisFile(string FileName, byte[] Data);

/// <summary>The files of one analysis request; every slot is optional (the analyzer reports a missing mandatory slot itself).</summary>
public sealed record AnalysisFiles(AnalysisFile? TrialBalance, AnalysisFile? Receivables, AnalysisFile? Payables, AnalysisFile? Stock);

/// <summary>
/// LW-M19 M-A (T-MIG-001): the orchestration of the read-only M2b analysis, fail closed in this order: (1) the gate (<c>enabled</c>, default false: <c>migration_analysis_not_enabled</c>, Conflict), (2) the company context
/// (<c>migration_context_not_available</c>, Conflict, when the provider has none), (3) the bounded file readers (a refused file is reported inside the result, never partially used), (4) the read-only snapshots, (5) the unchanged
/// <see cref="ControlAnalysisService"/>. It writes nothing, applies nothing and never authorizes an apply (<see cref="ControlAnalysisResult.ApplyAuthorized"/> is constant false). Authorization (permission) is the CALLER's duty and
/// must happen before this is called; no permission code exists for the analysis yet (OQ-2, design 8), see PERMISSION-NOTES.
/// </summary>
public sealed class MigrationAnalysisRunner(IControlConfigurationSource config, IReferenceDataSource references, IMigrationContextProvider contexts, ImportOptions limits, bool enabled = false,
    IMigrationCalendarSource? calendar = null)
{
    public const string NotEnabled = "migration_analysis_not_enabled", ContextUnavailable = "migration_context_not_available", CalendarUnavailable = "migration_calendar_not_available", TimeZoneMismatch = "migration_timezone_mismatch";

    public async Task<ConfigResult<ControlAnalysisResult>> RunAsync(Guid companyId, DateOnly cutover, string? timeZoneId, AnalysisFiles files, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(files);
        if (!enabled) return ConfigResult<ControlAnalysisResult>.Fail(ConfigStatus.Conflict, NotEnabled);
        var ctx = await contexts.GetAsync(companyId, cutover, ct);
        if (ctx is null) return ConfigResult<ControlAnalysisResult>.Fail(ConfigStatus.Conflict, ContextUnavailable);

        // DATA-09: when a calendar source is composed the company time zone is the ONLY time zone of the plan (a caller value must equal it) and the cutover must be the first day of an OPEN fiscal period
        // (design section 6). Without a calendar source the time zone stays whatever the caller gave (null: the analysis then reports timezone_unknown and never yields a plan hash).
        MigrationIssue? cutoverIssue = null;
        if (calendar is not null)
        {
            var cal = await calendar.GetAsync(companyId, ct);
            if (cal is null) return ConfigResult<ControlAnalysisResult>.Fail(ConfigStatus.Conflict, CalendarUnavailable);
            if (timeZoneId is not null && !string.Equals(timeZoneId, cal.TimeZoneId, StringComparison.Ordinal)) return ConfigResult<ControlAnalysisResult>.Fail(ConfigStatus.Conflict, TimeZoneMismatch);
            timeZoneId = cal.TimeZoneId;
            if (MigrationCutoverRules.ValidateCutover(cutover, cal.Periods) is { } code) cutoverIssue = new MigrationIssue(code, Detail: cutover.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
        }

        var tb = files.TrialBalance is { } t ? CanonicalMigrationReader.ReadTrialBalance(t.FileName, t.Data, limits) : null;
        var ar = files.Receivables is { } r ? CanonicalMigrationReader.ReadReceivables(r.FileName, r.Data, limits) : null;
        var ap = files.Payables is { } p ? CanonicalMigrationReader.ReadPayables(p.FileName, p.Data, limits) : null;
        var st = files.Stock is { } s ? CanonicalMigrationReader.ReadStock(s.FileName, s.Data, limits) : null;

        var snapshot = await config.ReadAsync(companyId, ct);
        var refs = await references.ReadAsync(companyId, ct);
        var result = ControlAnalysisService.Analyze(ctx, timeZoneId, snapshot, refs, tb, ar, ap, st);
        // a cutover refusal withholds the plan hash and the evidence digest exactly like every other finding
        if (cutoverIssue is not null) result = result with { Passed = false, PlanHash = null, EvidenceDigest = null, Issues = [.. result.Issues, ((string?)null, cutoverIssue)] };
        return ConfigResult<ControlAnalysisResult>.Ok(result);
    }
}
