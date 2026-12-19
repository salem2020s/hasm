using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Reporting;

namespace Hasm.Infrastructure.Tests;

/// <summary>QA-026: the aggregated trial balance refuses a company without a base currency, and mixed base currencies, with an actionable error naming ONLY companies the caller may report on; nothing is converted, combined or silently omitted.</summary>
public class AggregationReportNamedErrorTests
{
    private static readonly DateOnly F = new(2026, 1, 1), T = new(2026, 12, 31);
    private static TrialBalanceView Tb(string cur, decimal d) => new(F, T, cur, [], 0m, d, d, 0m, true);
    private static ConfigResult<TrialBalanceView> Ok(string cur, decimal d) => ConfigResult<TrialBalanceView>.Ok(Tb(cur, d));

    private static AggregationReportService Svc(Dictionary<Guid, ConfigResult<TrialBalanceView>> map) =>
        new((u, c, f, t, ct) => Task.FromResult(!map.TryGetValue(c, out var r) ? ConfigResult<ScopedTrialBalance>.Fail(ConfigStatus.Forbidden, "forbidden")
            : r.IsOk ? ConfigResult<ScopedTrialBalance>.Ok(new(r.Value!, false)) : new ConfigResult<ScopedTrialBalance>(r.Status, r.Code, default, r.Fields)));

    [Fact]
    public async Task A_company_without_a_base_currency_is_named_and_the_others_are_not()
    {
        Guid good = Guid.NewGuid(), bad = Guid.NewGuid();
        var r = await Svc(new() { [good] = Ok("SYP", 10m), [bad] = Ok("", 5m) }).TrialBalanceAsync(Guid.NewGuid(), [good, bad], F, T);
        Assert.Equal((ConfigStatus.Conflict, "base_currency_not_set"), (r.Status, r.Code));
        Assert.Null(r.Value);                                                                                         // no total is produced
        var field = Assert.Single(r.Fields!);
        Assert.Equal(("company:" + bad.ToString("D"), "base_currency_not_set"), (field.Field, field.Code));
        Assert.DoesNotContain(r.Fields!, f => f.Field.Contains(good.ToString("D")));
    }

    [Fact]
    public async Task Whitespace_only_base_currency_is_not_a_currency_and_every_affected_company_is_named()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), c = Guid.NewGuid();
        var r = await Svc(new() { [a] = Ok("  ", 1m), [b] = Ok("SYP", 1m), [c] = Ok("", 1m) }).TrialBalanceAsync(Guid.NewGuid(), [a, b, c], F, T);
        Assert.Equal("base_currency_not_set", r.Code);
        Assert.Equal(new[] { a, c }.Select(x => "company:" + x.ToString("D")).Order(), r.Fields!.Select(f => f.Field).Order());
    }

    [Fact]
    public async Task A_company_the_caller_may_not_report_on_is_never_named_and_never_blocks_the_authorized_total()
    {
        Guid mine = Guid.NewGuid(), hiddenNoCurrency = Guid.NewGuid();
        var map = new Dictionary<Guid, ConfigResult<TrialBalanceView>> { [mine] = Ok("SYP", 7m) };                     // the other company answers Forbidden (not in the map)
        var r = await Svc(map).TrialBalanceAsync(Guid.NewGuid(), [mine, hiddenNoCurrency], F, T);
        Assert.True(r.IsOk);
        Assert.Equal([mine], r.Value!.Companies.Select(x => x.CompanyId));
        Assert.Equal(7m, r.Value.TotalDebit);
        var nothing = await Svc(map).TrialBalanceAsync(Guid.NewGuid(), [hiddenNoCurrency], F, T);                      // only an unauthorized company: forbidden, and no id in the answer
        Assert.Equal(ConfigStatus.Forbidden, nothing.Status);
        Assert.Null(nothing.Fields);
    }

    [Fact]
    public async Task Mixed_base_currencies_are_refused_naming_each_company_with_its_currency_and_nothing_is_combined()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid();
        var r = await Svc(new() { [a] = Ok("SYP", 1m), [b] = Ok("USD", 1m) }).TrialBalanceAsync(Guid.NewGuid(), [a, b], F, T);
        Assert.Equal((ConfigStatus.Conflict, "mixed_base_currency"), (r.Status, r.Code));
        Assert.Null(r.Value);
        Assert.Equal([("company:" + a.ToString("D"), "base_currency:SYP"), ("company:" + b.ToString("D"), "base_currency:USD")], r.Fields!.Select(f => (f.Field, f.Code)));
    }

    [Fact]
    public async Task A_valid_single_currency_aggregation_and_an_empty_company_are_summed_exactly()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid();
        var r = await Svc(new() { [a] = Ok("SYP", 15_900_000m), [b] = Ok("SYP", 0m) }).TrialBalanceAsync(Guid.NewGuid(), [a, b], F, T);
        Assert.True(r.IsOk);
        Assert.Equal("SYP", r.Value!.BaseCurrency);
        Assert.Equal((15_900_000m, 15_900_000m), (r.Value.TotalDebit, r.Value.TotalCredit));
        Assert.Equal(2, r.Value.Companies.Count);                                                                      // the empty company is present, not omitted
    }

    [Fact]
    public async Task A_company_that_fails_for_any_reason_other_than_authorization_fails_the_whole_report_it_is_never_silently_dropped()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid();
        var broken = new ConfigResult<TrialBalanceView>(ConfigStatus.Conflict, "something_wrong", default);
        var r = await Svc(new() { [a] = Ok("SYP", 1m), [b] = broken }).TrialBalanceAsync(Guid.NewGuid(), [a, b], F, T);
        Assert.Equal((ConfigStatus.Conflict, "something_wrong"), (r.Status, r.Code));
        Assert.Null(r.Value);
    }
}
