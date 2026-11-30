using Hasm.Api.Hosting;
using Hasm.Infrastructure.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace Hasm.Api.Tests;

/// <summary>The anonymous readiness endpoint must not let a flood open database connections: single-flight plus a short cache that also covers failures.</summary>
public class ReadinessServiceTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static ReadinessService Service(Clock clock, Func<CancellationToken, Task<ReadinessResult>> probe) =>
        new(new ConfigurationBuilder().Build(), NullLogger<ReadinessService>.Instance, clock, probe);

    [Fact]
    public async Task Concurrent_requests_share_one_probe_and_the_result_is_cached_for_the_ttl_failures_included()
    {
        var clock = new Clock();
        var calls = 0;
        var release = new TaskCompletionSource();
        var service = Service(clock, async _ =>
        {
            Interlocked.Increment(ref calls);
            await release.Task;
            return new ReadinessResult(ReadinessService.DatabaseUnavailable, true);
        });

        var pending = Enumerable.Range(0, 50).Select(_ => service.CheckAsync()).ToArray();
        release.SetResult();
        var results = await Task.WhenAll(pending);
        Assert.Equal(1, calls);
        Assert.All(results, r => Assert.Equal(ReadinessService.DatabaseUnavailable, r.State));

        await service.CheckAsync();                                   // inside the TTL: the cached failure, no new probe
        Assert.Equal(1, calls);
        clock.Now += ReadinessService.CacheTtl + TimeSpan.FromMilliseconds(1);
        await service.CheckAsync();                                   // after the TTL: probes again
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task A_synchronously_failing_probe_is_probed_again_after_the_ttl()
    {
        var clock = new Clock();
        var calls = 0;
        var service = Service(clock, _ => { calls++; throw new DatabaseConfigurationException("x"); });
        await service.CheckAsync();
        await service.CheckAsync();
        Assert.Equal(1, calls);
        clock.Now += ReadinessService.CacheTtl + TimeSpan.FromMilliseconds(1);
        await service.CheckAsync();
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task A_configuration_error_is_unavailable_and_not_transient()
    {
        var service = Service(new Clock(), _ => throw new DatabaseConfigurationException("secret detail"));
        var r = await service.CheckAsync();
        Assert.Equal((ReadinessService.DatabaseUnavailable, false), (r.State, r.Transient));
    }
}
