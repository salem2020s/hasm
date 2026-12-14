using Hasm.Infrastructure.Recurring;
using Hasm.Infrastructure.Recurring.Api;

namespace Hasm.Infrastructure.Tests;

/// <summary>LW-M12 M-B P2: the pure dry-run preview (time zone, window, already-run exclusion, limits).</summary>
public class RecurringApiTests
{
    private static readonly DateTimeOffset Now = new(2026, 3, 10, 23, 30, 0, TimeSpan.Zero);
    private static RecurrenceRule Daily(DateOnly start) => new(RecurrenceUnit.Day, 1, start, null);
    private static readonly IReadOnlySet<int> None = new HashSet<int>();

    [Fact]
    public void Default_window_zero_lists_only_todays_cycle_as_due_and_older_ones_as_skipped_beyond_window()
    {
        var r = RecurringPreview.Compute(Daily(new DateOnly(2026, 3, 8)), "UTC", Now, 0, 31, None);
        Assert.Equal("ok", r.Status);
        Assert.Equal(new[] { "skipped_beyond_window", "skipped_beyond_window", "due" }, r.Cycles.Select(c => c.Disposition));
    }

    [Fact]
    public void The_company_time_zone_decides_today_and_a_run_cycle_is_excluded()
    {
        var utc = RecurringPreview.Compute(Daily(new DateOnly(2026, 3, 10)), "UTC", Now, 0, 31, None);
        var amman = RecurringPreview.Compute(Daily(new DateOnly(2026, 3, 10)), "Asia/Amman", Now, 0, 31, None);   // 23:30 UTC is already the 11th in Amman
        Assert.Equal(new DateOnly(2026, 3, 10), utc.Today);
        Assert.Equal(new DateOnly(2026, 3, 11), amman.Today);
        Assert.Equal(2, amman.Cycles.Count);
        Assert.Single(RecurringPreview.Compute(Daily(new DateOnly(2026, 3, 10)), "Asia/Amman", Now, 0, 31, new HashSet<int> { 0 }).Cycles);
    }

    [Fact]
    public void Cap_truncation_unknown_zone_invalid_rule_and_scan_limit_are_reported()
    {
        Assert.True(RecurringPreview.Compute(Daily(new DateOnly(2026, 1, 1)), "UTC", Now, 0, 3, None).Truncated);
        Assert.Equal("invalid_time_zone", RecurringPreview.Compute(Daily(new DateOnly(2026, 1, 1)), "No/Zone", Now, 0, 3, None).Status);
        Assert.Equal("invalid_input", RecurringPreview.Compute(new RecurrenceRule(RecurrenceUnit.Day, 0, new DateOnly(2026, 1, 1), null), "UTC", Now, 0, 3, None).Status);
        Assert.Equal("invalid_input", RecurringPreview.Compute(Daily(new DateOnly(2026, 1, 1)), "UTC", Now, -1, 3, None).Status);
        Assert.Equal("scan_limit_exceeded", RecurringPreview.Compute(Daily(new DateOnly(1700, 1, 1)), "UTC", Now, 0, 3, None).Status);
    }

    [Fact]
    public void Permission_codes_are_the_two_new_view_and_retry_codes()
    {
        Assert.Equal(["company.recurring.view", "company.recurring.retry"], RecurringApiPermissions.All);
    }

    [Fact]
    public void Endpoint_source_offers_no_claim_complete_or_fail_call()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !Directory.Exists(Path.Combine(dir, "src", "backend", "Hasm.Api"))) dir = Path.GetDirectoryName(dir);
        Assert.NotNull(dir);
        var text = File.ReadAllText(Path.Combine(dir!, "src", "backend", "Hasm.Api", "Company", "RecurringEndpoints.cs"));
        foreach (var bad in new[] { ".ClaimAsync(", ".CompleteAsync(", ".FailAsync(", "RecurringRunEngine(" })
            Assert.DoesNotContain(bad, text, StringComparison.Ordinal);
    }
}
