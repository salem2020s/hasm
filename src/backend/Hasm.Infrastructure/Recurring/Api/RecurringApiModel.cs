using System.Globalization;

namespace Hasm.Infrastructure.Recurring.Api;

public static class RecurringApiPermissions
{
    public const string View = "company.recurring.view";
    public const string Retry = "company.recurring.retry";

    /// <summary>The codes that must be registered in the PermissionCatalog (in no preset) before the API is enabled.</summary>
    public static readonly string[] All = [View, Retry];
}

/// <summary>The principal of the CURRENT request: user and company from the server-side session only.</summary>
public sealed record RecurringApiPrincipal(Guid UserId, Guid CompanyId, IReadOnlySet<string> Permissions);

public sealed class HttpRecurringPrincipalSource
{
    public RecurringApiPrincipal? Current { get; set; }
}

public sealed record RecurringPreviewCycle(int CycleIndex, DateOnly CycleDate, string Disposition);

public sealed record RecurringPreviewResult(string Status, DateOnly? Today, IReadOnlyList<RecurringPreviewCycle> Cycles, bool Truncated);

/// <summary>
/// Dry run of the cycles a pass would see: the pure <see cref="RecurrenceSchedule"/> in the company time zone with the engine's catch-up window rule (cycles older than today minus the window are "skipped_beyond_window", never silently dropped).
/// Reads nothing but its arguments; claims no cycle and creates no document.
/// </summary>
public static class RecurringPreview
{
    public const int MaxScan = 100_000;

    public static RecurringPreviewResult Compute(RecurrenceRule rule, string timeZoneId, DateTimeOffset utcNow, int catchUpWindowDays, int maxCycles, IReadOnlySet<int> alreadyRun)
    {
        if (rule is null || !rule.IsValid || catchUpWindowDays is < 0 or > 3660 || maxCycles is < 1 or > 1000) return new RecurringPreviewResult("invalid_input", null, [], false);
        if (RecurringRunEngine.CompanyLocalDate(utcNow, timeZoneId) is not { } today) return new RecurringPreviewResult("invalid_time_zone", null, [], false);
        if (RecurrenceSchedule.CycleDate(rule, MaxScan) is { } far && far <= today) return new RecurringPreviewResult("scan_limit_exceeded", today, [], false);
        var due = RecurrenceSchedule.DueCycles(rule, today, alreadyRun, maxCycles, out var truncated);
        var windowStart = today.AddDays(-catchUpWindowDays);
        var cycles = due.Select(i => { var d = RecurrenceSchedule.CycleDate(rule, i)!.Value; return new RecurringPreviewCycle(i, d, d < windowStart ? "skipped_beyond_window" : "due"); }).ToList();
        return new RecurringPreviewResult("ok", today, cycles, truncated);
    }
}

public static class RecurringApiBodies
{
    public static object Run(RecurringRunView r) => new
    {
        id = r.Id, templateId = r.TemplateId, cycleIndex = r.CycleIndex, cycleDate = r.CycleDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), status = r.Status.ToString().ToLowerInvariant(),
        documentType = r.DocumentType, documentId = r.DocumentId, failureReason = r.FailureReason, attempt = r.Attempt, claimedBy = r.ClaimedBy, claimedAtUtc = r.ClaimedAtUtc,
        completedAtUtc = r.CompletedAtUtc, revision = r.Revision,
    };

    public static object Preview(RecurringPreviewResult p) => new
    {
        today = p.Today?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), truncated = p.Truncated,
        cycles = p.Cycles.Select(c => new { cycleIndex = c.CycleIndex, cycleDate = c.CycleDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), disposition = c.Disposition }),
    };
}
