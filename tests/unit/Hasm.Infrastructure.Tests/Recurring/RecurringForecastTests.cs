using Hasm.Infrastructure.Recurring;
using Hasm.Infrastructure.Recurring.Preview;

namespace Hasm.Infrastructure.Tests.Recurring;

public class RecurringForecastTests
{
    private static readonly HashSet<int> None = [];
    private static DateTimeOffset U(int y, int m, int d, int h = 12) => new(y, m, d, h, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Month_end_clamp_does_not_drift()
    {
        var r = RecurringForecast.Forecast(new(RecurrenceUnit.Month, 1, new DateOnly(2026, 1, 31), null), "UTC", U(2026, 1, 31), 4, None);
        Assert.Equal([new DateOnly(2026, 1, 31), new DateOnly(2026, 2, 28), new DateOnly(2026, 3, 31), new DateOnly(2026, 4, 30)], r.Upcoming.Select(c => c.CycleDate));
    }
    [Fact]
    public void Leap_day_yearly()
    {
        var r = RecurringForecast.Forecast(new(RecurrenceUnit.Year, 1, new DateOnly(2024, 2, 29), null), "UTC", U(2024, 2, 29), 3, None);
        Assert.Equal([new DateOnly(2024, 2, 29), new DateOnly(2025, 2, 28), new DateOnly(2026, 2, 28)], r.Upcoming.Select(c => c.CycleDate));
    }
    [Fact] public void Dst_boundary_local_date() { var r = RecurringForecast.Forecast(new(RecurrenceUnit.Day, 1, new DateOnly(2026, 3, 1), null), "America/New_York", U(2026, 3, 9, 5), 1, None); Assert.Equal(new DateOnly(2026, 3, 9), r.Today); Assert.Equal(new DateOnly(2026, 3, 9), r.Upcoming[0].CycleDate); }
    [Fact] public void Local_date_differs_from_utc_date() { var r = RecurringForecast.Forecast(new(RecurrenceUnit.Day, 1, new DateOnly(2026, 1, 1), null), "Pacific/Auckland", U(2026, 6, 1, 20), 1, None); Assert.Equal(new DateOnly(2026, 6, 2), r.Today); }
    [Fact] public void End_date_respected() { var r = RecurringForecast.Forecast(new(RecurrenceUnit.Day, 1, new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 3)), "UTC", U(2026, 1, 2), 10, None); Assert.Equal(2, r.Upcoming.Count); }
    [Fact] public void Already_run_cycles_reported_excluded() { var r = RecurringForecast.Forecast(new(RecurrenceUnit.Day, 1, new DateOnly(2026, 1, 1), null), "UTC", U(2026, 1, 1), 2, new HashSet<int> { 0 }); Assert.Equal([0], r.Excluded.Select(c => c.CycleIndex)); Assert.Equal([1, 2], r.Upcoming.Select(c => c.CycleIndex)); }
    [Fact] public void Past_cycles_not_listed() { var r = RecurringForecast.Forecast(new(RecurrenceUnit.Day, 1, new DateOnly(2026, 1, 1), null), "UTC", U(2026, 1, 10), 1, None); Assert.Equal(9, r.Upcoming[0].CycleIndex); }
    [Theory] [InlineData(0)] [InlineData(367)] [InlineData(-5)]
    public void Count_out_of_bounds_refused(int n) { Assert.Equal("invalid_count", RecurringForecast.Forecast(new(RecurrenceUnit.Day, 1, new DateOnly(2026, 1, 1), null), "UTC", U(2026, 1, 1), n, None).Status); }
    [Fact] public void Max_count_accepted() { var r = RecurringForecast.Forecast(new(RecurrenceUnit.Day, 1, new DateOnly(2026, 1, 1), null), "UTC", U(2026, 1, 1), 366, None); Assert.Equal("ok", r.Status); Assert.Equal(366, r.Upcoming.Count); }
    [Fact] public void Invalid_zone_returns_existing_status() { Assert.Equal("invalid_time_zone", RecurringForecast.Forecast(new(RecurrenceUnit.Day, 1, new DateOnly(2026, 1, 1), null), "Not/AZone", U(2026, 1, 1), 1, None).Status); }
    [Fact] public void Invalid_rule_refused() { Assert.Equal("invalid_rule", RecurringForecast.Forecast(new(RecurrenceUnit.Day, 0, new DateOnly(2026, 1, 1), null), "UTC", U(2026, 1, 1), 1, None).Status); }
}
