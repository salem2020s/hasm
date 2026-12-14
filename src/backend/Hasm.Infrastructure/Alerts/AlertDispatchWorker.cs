using System.Threading.Channels;

namespace Hasm.Infrastructure.Alerts;

public sealed record AlertDispatchOptions
{
    /// <summary>Alerts waiting for delivery; when full the NEWEST alert is dropped and counted (bounded memory under a burst).</summary>
    public int QueueCapacity { get; set; } = 256;
}

/// <summary>Counters only (no text): what the worker did since it started.</summary>
public sealed record AlertDispatchStats(long Enqueued, long Dropped, long Sent, long Failed, long Refused, long Skipped, long Disabled, long Faulted);

/// <summary>
/// Phase 4.6 S6 remainder (LW-M12 M-D P4): connects <see cref="AlertChannel"/> to <see cref="SmtpAlertSender"/>. INERT: nothing registers, starts or calls it (<see cref="AlertDispatchRegistration"/> is not called anywhere); no hosting package is referenced,
/// so it has the shape of a hosted service (<see cref="StartAsync"/>, <see cref="StopAsync"/>) for the host to adapt.
/// The channel callback (<see cref="OnAlert"/>) only writes to a bounded queue and returns at once (never blocks the raiser, never throws). One consumer loop delivers through the sender; the sender's rate limit, retry, TLS rule, disabled-by-default option and secret handling are unchanged.
/// Nothing is logged and no exception text is kept: a failure of the sender is counted (<see cref="AlertDispatchStats.Faulted"/>) and the loop continues. Stop cancels in-flight work and drains nothing further.
/// </summary>
public sealed class AlertDispatchWorker : IAlertSubscriber, IAsyncDisposable
{
    private readonly AlertChannel channel;
    private readonly SmtpAlertSender sender;
    private readonly Channel<AlertEvent> queue;
    private long enqueued, dropped, sent, failed, refused, skipped, disabled, faulted;
    private IDisposable? subscription;
    private CancellationTokenSource? cts;
    private Task? loop;
    private bool stopped;   // the queue writer is completed by StopAsync for good: a restart would silently drop every alert, so it is refused (review L-3 of LW-M12)
    private readonly object gate = new();

    public AlertDispatchWorker(AlertChannel channel, SmtpAlertSender sender, AlertDispatchOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(channel); ArgumentNullException.ThrowIfNull(sender);
        var o = options ?? new AlertDispatchOptions();
        if (o.QueueCapacity is < 1 or > 65536) throw new ArgumentException("alert_dispatch_options_invalid");
        this.channel = channel; this.sender = sender;
        queue = Channel.CreateBounded<AlertEvent>(new BoundedChannelOptions(o.QueueCapacity) { FullMode = BoundedChannelFullMode.Wait, SingleReader = true, SingleWriter = false });
    }

    public AlertDispatchStats Stats => new(Interlocked.Read(ref enqueued), Interlocked.Read(ref dropped), Interlocked.Read(ref sent), Interlocked.Read(ref failed), Interlocked.Read(ref refused), Interlocked.Read(ref skipped), Interlocked.Read(ref disabled), Interlocked.Read(ref faulted));

    public bool IsRunning { get { lock (gate) return loop is { IsCompleted: false }; } }

    /// <summary>Never blocks and never throws: a full queue drops the new alert (counted).</summary>
    public void OnAlert(AlertEvent alert)
    {
        if (alert is null) return;
        if (queue.Writer.TryWrite(alert)) Interlocked.Increment(ref enqueued);
        else Interlocked.Increment(ref dropped);
    }

    public Task StartAsync(CancellationToken ct = default)
    {
        lock (gate)
        {
            if (stopped) throw new InvalidOperationException("alert_dispatch_worker_stopped");   // create a new worker instead
            if (loop is not null) return Task.CompletedTask;   // idempotent
            cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            subscription = channel.Subscribe(this);
            loop = Task.Run(() => RunAsync(cts.Token));
        }
        return Task.CompletedTask;
    }

    private async Task RunAsync(CancellationToken ct)
    {
        try
        {
            await foreach (var alert in queue.Reader.ReadAllAsync(ct).ConfigureAwait(false))
            {
                try
                {
                    var r = await sender.SendAsync(alert, ct).ConfigureAwait(false);
                    switch (r.Status)
                    {
                        case SmtpSendStatus.Sent: Interlocked.Increment(ref sent); break;
                        case SmtpSendStatus.Failed: Interlocked.Increment(ref failed); break;
                        case SmtpSendStatus.Refused: Interlocked.Increment(ref refused); break;
                        case SmtpSendStatus.Skipped: Interlocked.Increment(ref skipped); break;
                        default: Interlocked.Increment(ref disabled); break;
                    }
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
                catch (Exception) { Interlocked.Increment(ref faulted); }   // text dropped; the loop survives
            }
        }
        catch (OperationCanceledException) { /* stopping */ }
    }

    /// <summary>Unsubscribes, stops accepting, cancels the consumer and waits for it (bounded by <paramref name="ct"/>).</summary>
    public async Task StopAsync(CancellationToken ct = default)
    {
        Task? running; CancellationTokenSource? source; IDisposable? sub;
        lock (gate) { running = loop; source = cts; sub = subscription; subscription = null; stopped = true; }
        sub?.Dispose();
        queue.Writer.TryComplete();
        source?.Cancel();
        if (running is not null) await running.WaitAsync(ct).ConfigureAwait(false);
        source?.Dispose();
        lock (gate) { loop = null; cts = null; }
    }

    public async ValueTask DisposeAsync() { try { await StopAsync(CancellationToken.None).ConfigureAwait(false); } catch (Exception) { /* disposing never throws */ } }
}
