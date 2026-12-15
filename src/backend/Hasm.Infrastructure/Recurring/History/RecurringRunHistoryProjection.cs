namespace Hasm.Infrastructure.Recurring.History;

public sealed record RecurringRunHistory(
    Guid TemplateId, int Total, int Claimed, int Produced, int Failed, RecurringRunView? LastProduced, RecurringRunView? LastFailed, int MaxAttemptsUsed, IReadOnlyList<RecurringRunView> Page);

/// <summary>B2-REC-2: pure per-template history projection (cycle index ascending, then id). Reads nothing, writes nothing. A limit above <see cref="MaxLimit"/> is refused, never clamped.</summary>
public static class RecurringRunHistoryProjection
{
    public const int MaxLimit = 200;
    public const string InvalidPaging = "recurring_history_invalid_paging";

    public static RecurringRunHistory Project(Guid templateId, IEnumerable<RecurringRunView> runs, int offset, int limit)
    {
        ArgumentNullException.ThrowIfNull(runs);
        if (offset < 0 || limit < 1 || limit > MaxLimit) throw new ArgumentOutOfRangeException(nameof(limit), InvalidPaging);
        var all = runs.Where(r => r.TemplateId == templateId).OrderBy(r => r.CycleIndex).ThenBy(r => r.Id).ToList();
        return new RecurringRunHistory(
            templateId, all.Count,
            all.Count(r => r.Status == RecurringRunStatus.Claimed), all.Count(r => r.Status == RecurringRunStatus.Produced), all.Count(r => r.Status == RecurringRunStatus.Failed),
            all.LastOrDefault(r => r.Status == RecurringRunStatus.Produced), all.LastOrDefault(r => r.Status == RecurringRunStatus.Failed),
            all.Count == 0 ? 0 : all.Max(r => r.Attempt),
            all.Skip(offset).Take(limit).ToList());
    }
}
