using Hasm.Infrastructure.Diagnostics;

namespace Hasm.Infrastructure.Alerts;

public enum AlertSeverity { Info = 0, Warning = 1, Critical = 2 }

/// <summary>One delivered alert. Every text field is already redacted, neutralised (no CR/LF/control characters) and bounded; <see cref="SuppressedSinceLast"/> counts events of the same code dropped by de-duplication or rate limiting since the previous delivered one.</summary>
public sealed record AlertEvent(AlertSeverity Severity, string Code, string Message, DateTimeOffset TimestampUtc, string Source, int SuppressedSinceLast);

public enum AlertRaiseOutcome { Delivered, SuppressedDuplicate, SuppressedRateLimit }

public readonly record struct AlertRaiseResult(AlertRaiseOutcome Outcome, AlertEvent? Event);

/// <summary>Receives delivered alerts. Must be quick and must not block; an exception thrown here is contained by the channel (counted, never propagated, never logged with its text).</summary>
public interface IAlertSubscriber { void OnAlert(AlertEvent alert); }

public sealed record AlertChannelOptions
{
    /// <summary>Delivered events kept for <see cref="AlertChannel.Recent"/> (ring; oldest dropped).</summary>
    public int RecentCapacity { get; init; } = 256;
    public int MaxMessageChars { get; init; } = 512;
    /// <summary>Rate window per code and the number of DIFFERENT messages of one code delivered inside it (D-048 default: 3 per 60 s). An identical message inside the window is a duplicate and is never delivered twice.</summary>
    public TimeSpan Window { get; init; } = TimeSpan.FromSeconds(60);
    public int BurstPerCodeInWindow { get; init; } = 3;
    /// <summary>Distinct codes tracked at once; further codes share one overflow bucket (their own code is kept on the event).</summary>
    public int MaxTrackedCodes { get; init; } = 256;
    public int MaxSubscribers { get; init; } = 16;
}

/// <summary>
/// Phase 4.6 S6 (docs/PHASE-4.6.md, D-048): the LOCAL alert event channel. In-process, bounded, thread-safe, no database and no file (nothing survives a restart: the durable record is the audit chain / log, not this channel).
/// Time comes from an injected <see cref="TimeProvider"/> (deterministic tests). Every message and exception text passes <see cref="LogRedactor"/>; CR/LF and control characters are neutralised (log forging); sizes are bounded;
/// code and source must match [A-Za-z0-9._-]{1,64} (otherwise a fixed placeholder is used, the offending text is never echoed). INERT: nothing registers or calls it yet (final wiring waits for 4.5).
/// </summary>
public sealed class AlertChannel(TimeProvider clock, AlertChannelOptions? options = null)
{
    public const string InvalidCode = "invalid_code", InvalidSource = "invalid_source", OverflowBucket = "(overflow)";
    private readonly AlertChannelOptions opt = Validated(options ?? new AlertChannelOptions());
    private readonly object gate = new();
    private readonly Dictionary<string, CodeState> states = new(StringComparer.Ordinal);
    private readonly Queue<AlertEvent> recent = new();
    private IAlertSubscriber[] subscribers = [];
    private long subscriberFailures;

    private sealed class CodeState { public DateTimeOffset WindowStart; public int Delivered; public string? LastMessage; public int Suppressed; }

    private static AlertChannelOptions Validated(AlertChannelOptions o)
    {
        if (o.RecentCapacity is < 1 or > 4096 || o.MaxMessageChars is < 16 or > 4096 || o.Window <= TimeSpan.Zero || o.Window > TimeSpan.FromHours(24)
            || o.BurstPerCodeInWindow is < 1 or > 100 || o.MaxTrackedCodes is < 1 or > 4096 || o.MaxSubscribers is < 1 or > 64)
            throw new ArgumentException("alert_channel_options_invalid");
        return o;
    }

    public static bool IsValidToken(string? s)
    {
        if (string.IsNullOrEmpty(s) || s.Length > 64) return false;
        foreach (var c in s) if (!(c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '.' or '-' or '_')) return false;
        return true;
    }

    /// <summary>Contained failures of subscribers since creation (their exception text is never kept).</summary>
    public long SubscriberFailures => Interlocked.Read(ref subscriberFailures);

    public IDisposable Subscribe(IAlertSubscriber subscriber)
    {
        ArgumentNullException.ThrowIfNull(subscriber);
        lock (gate)
        {
            if (subscribers.Length >= opt.MaxSubscribers) throw new InvalidOperationException("alert_subscriber_limit");
            subscribers = [.. subscribers, subscriber];
        }
        return new Unsubscriber(this, subscriber);
    }

    private sealed class Unsubscriber(AlertChannel owner, IAlertSubscriber s) : IDisposable
    {
        private int done;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref done, 1) == 1) return;
            lock (owner.gate) owner.subscribers = owner.subscribers.Where(x => !ReferenceEquals(x, s)).ToArray();
        }
    }

    /// <summary>Delivered events, oldest first (a copy).</summary>
    public IReadOnlyList<AlertEvent> Recent() { lock (gate) return recent.ToArray(); }

    /// <summary>Redacts, bounds, de-duplicates and delivers. Never throws for bad input (an internal failure yields the redaction placeholder as message).</summary>
    public AlertRaiseResult Raise(AlertSeverity severity, string? code, string? message, Exception? exception = null, string? source = null)
    {
        var sev = Enum.IsDefined(severity) ? severity : AlertSeverity.Warning;
        var safeCode = IsValidToken(code) ? code! : InvalidCode;
        var safeSource = source is null ? "hasm" : IsValidToken(source) ? source : InvalidSource;
        var text = BuildMessage(message, exception);
        var now = clock.GetUtcNow();
        AlertEvent evt; IAlertSubscriber[] targets;
        lock (gate)
        {
            var key = TrackKey(safeCode, now);
            if (!states.TryGetValue(key, out var st)) states[key] = st = new CodeState { WindowStart = now };
            if (now - st.WindowStart >= opt.Window || now < st.WindowStart) { st.WindowStart = now; st.Delivered = 0; st.LastMessage = null; }
            if (st.LastMessage is not null && string.Equals(st.LastMessage, text, StringComparison.Ordinal)) { st.Suppressed = Math.Min(st.Suppressed + 1, int.MaxValue - 1); return new(AlertRaiseOutcome.SuppressedDuplicate, null); }
            if (st.Delivered >= opt.BurstPerCodeInWindow) { st.Suppressed = Math.Min(st.Suppressed + 1, int.MaxValue - 1); return new(AlertRaiseOutcome.SuppressedRateLimit, null); }
            st.Delivered++; st.LastMessage = text;
            evt = new AlertEvent(sev, safeCode, text, now, safeSource, st.Suppressed); st.Suppressed = 0;
            recent.Enqueue(evt);
            while (recent.Count > opt.RecentCapacity) recent.Dequeue();
            targets = subscribers;
        }
        foreach (var t in targets)
        {
            try { t.OnAlert(evt); }
            catch (Exception) { Interlocked.Increment(ref subscriberFailures); }   // contained; the text could carry anything
        }
        return new(AlertRaiseOutcome.Delivered, evt);
    }

    private string TrackKey(string code, DateTimeOffset now)
    {
        if (states.ContainsKey(code)) return code;
        if (states.Count >= opt.MaxTrackedCodes)
        {
            foreach (var k in states.Where(kv => now - kv.Value.WindowStart >= opt.Window && kv.Value.Suppressed == 0).Select(kv => kv.Key).ToList()) states.Remove(k);
            if (states.Count >= opt.MaxTrackedCodes) return OverflowBucket;
        }
        return code;
    }

    private string BuildMessage(string? message, Exception? ex)
    {
        try
        {
            var text = LogRedactor.RedactText(message);
            if (ex is not null) text = (text.Length == 0 ? "" : text + " | ") + LogRedactor.RedactException(ex);
            text = LogRedactor.Neutralise(text);
            return text.Length > opt.MaxMessageChars ? text[..opt.MaxMessageChars] + "...[TRUNCATED]" : text;
        }
        catch (Exception) { return LogRedactor.Unsafe; }
    }
}
