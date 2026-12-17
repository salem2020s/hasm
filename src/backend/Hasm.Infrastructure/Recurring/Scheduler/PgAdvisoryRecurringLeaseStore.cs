using System.Security.Cryptography;
using System.Text;
using Npgsql;

namespace Hasm.Infrastructure.Recurring.Scheduler;

/// <summary>
/// T-PRT-002 remainder: a PostgreSQL SESSION advisory-lock implementation of <see cref="IRecurringLeaseStore"/>. NO table and NO migration. One DEDICATED connection (supplied by <paramref name="openConnection"/>, already open) is held per lease;
/// <c>pg_try_advisory_lock(bigint)</c> on a hash of the key is the lease, so it is released on dispose and automatically when the connection or backend dies (a crashed worker never blocks a template). The ttl is advisory
/// (<see cref="IRecurringLease.ExpiresAtUtc"/>): PostgreSQL has no time-based expiry here. The lease is a liveness aid only; correctness (no double run) is always the ledger's unique (template, cycle) claim.
/// The statement needs no privilege beyond connecting. NOT registered anywhere (Cloud wires it).
/// </summary>
public sealed class PgAdvisoryRecurringLeaseStore(Func<CancellationToken, Task<NpgsqlConnection>> openConnection, TimeProvider clock) : IRecurringLeaseStore
{
    /// <summary>Stable signed 64-bit key of a lease key (first 8 bytes of SHA-256, big-endian).</summary>
    public static long LockKey(string key) => System.Buffers.Binary.BinaryPrimitives.ReadInt64BigEndian(SHA256.HashData(Encoding.UTF8.GetBytes(key)));

    public async Task<IRecurringLease?> TryAcquireAsync(string key, string owner, TimeSpan ttl, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(owner) || ttl <= TimeSpan.Zero) return null;
        var conn = await openConnection(ct);
        try
        {
            await using var cmd = new NpgsqlCommand("SELECT pg_try_advisory_lock(@k)", conn);
            cmd.Parameters.AddWithValue("k", LockKey(key));
            if (await cmd.ExecuteScalarAsync(ct) is true) return new Lease(conn, key, owner, clock.GetUtcNow() + ttl);
        }
        catch { await conn.DisposeAsync(); throw; }
        await conn.DisposeAsync();
        return null;
    }

    private sealed class Lease(NpgsqlConnection conn, string key, string owner, DateTimeOffset expires) : IRecurringLease
    {
        private int _released;
        public string Key => key;
        public string Owner => owner;
        public DateTimeOffset ExpiresAtUtc => expires;

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _released, 1) != 0) return;
            try
            {
                if (conn.State == System.Data.ConnectionState.Open)
                {
                    await using var cmd = new NpgsqlCommand("SELECT pg_advisory_unlock(@k)", conn);
                    cmd.Parameters.AddWithValue("k", LockKey(key));
                    await cmd.ExecuteScalarAsync();
                }
            }
            catch { /* a dead connection has already released the session lock */ }
            finally { await conn.DisposeAsync(); }
        }
    }
}
