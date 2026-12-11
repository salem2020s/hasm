namespace Hasm.Infrastructure.Recurring;

public enum RecurrenceUnit { Day = 1, Week = 2, Month = 3, Year = 4 }

/// <summary>Phase 3.21(b): pure cycle arithmetic of the scheduler core (unwired; no persistence, no document creation). Dates are company-local calendar dates: the caller converts "now" with the company time zone first (the clock/timezone rule), so this type never reads a clock.</summary>
public sealed record RecurrenceRule(RecurrenceUnit Unit, int Every, DateOnly Start, DateOnly? End)
{
    public bool IsValid => Every is >= 1 and <= 366 && (End is null || End >= Start);
}

public static class RecurrenceSchedule
{
    /// <summary>The n-th cycle date (0-based), computed from <see cref="RecurrenceRule.Start"/> (never chained, so a month-end clamp such as 31 Jan to 28 Feb does not drift: cycle 2 of a monthly series from 31 Jan is 31 Mar). Null when past <see cref="RecurrenceRule.End"/> or beyond DateOnly.</summary>
    public static DateOnly? CycleDate(RecurrenceRule rule, int index)
    {
        ArgumentNullException.ThrowIfNull(rule);
        if (!rule.IsValid) throw new ArgumentException("Invalid recurrence rule.", nameof(rule));
        if (index < 0) throw new ArgumentOutOfRangeException(nameof(index));
        long steps = (long)index * rule.Every;
        try
        {
            var d = rule.Unit switch
            {
                RecurrenceUnit.Day => rule.Start.AddDays(checked((int)steps)),
                RecurrenceUnit.Week => rule.Start.AddDays(checked((int)(steps * 7))),
                RecurrenceUnit.Month => rule.Start.AddMonths(checked((int)steps)),
                RecurrenceUnit.Year => rule.Start.AddYears(checked((int)steps)),
                _ => throw new ArgumentException("Unknown unit.", nameof(rule)),
            };
            return rule.End is { } e && d > e ? null : d;
        }
        catch (Exception ex) when (ex is ArgumentOutOfRangeException or OverflowException) { return null; }
    }

    /// <summary>Indexes of the cycles due on or before <paramref name="today"/> (company-local) that are not in <paramref name="alreadyRun"/>, oldest first, at most <paramref name="maxCatchUp"/>. Catch-up is bounded explicitly; the caller decides what to do with the remainder (nothing is skipped silently: <paramref name="truncated"/> reports it).</summary>
    public static IReadOnlyList<int> DueCycles(RecurrenceRule rule, DateOnly today, IReadOnlySet<int> alreadyRun, int maxCatchUp, out bool truncated)
    {
        if (maxCatchUp < 1) throw new ArgumentOutOfRangeException(nameof(maxCatchUp));
        var due = new List<int>();
        truncated = false;
        for (var i = 0; ; i++)
        {
            var d = CycleDate(rule, i);
            if (d is null || d > today) break;
            if (alreadyRun.Contains(i)) continue;
            if (due.Count == maxCatchUp) { truncated = true; break; }
            due.Add(i);
        }
        return due;
    }

    /// <summary>Idempotency key: one run per (template, cycle). Stable text; the future unique index in the run ledger uses the same pair.</summary>
    public static string IdempotencyKey(Guid templateId, int cycleIndex) => $"{templateId:N}:{cycleIndex}";
}
