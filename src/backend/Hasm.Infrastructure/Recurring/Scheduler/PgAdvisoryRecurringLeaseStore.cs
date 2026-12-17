using System.Security.Cryptography;
using System.Text;
using Npgsql;

namespace Hasm.Infrastructure.Recurring.Scheduler;

/// <summary>
/// T-PRT-002 remainder: a PostgreSQL SESSION advisory-lock implementation of <see cref="IRecurringLeaseStore"/>. NO table and NO migration. One DEDICATED connection (supplied by <paramref name="openConnection"/>, already open) is held per lease;
/// <c>pg_try_advisory_lock(bigint)</c> on a hash of the key is the lease, so it is released on dispose and automatically when the connection or backend dies (a crashed worker never blocks a template). The ttl is ENFORCED client-side (M-1): a timer
/// releases the lease (unlock and drop the connection) when <see cref="IRecurringLease.ExpiresAtUtc"/> passes, so a hung but connected holder cannot keep a template forever. The lease is a liveness aid only; correctness (no double run) is always the ledger's unique (template, cycle) claim.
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
            if (await cmd.ExecuteScalarAsync(ct) is true) return new Lease(conn, key, owner, clock.GetUtcNow() + ttl, clock, ttl);
        }
        catch { await conn.DisposeAsync(); throw; }
        await conn.DisposeAsync();
        return null;
    }

    /// <summary>M-2: releases a session lock; when the unlock throws or reports false the physical connection is DISCARDED (never reused by the pool) so the lock cannot survive. Returns true when released cleanly.</summary>
    internal static async Task<bool> ReleaseAsync(Func<Task<bool>> unlock, Action discardPhysicalConnection)
    {
        try { if (await unlock()) return true; }
        catch { /* fall through to discard */ }
        discardPhysicalConnection();
        return false;
    }

    private sealed class Lease : IRecurringLease
    {
        private readonly NpgsqlConnection _conn;
        private int _released;
        private readonly ITimer _expiry;
        public Lease(NpgsqlConnection conn, string key, string owner, DateTimeOffset expires, TimeProvider clock, TimeSpan ttl)
        {
            _conn = conn; Key = key; Owner = owner; ExpiresAtUtc = expires;
            _expiry = clock.CreateTimer(_ => _ = DisposeAsync().AsTask().ContinueWith(_ => { }, TaskScheduler.Default), null, ttl, Timeout.InfiniteTimeSpan);
        }
        public string Key { get; }
        public string Owner { get; }
        public DateTimeOffset ExpiresAtUtc { get; }

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _released, 1) != 0) return;
            await _expiry.DisposeAsync();
            try
            {
                if (_conn.State == System.Data.ConnectionState.Open)
                {
                    await ReleaseAsync(async () =>
                    {
                        await using var cmd = new NpgsqlCommand("SELECT pg_advisory_unlock(@k)", _conn);
                        cmd.Parameters.AddWithValue("k", LockKey(Key));
                        return await cmd.ExecuteScalarAsync() is true;
                    }, () => NpgsqlConnection.ClearPool(_conn));
                }
            }
            finally { await _conn.DisposeAsync(); }
        }
    }
}
