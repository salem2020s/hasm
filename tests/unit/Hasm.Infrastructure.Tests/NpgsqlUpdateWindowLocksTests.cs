using Hasm.Infrastructure.Backup;
using Hasm.Infrastructure.Updates;
using Npgsql;
using Xunit;

namespace Hasm.Infrastructure.Tests;

/// <summary>CLOUD-OPS-1 C03/C04: the real window lock adapter over a fake session seam (the PostgreSQL behaviour of the keys is the lead's PG validation).</summary>
public sealed class NpgsqlUpdateWindowLocksTests
{
    private sealed class Server
    {
        public readonly HashSet<(int, int)> HeldByOthers = [];
        public readonly List<string> Log = [];
        public int Opened, Disposed;
        public bool ThrowOnLock;
    }

    private sealed class Factory(Server server) : IWindowLockSessionFactory
    {
        public Task<IWindowLockSession> OpenAsync(CancellationToken ct) { server.Opened++; return Task.FromResult<IWindowLockSession>(new Session(server)); }
    }

    private sealed class Session(Server server) : IWindowLockSession
    {
        private readonly List<(int, int)> mine = [];
        public Task<bool> TryLockAsync(int ns, int key, CancellationToken ct)
        {
            if (server.ThrowOnLock) throw new InvalidOperationException("db down");
            if (server.HeldByOthers.Contains((ns, key))) { server.Log.Add($"busy:{ns:X}/{key}"); return Task.FromResult(false); }
            mine.Add((ns, key)); server.HeldByOthers.Add((ns, key)); server.Log.Add($"take:{ns:X}/{key}"); return Task.FromResult(true);
        }
        public Task UnlockAllAsync() { foreach (var m in mine) server.HeldByOthers.Remove(m); mine.Clear(); return Task.CompletedTask; }
        public Task<T> WithConnectionAsync<T>(Func<NpgsqlConnection, Task<T>> action) => throw new NotSupportedException();
        public async ValueTask DisposeAsync() { await UnlockAllAsync(); server.Disposed++; }
    }

    [Fact]
    public void The_keys_are_the_ones_of_the_existing_owners__and_only_provisioning_is_not_supported()
    {
        Assert.Equal((0x48425255, 0), NpgsqlUpdateWindowLocks.KeyOf(UpdateWindowLockKind.BackupRun));                 // BackupRunService run lock
        Assert.Equal((0x48425255, 1), NpgsqlUpdateWindowLocks.KeyOf(UpdateWindowLockKind.Retention));                 // RetentionService restore/retention object
        Assert.Equal((0x48425255, 1), NpgsqlUpdateWindowLocks.KeyOf(UpdateWindowLockKind.Restore));                   // the SAME object: there is no second key for restore
        Assert.Null(NpgsqlUpdateWindowLocks.KeyOf(UpdateWindowLockKind.Provisioning));
    }

    [Fact]
    public async Task A_free_lock_is_taken_on_its_own_session_and_released_and_closed_on_dispose_twice_is_harmless()
    {
        var s = new Server(); var locks = new NpgsqlUpdateWindowLocks(new Factory(s));
        var l = await locks.TryAcquireAsync(UpdateWindowLockKind.BackupRun, default);
        Assert.NotNull(l); Assert.Equal(UpdateWindowLockKind.BackupRun, l!.Kind); Assert.Contains((0x48425255, 0), s.HeldByOthers);
        await l.DisposeAsync(); await l.DisposeAsync();
        Assert.Empty(s.HeldByOthers); Assert.Equal(1, s.Disposed);
    }

    [Fact]
    public async Task A_lock_held_by_another_session_returns_null_without_waiting_and_closes_the_probe_session()
    {
        var s = new Server(); s.HeldByOthers.Add((0x48425255, 1)); var locks = new NpgsqlUpdateWindowLocks(new Factory(s));
        Assert.Null(await locks.TryAcquireAsync(UpdateWindowLockKind.Retention, default));
        Assert.Equal(1, s.Disposed); Assert.Equal(["busy:48425255/1"], s.Log);                                         // exactly one non-blocking attempt
    }

    [Fact]
    public async Task A_connection_error_throws_and_leaks_no_session()
    {
        var s = new Server { ThrowOnLock = true };
        await Assert.ThrowsAsync<InvalidOperationException>(() => new NpgsqlUpdateWindowLocks(new Factory(s)).TryAcquireAsync(UpdateWindowLockKind.BackupRun, default));
        Assert.Equal(1, s.Disposed);
    }

    [Fact]
    public async Task Provisioning_fails_closed_before_any_session_is_opened()
    {
        var s = new Server();
        var ex = await Assert.ThrowsAsync<UpdateApplyException>(() => new NpgsqlUpdateWindowLocks(new Factory(s)).TryAcquireAsync(UpdateWindowLockKind.Provisioning, default));
        Assert.Equal("window_lock_kind_unsupported", ex.Code); Assert.Equal(0, s.Opened);
    }

    [Fact]
    public async Task Retention_and_Restore_share_one_session_of_the_same_key_released_when_the_last_is_disposed()
    {
        var s = new Server(); var locks = new NpgsqlUpdateWindowLocks(new Factory(s));
        var ret = await locks.TryAcquireAsync(UpdateWindowLockKind.Retention, default);
        var res = await locks.TryAcquireAsync(UpdateWindowLockKind.Restore, default);
        Assert.NotNull(ret); Assert.NotNull(res); Assert.Equal(UpdateWindowLockKind.Restore, res!.Kind);
        Assert.Equal(1, s.Opened);                                                                                     // one session, not two (a second session would be refused by the first)
        await res.DisposeAsync(); await res.DisposeAsync();                                                            // twice is harmless
        Assert.Contains((0x48425255, 1), s.HeldByOthers); Assert.Equal(0, s.Disposed);                                 // still held for Retention
        await ret!.DisposeAsync();
        Assert.Empty(s.HeldByOthers); Assert.Equal(1, s.Disposed);
        // after full release the key can be taken again on a fresh session
        Assert.NotNull(await locks.TryAcquireAsync(UpdateWindowLockKind.Restore, default)); Assert.Equal(2, s.Opened);
    }

    [Fact]
    public async Task Restore_is_refused_busy_when_another_session_holds_the_restore_object()
    {
        var s = new Server(); s.HeldByOthers.Add((0x48425255, 1));
        Assert.Null(await new NpgsqlUpdateWindowLocks(new Factory(s)).TryAcquireAsync(UpdateWindowLockKind.Restore, default));
        Assert.Equal(1, s.Disposed);
    }

    [Fact]
    public async Task The_holder_over_the_adapter_never_opens_the_window_while_provisioning_is_unsupported_and_releases_what_it_took()
    {
        var s = new Server(); var holder = new UpdateWindowLockHolder(new NpgsqlUpdateWindowLocks(new Factory(s)));
        var ex = await Assert.ThrowsAsync<UpdateApplyException>(() => holder.AcquireAllAsync(default));
        Assert.Equal("window_lock_kind_unsupported", ex.Code);
        Assert.Empty(s.HeldByOthers); Assert.Equal(0, holder.HeldCount);                                              // BackupRun, Retention and Restore were taken, then released all-or-nothing
        Assert.Equal(2, s.Disposed);                                                                                   // two sessions (run lock + the shared restore object)
    }

    [Fact]
    public async Task C04_a_concurrent_run_lock_holder_makes_the_window_busy_and_Held_returns_the_held_lock_by_kind()
    {
        var s = new Server(); s.HeldByOthers.Add((0x48425255, 0));
        var holder = new UpdateWindowLockHolder(new NpgsqlUpdateWindowLocks(new Factory(s)));
        var ex = await Assert.ThrowsAsync<UpdateApplyException>(() => holder.AcquireAllAsync(default));
        Assert.Equal(UpdateWindowLockHolder.BusyCode, ex.Code);
        Assert.Null(holder.Held(UpdateWindowLockKind.BackupRun));
    }

    [Fact]
    public void C04_the_backup_on_a_held_session_exists_and_refuses_a_session_without_the_lock_before_writing()
    {
        // the production seam: RunOnHeldLockAsync(root, held session, ...) never takes or releases the lock itself
        var m = typeof(BackupRunService).GetMethod(nameof(BackupRunService.RunOnHeldLockAsync));
        Assert.NotNull(m);
        Assert.Equal(typeof(NpgsqlConnection), m!.GetParameters()[1].ParameterType);
        var src = File.ReadAllText(Path.Combine(RepositoryRoot(), "src", "backend", "Hasm.Infrastructure", "Backup", "BackupRun.cs"));
        var body = src[src.IndexOf("RunOnHeldLockAsync", StringComparison.Ordinal)..];
        body = body[..body.IndexOf("Interval of the no-op", StringComparison.Ordinal)];
        Assert.True(body.IndexOf("run_lock_not_held", StringComparison.Ordinal) < body.IndexOf("RunLockedAsync", StringComparison.Ordinal));        // refusal precedes any run
        Assert.DoesNotContain("pg_try_advisory_lock", body); Assert.DoesNotContain("pg_advisory_unlock", body);                                    // never takes or releases
        var program = File.ReadAllText(Path.Combine(RepositoryRoot(), "src", "backend", "Hasm.Admin", "Program.cs"));
        Assert.Contains("RunOnHeldLockAsync(backupRoot, conn", program);
        Assert.DoesNotContain(".RunAsync(backupRoot", program);                                                       // the update backup never takes a second run lock
    }

    private static string RepositoryRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "CLAUDE.md"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("repository root not found");
    }
}
