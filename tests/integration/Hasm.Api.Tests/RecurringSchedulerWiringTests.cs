using Hasm.Api.Company;
using Hasm.Infrastructure.Recurring.Scheduler;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace Hasm.Api.Tests;

/// <summary>Q-L17: the Q-L2 tick driver and PostgreSQL advisory lease are registered; the hosted service exists but is OFF by default (D-663: the retry route stays 501, nothing is produced without a document factory).</summary>
public class RecurringSchedulerWiringTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    private static IConfiguration Cfg(params (string K, string V)[] kv) => new ConfigurationBuilder().AddInMemoryCollection(kv.Select(x => new KeyValuePair<string, string?>(x.K, x.V))).Build();

    [Fact]
    public void Options_default_to_off_and_only_the_exact_word_true_enables()
    {
        Assert.False(RecurringSchedulerOptions.FromConfiguration(Cfg()).Enabled);
        Assert.False(RecurringSchedulerOptions.FromConfiguration(Cfg((RecurringSchedulerOptions.EnabledKey, "1"))).Enabled);
        Assert.False(RecurringSchedulerOptions.FromConfiguration(Cfg((RecurringSchedulerOptions.EnabledKey, "yes"))).Enabled);
        Assert.True(RecurringSchedulerOptions.FromConfiguration(Cfg((RecurringSchedulerOptions.EnabledKey, "True"))).Enabled);
        Assert.Equal(Guid.Empty, RecurringSchedulerOptions.FromConfiguration(Cfg()).ActorUserId);
        Assert.Equal(RecurringSchedulerOptions.DefaultInterval, RecurringSchedulerOptions.FromConfiguration(Cfg()).Interval);
        Assert.Equal(TimeSpan.FromSeconds(30), RecurringSchedulerOptions.FromConfiguration(Cfg((RecurringSchedulerOptions.IntervalKey, "1"))).Interval);
        Assert.Equal(TimeSpan.FromHours(24), RecurringSchedulerOptions.FromConfiguration(Cfg((RecurringSchedulerOptions.IntervalKey, "99999999"))).Interval);
    }

    /// <summary>Placeholder database settings only so the singletons can be constructed; nothing connects (lazy), the lease and company enumeration are never invoked.</summary>
    private WebApplicationFactory<Program> Configured() => factory.WithWebHostBuilder(b =>
    {
        b.UseSetting("Hasm:Database:Password", "placeholder-pw");
        b.UseSetting("Hasm:Database:SystemDatabaseName", "d00112233445566778899aabbccddeeff");
        b.UseSetting("Hasm:Database:Host", "localhost");
        b.UseSetting("Hasm:Database:Username", "placeholder-user");
        b.UseSetting("Hasm:Database:CompanyCredentialDirectory", Path.Combine(Path.GetTempPath(), "hasm-wiring-" + Guid.NewGuid().ToString("N")));
    });

    [Fact]
    public void The_driver_scheduler_and_advisory_lease_resolve_and_the_hosted_service_is_registered_off()
    {
        using var f = Configured();
        var sp = f.Services;
        Assert.IsType<PgAdvisoryRecurringLeaseStore>(sp.GetRequiredService<IRecurringLeaseStore>());
        Assert.Same(sp.GetRequiredService<RecurringScheduler>(), sp.GetRequiredService<RecurringScheduler>());
        Assert.NotNull(sp.GetRequiredService<RecurringTickDriver>());
        Assert.Contains(sp.GetServices<IHostedService>(), s => s is RecurringTickHostedService);
        Assert.False(sp.GetRequiredService<RecurringSchedulerOptions>().Enabled);
    }

    [Fact]
    public async Task The_hosted_service_does_nothing_when_off_or_without_an_actor_and_never_resolves_the_driver()
    {
        var empty = new ServiceCollection().BuildServiceProvider();   // resolving the driver from it would throw
        foreach (var options in new[] { new RecurringSchedulerOptions(false, Guid.NewGuid(), TimeSpan.FromSeconds(30)), new RecurringSchedulerOptions(true, Guid.Empty, TimeSpan.FromSeconds(30)) })
        {
            using var host = new RecurringTickHostedService(options, empty, TimeProvider.System, NullLogger.Instance);
            await host.StartAsync(CancellationToken.None);
            await (host.ExecuteTask ?? Task.CompletedTask).WaitAsync(TimeSpan.FromSeconds(5));
            await host.StopAsync(CancellationToken.None);
        }
    }
}
