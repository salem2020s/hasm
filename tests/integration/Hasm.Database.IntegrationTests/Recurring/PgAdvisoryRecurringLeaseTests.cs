using Hasm.Infrastructure.Recurring;
using Hasm.Infrastructure.Recurring.Scheduler;
using Npgsql;

namespace Hasm.Database.IntegrationTests;

/// <summary>Q-L2 LOCAL EVIDENCE (real PostgreSQL): the session advisory-lock lease store (no table, no migration). Run only through scripts/test-pg/local-pg-test.sh.</summary>
public class PgAdvisoryRecurringLeaseTests : B6TestBase
{
    private static readonly TimeSpan Ttl = TimeSpan.FromMinutes(5);
    private const string Key = "recurring:test-lease-key";

    private PgAdvisoryRecurringLeaseStore Store()
    {
        var cs = new NpgsqlConnectionStringBuilder(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName)) { Pooling = false }.ConnectionString;
        return new PgAdvisoryRecurringLeaseStore(async ct => { var c = new NpgsqlConnection(cs); await c.OpenAsync(ct); return c; }, Clock);
    }

    [PostgresFact]
    public async Task A_held_lease_excludes_a_second_holder_across_connections_until_it_is_disposed()
    {
        await PrepareB6(); var store = Store();
        var first = await store.TryAcquireAsync(Key, "w1", Ttl, default);
        Assert.NotNull(first); Assert.Equal((Key, "w1"), (first!.Key, first.Owner));
        Assert.Null(await store.TryAcquireAsync(Key, "w2", Ttl, default));
        var other = await store.TryAcquireAsync(Key + "-other", "w2", Ttl, default);   // a different key is independent
        Assert.NotNull(other); await other!.DisposeAsync();
        await first.DisposeAsync(); await first.DisposeAsync();                          // idempotent
        var again = await store.TryAcquireAsync(Key, "w2", Ttl, default);
        Assert.NotNull(again); await again!.DisposeAsync();
    }

    [PostgresFact]
    public async Task Parallel_acquirers_of_one_key_yield_exactly_one_holder()
    {
        await PrepareB6(); var store = Store();
        var leases = await Task.WhenAll(Enumerable.Range(0, 12).Select(i => store.TryAcquireAsync(Key, "w" + i, Ttl, default)));
        Assert.Equal(1, leases.Count(l => l is not null));
        foreach (var l in leases) if (l is not null) await l.DisposeAsync();
    }

    [PostgresFact]
    public async Task A_lease_is_taken_over_after_its_connection_dies_and_the_old_dispose_is_harmless()
    {
        await PrepareB6(); var store = Store();
        var dead = await store.TryAcquireAsync(Key, "crashed", Ttl, default);
        Assert.NotNull(dead);
        var k = PgAdvisoryRecurringLeaseStore.LockKey(Key);
        await using (var admin = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName)))
        {
            await admin.OpenAsync();
            await using var cmd = new NpgsqlCommand("SELECT pg_terminate_backend(pid) FROM pg_locks WHERE locktype = 'advisory' AND granted AND ((classid::bigint << 32) | objid::bigint) = @k AND pid <> pg_backend_pid()", admin);
            cmd.Parameters.AddWithValue("k", k);
            Assert.True(await cmd.ExecuteScalarAsync() is true);
        }
        IAsyncDisposable? taken = null;
        for (var i = 0; i < 50 && taken is null; i++) { taken = await store.TryAcquireAsync(Key, "survivor", Ttl, default); if (taken is null) await Task.Delay(100); }
        Assert.NotNull(taken);
        await dead!.DisposeAsync();                                                       // the dead holder's dispose must not release the survivor's lock
        Assert.Null(await store.TryAcquireAsync(Key, "third", Ttl, default));
        await taken!.DisposeAsync();
    }

    [PostgresFact]
    public async Task The_least_privilege_runtime_role_can_acquire_and_release_a_lease()
    {
        await PrepareB6();
        var store = new PgAdvisoryRecurringLeaseStore(async ct => await AsRuntime(), Clock);
        var lease = await store.TryAcquireAsync(Key, "runtime", Ttl, default);
        Assert.NotNull(lease);
        Assert.Null(await Store().TryAcquireAsync(Key, "admin", Ttl, default));
        await lease!.DisposeAsync();
        var after = await Store().TryAcquireAsync(Key, "admin", Ttl, default);
        Assert.NotNull(after); await after!.DisposeAsync();
    }

    [PostgresFact]
    public async Task M1_a_held_but_idle_lease_is_released_when_its_ttl_expires()
    {
        await PrepareB6();
        var cs = new NpgsqlConnectionStringBuilder(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName)) { Pooling = false }.ConnectionString;
        var store = new PgAdvisoryRecurringLeaseStore(async ct => { var c = new NpgsqlConnection(cs); await c.OpenAsync(ct); return c; }, TimeProvider.System);
        var hung = await store.TryAcquireAsync(Key, "hung", TimeSpan.FromMilliseconds(500), default);   // never disposed by its holder
        Assert.NotNull(hung);
        Assert.Null(await store.TryAcquireAsync(Key, "w2", Ttl, default));
        IRecurringLease? taken = null;
        for (var i = 0; i < 40 && taken is null; i++) { await Task.Delay(250); taken = await store.TryAcquireAsync(Key, "w2", Ttl, default); }
        Assert.NotNull(taken); await taken!.DisposeAsync(); await hung!.DisposeAsync();
    }
}
