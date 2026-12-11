using Hasm.Infrastructure.Reporting;
using Microsoft.Extensions.Configuration;

namespace Hasm.Infrastructure.Tests;

// Security audit 5.2 SA-06: bounded concurrent exports and a per-user start rate; normal use is unaffected.
public class ExportGateTests
{
    private sealed class Clock(DateTimeOffset now) : TimeProvider { public DateTimeOffset Now = now; public override DateTimeOffset GetUtcNow() => Now; }
    private static readonly DateTimeOffset T0 = new(2026, 12, 11, 8, 0, 0, TimeSpan.Zero);

    private static ReportOptions Options(params (string, string)[] v) =>
        ReportOptions.FromConfiguration(new ConfigurationBuilder().AddInMemoryCollection(v.ToDictionary(x => "Hasm:Reports:" + x.Item1, x => (string?)x.Item2)).Build());

    [Fact]
    public void Defaults_are_8_total_3_per_user_30_per_minute_and_existing_limits_are_unchanged()
    {
        var o = Options();
        Assert.Equal((8, 3, 30), (o.MaxConcurrentExports, o.MaxConcurrentExportsPerUser, o.MaxExportsPerUserPerMinute));
        Assert.Equal((500_000, 50_000, 100), (o.MaxExportRows, o.MaxPdfRows, o.MaxRangeYears));
    }

    [Theory]
    [InlineData("0", 8)]
    [InlineData("-3", 8)]
    [InlineData("x", 8)]
    [InlineData("100000", 64)]
    public void Invalid_values_fall_back_and_never_disable_the_limit(string configured, int expected) =>
        Assert.Equal(expected, Options(("MaxConcurrentExports", configured)).MaxConcurrentExports);

    [Fact]
    public void Per_user_concurrency_is_refused_at_once_and_a_released_slot_is_reusable()
    {
        var gate = new ExportGate(Options(("MaxConcurrentExportsPerUser", "2"), ("MaxExportsPerUserPerMinute", "1000")), new Clock(T0));
        var u = Guid.NewGuid();
        var a = gate.TryEnter(u); var b = gate.TryEnter(u); var c = gate.TryEnter(u);
        Assert.Equal(ExportAdmission.Admitted, a.Result); Assert.Equal(ExportAdmission.Admitted, b.Result);
        Assert.Equal(ExportAdmission.Busy, c.Result); Assert.Null(c.Slot);
        Assert.Equal(ExportAdmission.Admitted, gate.TryEnter(Guid.NewGuid()).Result);   // another user is not starved
        a.Slot!.Dispose(); a.Slot.Dispose();                                             // idempotent
        Assert.Equal(ExportAdmission.Admitted, gate.TryEnter(u).Result);
    }

    [Fact]
    public void The_total_ceiling_holds_across_users()
    {
        var gate = new ExportGate(Options(("MaxConcurrentExports", "2"), ("MaxConcurrentExportsPerUser", "2"), ("MaxExportsPerUserPerMinute", "1000")), new Clock(T0));
        using var a = gate.TryEnter(Guid.NewGuid()).Slot; using var b = gate.TryEnter(Guid.NewGuid()).Slot;
        Assert.Equal(ExportAdmission.Busy, gate.TryEnter(Guid.NewGuid()).Result);
        Assert.Equal(2, gate.InUse);
    }

    [Fact]
    public void The_per_minute_rate_is_enforced_with_a_retry_hint_and_recovers_after_the_window()
    {
        var clock = new Clock(T0);
        var gate = new ExportGate(Options(("MaxExportsPerUserPerMinute", "3")), clock);
        var u = Guid.NewGuid();
        for (var i = 0; i < 3; i++) { var r = gate.TryEnter(u); Assert.Equal(ExportAdmission.Admitted, r.Result); r.Slot!.Dispose(); clock.Now += TimeSpan.FromSeconds(10); }
        var refused = gate.TryEnter(u);
        Assert.Equal(ExportAdmission.RateLimited, refused.Result);
        Assert.InRange(refused.RetryAfterSeconds, 1, 60);
        Assert.Equal(ExportAdmission.Admitted, gate.TryEnter(Guid.NewGuid()).Result);   // per user
        clock.Now += TimeSpan.FromSeconds(31);
        Assert.Equal(ExportAdmission.Admitted, gate.TryEnter(u).Result);
    }

    [Fact]
    public void A_refused_attempt_does_not_consume_rate_budget()
    {
        var gate = new ExportGate(Options(("MaxConcurrentExportsPerUser", "1"), ("MaxExportsPerUserPerMinute", "2")), new Clock(T0));
        var u = Guid.NewGuid();
        var a = gate.TryEnter(u);
        for (var i = 0; i < 5; i++) Assert.Equal(ExportAdmission.Busy, gate.TryEnter(u).Result);
        a.Slot!.Dispose();
        Assert.Equal(ExportAdmission.Admitted, gate.TryEnter(u).Result);
    }
}
