using Hasm.Infrastructure.Alerts;

namespace Hasm.Infrastructure.Tests;

/// <summary>S-3: the plain operational alert poller: disabled without a source, de-duplicated per alert, bounded per poll, never throws, nothing hosted.</summary>
public sealed class OperationalAlertPollerTests
{
    private static readonly AlertThresholds T = new(TimeSpan.FromHours(30), 80, 10_000, 1_000);

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = new(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Source(Func<DateTimeOffset, OperationalSnapshot?> read) : IOperationalSnapshotSource
    {
        public int Reads;
        public Task<OperationalSnapshot?> ReadAsync(DateTimeOffset now, CancellationToken ct) { Reads++; return Task.FromResult(read(now)); }
    }

    private sealed class Sink : IAlertSubscriber
    {
        public readonly List<AlertEvent> Events = [];
        public void OnAlert(AlertEvent a) => Events.Add(a);
    }

    private static OperationalSnapshot Snap(DateTimeOffset now, params DiskSnapshot[] disks) =>
        new(now, [], new LicenceAlertSnapshot("PerpetualActive", "Full", false, true, null, 0, null, 0, 10, 1, []), disks);

    private static (OperationalAlertPoller Poller, Sink Sink, Clock Clock, AlertChannel Channel) Make(Source src, int max = 50, TimeSpan? repeat = null, AlertChannelOptions? channelOptions = null)
    {
        var clock = new Clock();
        var channel = new AlertChannel(clock, channelOptions);
        var sink = new Sink();
        channel.Subscribe(sink);
        return (new OperationalAlertPoller(src, channel, new OperationalAlertPollerOptions(T, max, repeat), clock), sink, clock, channel);
    }

    [Fact]
    public async Task Without_a_source_a_channel_or_valid_options_it_is_disabled_and_reads_and_raises_nothing()
    {
        var clock = new Clock();
        var channel = new AlertChannel(clock);
        var src = new Source(n => Snap(n, new DiskSnapshot("install", 1)));
        foreach (var p in new[]
        {
            new OperationalAlertPoller(null, channel, new OperationalAlertPollerOptions(T, 5, null), clock),
            new OperationalAlertPoller(src, null, new OperationalAlertPollerOptions(T, 5, null), clock),
            new OperationalAlertPoller(src, channel, null, clock),
            new OperationalAlertPoller(src, channel, new OperationalAlertPollerOptions(T, 0, null), clock),
            new OperationalAlertPoller(src, channel, new OperationalAlertPollerOptions(T, 5, TimeSpan.Zero), clock),
            new OperationalAlertPoller(src, channel, new OperationalAlertPollerOptions(T with { LicenceUsageWarnPercent = 0 }, 5, null), clock),
        })
        {
            Assert.False(p.IsEnabled);
            Assert.Equal(OperationalPollStatus.Disabled, (await p.PollAsync()).Status);
        }
        Assert.Equal(0, src.Reads);
        Assert.Empty(channel.Recent());
    }

    [Fact]
    public async Task An_alert_is_raised_once_while_it_stays_active_raised_again_after_it_clears_or_gets_worse()
    {
        var disk = 5_000L;
        var (poller, sink, clock, _) = Make(new Source(n => Snap(n, new DiskSnapshot("install", disk))));
        var first = await poller.PollAsync();
        Assert.Equal((OperationalPollStatus.Completed, 1, 1, 0), (first.Status, first.Evaluated, first.Raised, first.Suppressed));
        var again = await poller.PollAsync();
        Assert.Equal((0, 1), (again.Raised, again.Suppressed));
        disk = 500;   // worse: warning to critical under the same code family but a different code (disk_free_critical)
        var worse = await poller.PollAsync();
        Assert.Equal(1, worse.Raised);
        Assert.Equal(1, worse.Cleared);   // disk_free_low is no longer active
        disk = 50_000;   // healthy
        var healthy = await poller.PollAsync();
        Assert.Equal((0, 1), (healthy.Raised, healthy.Cleared));
        disk = 5_000;    // recurrence (after the channel's own duplicate window, which would otherwise drop the identical message)
        clock.Now += TimeSpan.FromMinutes(2);
        Assert.Equal(1, (await poller.PollAsync()).Raised);
        Assert.Equal(3, sink.Events.Count);
        Assert.Equal(new[] { "disk_free_low", "disk_free_critical", "disk_free_low" }, sink.Events.Select(e => e.Code).ToArray());
    }

    [Fact]
    public async Task A_stated_repeat_span_raises_a_still_active_alert_again_and_not_before()
    {
        var (poller, sink, clock, _) = Make(new Source(n => Snap(n, new DiskSnapshot("install", 5_000))), repeat: TimeSpan.FromHours(2),
            channelOptions: new AlertChannelOptions { Window = TimeSpan.FromMinutes(1) });
        Assert.Equal(1, (await poller.PollAsync()).Raised);
        clock.Now += TimeSpan.FromHours(1);
        Assert.Equal(0, (await poller.PollAsync()).Raised);
        clock.Now += TimeSpan.FromHours(1);
        Assert.Equal(1, (await poller.PollAsync()).Raised);
        Assert.Equal(2, sink.Events.Count);
    }

    [Fact]
    public async Task Each_poll_raises_at_most_the_stated_bound_critical_first_and_defers_the_rest_to_the_next_poll()
    {
        var disks = new[] { new DiskSnapshot("a", 5_000), new DiskSnapshot("b", 100), new DiskSnapshot("c", 5_000) };
        var (poller, sink, _, _) = Make(new Source(n => Snap(n, disks)), max: 2, channelOptions: new AlertChannelOptions { BurstPerCodeInWindow = 100 });
        var one = await poller.PollAsync();
        Assert.Equal((3, 2, 1), (one.Evaluated, one.Raised, one.Deferred));
        Assert.Equal("disk_free_critical", sink.Events[0].Code);   // critical first
        var two = await poller.PollAsync();
        Assert.Equal((1, 2, 0), (two.Raised, two.Suppressed, two.Deferred));
        Assert.Equal(3, sink.Events.Count);
    }

    [Fact]
    public async Task A_failing_source_a_refused_snapshot_and_an_empty_snapshot_never_throw_and_keep_no_exception_text()
    {
        var clock = new Clock();
        var channel = new AlertChannel(clock);
        var opt = new OperationalAlertPollerOptions(T, 5, null);
        var throwing = new OperationalAlertPoller(new ThrowingSource(), channel, opt, clock);
        var r = await throwing.PollAsync();
        Assert.Equal(OperationalPollStatus.SourceFailed, r.Status);
        Assert.Null(r.Error);
        Assert.Equal(1, throwing.Failures);
        var empty = await new OperationalAlertPoller(new Source(_ => null), channel, opt, clock).PollAsync();
        Assert.Equal(OperationalPollStatus.NoSnapshot, empty.Status);
        var tooMany = await new OperationalAlertPoller(new Source(n => Snap(n, Enumerable.Range(0, OperationalAlertEvaluator.MaxDisks + 1).Select(i => new DiskSnapshot("d" + i, 1)).ToArray())), channel, opt, clock).PollAsync();
        Assert.Equal((OperationalPollStatus.Refused, "snapshot_too_large"), (tooMany.Status, tooMany.Error));
        Assert.Empty(channel.Recent());
        var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        Assert.Equal(OperationalPollStatus.Cancelled, (await new OperationalAlertPoller(new CancellingSource(), channel, opt, clock).PollAsync(cancelled.Token)).Status);
    }

    private sealed class ThrowingSource : IOperationalSnapshotSource
    {
        public Task<OperationalSnapshot?> ReadAsync(DateTimeOffset now, CancellationToken ct) => throw new InvalidOperationException("C:/secret/path pass=Sup3rSecret");
    }

    private sealed class CancellingSource : IOperationalSnapshotSource
    {
        public Task<OperationalSnapshot?> ReadAsync(DateTimeOffset now, CancellationToken ct) { ct.ThrowIfCancellationRequested(); return Task.FromResult<OperationalSnapshot?>(null); }
    }

    [Fact]
    public async Task A_second_poll_started_while_one_runs_is_skipped()
    {
        var gate = new TaskCompletionSource<OperationalSnapshot?>();
        var clock = new Clock();
        var poller = new OperationalAlertPoller(new GatedSource(gate.Task), new AlertChannel(clock), new OperationalAlertPollerOptions(T, 5, null), clock);
        var running = poller.PollAsync();
        Assert.Equal(OperationalPollStatus.Overlapped, (await poller.PollAsync()).Status);
        gate.SetResult(null);
        Assert.Equal(OperationalPollStatus.NoSnapshot, (await running).Status);
    }

    private sealed class GatedSource(Task<OperationalSnapshot?> gate) : IOperationalSnapshotSource
    {
        public Task<OperationalSnapshot?> ReadAsync(DateTimeOffset now, CancellationToken ct) => gate;
    }

    [Fact]
    public async Task The_delivered_message_holds_codes_and_numbers_and_the_channel_code_is_valid_for_every_evaluator_code()
    {
        var (poller, sink, _, _) = Make(new Source(n => new OperationalSnapshot(n, [new ReplicaDestinationSnapshot("nas1", true, n, true, [new ReplicaFindingSnapshot("verify_failed", 1)])],
            new LicenceAlertSnapshot("PerpetualActive", "Full", false, true, null, 0, null, 0, 10, 1, ["trial_ending"]), [])));
        await poller.PollAsync();
        Assert.Contains(sink.Events, e => e.Code == "replica_finding.verify_failed" && e.Severity == AlertSeverity.Critical && e.Message.Contains("replica nas1 replica_finding:verify_failed finding=verify_failed", StringComparison.Ordinal));
        Assert.All(sink.Events, e => Assert.True(AlertChannel.IsValidToken(e.Code)));
        Assert.Equal("operational-alerts", sink.Events[0].Source);
    }

    [Fact]
    public void The_poller_is_a_plain_class_nothing_hosts_it_and_it_names_no_redaction_or_licensing_type()
    {
        var t = typeof(OperationalAlertPoller);
        Assert.DoesNotContain(t.GetInterfaces(), i => i.Name is "IHostedService" or "IHostedLifecycleService");
        Assert.False(t.BaseType?.Name == "BackgroundService");
        Assert.False(typeof(IDisposable).IsAssignableFrom(t));
        Assert.DoesNotContain(t.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic), f => typeof(System.Threading.Timer).IsAssignableFrom(f.FieldType) || typeof(Thread).IsAssignableFrom(f.FieldType));
        var source = File.ReadAllText(FindSource("Alerts/OperationalAlertPoller.cs"));
        Assert.DoesNotContain("LogRedactor", source, StringComparison.Ordinal);
        Assert.DoesNotContain("Licensing", source, StringComparison.Ordinal);
    }

    private static string FindSource(string relative)
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
        {
            var p = Path.Combine(d.FullName, "src", "backend", "Hasm.Infrastructure", relative);
            if (File.Exists(p)) return p;
        }
        throw new FileNotFoundException(relative);
    }
}
