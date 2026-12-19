namespace Hasm.Infrastructure.Recurring.Preview;

public sealed record RecurringForecastCycle(int CycleIndex, DateOnly CycleDate, bool AlreadyRun);

public sealed record RecurringForecastResult(string Status, DateOnly? Today, IReadOnlyList<RecurringForecastCycle> Upcoming, IReadOnlyList<RecurringForecastCycle> Excluded);

/// <summary>
/// B2-REC-5: pure forecast of the next N cycle dates on or after the company-local today. Cycle dates come from <see cref="RecurrenceSchedule.CycleDate"/> (from Start, never chained). Cycles already run are
/// reported as excluded, not counted toward N. Statuses: ok, invalid_time_zone (the existing status), invalid_count, invalid_rule.
/// </summary>
public static class RecurringForecast
{
    public const int MaxCount = 366;
    public const string Ok = "ok", InvalidTimeZone = "invalid_time_zone", InvalidCount = "invalid_count", InvalidRule = "invalid_rule";

    public static RecurringForecastResult Forecast(RecurrenceRule rule, string timeZoneId, DateTimeOffset utcNow, int count, IReadOnlySet<int> alreadyRun)
    {
        ArgumentNullException.ThrowIfNull(rule); ArgumentNullException.ThrowIfNull(alreadyRun);
        if (count < 1 || count > MaxCount) return new(InvalidCount, null, [], []);
        if (!rule.IsValid) return new(InvalidRule, null, [], []);
        if (RecurringRunEngine.CompanyLocalDate(utcNow, timeZoneId) is not { } today) return new(InvalidTimeZone, null, [], []);
        var upcoming = new List<RecurringForecastCycle>(); var excluded = new List<RecurringForecastCycle>();
        for (var i = 0; upcoming.Count < count; i++)
        {
            if (RecurrenceSchedule.CycleDate(rule, i) is not { } d) break;
            if (d < today) continue;
            if (alreadyRun.Contains(i)) excluded.Add(new(i, d, true)); else upcoming.Add(new(i, d, false));
        }
        return new(Ok, today, upcoming, excluded);
    }
}
