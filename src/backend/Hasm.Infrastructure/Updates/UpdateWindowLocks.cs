namespace Hasm.Infrastructure.Updates;

/// <summary>The locks D-175 step 2 holds for the update window (a fixed acquisition order, the enum order, so two holders cannot deadlock).</summary>
public enum UpdateWindowLockKind { BackupRun = 0, Retention = 1, Restore = 2, Provisioning = 3 }

/// <summary>One held lock. Disposing releases it; disposing twice is harmless.</summary>
public interface IUpdateWindowLock : IAsyncDisposable { UpdateWindowLockKind Kind { get; } }

/// <summary>
/// Port over the four existing lock owners (backup run, retention, restore, provisioning; the adapters live where those locks live and are Cloud-wired, LB-1 REQUEST-002). Returns null when the lock is
/// held by someone else (never waits, never steals); a connection or lock error throws and the step fails closed.
/// </summary>
public interface IUpdateWindowLocks
{
    Task<IUpdateWindowLock?> TryAcquireAsync(UpdateWindowLockKind kind, CancellationToken ct);
}

/// <summary>Holds the locks of one update window in memory. A process that dies loses them with its connections. The engine NEVER re-executes a Done step on rollback or resume, so a resumed process
/// does NOT get them back through the plan: the resume and rollback entries call <see cref="EnsureHeldForAsync"/> BEFORE the engine runs (M-3), and refuse <c>window_lock_busy</c> when another owner holds one.</summary>
public sealed class UpdateWindowLockHolder(IUpdateWindowLocks locks) : IAsyncDisposable
{
    public const string BusyCode = "window_lock_busy";
    private readonly List<IUpdateWindowLock> held = [];
    public int HeldCount => held.Count;
    public IReadOnlyList<UpdateWindowLockKind> HeldKinds => held.Select(h => h.Kind).ToList();

    /// <summary>The currently held lock of <paramref name="kind"/>, or null (C04: the pre-update backup runs on the held backup-run session).</summary>
    public IUpdateWindowLock? Held(UpdateWindowLockKind kind) => held.FirstOrDefault(h => h.Kind == kind);

    /// <summary>All or nothing, in enum order: when any lock is busy (or fails) the ones already taken are released and the step fails with <see cref="BusyCode"/>.</summary>
    public async Task AcquireAllAsync(CancellationToken ct)
    {
        await ReleaseAllAsync();                              // idempotent re-run: never hold a lock twice
        try
        {
            foreach (var kind in Enum.GetValues<UpdateWindowLockKind>().Order())
            {
                var l = await locks.TryAcquireAsync(kind, ct);
                if (l is null) throw new UpdateApplyException(BusyCode);
                held.Add(l);
            }
        }
        catch { await ReleaseAllAsync(); throw; }
    }

    /// <summary>
    /// M-3: for a rollback or forward resume in a NEW process. When the journal shows the acquire step started (it has an intent), is not yet compensated and the release step is not Done, the window is still logically open: all four locks are
    /// (re)acquired all-or-nothing (<c>window_lock_busy</c> when any is busy) before anything is compensated or resumed. Otherwise nothing is taken. Already held: nothing changes.
    /// </summary>
    public async Task EnsureHeldForAsync(UpdateJournalState journal, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(journal);
        if (!IsWindowOpen(journal) || held.Count == Enum.GetValues<UpdateWindowLockKind>().Length) return;
        await AcquireAllAsync(ct);
    }

    /// <summary>The window is logically open: the acquire step has an intent, is not compensated and the release step is not Done.</summary>
    public static bool IsWindowOpen(UpdateJournalState journal) =>
        journal.IntentSteps.Contains(UpdateWindowLockSteps.AcquireName) && !journal.RolledBackSteps.Contains(UpdateWindowLockSteps.AcquireName) && !journal.DoneSteps.Contains(UpdateWindowLockSteps.ReleaseName);

    /// <summary>
    /// D-2, FAIL CLOSED entry for rollback and forward resume: with a holder it re-takes the locks (<see cref="EnsureHeldForAsync"/>); WITHOUT a holder (a composition that forgot <c>UpdateApplyPorts.WindowLocks</c>) a journal that shows an open window is
    /// refused <c>window_locks_unavailable</c> before anything is compensated or resumed. A journal without a window needs no holder.
    /// </summary>
    public static async Task EnsureForResumeAsync(UpdateWindowLockHolder? holder, UpdateJournalState journal, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(journal);
        if (holder is not null) { await holder.EnsureHeldForAsync(journal, ct); return; }
        if (IsWindowOpen(journal)) throw new UpdateApplyException("window_locks_unavailable");
    }

    /// <summary>Releases in reverse order; a failing release does not stop the others (the first failure is rethrown afterwards).</summary>
    public async Task ReleaseAllAsync()
    {
        Exception? first = null;
        for (var i = held.Count - 1; i >= 0; i--)
        {
            try { await held[i].DisposeAsync(); } catch (Exception ex) { first ??= ex; }
        }
        held.Clear();
        if (first is not null) throw new UpdateApplyException("window_lock_release_failed");
    }

    public ValueTask DisposeAsync() => new(ReleaseAllAsync());
}

/// <summary>The two steps of the window: acquire (first of the plan, before the marker) and release (last, after reopen). Compensation of the acquire releases on every rollback path.</summary>
public static class UpdateWindowLockSteps
{
    public const string AcquireName = "window-locks-acquire", ReleaseName = "window-locks-release";

    public static IUpdateStep Acquire(UpdateWindowLockHolder holder) => new UpdateDelegateStep(AcquireName, _ => string.Join(',', Enum.GetValues<UpdateWindowLockKind>().Order().Select(k => k.ToString())),
        (_, ct) => holder.AcquireAllAsync(ct), (_, _, _) => holder.ReleaseAllAsync());

    public static IUpdateStep Release(UpdateWindowLockHolder holder) => new UpdateDelegateStep(ReleaseName, _ => "",
        (_, _) => holder.ReleaseAllAsync(), (_, _, _) => Task.CompletedTask);
}
