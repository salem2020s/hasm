using Microsoft.Extensions.DependencyInjection;
using Hasm.Infrastructure.Alerts;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 4.6 S6 remainder (LW-M12 M-D P4): the alert dispatch worker with a fake transport and a fake clock. No network, no real credential; every secret is a canary.</summary>
public sealed class AlertDispatchWorkerTests
{
    private const string PassCanary = "Cnry-Disp-Pass-90ab12ef";
    private const string ExCanary = "Cnry-Disp-Exc-5d6e7f80";

    private sealed class Transport : ISmtpTransport
    {
        public readonly List<SmtpMail> Mails = []; private readonly object g = new();
        public Func<CancellationToken, Task>? Hook; public Exception? Fail;
        public async Task SendAsync(SmtpMail mail, SmtpConnection connection, SmtpCredentials? credentials, CancellationToken ct)
        {
            lock (g) Mails.Add(mail);
            if (Hook is not null) await Hook(ct);
            if (Fail is not null) throw Fail;
        }
        public int Count { get { lock (g) return Mails.Count; } }
    }

    private sealed class Secrets : ISecretSource { public string? Read(string name) => name == "smtp.password" ? PassCanary : "user"; }

    private static SmtpAlertOptions On(int perHour = 1000) => new() { Enabled = true, Host = "smtp.example.org", From = "alerts@example.org", To = ["admin@example.org"], MaxMailsPerHour = perHour, MaxAttempts = 1 };

    private static (AlertChannel Channel, SmtpAlertSender Sender, Transport T, AlertDispatchWorker W) Make(SmtpAlertOptions? o = null, int capacity = 256, Transport? t = null)
    {
        var clock = new AlertFakeClock(); t ??= new Transport();
        var channel = new AlertChannel(clock, new AlertChannelOptions { BurstPerCodeInWindow = 100, RecentCapacity = 4096 });
        var sender = new SmtpAlertSender(o ?? On(), t, new Secrets(), clock, channel, (d, _) => Task.CompletedTask);
        return (channel, sender, t, new AlertDispatchWorker(channel, sender, new AlertDispatchOptions { QueueCapacity = capacity }));
    }

    private static async Task Until(Func<bool> done, int ms = 5000) { var end = Environment.TickCount64 + ms; while (!done() && Environment.TickCount64 < end) await Task.Delay(10); Assert.True(done(), "condition not reached in time"); }

    [Fact]
    public async Task A_stopped_worker_refuses_a_restart_instead_of_silently_dropping_every_alert()   // review L-3 of LW-M12
    {
        var (_, _, _, w) = Make();
        await w.StartAsync();
        await w.StopAsync();
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => w.StartAsync());
        Assert.Equal("alert_dispatch_worker_stopped", ex.Message);
        Assert.False(w.IsRunning);
    }

    [Fact]
    public async Task An_alert_raised_on_the_channel_is_delivered_through_the_sender()
    {
        var (ch, _, t, w) = Make();
        await w.StartAsync();
        ch.Raise(AlertSeverity.Critical, "disk.full", "disk almost full");
        await Until(() => t.Count == 1);
        Assert.Equal("[HASM] CRITICAL disk.full", t.Mails[0].Subject);
        await w.StopAsync();
        Assert.Equal(1, w.Stats.Sent); Assert.Equal(1, w.Stats.Enqueued);
    }

    [Fact]
    public async Task The_channel_callback_never_blocks_even_when_the_transport_is_stuck()
    {
        var gate = new TaskCompletionSource();
        var t = new Transport { Hook = ct => gate.Task.WaitAsync(ct) };
        var (ch, _, _, w) = Make(t: t, capacity: 4);
        await w.StartAsync();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        for (var i = 0; i < 50; i++) ch.Raise(AlertSeverity.Critical, "burst", "event " + i);
        Assert.True(sw.ElapsedMilliseconds < 2000, "raising 50 alerts while the transport hangs must not block: " + sw.ElapsedMilliseconds + " ms");
        gate.SetResult();
        await w.StopAsync();
    }

    [Fact]
    public async Task A_burst_is_bounded_the_queue_drops_the_newest_and_counts_them()
    {
        var gate = new TaskCompletionSource();
        var t = new Transport { Hook = ct => gate.Task.WaitAsync(ct) };
        var (ch, _, _, w) = Make(t: t, capacity: 5);
        await w.StartAsync();
        for (var i = 0; i < 200; i++) ch.Raise(AlertSeverity.Critical, "burst" + (i % 4), "event " + i);   // 4 codes: the channel's own per-code burst limit (100) is not what is tested here
        var s = w.Stats;
        Assert.Equal(200, s.Enqueued + s.Dropped);
        Assert.True(s.Dropped >= 190 - 1, "at most the capacity plus the one in flight are accepted: " + s.Dropped);
        Assert.True(s.Enqueued <= 6 + 1);
        gate.SetResult();
        await w.StopAsync();
    }

    [Fact]
    public async Task A_failing_transport_is_counted_the_loop_survives_and_nothing_secret_is_kept()
    {
        var t = new Transport { Fail = new SmtpTransportException(false) };
        var (ch, _, _, w) = Make(t: t);
        await w.StartAsync();
        for (var i = 0; i < 5; i++) ch.Raise(AlertSeverity.Critical, "c", "m" + i);
        await Until(() => w.Stats.Failed == 5);
        t.Fail = null; ch.Raise(AlertSeverity.Critical, "c", "after");
        await Until(() => w.Stats.Sent == 1);
        Assert.True(w.IsRunning);
        await w.StopAsync();
        Assert.DoesNotContain(PassCanary, w.Stats.ToString());
    }

    [Fact]
    public async Task An_exception_thrown_by_the_sender_path_is_contained_and_counted_without_its_text()
    {
        var t = new Transport { Fail = new InvalidOperationException(ExCanary) };
        var (ch, _, _, w) = Make(t: t);
        await w.StartAsync();
        ch.Raise(AlertSeverity.Critical, "c", "m");
        await Until(() => w.Stats.Failed + w.Stats.Faulted == 1);
        Assert.True(w.IsRunning);
        Assert.DoesNotContain(ExCanary, w.Stats.ToString());
        await w.StopAsync();
    }

    [Fact]
    public async Task A_disabled_sender_sends_nothing()
    {
        var (ch, _, t, w) = Make(new SmtpAlertOptions());
        await w.StartAsync();
        ch.Raise(AlertSeverity.Critical, "c", "m");
        await Until(() => w.Stats.Disabled == 1);
        Assert.Equal(0, t.Count);
        await w.StopAsync();
    }

    [Fact]
    public async Task The_senders_hourly_mail_cap_is_honoured_the_worker_adds_no_second_path()
    {
        var (ch, _, t, w) = Make(On(perHour: 3));
        await w.StartAsync();
        for (var i = 0; i < 10; i++) ch.Raise(AlertSeverity.Critical, "c", "m" + i);
        await Until(() => w.Stats.Sent + w.Stats.Refused == 10);
        Assert.Equal(3, t.Count); Assert.Equal(7, w.Stats.Refused);
        await w.StopAsync();
    }

    [Fact]
    public async Task Cancellation_stops_a_slow_send_cleanly_and_no_alert_is_delivered_after_stop()
    {
        var started = new TaskCompletionSource();
        var t = new Transport { Hook = async ct => { started.TrySetResult(); await Task.Delay(Timeout.Infinite, ct); } };
        var (ch, _, _, w) = Make(t: t);
        await w.StartAsync();
        ch.Raise(AlertSeverity.Critical, "c", "slow");
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await w.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(w.IsRunning);
        var before = t.Count;
        ch.Raise(AlertSeverity.Critical, "c", "after stop");
        await Task.Delay(100);
        Assert.Equal(before, t.Count);   // unsubscribed
        await w.StopAsync();             // idempotent
    }

    [Fact]
    public async Task Start_is_idempotent_and_a_second_worker_instance_is_not_needed()
    {
        var (ch, _, t, w) = Make();
        await w.StartAsync(); await w.StartAsync();
        ch.Raise(AlertSeverity.Critical, "c", "once");
        await Until(() => t.Count == 1); await Task.Delay(100);
        Assert.Equal(1, t.Count);
        await w.DisposeAsync();
    }

    [Fact]
    public void Options_are_validated_and_registration_registers_but_starts_nothing()
    {
        var clock = new AlertFakeClock(); var ch = new AlertChannel(clock);
        var sender = new SmtpAlertSender(new SmtpAlertOptions(), new Transport(), new Secrets(), clock);
        Assert.Throws<ArgumentException>(() => new AlertDispatchWorker(ch, sender, new AlertDispatchOptions { QueueCapacity = 0 }));
        var services = new ServiceCollection().AddHasmAlertDispatch(o => o.QueueCapacity = 8);
        Assert.Contains(services, d => d.ServiceType == typeof(AlertDispatchWorker));
        Assert.Equal(8, services.Single(d => d.ServiceType == typeof(AlertDispatchOptions)).ImplementationInstance is AlertDispatchOptions op ? op.QueueCapacity : -1);
    }

    [Fact]
    public void Nothing_calls_the_registration_and_the_sources_have_no_logging_or_network()
    {
        var root = AppContext.BaseDirectory; while (root is not null && !Directory.Exists(Path.Combine(root, "src", "backend"))) root = Path.GetDirectoryName(root);
        foreach (var host in new[] { "Hasm.Api", "Hasm.Admin" })
            foreach (var f in Directory.EnumerateFiles(Path.Combine(root!, "src", "backend", host), "*.cs", SearchOption.AllDirectories).Where(p => !p.Contains("/obj/") && !p.Contains("/bin/")))
                Assert.DoesNotContain("AddHasmAlertDispatch", File.ReadAllText(f));
        var src = File.ReadAllText(Path.Combine(root!, "src", "backend", "Hasm.Infrastructure", "Alerts", "AlertDispatchWorker.cs"));
        foreach (var banned in new[] { "ILogger", "Console.", "HttpClient", "Socket", "Process.", "File.", "ex.Message", "ToString()" }) Assert.DoesNotContain(banned, src);
    }
}
