using System.Collections.Concurrent;

namespace Hasm.Infrastructure.Inbox;

/// <summary>
/// Per-user concurrency guard of the inbox computations (review M-2 of D-576 S1-S3): at most <see cref="Max"/> inbox computations of one user run at the same time in this server process; a further one is refused at
/// once (the API answers the existing <c>429 too_many_attempts</c>) instead of queueing work. Cost control only, never authorization.
/// </summary>
public sealed class InboxRequestGuard(int max = InboxRequestGuard.DefaultMax)
{
    public const int DefaultMax = 2;
    public int Max { get; } = max;
    private readonly ConcurrentDictionary<Guid, int> inFlight = new();

    /// <summary>Takes a slot for <paramref name="userId"/>; null when the user already has <see cref="Max"/> computations running. Dispose the lease to release the slot.</summary>
    public IDisposable? TryEnter(Guid userId)
    {
        if (inFlight.AddOrUpdate(userId, 1, (_, n) => n + 1) <= Max) return new Lease(this, userId);
        Release(userId);
        return null;
    }

    internal int InFlight(Guid userId) => inFlight.GetValueOrDefault(userId);

    internal void Release(Guid userId)
    {
        while (true)
        {
            var n = inFlight.GetValueOrDefault(userId);
            if (n == 0) return;   // nothing held (absent key): never spin on a failed TryRemove (L-7)
            if (n <= 1) { if (inFlight.TryRemove(new KeyValuePair<Guid, int>(userId, n))) return; }
            else if (inFlight.TryUpdate(userId, n - 1, n)) return;
        }
    }

    private sealed class Lease(InboxRequestGuard owner, Guid userId) : IDisposable
    {
        private int disposed;
        public void Dispose() { if (Interlocked.Exchange(ref disposed, 1) == 0) owner.Release(userId); }
    }
}
