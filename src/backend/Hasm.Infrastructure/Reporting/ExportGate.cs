using Hasm.Infrastructure.Attachments;

namespace Hasm.Infrastructure.Reporting;

public enum ExportAdmission { Admitted = 0, Busy = 1, RateLimited = 2 }

/// <summary>
/// Admission control for report/statement exports (security audit 5.2 SA-06): a process-wide and a per-user ceiling of simultaneous exports (<see cref="UploadGate"/> pattern, never waits) and a
/// per-user start rate over a one-minute sliding window. Refusal is immediate and stable (<c>export_busy</c>, <c>export_rate_limited</c>); the slot must be disposed on every path.
/// </summary>
public sealed class ExportGate(ReportOptions options, TimeProvider clock)
{
    private readonly UploadGate concurrency = new(options.MaxConcurrentExports, options.MaxConcurrentExportsPerUser);
    private readonly object sync = new();
    private readonly Dictionary<Guid, Queue<DateTimeOffset>> starts = [];

    public int InUse => concurrency.InUse;

    public (ExportAdmission Result, IDisposable? Slot, int RetryAfterSeconds) TryEnter(Guid userId)
    {
        var now = clock.GetUtcNow();
        lock (sync)
        {
            if (starts.Count > 1024) foreach (var k in starts.Where(e => e.Value.Count == 0 || now - e.Value.Peek() >= TimeSpan.FromMinutes(1)).Select(e => e.Key).ToList()) starts.Remove(k);
            if (!starts.TryGetValue(userId, out var q)) starts[userId] = q = new Queue<DateTimeOffset>();
            while (q.Count > 0 && now - q.Peek() >= TimeSpan.FromMinutes(1)) q.Dequeue();
            if (q.Count >= options.MaxExportsPerUserPerMinute)
                return (ExportAdmission.RateLimited, null, Math.Max(1, (int)Math.Ceiling((q.Peek() + TimeSpan.FromMinutes(1) - now).TotalSeconds)));
            var slot = concurrency.TryEnter(userId);
            if (slot is null) return (ExportAdmission.Busy, null, 5);
            q.Enqueue(now);   // only an admitted export counts toward the rate
            return (ExportAdmission.Admitted, slot, 0);
        }
    }
}
