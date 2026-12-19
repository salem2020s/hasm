using Hasm.Infrastructure.Companies;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Configuration;
using Hasm.Infrastructure.Recurring;
using Hasm.Infrastructure.Recurring.Scheduler;
using Hasm.Infrastructure.Recurring.Template;
using Npgsql;

namespace Hasm.Api.Company;

/// <summary>
/// Q-L17 / T-PRT-002: configuration of the recurring tick host. DEFAULT OFF (<c>Recurring:Scheduler:Enabled</c> absent or not exactly "true" = off). Enabling needs a non-empty
/// <c>Recurring:Scheduler:ActorUserId</c> (the user id stamped on ledger rows; its choice is an owner/Cloud activation decision, no value is invented here). The interval is clamped to 30 seconds .. 24 hours.
/// Even when enabled nothing is created: no <see cref="IRecurringDocumentFactory"/> is registered in production, so the engine reports FactoryNotRegistered per template (D-663: the retry ROUTE stays 501).
/// </summary>
public sealed record RecurringSchedulerOptions(bool Enabled, Guid ActorUserId, TimeSpan Interval)
{
    public const string EnabledKey = "Recurring:Scheduler:Enabled";
    public const string ActorKey = "Recurring:Scheduler:ActorUserId";
    public const string IntervalKey = "Recurring:Scheduler:IntervalSeconds";
    public static readonly TimeSpan DefaultInterval = TimeSpan.FromMinutes(5);

    public static RecurringSchedulerOptions FromConfiguration(IConfiguration configuration)
    {
        var enabled = string.Equals(configuration[EnabledKey], "true", StringComparison.OrdinalIgnoreCase);
        var actor = Guid.TryParse(configuration[ActorKey], out var g) ? g : Guid.Empty;
        var interval = int.TryParse(configuration[IntervalKey], out var s) ? TimeSpan.FromSeconds(Math.Clamp(s, 30, 86400)) : DefaultInterval;
        return new(enabled, actor, interval);
    }
}

/// <summary>Q-L17: registration of the Q-L2 tick driver, the PostgreSQL advisory lease store and the (default-off) hosted service. Resolution is lazy: nothing connects to a database at start-up.</summary>
public static class RecurringSchedulerApiSetup
{
    public static IServiceCollection AddHasmRecurringScheduler(this IServiceCollection services, IConfiguration configuration)
    {
        string SystemConnection() { var o = HasmDatabaseOptions.FromConfiguration(configuration); o.EnsureValid(requireAdmin: false); return o.BuildSystemConnectionString(admin: false); }
        var options = RecurringSchedulerOptions.FromConfiguration(configuration);
        services.AddSingleton(options);
        // one dedicated, already-open connection per lease on the non-admin system database (advisory locks need no privilege); the store releases or discards it
        services.AddSingleton<IRecurringLeaseStore>(sp => new PgAdvisoryRecurringLeaseStore(async ct =>
        {
            var conn = new NpgsqlConnection(SystemConnection());
            try { await conn.OpenAsync(ct); return conn; }
            catch { await conn.DisposeAsync(); throw; }
        }, sp.GetRequiredService<TimeProvider>()));
        // production registers NO document factory: the unregistered default makes the engine claim nothing; pause/skip are enforced by the 0079 triggers on the ledger and the scheduler skips paused templates
        services.AddSingleton(sp => new RecurringScheduler(
            new RecurringRunEngine(new RecurringRunLedgerStore(sp.GetRequiredService<RecurringRunLedgerService>()), sp.GetService<IRecurringDocumentFactory>() ?? new UnregisteredRecurringDocumentFactory(), sp.GetRequiredService<TimeProvider>()),
            sp.GetRequiredService<IRecurringLeaseStore>(), $"{Environment.MachineName}:{Environment.ProcessId}"));
        services.AddSingleton(sp =>
        {
            var o = sp.GetRequiredService<RecurringSchedulerOptions>();
            var resolver = sp.GetRequiredService<CompanyDatabaseResolver>();
            var clock = sp.GetRequiredService<TimeProvider>();
            return new RecurringTickDriver(
                sp.GetRequiredService<RecurringScheduler>(),
                async ct => (await new CompanyRegistry(SystemConnection()).ListAsync(ct)).Where(c => c.State == ProvisioningState.Ready).Select(c => c.Id).ToList(),
                companyId => new SqlRecurringTemplateStore(resolver, companyId, clock),
                o.ActorUserId, clock);
        });
        services.AddHostedService(sp => new RecurringTickHostedService(sp.GetRequiredService<RecurringSchedulerOptions>(), sp, sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ILoggerFactory>().CreateLogger("Hasm.Recurring")));
        return services;
    }
}

/// <summary>Runs the tick driver on the configured interval ONLY when <see cref="RecurringSchedulerOptions.Enabled"/> and an actor are configured; otherwise it returns at once and nothing is resolved. A failed tick is logged by error type and never stops the host.</summary>
public sealed class RecurringTickHostedService(RecurringSchedulerOptions options, IServiceProvider services, TimeProvider clock, ILogger logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Enabled) return;
        if (options.ActorUserId == Guid.Empty) { logger.LogWarning("Recurring scheduler is enabled but {Key} is not a valid user id: not started.", RecurringSchedulerOptions.ActorKey); return; }
        try
        {
            var driver = services.GetRequiredService<RecurringTickDriver>();
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    var reports = await driver.TickOnceAsync(stoppingToken);
                    foreach (var r in reports.Where(r => r.Failure is not null)) logger.LogWarning("Recurring tick failed for a company ({ErrorType}).", r.Failure);
                }
                catch (Exception ex) when (ex is not OperationCanceledException) { logger.LogWarning("Recurring tick failed ({ErrorType}).", ex.GetType().Name); }
                await Task.Delay(options.Interval, clock, stoppingToken);
            }
        }
        catch (OperationCanceledException) { /* shutting down */ }
    }
}
