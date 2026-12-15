using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.DataMigration;
using Hasm.Infrastructure.DataMigration.Analysis;
using Hasm.Infrastructure.DataMigration.Reader;
using Hasm.Infrastructure.Imports;
using static Hasm.Infrastructure.Tests.MigrationTestData;

namespace Hasm.Infrastructure.Tests;

/// <summary>DATA-09: the production time zone and fiscal calendar of the M2b analysis. The company time zone is the only plan time zone, the cutover must open an OPEN fiscal period, and every missing fact fails closed.</summary>
public sealed class MigrationCalendarAndRunnerTests
{
    private sealed class Cfg : IControlConfigurationSource { public Task<ControlConfigurationSnapshot> ReadAsync(Guid c, CancellationToken ct = default) => Task.FromResult(MigrationTestData.Config()); }
    private sealed class Refs : IReferenceDataSource { public Task<MigrationReferenceData> ReadAsync(Guid c, CancellationToken ct = default) => Task.FromResult(MigrationTestData.Refs()); }
    private sealed class Ctx : IMigrationContextProvider { public Task<MigrationContext?> GetAsync(Guid c, DateOnly cut, CancellationToken ct = default) => Task.FromResult<MigrationContext?>(MigrationTestData.Ctx()); }
    private sealed class Cal(MigrationCalendar? value) : IMigrationCalendarSource { public int Calls; public Task<MigrationCalendar?> GetAsync(Guid c, CancellationToken ct = default) { Calls++; return Task.FromResult(value); } }

    private static MigrationCalendar Calendar(FiscalPeriodStatus status = FiscalPeriodStatus.Open, string zone = Zone) =>
        new(zone, [new FiscalPeriodInfo(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31), FiscalPeriodStatus.Closed), new FiscalPeriodInfo(new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31), status)]);

    private static MigrationAnalysisRunner Runner(IMigrationCalendarSource? cal) => new(new Cfg(), new Refs(), new Ctx(), Limits, enabled: true, calendar: cal);
    private static AnalysisFiles Files() => new(new AnalysisFile("tb.csv", B(TbOk)), new AnalysisFile("ar.csv", B(ArOk)), new AnalysisFile("ap.csv", B(ApOk)), new AnalysisFile("st.csv", B(StOk)));

    [Fact]
    public async Task Company_zone_and_open_period_cutover_give_a_passing_plan_hash()
    {
        var r = await Runner(new Cal(Calendar())).RunAsync(Guid.NewGuid(), Cutover, null, Files());
        Assert.True(r.IsOk);
        Assert.True(r.Value!.Passed, string.Join(",", r.Value.Issues.Select(i => i.Issue.Code)));
        Assert.NotNull(r.Value.PlanHash);
        Assert.False(r.Value.ApplyAuthorized);
    }

    [Fact]
    public async Task Without_a_calendar_source_the_zone_stays_unknown_and_no_plan_hash_exists()
    {
        var r = await Runner(null).RunAsync(Guid.NewGuid(), Cutover, null, Files());
        Assert.False(r.Value!.Passed);
        Assert.Contains(r.Value.Issues, i => i.Issue.Code == "timezone_unknown");
        Assert.Null(r.Value.PlanHash);
    }

    [Theory]
    [InlineData(FiscalPeriodStatus.Closed, "cutover_period_not_open")]
    [InlineData(FiscalPeriodStatus.Locked, "cutover_period_not_open")]
    public async Task A_cutover_in_a_closed_or_locked_period_withholds_plan_hash_and_digest(FiscalPeriodStatus status, string code)
    {
        var r = await Runner(new Cal(Calendar(status))).RunAsync(Guid.NewGuid(), Cutover, null, Files());
        Assert.False(r.Value!.Passed);
        Assert.Contains(r.Value.Issues, i => i.Issue.Code == code);
        Assert.Null(r.Value.PlanHash); Assert.Null(r.Value.EvidenceDigest);
    }

    [Fact]
    public async Task A_cutover_inside_a_period_or_outside_every_period_is_refused()
    {
        var mid = new DateOnly(2027, 1, 15);
        var r1 = await Runner(new Cal(Calendar())).RunAsync(Guid.NewGuid(), mid, null, Files());
        Assert.Contains(r1.Value!.Issues, i => i.Issue.Code == "cutover_not_period_start");
        var r2 = await Runner(new Cal(Calendar())).RunAsync(Guid.NewGuid(), new DateOnly(2030, 1, 1), null, Files());
        Assert.Contains(r2.Value!.Issues, i => i.Issue.Code == "cutover_period_unknown");
        Assert.Null(r1.Value.PlanHash); Assert.Null(r2.Value.PlanHash);
    }

    [Fact]
    public async Task A_missing_calendar_is_refused_before_any_analysis_and_a_foreign_zone_is_never_accepted()
    {
        var none = await Runner(new Cal(null)).RunAsync(Guid.NewGuid(), Cutover, null, Files());
        Assert.Equal((ConfigStatus.Conflict, MigrationAnalysisRunner.CalendarUnavailable), (none.Status, none.Code));
        var other = await Runner(new Cal(Calendar())).RunAsync(Guid.NewGuid(), Cutover, "Europe/Vienna", Files());
        Assert.Equal((ConfigStatus.Conflict, MigrationAnalysisRunner.TimeZoneMismatch), (other.Status, other.Code));
        var same = await Runner(new Cal(Calendar())).RunAsync(Guid.NewGuid(), Cutover, Zone, Files());
        Assert.True(same.Value!.Passed);
    }

    [Fact]
    public void The_calendar_builder_maps_states_one_to_one_and_fails_closed()
    {
        var d = new DateOnly(2027, 1, 1);
        var ok = CompanyMigrationCalendarReader.Build("Asia/Damascus", [(d, d.AddDays(30), (short)FiscalPeriodState.Open), (d.AddDays(31), d.AddDays(58), (short)FiscalPeriodState.SoftClosed), (d.AddDays(59), d.AddDays(89), (short)FiscalPeriodState.FinalClosed)]);
        Assert.Equal([FiscalPeriodStatus.Open, FiscalPeriodStatus.Closed, FiscalPeriodStatus.Locked], ok!.Periods.Select(p => p.Status));
        Assert.Null(CompanyMigrationCalendarReader.Build("Asia/Damascus", []));
        Assert.Null(CompanyMigrationCalendarReader.Build("", [(d, d, 1)]));
        Assert.Null(CompanyMigrationCalendarReader.Build("Asia/Damascus", [(d, d, 99)]));
        Assert.Null(CompanyMigrationCalendarReader.Build("Asia/Damascus", [(d.AddDays(1), d, 1)]));
    }

    [Fact]
    public void The_context_reader_is_the_production_implementation_of_the_provider_port() =>
        Assert.True(typeof(IMigrationContextProvider).IsAssignableFrom(typeof(CompanyMigrationContextReader)));
}
