using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Reporting;

namespace Hasm.Infrastructure.Tests;

public class AggregationReportTests
{
    private static readonly DateOnly F = new(2026, 1, 1), T = new(2026, 12, 31);
    private static TrialBalanceView Tb(string cur, decimal d) => new(F, T, cur, [], 0m, d, d, 0m, true);

    private static AggregationReportService Svc(Dictionary<Guid, ConfigResult<TrialBalanceView>> map, params Guid[] partial) =>
        new((u, c, f, t, ct) => Task.FromResult(!map.TryGetValue(c, out var r) ? ConfigResult<ScopedTrialBalance>.Fail(ConfigStatus.Forbidden, "forbidden")
            : r.IsOk ? ConfigResult<ScopedTrialBalance>.Ok(new(r.Value!, partial.Contains(c))) : new ConfigResult<ScopedTrialBalance>(r.Status, r.Code, default, r.Fields)));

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

    [Fact]
    public async Task More_than_the_maximum_number_of_companies_is_refused_and_a_reversed_range_is_judged_only_after_the_permission_check()
    {
        var many = Enumerable.Range(0, AggregationReportService.MaxCompanies + 1).Select(_ => Guid.NewGuid()).ToList();
        // V-26 L2: the cap counts companies the caller may REPORT on (filter, then cap): 51 candidates none of which is reportable are Forbidden, not Invalid
        Assert.Equal(ConfigStatus.Forbidden, (await Svc([]).TrialBalanceAsync(Guid.NewGuid(), many, F, T)).Status);
        var over = await Svc(many.ToDictionary(x => x, _ => ConfigResult<TrialBalanceView>.Ok(Tb("JOD", 1m)))).TrialBalanceAsync(Guid.NewGuid(), many, F, T);
        Assert.Equal((ConfigStatus.Invalid, "invalid_selection", null), (over.Status, over.Code, over.Fields));
        Assert.True((await Svc(many.Take(AggregationReportService.MaxCompanies).ToDictionary(x => x, _ => ConfigResult<TrialBalanceView>.Ok(Tb("JOD", 1m)))).TrialBalanceAsync(Guid.NewGuid(), many.Take(AggregationReportService.MaxCompanies).ToList(), F, T)).IsOk);
        // nothing authorized: 403 whatever the range (no 400 before the permission decision)
        Assert.Equal(ConfigStatus.Forbidden, (await Svc([]).TrialBalanceAsync(Guid.NewGuid(), [Guid.NewGuid()], T, F)).Status);
        // an authorized company judges the range itself (here: refuses it)
        Guid a = Guid.NewGuid();
        var bad = Svc(new() { [a] = ConfigResult<TrialBalanceView>.Invalid([new("to", "invalid_range")]) });
        Assert.Equal(ConfigStatus.Invalid, (await bad.TrialBalanceAsync(Guid.NewGuid(), [a], T, F)).Status);
    }

    [Fact]
    public async Task A_company_without_a_base_currency_is_never_summed()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid();
        var s = Svc(new() { [a] = ConfigResult<TrialBalanceView>.Ok(Tb("", 10m)), [b] = ConfigResult<TrialBalanceView>.Ok(Tb("", 5m)) });
        var r = await s.TrialBalanceAsync(Guid.NewGuid(), [a, b], F, T);
        Assert.Equal((ConfigStatus.Conflict, "base_currency_not_set"), (r.Status, r.Code));
        Assert.Null(r.Value);
    }

    [Fact]
    public async Task A_member_of_more_than_the_cap_who_may_report_on_fewer_gets_the_total_of_those()
    {
        var many = Enumerable.Range(0, AggregationReportService.MaxCompanies + 10).Select(_ => Guid.NewGuid()).ToList();
        var reportable = many.Skip(5).Take(7).ToList();
        var s = Svc(reportable.ToDictionary(x => x, _ => ConfigResult<TrialBalanceView>.Ok(Tb("JOD", 2m))));
        var r = await s.TrialBalanceAsync(Guid.NewGuid(), many, F, T);
        Assert.True(r.IsOk);
        Assert.Equal(7, r.Value!.Companies.Count);
        Assert.Equal(14m, r.Value.TotalDebit);
        // above the candidate bound the request is refused without probing
        var tooMany = Enumerable.Range(0, AggregationReportService.MaxCandidates + 1).Select(_ => Guid.NewGuid()).ToList();
        var refused = await Svc([]).TrialBalanceAsync(Guid.NewGuid(), tooMany, F, T);
        Assert.Equal((ConfigStatus.Invalid, "invalid_selection", null), (refused.Status, refused.Code, refused.Fields));   // M1: plain code, no fields (wire shape 400 {error})
    }

    [Fact]
    public async Task An_unavailable_company_database_is_a_stable_code_not_an_exception()
    {
        Guid a = Guid.NewGuid();
        foreach (Exception down in new Exception[] { new Npgsql.NpgsqlException("db down"), new TimeoutException(), new IOException(), new Hasm.Infrastructure.CompanyDatabase.CompanyDatabaseException("x") })
        {
            var s = new AggregationReportService((u, c, f, t, ct) => throw down);
            var r = await s.TrialBalanceAsync(Guid.NewGuid(), [a], F, T);
            Assert.Equal((ConfigStatus.Conflict, AggregationReportService.UnavailableCode), (r.Status, r.Code));
        }
        // M5: a server SQL error is an outage only for connection-type SQLSTATEs
        foreach (var st in new[] { "08006", "08001", "3D000", "57P01", "57P03", "53300" })
            Assert.True(AggregationReportService.IsDatabaseUnavailable(new Npgsql.PostgresException("m", "ERROR", "ERROR", st)), st);
        foreach (var st in new[] { "42P01", "42703", "23505", "22012", "XX000" })
            Assert.False(AggregationReportService.IsDatabaseUnavailable(new Npgsql.PostgresException("m", "ERROR", "ERROR", st)), st);
        var sqlDefect = new AggregationReportService((u, c, f, t, ct) => throw new Npgsql.PostgresException("m", "ERROR", "ERROR", "42P01"));
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => sqlDefect.TrialBalanceAsync(Guid.NewGuid(), [a], F, T));
        // M4: a programming defect is NOT relabelled as an outage; it propagates
        var defect = new AggregationReportService((u, c, f, t, ct) => throw new InvalidOperationException("bug"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => defect.TrialBalanceAsync(Guid.NewGuid(), [a], F, T));
        var cancelled = new AggregationReportService((u, c, f, t, ct) => throw new OperationCanceledException());
        await Assert.ThrowsAsync<OperationCanceledException>(() => cancelled.TrialBalanceAsync(Guid.NewGuid(), [a], F, T));
    }
}
