using Hasm.Infrastructure.Updates;
using Xunit;

namespace Hasm.Infrastructure.Tests;

public sealed class UpdateWindowLocksTests : IDisposable
{
    private readonly string state = Path.Combine(Path.GetTempPath(), "hasm-wl-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { try { Directory.Delete(state, true); } catch (IOException) { } }

    private sealed class FakeLocks : IUpdateWindowLocks
    {
        public readonly HashSet<UpdateWindowLockKind> Busy = [];       // held by someone else
        public readonly HashSet<UpdateWindowLockKind> Held = [];        // held by us
        public readonly List<string> Log = [];
        public UpdateWindowLockKind? ThrowOn;
        public UpdateWindowLockKind? ThrowOnRelease;
        public Task<IUpdateWindowLock?> TryAcquireAsync(UpdateWindowLockKind kind, CancellationToken ct)
        {
            if (ThrowOn == kind) throw new InvalidOperationException("db down");
            if (Busy.Contains(kind) || Held.Contains(kind)) { Log.Add("busy:" + kind); return Task.FromResult<IUpdateWindowLock?>(null); }
            Held.Add(kind); Log.Add("take:" + kind);
            return Task.FromResult<IUpdateWindowLock?>(new Lock(this, kind));
        }
        private sealed class Lock(FakeLocks o, UpdateWindowLockKind k) : IUpdateWindowLock
        {
            private bool done;
            public UpdateWindowLockKind Kind => k;
            public ValueTask DisposeAsync()
            {
                if (done) return ValueTask.CompletedTask;
                done = true; o.Held.Remove(k); o.Log.Add("free:" + k);
                if (o.ThrowOnRelease == k) throw new InvalidOperationException("release failed");
                return ValueTask.CompletedTask;
            }
        }
    }

    private UpdateRunContext Ctx() => new("0123456789abcdef0123456789abcdef", state, Path.Combine(state, "install"), "", new UpdateTrust(1, []), null, "win-x64", "1.0.0");

    private UpdateApplyEngine Engine(IReadOnlyList<IUpdateStep> steps) => new(new UpdateApplyJournal(state), steps);

    private static UpdateDelegateStep Work(string name, Action? act = null) => new(name, _ => "", (_, _) => { act?.Invoke(); return Task.CompletedTask; }, (_, _, _) => Task.CompletedTask);

    [Fact]
    public async Task All_four_locks_are_taken_in_enum_order_and_released_in_reverse_after_a_successful_window()
    {
        var l = new FakeLocks(); var h = new UpdateWindowLockHolder(l); var during = -1;
        var plan = new List<IUpdateStep> { UpdateWindowLockSteps.Acquire(h), Work("work", () => during = l.Held.Count), UpdateWindowLockSteps.Release(h) };
        Assert.Equal(UpdateRunResult.Applied, await Engine(plan).RunAsync(Ctx()));
        Assert.Equal(4, during);
        Assert.Empty(l.Held);
        Assert.Equal(["take:BackupRun", "take:Retention", "take:Restore", "take:Provisioning", "free:Provisioning", "free:Restore", "free:Retention", "free:BackupRun"], l.Log);
    }

    [Fact]
    public async Task A_busy_lock_refuses_the_update_before_any_later_step_and_releases_what_was_taken()
    {
        var l = new FakeLocks(); l.Busy.Add(UpdateWindowLockKind.Restore); var h = new UpdateWindowLockHolder(l); var ran = false;
        var plan = new List<IUpdateStep> { UpdateWindowLockSteps.Acquire(h), Work("work", () => ran = true), UpdateWindowLockSteps.Release(h) };
        Assert.Equal(UpdateRunResult.RolledBack, await Engine(plan).RunAsync(Ctx()));
        Assert.False(ran);
        Assert.Empty(l.Held);
        Assert.Equal(UpdateWindowLockHolder.BusyCode, new UpdateApplyJournal(state).Observe().FailureCode);
        Assert.DoesNotContain("take:Provisioning", l.Log);                      // never took the ones after the busy lock
    }

    [Fact]
    public async Task A_lock_error_fails_closed_and_releases_everything()
    {
        var l = new FakeLocks { ThrowOn = UpdateWindowLockKind.Retention }; var h = new UpdateWindowLockHolder(l);
        var plan = new List<IUpdateStep> { UpdateWindowLockSteps.Acquire(h), Work("work") };
        Assert.Equal(UpdateRunResult.RolledBack, await Engine(plan).RunAsync(Ctx()));
        Assert.Empty(l.Held);
        Assert.Equal(0, h.HeldCount);
    }

    [Fact]
    public async Task A_failure_after_acquire_rolls_back_and_the_compensation_releases_the_locks()
    {
        var l = new FakeLocks(); var h = new UpdateWindowLockHolder(l);
        var plan = new List<IUpdateStep> { UpdateWindowLockSteps.Acquire(h), Work("boom", () => throw new UpdateApplyException("boom_code")), UpdateWindowLockSteps.Release(h) };
        Assert.Equal(UpdateRunResult.RolledBack, await Engine(plan).RunAsync(Ctx()));
        Assert.Empty(l.Held);
        Assert.Equal("boom_code", new UpdateApplyJournal(state).Observe().FailureCode);
    }

    [Fact]
    public async Task An_interrupted_run_resumed_in_a_new_process_leaves_no_lock_held()
    {
        var l = new FakeLocks(); var h = new UpdateWindowLockHolder(l);
        var journal = new UpdateApplyJournal(state);
        journal.Fault = (n, before) => { if (n == 5 && before) throw new UpdateJournalException("journal_write_failed"); };     // power loss inside the run
        var plan = new List<IUpdateStep> { UpdateWindowLockSteps.Acquire(h), Work("work"), UpdateWindowLockSteps.Release(h) };
        Assert.Equal(UpdateRunResult.Stopped, await new UpdateApplyEngine(journal, plan).RunAsync(Ctx()));
        await h.DisposeAsync();                                                  // the dead process loses its connections
        var l2 = new FakeLocks(); var h2 = new UpdateWindowLockHolder(l2);
        var plan2 = new List<IUpdateStep> { UpdateWindowLockSteps.Acquire(h2), Work("work"), UpdateWindowLockSteps.Release(h2) };
        var result = await Engine(plan2).ResumeAsync(Ctx());
        Assert.Equal(UpdateRunResult.RolledBack, result);
        Assert.Empty(l2.Held);
    }

    [Fact]
    public async Task Re_running_the_acquire_never_holds_a_lock_twice()
    {
        var l = new FakeLocks(); var h = new UpdateWindowLockHolder(l);
        await h.AcquireAllAsync(CancellationToken.None);
        await h.AcquireAllAsync(CancellationToken.None);
        Assert.Equal(4, h.HeldCount);
        Assert.Equal(4, l.Held.Count);
        await h.DisposeAsync();
        Assert.Empty(l.Held);
    }

    [Fact]
    public async Task A_failing_release_still_releases_the_others_and_reports_a_stable_code()
    {
        var l = new FakeLocks { ThrowOnRelease = UpdateWindowLockKind.Provisioning }; var h = new UpdateWindowLockHolder(l);
        await h.AcquireAllAsync(CancellationToken.None);
        var ex = await Assert.ThrowsAsync<UpdateApplyException>(() => h.ReleaseAllAsync());
        Assert.Equal("window_lock_release_failed", ex.Code);
        Assert.Empty(l.Held);
        Assert.Equal(0, h.HeldCount);
    }

    [Fact]
    public async Task After_a_forward_failure_the_caller_disposes_the_holder_and_nothing_stays_locked()
    {
        var l = new FakeLocks(); await using (var h = new UpdateWindowLockHolder(l))
        {
            var plan = new List<IUpdateStep> { UpdateWindowLockSteps.Acquire(h), new UpdateDelegateStep("pnr", _ => "", (_, _) => Task.CompletedTask, (_, _, _) => Task.CompletedTask, pointOfNoReturn: true),
                Work("after", () => throw new UpdateApplyException("reopen_failed")), UpdateWindowLockSteps.Release(h) };
            Assert.Equal(UpdateRunResult.ForwardFailed, await Engine(plan).RunAsync(Ctx()));
            Assert.Equal(4, l.Held.Count);                                       // the window stays locked for the operator's forward resume ...
        }
        Assert.Empty(l.Held);                                                    // ... until the command ends and disposes the holder
    }

    [Fact]
    public async Task Acquire_is_all_or_nothing_a_busy_third_lock_refuses_window_lock_busy_and_the_first_two_are_released()
    {
        var l = new FakeLocks(); l.Busy.Add(UpdateWindowLockKind.Restore); var h = new UpdateWindowLockHolder(l);
        var ex = await Assert.ThrowsAsync<UpdateApplyException>(() => h.AcquireAllAsync(CancellationToken.None));
        Assert.Equal(UpdateWindowLockHolder.BusyCode, ex.Code);
        Assert.Equal(0, h.HeldCount);
        Assert.Empty(l.Held);
        Assert.Equal(["take:BackupRun", "take:Retention", "busy:Restore", "free:Retention", "free:BackupRun"], l.Log);
    }

    private async Task<(FakeLocks Locks, int[] HeldDuringCompensation)> InterruptedRunAsync()
    {
        var l = new FakeLocks(); var h = new UpdateWindowLockHolder(l);
        var journal = new UpdateApplyJournal(state);
        journal.Fault = (n, before) => { if (n == 5 && before) throw new UpdateJournalException("journal_write_failed"); };
        var plan = new List<IUpdateStep> { UpdateWindowLockSteps.Acquire(h), Work("work"), UpdateWindowLockSteps.Release(h) };
        Assert.Equal(UpdateRunResult.Stopped, await new UpdateApplyEngine(journal, plan).RunAsync(Ctx()));
        await h.DisposeAsync();                                                  // the dead process loses its connections
        return (l, [0]);
    }

    [Fact]
    public async Task A_rollback_in_a_new_process_takes_the_four_window_locks_BEFORE_compensating()
    {
        await InterruptedRunAsync();
        var l2 = new FakeLocks(); var h2 = new UpdateWindowLockHolder(l2); var during = -1;
        var plan2 = new List<IUpdateStep> { UpdateWindowLockSteps.Acquire(h2),
            new UpdateDelegateStep("work", _ => "", (_, _) => Task.CompletedTask, (_, _, _) => { during = l2.Held.Count; return Task.CompletedTask; }), UpdateWindowLockSteps.Release(h2) };
        await h2.EnsureHeldForAsync(new UpdateApplyJournal(state).Observe(), CancellationToken.None);
        Assert.Equal(4, h2.HeldCount);
        Assert.Equal(UpdateRunResult.RolledBack, await Engine(plan2).RollbackAsync(Ctx()));
        Assert.Equal(4, during);                                                 // the compensation of the work step ran under all four locks
        Assert.Empty(l2.Held);                                                   // the compensation of the acquire step released them
    }

    [Fact]
    public async Task A_rollback_in_a_new_process_is_refused_window_lock_busy_when_another_owner_holds_a_lock_and_nothing_is_taken()
    {
        await InterruptedRunAsync();
        var l2 = new FakeLocks(); l2.Busy.Add(UpdateWindowLockKind.Retention); var h2 = new UpdateWindowLockHolder(l2);
        var ex = await Assert.ThrowsAsync<UpdateApplyException>(() => h2.EnsureHeldForAsync(new UpdateApplyJournal(state).Observe(), CancellationToken.None));
        Assert.Equal(UpdateWindowLockHolder.BusyCode, ex.Code);
        Assert.Empty(l2.Held);
    }

    [Fact]
    public async Task EnsureHeld_takes_nothing_when_the_window_has_no_acquire_or_is_already_released()
    {
        var l = new FakeLocks(); var h = new UpdateWindowLockHolder(l);
        await h.EnsureHeldForAsync(new UpdateApplyJournal(state).Observe(), CancellationToken.None);       // empty journal
        Assert.Equal(0, h.HeldCount);
        var plan = new List<IUpdateStep> { UpdateWindowLockSteps.Acquire(h), Work("work"), UpdateWindowLockSteps.Release(h) };
        Assert.Equal(UpdateRunResult.Applied, await Engine(plan).RunAsync(Ctx()));
        await h.EnsureHeldForAsync(new UpdateApplyJournal(state).Observe(), CancellationToken.None);       // the release is Done: the window is closed
        Assert.Equal(0, h.HeldCount);
    }
}
