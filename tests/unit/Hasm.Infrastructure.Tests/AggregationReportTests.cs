using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Reporting;

namespace Hasm.Infrastructure.Tests;

public class AggregationReportTests
{
    private static readonly DateOnly F = new(2026, 1, 1), T = new(2026, 12, 31);
    private static TrialBalanceView Tb(string cur, decimal d) => new(F, T, cur, [], 0m, d, d, 0m, true);

    private static AggregationReportService Svc(Dictionary<Guid, ConfigResult<TrialBalanceView>> map, params Guid[] partial) =>
        new((u, c, f, t, ct) => Task.FromResult(map.TryGetValue(c, out var r) ? r : ConfigResult<TrialBalanceView>.Fail(ConfigStatus.Forbidden, "forbidden")), (u, c, ct) => Task.FromResult(partial.Contains(c)));

    [Fact]
    public async Task Sums_authorized_companies_and_hides_unauthorized_ones()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), x = Guid.NewGuid();
        var s = Svc(new() { [a] = ConfigResult<TrialBalanceView>.Ok(Tb("JOD", 10m)), [b] = ConfigResult<TrialBalanceView>.Ok(Tb("JOD", 5m)) });
        var r = await s.TrialBalanceAsync(Guid.NewGuid(), [a, b, x, a], F, T);
        Assert.True(r.IsOk);
        Assert.Equal([a, b], r.Value!.Companies.Select(c => c.CompanyId));
        Assert.Equal((15m, 15m), (r.Value.TotalDebit, r.Value.TotalCredit));
    }

    [Fact]
    public async Task Mixed_base_currencies_are_refused_and_nothing_authorized_is_forbidden()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid();
        var s = Svc(new() { [a] = ConfigResult<TrialBalanceView>.Ok(Tb("JOD", 1m)), [b] = ConfigResult<TrialBalanceView>.Ok(Tb("USD", 1m)) });
        var m = await s.TrialBalanceAsync(Guid.NewGuid(), [a, b], F, T);
        Assert.Equal((ConfigStatus.Conflict, "mixed_base_currency"), (m.Status, m.Code));
        var n = await s.TrialBalanceAsync(Guid.NewGuid(), [Guid.NewGuid()], F, T);
        Assert.Equal(ConfigStatus.Forbidden, n.Status);
        Assert.Equal(ConfigStatus.Invalid, (await s.TrialBalanceAsync(Guid.NewGuid(), [], F, T)).Status);
    }

    [Fact]
    public async Task A_company_seen_only_in_part_is_flagged_and_the_total_is_marked_partial()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid();
        var map = new Dictionary<Guid, ConfigResult<TrialBalanceView>> { [a] = ConfigResult<TrialBalanceView>.Ok(Tb("JOD", 10m)), [b] = ConfigResult<TrialBalanceView>.Ok(Tb("JOD", 5m)) };
        var full = await Svc(map).TrialBalanceAsync(Guid.NewGuid(), [a, b], F, T);
        Assert.False(full.Value!.HasPartialScope);
        var part = await Svc(map, b).TrialBalanceAsync(Guid.NewGuid(), [a, b], F, T);
        Assert.True(part.Value!.HasPartialScope);
        Assert.Equal([false, true], part.Value.Companies.Select(c => c.IsPartialScope));
    }
}
