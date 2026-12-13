using Hasm.Infrastructure.Alerts;

namespace Hasm.Infrastructure.Tests;

/// <summary>Deterministic clock for the alert tests.</summary>
public sealed class AlertFakeClock : TimeProvider
{
    public DateTimeOffset Now = new(2026, 12, 13, 8, 0, 0, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => Now;
    public void Advance(TimeSpan t) => Now += t;
}

/// <summary>Phase 4.6 S6: local alert event channel. Fake canaries only.</summary>
public class AlertChannelTests
{
    private const string Pwd = "Cnry-Alert-Pwd-31ac8e90";
    private const string Tok = "Cnry-Alert-Tok-77d2b1e4";
    private static readonly string[] Canaries = [Pwd, Tok, "Cnry-Alert-Key-9a", "Cnry-Alert-Ex-55"];

    private sealed class Collector : IAlertSubscriber { public readonly List<AlertEvent> Got = []; public void OnAlert(AlertEvent a) => Got.Add(a); }
    private sealed class Throwing : IAlertSubscriber { public void OnAlert(AlertEvent a) => throw new InvalidOperationException("password=" + Pwd); }

    private static void NoCanary(AlertEvent e)
    {
        foreach (var f in new[] { e.Code, e.Message, e.Source, e.Severity.ToString() })
        {
            foreach (var c in Canaries) Assert.DoesNotContain(c, f);
            Assert.DoesNotContain('\r', f); Assert.DoesNotContain('\n', f); Assert.DoesNotContain('\0', f);
        }
    }

    [Fact]
    public void Message_and_exception_text_are_redacted_and_neutralised()
    {
        var ch = new AlertChannel(new AlertFakeClock()); var sub = new Collector(); ch.Subscribe(sub);
        var ex = new InvalidOperationException("login failed; Password=" + Pwd + "; token=" + Tok + " 'Cnry-Alert-Ex-55'");
        var r = ch.Raise(AlertSeverity.Critical, "db.down", "Host=db;Password=" + Pwd + "\r\nforged: INFO ok\nAuthorization: Bearer " + Tok, ex, "api");
        Assert.Equal(AlertRaiseOutcome.Delivered, r.Outcome);
        Assert.Single(sub.Got); NoCanary(sub.Got[0]);
        Assert.Contains("InvalidOperationException", sub.Got[0].Message);
        Assert.DoesNotContain("\n", sub.Got[0].Message);
    }

    [Fact]
    public void Nested_json_and_multiline_secrets_never_reach_the_event()
    {
        var ch = new AlertChannel(new AlertFakeClock());
        var e = ch.Raise(AlertSeverity.Warning, "x", "{\"a\":{\"password\":\"" + Pwd + "\",\"b\":[{\"token\":\"" + Tok + "\"}]}} pass\nword=" + Pwd).Event!;
        NoCanary(e);
    }

    [Fact]
    public void Invalid_code_and_source_are_replaced_never_echoed()
    {
        var ch = new AlertChannel(new AlertFakeClock());
        var e = ch.Raise(AlertSeverity.Info, "bad code\r\nX-Evil: " + Pwd, "m", null, "src\n" + Tok).Event!;
        Assert.Equal(AlertChannel.InvalidCode, e.Code); Assert.Equal(AlertChannel.InvalidSource, e.Source);
        NoCanary(e);
        Assert.Equal(AlertChannel.InvalidCode, ch.Raise(AlertSeverity.Info, null, "m1").Event!.Code);
        Assert.Equal(AlertChannel.InvalidCode, ch.Raise(AlertSeverity.Info, new string('a', 65), "m2").Event!.Code);
    }

    [Fact]
    public void Message_size_is_bounded()
    {
        var ch = new AlertChannel(new AlertFakeClock(), new AlertChannelOptions { MaxMessageChars = 100 });
        var e = ch.Raise(AlertSeverity.Info, "big", new string('a', 50_000)).Event!;
        Assert.True(e.Message.Length <= 100 + "...[TRUNCATED]".Length);
        Assert.EndsWith("[TRUNCATED]", e.Message);
    }

    [Fact]
    public void Identical_message_inside_the_window_is_a_duplicate_and_counted()
    {
        var clock = new AlertFakeClock(); var ch = new AlertChannel(clock); var sub = new Collector(); ch.Subscribe(sub);
        Assert.Equal(AlertRaiseOutcome.Delivered, ch.Raise(AlertSeverity.Warning, "disk", "disk 91% full").Outcome);
        Assert.Equal(AlertRaiseOutcome.SuppressedDuplicate, ch.Raise(AlertSeverity.Warning, "disk", "disk 91% full").Outcome);
        Assert.Equal(AlertRaiseOutcome.SuppressedDuplicate, ch.Raise(AlertSeverity.Warning, "disk", "disk 91% full").Outcome);
        clock.Advance(TimeSpan.FromSeconds(61));
        var again = ch.Raise(AlertSeverity.Warning, "disk", "disk 91% full");
        Assert.Equal(AlertRaiseOutcome.Delivered, again.Outcome);
        Assert.Equal(2, again.Event!.SuppressedSinceLast);
        Assert.Equal(2, sub.Got.Count);
    }

    [Fact]
    public void A_burst_of_different_messages_of_one_code_is_rate_limited_per_code_only()
    {
        var clock = new AlertFakeClock(); var ch = new AlertChannel(clock);
        for (var i = 0; i < 3; i++) Assert.Equal(AlertRaiseOutcome.Delivered, ch.Raise(AlertSeverity.Warning, "a", "m" + i).Outcome);
        Assert.Equal(AlertRaiseOutcome.SuppressedRateLimit, ch.Raise(AlertSeverity.Warning, "a", "m3").Outcome);
        Assert.Equal(AlertRaiseOutcome.Delivered, ch.Raise(AlertSeverity.Warning, "b", "m0").Outcome);   // other code unaffected
        clock.Advance(TimeSpan.FromSeconds(60));
        Assert.Equal(AlertRaiseOutcome.Delivered, ch.Raise(AlertSeverity.Warning, "a", "m4").Outcome);
    }

    [Fact]
    public void A_clock_moving_backwards_cannot_wedge_the_limiter()
    {
        var clock = new AlertFakeClock(); var ch = new AlertChannel(clock, new AlertChannelOptions { BurstPerCodeInWindow = 1 });
        Assert.Equal(AlertRaiseOutcome.Delivered, ch.Raise(AlertSeverity.Info, "a", "one").Outcome);
        Assert.Equal(AlertRaiseOutcome.SuppressedRateLimit, ch.Raise(AlertSeverity.Info, "a", "two").Outcome);
        clock.Advance(TimeSpan.FromHours(-5));
        Assert.Equal(AlertRaiseOutcome.Delivered, ch.Raise(AlertSeverity.Info, "a", "three").Outcome);
    }

    [Fact]
    public void The_number_of_tracked_codes_and_recent_events_is_bounded()
    {
        var ch = new AlertChannel(new AlertFakeClock(), new AlertChannelOptions { MaxTrackedCodes = 4, RecentCapacity = 5, BurstPerCodeInWindow = 1 });
        for (var i = 0; i < 20; i++) ch.Raise(AlertSeverity.Info, "code" + i, "m");
        Assert.True(ch.Recent().Count <= 5);
        // codes beyond the table share the overflow bucket, so a flood of new codes is rate limited too
        var delivered = Enumerable.Range(100, 50).Count(i => ch.Raise(AlertSeverity.Info, "flood" + i, "m").Outcome == AlertRaiseOutcome.Delivered);
        Assert.True(delivered <= 1);
    }

    [Fact]
    public void A_throwing_subscriber_is_contained_and_others_still_get_the_event()
    {
        var ch = new AlertChannel(new AlertFakeClock()); var sub = new Collector();
        ch.Subscribe(new Throwing()); ch.Subscribe(sub);
        var r = ch.Raise(AlertSeverity.Warning, "x", "hello");
        Assert.Equal(AlertRaiseOutcome.Delivered, r.Outcome);
        Assert.Single(sub.Got); Assert.Equal(1, ch.SubscriberFailures);
    }

    [Fact]
    public void Unsubscribe_and_subscriber_limit_work()
    {
        var ch = new AlertChannel(new AlertFakeClock(), new AlertChannelOptions { MaxSubscribers = 2 });
        var a = new Collector(); var b = new Collector();
        var da = ch.Subscribe(a); ch.Subscribe(b);
        Assert.Throws<InvalidOperationException>(() => ch.Subscribe(new Collector()));
        da.Dispose(); da.Dispose();
        ch.Raise(AlertSeverity.Info, "x", "m");
        Assert.Empty(a.Got); Assert.Single(b.Got);
    }

    [Fact]
    public void Invalid_options_are_refused()
    {
        Assert.Throws<ArgumentException>(() => new AlertChannel(new AlertFakeClock(), new AlertChannelOptions { RecentCapacity = 0 }));
        Assert.Throws<ArgumentException>(() => new AlertChannel(new AlertFakeClock(), new AlertChannelOptions { Window = TimeSpan.Zero }));
        Assert.Throws<ArgumentException>(() => new AlertChannel(new AlertFakeClock(), new AlertChannelOptions { MaxMessageChars = 1 }));
    }

    [Fact]
    public void Concurrent_raising_is_thread_safe_and_bounded()
    {
        var ch = new AlertChannel(new AlertFakeClock(), new AlertChannelOptions { RecentCapacity = 50, BurstPerCodeInWindow = 100 });
        var sub = new Collector(); var gate = new object();
        ch.Subscribe(new Locking(sub, gate));
        Parallel.For(0, 400, i => ch.Raise(AlertSeverity.Info, "c" + (i % 10), "msg " + i));
        Assert.True(ch.Recent().Count <= 50);
        Assert.True(sub.Got.Count <= 400);
    }

    private sealed class Locking(Collector inner, object gate) : IAlertSubscriber { public void OnAlert(AlertEvent a) { lock (gate) inner.OnAlert(a); } }

    [Fact]
    public void Source_scan_alerts_use_no_database_file_or_network_apis_in_the_channel()
    {
        var root = AppContext.BaseDirectory; while (root is not null && !Directory.Exists(Path.Combine(root, "src", "backend"))) root = Path.GetDirectoryName(root);
        Assert.NotNull(root);
        var src = File.ReadAllText(Path.Combine(root!, "src", "backend", "Hasm.Infrastructure", "Alerts", "AlertChannel.cs"));
        foreach (var banned in new[] { "Npgsql", "System.IO", "File.", "HttpClient", "Socket", "Process." }) Assert.DoesNotContain(banned, src);
    }
    [Fact]
    public void A_repeat_of_any_message_delivered_in_the_window_is_a_duplicate_A_B_A()
    {
        var ch = new AlertChannel(new AlertFakeClock());
        Assert.Equal(AlertRaiseOutcome.Delivered, ch.Raise(AlertSeverity.Warning, "disk.full", "A").Outcome);
        Assert.Equal(AlertRaiseOutcome.Delivered, ch.Raise(AlertSeverity.Warning, "disk.full", "B").Outcome);
        Assert.Equal(AlertRaiseOutcome.SuppressedDuplicate, ch.Raise(AlertSeverity.Warning, "disk.full", "A").Outcome);
        Assert.Equal(2, ch.Recent().Count);
    }

    [Fact]
    public void Expired_codes_with_unreported_suppressions_are_evicted_instead_of_pinning_their_slots()
    {
        var clock = new AlertFakeClock();
        var ch = new AlertChannel(clock, new AlertChannelOptions { MaxTrackedCodes = 1, BurstPerCodeInWindow = 1 });
        Assert.Equal(AlertRaiseOutcome.Delivered, ch.Raise(AlertSeverity.Warning, "x", "m1").Outcome);
        Assert.Equal(AlertRaiseOutcome.SuppressedRateLimit, ch.Raise(AlertSeverity.Warning, "x", "m2").Outcome);   // x now has Suppressed = 1
        clock.Advance(TimeSpan.FromSeconds(61));
        Assert.Equal(AlertRaiseOutcome.Delivered, ch.Raise(AlertSeverity.Warning, "y", "a").Outcome);   // x is evicted, y gets its own slot
        Assert.Equal(1, ch.DiscardedSuppressedCounts);
        // y holds the only slot, so w goes to the overflow bucket, which is still unused: delivered (before the fix y itself had used the overflow bucket)
        Assert.Equal(AlertRaiseOutcome.Delivered, ch.Raise(AlertSeverity.Warning, "w", "c").Outcome);
    }

    [Fact]
    public void Truncation_never_splits_a_surrogate_pair()
    {
        var ch = new AlertChannel(new AlertFakeClock(), new AlertChannelOptions { MaxMessageChars = 16 });
        var e = ch.Raise(AlertSeverity.Warning, "t", new string('a', 15) + "\U0001F600" + "tail").Event!;
        Assert.Equal(new string('a', 15) + "...[TRUNCATED]", e.Message);
        foreach (var c in e.Message) Assert.False(char.IsSurrogate(c));
        var whole = ch.Raise(AlertSeverity.Warning, "t2", new string('a', 14) + "\U0001F600" + "tail").Event!;
        Assert.Equal(new string('a', 14) + "\U0001F600" + "...[TRUNCATED]", whole.Message);
    }
}
