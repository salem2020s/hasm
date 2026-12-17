using Hasm.Infrastructure.Backup;
using Hasm.Infrastructure.Configuration;
using Npgsql;

namespace Hasm.Infrastructure.Updates;

/// <summary>One advisory-lock SESSION of the update window, behind a seam so the adapter is unit-testable without PostgreSQL (CLOUD-OPS-1 C03).</summary>
internal interface IWindowLockSession : IAsyncDisposable
{
    /// <summary><c>pg_try_advisory_lock(ns, key)</c> on this session: false when held by another session; never waits.</summary>
    Task<bool> TryLockAsync(int ns, int key, CancellationToken ct);
    /// <summary>Releases every advisory lock of the session explicitly (the server frees a closed session asynchronously), best effort.</summary>
    Task UnlockAllAsync();
    /// <summary>Runs <paramref name="action"/> on the underlying connection with the idle keep-alive paused (one user of the connection at a time), then resumes it. Only the PostgreSQL session supports it.</summary>
    Task<T> WithConnectionAsync<T>(Func<NpgsqlConnection, Task<T>> action);
}

/// <summary>Opens a lock session; the production implementation opens the system database as the admin role.</summary>
internal interface IWindowLockSessionFactory { Task<IWindowLockSession> OpenAsync(CancellationToken ct); }

internal sealed class NpgsqlWindowLockSession : IWindowLockSession
{
    private readonly NpgsqlConnection conn;
    private SessionKeepAlive? keepAlive;
    private NpgsqlWindowLockSession(NpgsqlConnection conn) => this.conn = conn;

    public NpgsqlConnection Connection => conn;

    public static async Task<NpgsqlWindowLockSession> OpenAsync(string connectionString, CancellationToken ct)
    {
        var c = new NpgsqlConnection(connectionString);
        try { await c.OpenAsync(ct); return new NpgsqlWindowLockSession(c); }
        catch { await c.DisposeAsync(); throw; }
    }

    public async Task<bool> TryLockAsync(int ns, int key, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("SELECT pg_try_advisory_lock(@ns, @k)", conn);
        cmd.Parameters.AddWithValue("ns", ns);
        cmd.Parameters.AddWithValue("k", key);
        var got = (bool)(await cmd.ExecuteScalarAsync(ct))!;
        if (got) keepAlive ??= new SessionKeepAlive(conn, BackupRunService.KeepAliveInterval);     // a session lock ends with its session: keep the idle window session alive (review L3 of the backup run)
        return got;
    }

    public async Task UnlockAllAsync()
    {
        if (keepAlive is not null) { await keepAlive.DisposeAsync(); keepAlive = null; }
        try { await using var unlock = new NpgsqlCommand("SELECT pg_advisory_unlock_all()", conn); await unlock.ExecuteNonQueryAsync(CancellationToken.None); }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException) { /* a broken session ends its locks with the backend anyway */ }
    }

    public async Task<T> WithConnectionAsync<T>(Func<NpgsqlConnection, Task<T>> action)
    {
        if (keepAlive is not null) { await keepAlive.DisposeAsync(); keepAlive = null; }
        try { return await action(conn); }
        finally { keepAlive = new SessionKeepAlive(conn, BackupRunService.KeepAliveInterval); }
    }

    public async ValueTask DisposeAsync() { await UnlockAllAsync(); await conn.DisposeAsync(); }
}

internal sealed class NpgsqlWindowLockSessionFactory(HasmDatabaseOptions options) : IWindowLockSessionFactory
{
    public async Task<IWindowLockSession> OpenAsync(CancellationToken ct) => await NpgsqlWindowLockSession.OpenAsync(options.BuildSystemConnectionString(admin: true), ct);
}

/// <summary>One held window lock: owns its session; disposing unlocks explicitly and closes it (twice is harmless).</summary>
public sealed class UpdateWindowSessionLock : IUpdateWindowLock
{
    private readonly IWindowLockSession session;
    private int disposed;
    internal UpdateWindowSessionLock(UpdateWindowLockKind kind, IWindowLockSession session) { Kind = kind; this.session = session; }
    public UpdateWindowLockKind Kind { get; }
    /// <summary>The held session, for the pre-update backup (C04: the backup runs on the held run-lock session, never takes a second lock).</summary>
    internal IWindowLockSession Session => session;
    /// <summary>Runs <paramref name="action"/> on the held session's connection (keep-alive paused meanwhile).</summary>
    public Task<T> WithConnectionAsync<T>(Func<NpgsqlConnection, Task<T>> action) => session.WithConnectionAsync(action);
    public async ValueTask DisposeAsync() { if (Interlocked.Exchange(ref disposed, 1) == 0) await session.DisposeAsync(); }
}

/// <summary>A lock handle that shares one session with the other kinds of the SAME advisory key (reference counted): the last handle disposed releases and closes the session.</summary>
public sealed class UpdateWindowSharedLock : IUpdateWindowLock
{
    private readonly SharedKeyHold hold;
    private int disposed;
    internal UpdateWindowSharedLock(UpdateWindowLockKind kind, SharedKeyHold hold) { Kind = kind; this.hold = hold; }
    public UpdateWindowLockKind Kind { get; }
    public async ValueTask DisposeAsync() { if (Interlocked.Exchange(ref disposed, 1) == 0) await hold.ReleaseAsync(); }
}

internal sealed class SharedKeyHold(IWindowLockSession session, SemaphoreSlim adapterGate, Action onEmpty)
{
    private int refs;
    /// <summary>Caller holds the adapter gate.</summary>
    public void AddRef() => refs++;
    public async Task ReleaseAsync()
    {
        bool last;
        await adapterGate.WaitAsync();                      // decrement and removal are atomic against a concurrent acquire of the same key
        try { last = --refs == 0; if (last) onEmpty(); } finally { adapterGate.Release(); }
        if (last) await session.DisposeAsync();
    }
}

/// <summary>
/// CLOUD-OPS-1 C03 (REQUEST-002): the real, NON-BLOCKING lock adapters of the update window over the existing lock owners, one session per lock, same keys as the owners so a competing run is genuinely refused:
/// <list type="bullet">
/// <item><see cref="UpdateWindowLockKind.BackupRun"/>: (<c>RunLockNamespace</c>, 0), the backup run lock (<c>BackupRunService</c>; also the first lock of <c>RetentionService.ApplyAsync</c>, so holding it keeps a retention deletion out).</item>
/// <item><see cref="UpdateWindowLockKind.Retention"/> and <see cref="UpdateWindowLockKind.Restore"/>: both are the ONE advisory object (<c>RunLockNamespace</c>, <c>RestoreLockObject</c> = 1): the retention apply takes it exclusively as its second lock and every restore,
/// trial restore and recovery test (D-135) takes it shared, so held exclusively it keeps all of them out. The code has no second key for "restore"; the two kinds therefore share ONE session of this adapter (reference counted: the session is released when the last of them is disposed).</item>
/// <item><see cref="UpdateWindowLockKind.Provisioning"/>: REFUSED fail-closed (<c>window_lock_kind_unsupported</c>). Its owners are the PER-COMPANY provisioning locks (<c>CompanyProvisioner.AcquireLockAsync</c>, also taken by <c>CompanyAdministration</c> and <c>CompanyBackupService</c>) which the update's OWN migration
/// subprocess (<c>migrate-companies</c>) and per-company backup take on their own sessions: a window that held them would make the update refuse itself (<c>company_busy</c>). Exact dependency: a lock hand-over in those owners (a session-reuse seam, or a parent-held-lock proof for the child), recorded once in docs/evidence/cloud-ops-1/PROGRESS.md; until then the readiness item stays and the window cannot be opened.</item>
/// </list>
/// A lock held by another session returns null (never waits, never steals); a connection error throws and the step fails closed.
/// </summary>
public sealed class NpgsqlUpdateWindowLocks : IUpdateWindowLocks
{
    public const string UnsupportedCode = "window_lock_kind_unsupported";
    private readonly IWindowLockSessionFactory factory;
    private readonly Dictionary<(int, int), SharedKeyHold> holds = [];
    private readonly SemaphoreSlim gate = new(1, 1);

    public NpgsqlUpdateWindowLocks(HasmDatabaseOptions options) : this(new NpgsqlWindowLockSessionFactory(options)) { }
    internal NpgsqlUpdateWindowLocks(IWindowLockSessionFactory factory) => this.factory = factory;

    /// <summary>The (namespace, key) of a supported kind; null for the kind that is refused.</summary>
    internal static (int Ns, int Key)? KeyOf(UpdateWindowLockKind kind) => kind switch
    {
        UpdateWindowLockKind.BackupRun => (BackupRunService.RunLockNamespace, 0),
        UpdateWindowLockKind.Retention or UpdateWindowLockKind.Restore => (BackupRunService.RunLockNamespace, RetentionService.RestoreLockObject),
        _ => null,
    };

    public async Task<IUpdateWindowLock?> TryAcquireAsync(UpdateWindowLockKind kind, CancellationToken ct)
    {
        if (KeyOf(kind) is not { } k) throw new UpdateApplyException(UnsupportedCode);
        await gate.WaitAsync(ct);
        try
        {
            if (holds.TryGetValue(k, out var existing)) { existing.AddRef(); return new UpdateWindowSharedLock(kind, existing); }   // the same advisory object is already held by this window
            var session = await factory.OpenAsync(ct);
            try
            {
                if (!await session.TryLockAsync(k.Ns, k.Key, ct)) { await session.DisposeAsync(); return null; }
            }
            catch { await session.DisposeAsync(); throw; }
            if (k.Key == 0) return new UpdateWindowSessionLock(kind, session);       // the run lock keeps its session handle: the pre-update backup runs on it (C04)
            var hold = new SharedKeyHold(session, gate, () => holds.Remove(k));
            hold.AddRef(); holds[k] = hold;
            return new UpdateWindowSharedLock(kind, hold);
        }
        finally { gate.Release(); }
    }
}
