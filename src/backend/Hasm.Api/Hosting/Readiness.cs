using Hasm.Infrastructure.Configuration;
using Npgsql;

namespace Hasm.Api.Hosting;

/// <summary>
/// Readiness (QA-05): the process answering /api/v1/health is only ALIVE; it can still be unable to serve a login because the system database is down. This probe opens one short-lived,
/// unpooled connection with the runtime account and runs SELECT 1. The result is coarse and safe by construction: <c>ready</c> or <c>database_unavailable</c> (also for an invalid or
/// missing configuration). No host, port, account, connection string or exception text leaves this class; only the exception TYPE is logged. Company databases are checked per company
/// on use (503 company_unavailable), and migration currency is not checked here (not cheap, and not a reachability question).
/// </summary>
public static class ReadinessProbe
{
    public const string Ready = "ready";
    public const string DatabaseUnavailable = "database_unavailable";
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(4);

    public static async Task<string> CheckAsync(IConfiguration configuration, ILogger logger, CancellationToken ct)
    {
        try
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
            return Ready;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning("readiness.database_unavailable ({ErrorType})", ex.GetType().Name);
            return DatabaseUnavailable;
        }
    }
}
