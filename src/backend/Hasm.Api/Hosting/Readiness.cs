using Hasm.Infrastructure.Configuration;
using Npgsql;

namespace Hasm.Api.Hosting;

/// <summary>Coarse readiness result. <see cref="Transient"/> is false for a configuration problem (retrying will not help), so no Retry-After is sent for it.</summary>
public sealed record ReadinessResult(string State, bool Transient)
{
    public bool IsReady => State == ReadinessService.Ready;
}

/// <summary>
/// Readiness (QA-05): the process answering /api/v1/health is only ALIVE; it can still be unable to serve a login because the system database is down. The probe opens one short-lived,
/// unpooled connection with the runtime account and runs SELECT 1. The result is coarse and safe by construction: <c>ready</c> or <c>database_unavailable</c> (also for an invalid or
/// missing configuration). No host, port, account, connection string or exception text leaves this class; only the exception TYPE is logged.
/// The endpoint is anonymous, so the probe is protected against floods: at most ONE probe is in flight (concurrent callers share it) and every result, failures included, is cached for
/// <see cref="CacheTtl"/>, so the database sees at most one probe connection per interval however many requests arrive. Company databases are checked per company on use
/// (503 company_unavailable); migration currency is not checked here (not cheap, and not a reachability question).
/// </summary>
public sealed class ReadinessService(IConfiguration configuration, ILogger<ReadinessService> logger, TimeProvider clock, Func<CancellationToken, Task<ReadinessResult>>? probe = null)
{
    public const string Ready = "ready";
    public const string DatabaseUnavailable = "database_unavailable";
    public static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(4);

    private readonly Lock gate = new();
    private Task<ReadinessResult>? inFlight;
    private ReadinessResult? cached;
    private DateTimeOffset cachedUntil;

    public Task<ReadinessResult> CheckAsync()
    {
        lock (gate)
        {
            if (cached is not null && clock.GetUtcNow() < cachedUntil) return Task.FromResult(cached);
            return inFlight ??= RunAsync();
        }
    }

    private async Task<ReadinessResult> RunAsync()
    {
        await Task.Yield();   // a probe that fails synchronously must not complete before the caller has stored this task in inFlight (it would then never be cleared)
        ReadinessResult result;
        try { result = await (probe ?? ProbeDatabaseAsync)(CancellationToken.None); }   // never the caller's token: the result is shared
        catch (Exception ex)
        {
            logger.LogWarning("readiness.database_unavailable ({ErrorType})", ex.GetType().Name);
            result = new ReadinessResult(DatabaseUnavailable, ex is not (DatabaseConfigurationException or ArgumentException));
        }
        lock (gate)
        {
            cached = result;
            cachedUntil = clock.GetUtcNow() + CacheTtl;
            inFlight = null;
        }
        return result;
    }

    private async Task<ReadinessResult> ProbeDatabaseAsync(CancellationToken ct)
    {
        var options = HasmDatabaseOptions.FromConfiguration(configuration);
        options.EnsureValid(requireAdmin: false);
        var cs = new NpgsqlConnectionStringBuilder(options.BuildSystemConnectionString(admin: false)) { Pooling = false, Timeout = 3, CommandTimeout = 3 }.ConnectionString;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(Limit);
        await using var conn = new NpgsqlConnection(cs);
        await conn.OpenAsync(limit.Token);
        await using var cmd = new NpgsqlCommand("SELECT 1", conn);
        await cmd.ExecuteScalarAsync(limit.Token);
        return new ReadinessResult(Ready, true);
    }
}
