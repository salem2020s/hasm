namespace Hasm.Infrastructure.Alerts;

/// <summary>
/// Supplies the figures of ONE poll (replica status, licence status, disk space). The implementation reads only; it never writes and never invents a figure. A source that has nothing to report returns null (the poll then evaluates nothing).
/// The licence figures are filled by the licence side (NEEDS N-1); this class never reaches into the licence folder.
/// </summary>
public interface IOperationalSnapshotSource
{
    Task<OperationalSnapshot?> ReadAsync(DateTimeOffset now, CancellationToken ct);
}

/// <summary>
/// Options of the poller. There is NO default instance and no default number: the caller states every bound. <see cref="RepeatAfter"/> null means an alert that stays active is raised ONCE (until it clears or gets worse);
/// a value re-raises a still-active alert after that span.
/// </summary>
public sealed record OperationalAlertPollerOptions(AlertThresholds Thresholds, int MaxRaisesPerPoll, TimeSpan? RepeatAfter)
{
    public const int MaxRaisesCeiling = 500;

    public string? Validate()
    {
        if (Thresholds is null) return "thresholds_missing";
        if (Thresholds.Validate() is { } bad) return bad;
        if (MaxRaisesPerPoll is < 1 or > MaxRaisesCeiling) return "max_raises_invalid";
        if (RepeatAfter is { } r && r <= TimeSpan.Zero) return "repeat_after_invalid";
        return null;
    }
}

public enum OperationalPollStatus
{
    /// <summary>No source, no channel or unusable options: nothing is read, nothing is raised.</summary>
    Disabled = 0,
    Completed = 1,
    /// <summary>The source returned nothing (null).</summary>
    NoSnapshot = 2,
    /// <summary>The evaluator refused the snapshot (too large, thresholds unusable); the refusal code is in <see cref="OperationalPollResult.Error"/>.</summary>
    Refused = 3,
    /// <summary>The source threw; the exception text is never kept.</summary>
    SourceFailed = 4,
    /// <summary>Another poll of this instance was still running.</summary>
    Overlapped = 5,
    Cancelled = 6,
}

/// <param name="Evaluated">alerts the evaluator produced</param>
/// <param name="Raised">alerts delivered to the channel</param>
/// <param name="Suppressed">alerts not raised: already raised and still active, or dropped by the channel's own duplicate/rate rules</param>
/// <param name="Deferred">alerts left for the next poll because the per-poll bound was reached</param>
/// <param name="Cleared">remembered alerts that are no longer active (a recurrence is raised again)</param>
public sealed record OperationalPollResult(OperationalPollStatus Status, string? Error, int Evaluated, int Raised, int Suppressed, int Deferred, int Cleared)
{
    public static OperationalPollResult Of(OperationalPollStatus status, string? error = null) => new(status, error, 0, 0, 0, 0, 0);
}

/// <summary>
/// S-3 (Phase 4.6, non-S2 part): ONE poll = snapshot source, then <see cref="OperationalAlertEvaluator.Evaluate"/>, then <see cref="AlertChannel.Raise"/>. A PLAIN class: no hosting, no timer, no thread, no registration, nothing calls it yet; a host decides
/// when to call <see cref="PollAsync"/> (and registers it, a Cloud wiring step). Properties: DISABLED (nothing read, nothing raised) when the source, the channel or valid options are missing; DE-DUPLICATED per alert (code, source, subject): an alert that is still
/// active is not raised again until it clears, gets worse, or the stated <see cref="OperationalAlertPollerOptions.RepeatAfter"/> passed; BOUNDED per poll by <see cref="OperationalAlertPollerOptions.MaxRaisesPerPoll"/> (critical alerts first; the rest is
/// deferred, not forgotten); and it NEVER throws into the host (a failing source or channel is contained and counted; the exception text is never kept). The message of an alert holds stable codes and numbers only (the evaluator guarantees it).
/// The remembered set is bounded by the evaluator's own input bounds. Time comes from the injected clock.
/// </summary>
public sealed class OperationalAlertPoller
{
    private readonly IOperationalSnapshotSource? _source;
    private readonly AlertChannel? _channel;
    private readonly OperationalAlertPollerOptions? _options;
    private readonly TimeProvider _clock;
    private readonly SemaphoreSlim _single = new(1, 1);
    private readonly Dictionary<(string Code, string Source, string Subject), (OperationalAlertSeverity Severity, DateTimeOffset At)> _raised = [];
    private long _failures;

    public OperationalAlertPoller(IOperationalSnapshotSource? source, AlertChannel? channel, OperationalAlertPollerOptions? options, TimeProvider? clock = null)
    {
        _source = source; _channel = channel; _options = options; _clock = clock ?? TimeProvider.System;
    }

    /// <summary>True when a poll reads and raises: a source, a channel and valid options are present.</summary>
    public bool IsEnabled => _source is not null && _channel is not null && _options is not null && _options.Validate() is null;

    /// <summary>Contained failures (source or channel) since creation.</summary>
    public long Failures => Interlocked.Read(ref _failures);

    public async Task<OperationalPollResult> PollAsync(CancellationToken ct = default)
    {
        if (!IsEnabled) return OperationalPollResult.Of(OperationalPollStatus.Disabled);
        if (!_single.Wait(0)) return OperationalPollResult.Of(OperationalPollStatus.Overlapped);
        try
        {
            var now = _clock.GetUtcNow();
            OperationalSnapshot? snapshot;
            try { snapshot = await _source!.ReadAsync(now, ct).ConfigureAwait(false); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return OperationalPollResult.Of(OperationalPollStatus.Cancelled); }
            catch (Exception) { Interlocked.Increment(ref _failures); return OperationalPollResult.Of(OperationalPollStatus.SourceFailed); }   // the text could carry anything
            if (snapshot is null) return OperationalPollResult.Of(OperationalPollStatus.NoSnapshot);

            var evaluated = OperationalAlertEvaluator.Evaluate(snapshot, _options!.Thresholds);
            if (!evaluated.IsValid) return OperationalPollResult.Of(OperationalPollStatus.Refused, evaluated.Error);

            var active = evaluated.Alerts.ToDictionary(a => Key(a));
            var cleared = 0;
            foreach (var k in _raised.Keys.Where(k => !active.ContainsKey(k)).ToList()) { _raised.Remove(k); cleared++; }

            int attempts = 0, raised = 0, suppressed = 0, deferred = 0;
            foreach (var alert in evaluated.Alerts)   // severity first, then deterministic order
            {
                var key = Key(alert);
                if (_raised.TryGetValue(key, out var last) && alert.Severity <= last.Severity && !(_options.RepeatAfter is { } span && now - last.At >= span))
                { suppressed++; continue; }
                if (attempts >= _options.MaxRaisesPerPoll) { deferred++; continue; }
                attempts++;
                if (Raise(alert)) { raised++; _raised[key] = (alert.Severity, now); }
                else suppressed++;
            }
            return new OperationalPollResult(OperationalPollStatus.Completed, null, evaluated.Alerts.Count, raised, suppressed, deferred, cleared);
        }
        finally { _single.Release(); }
    }

    private static (string, string, string) Key(OperationalAlert a) => (a.Code, a.Source, a.Subject);

    /// <summary>Delivers one alert; false when the channel dropped it (its own duplicate or rate rule) or failed.</summary>
    private bool Raise(OperationalAlert a)
    {
        try
        {
            var severity = a.Severity == OperationalAlertSeverity.Critical ? AlertSeverity.Critical : AlertSeverity.Warning;
            var facts = string.Join(' ', a.Facts.OrderBy(f => f.Key, StringComparer.Ordinal).Select(f => f.Key + "=" + f.Value));
            var message = $"{a.Source} {a.Subject} {a.Code}" + (facts.Length == 0 ? "" : " " + facts);
            var result = _channel!.Raise(severity, ChannelCode(a.Code), message, null, "operational-alerts");
            return result.Outcome == AlertRaiseOutcome.Delivered;
        }
        catch (Exception) { Interlocked.Increment(ref _failures); return false; }
    }

    /// <summary>The channel accepts [A-Za-z0-9._-]{1,64}: the evaluator's ':' separator becomes '.', and the code is bounded.</summary>
    internal static string ChannelCode(string code)
    {
        var c = code.Replace(':', '.');
        return c.Length > 64 ? c[..64] : c;
    }
}
