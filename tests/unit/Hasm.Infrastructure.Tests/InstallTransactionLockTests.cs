using Hasm.Infrastructure.Installer;
using Hasm.Infrastructure.Installer.Transaction;
using Xunit;

namespace Hasm.Infrastructure.Tests;

/// <summary>Q-L32: the cross-process lock around Apply and Recover.</summary>
public sealed class InstallTransactionLockTests
{
    private sealed class FakeLock : IInstallLock
    {
        public bool Held, BusyAtStart, Unavailable, Throw; public int Acquired, Released; public Action? DuringHold;
        public InstallLockAttempt TryAcquire()
        {
            if (Throw) throw new IOException("boom");
            if (Unavailable) return new InstallLockAttempt(null, false);
            if (BusyAtStart || Held) return new InstallLockAttempt(null, true);
            Held = true; Acquired++;
            return new InstallLockAttempt(new Releaser(this), false);
        }
        private sealed class Releaser(FakeLock l) : IDisposable { public void Dispose() { l.Held = false; l.Released++; } }
    }

    private static InstallPorts With(InstallWorld w, FakeLock l) => w.Ports with { Lock = l };

    [Fact]
    public void Apply_holds_the_lock_for_the_whole_transaction_and_releases_it_on_success_and_on_failure()
    {
        var w = new InstallWorld(); var l = new FakeLock();
        w.Fault.Hook = (_, what) => { if (what == "journal") Assert.True(l.Held, "the lock is held while the journal is appended"); };
        Assert.True(new InstallTransaction(With(w, l)).Apply(w.Request()).Success);
        Assert.False(l.Held); Assert.Equal(1, l.Acquired); Assert.Equal(1, l.Released);
        var w2 = new InstallWorld(); var l2 = new FakeLock(); w2.Fault.FailAt = 3;
        Assert.False(new InstallTransaction(With(w2, l2)).Apply(w2.Request()).Success);
        Assert.False(l2.Held); Assert.Equal(1, l2.Released);
    }

    [Fact]
    public void A_second_apply_or_recover_while_the_lock_is_held_is_refused_before_anything_is_read_or_changed()
    {
        var w = new InstallWorld(); var l = new FakeLock { Held = true }; var before = w.State();
        var a = new InstallTransaction(With(w, l)).Apply(w.Request());
        var r = new InstallTransaction(With(w, l)).Recover(w.Request());
        Assert.False(a.Success); Assert.Equal("install_in_progress", a.Code); Assert.Equal("lock", a.Step);
        Assert.False(r.Success); Assert.Equal("install_in_progress", r.Code);
        Assert.Equal(before, w.State()); Assert.Equal(0, w.Fault.Count); Assert.Empty(w.Journal.List);
        Assert.True(l.Held);                                                                       // the other holder's lock is untouched
    }

    [Fact]
    public void A_lock_that_cannot_be_established_or_throws_refuses_with_its_own_code_and_changes_nothing()
    {
        var w = new InstallWorld(); var before = w.State();
        Assert.Equal("install_lock_unavailable", new InstallTransaction(With(w, new FakeLock { Unavailable = true })).Apply(w.Request()).Code);
        Assert.Equal("install_lock_unavailable", new InstallTransaction(With(w, new FakeLock { Throw = true })).Apply(w.Request()).Code);
        Assert.Equal(before, w.State()); Assert.Equal(0, w.Fault.Count);
    }

    [Fact]
    public void A_throwing_transaction_still_releases_the_lock_and_without_a_lock_port_the_transaction_runs_as_before()
    {
        var w = new InstallWorld(); var l = new FakeLock(); w.Fault.Throw = true; w.Fault.FailAt = 4;
        var res = new InstallTransaction(With(w, l)).Apply(w.Request());
        Assert.False(res.Success); Assert.False(l.Held); Assert.Equal(l.Acquired, l.Released);
        var w2 = new InstallWorld(); Assert.True(new InstallTransaction(w2.Ports).Apply(w2.Request()).Success);
    }
}
