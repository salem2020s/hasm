using Hasm.Infrastructure.Companies;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.DataMigration;
using Hasm.Infrastructure.DataMigration.Reader;
using FP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.FiscalPeriod;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// DATA-16: the migration calendar reader against real PostgreSQL. The company time zone and the fiscal periods are read server side, scoped to the one company, mapped one to one
/// (Open, SoftClosed to Closed, FinalClosed to Locked), nothing is written, and a company without a time zone or without a fiscal year yields no calendar (never an "open" default).
/// </summary>
public class CompanyMigrationCalendarReaderFacts : JournalTestBase
{
    private CompanyMigrationCalendarReader ReaderFor(CompanyRecord c) => new(MakeService(c), SinglePrincipalResolver(c));

    private Task<string> Digest(CompanyRecord c) => InCompany<string>(c.PhysicalDatabaseName,
        $"SELECT md5(coalesce(string_agg({FP.Id}::text || ':' || {FP.Status} || ':' || {FP.Revision}, ',' ORDER BY {FP.StartDate}), '')) FROM {FP.Table}");

    // The fiscal period state machine only allows 1<->2 and 2<->3 and revision +1 per update (company migration 0006): walk the legal path one step per UPDATE (Final Closed also records who final-closed it, CHECK k_0dfcb7aa); only forward walks are used here (leaving Final Closed needs an approved reopen request).
    private async Task SetStatus(CompanyRecord c, DateOnly start, short status)
    {
        var current = await InCompany<short>(c.PhysicalDatabaseName, $"SELECT {FP.Status} FROM {FP.Table} WHERE {FP.StartDate} = '{start:yyyy-MM-dd}'");
        while (current != status)
        {
            var next = (short)(current < status ? current + 1 : current - 1);
            await InCompany(c.PhysicalDatabaseName,
                $"UPDATE {FP.Table} SET {FP.Status} = {next}, {FP.StatusChangedAtUtc} = now(), {FP.StatusChangedBy} = '{Admin.Id}'{(next == 3 ? $", {FP.FinalClosedBy} = '{Admin.Id}'" : "")}, {FP.Revision} = {FP.Revision} + 1 WHERE {FP.StartDate} = '{start:yyyy-MM-dd}'");
            current = next;
        }
    }

    [PostgresFact]
    public async Task It_reads_the_company_time_zone_and_all_twelve_open_periods()
    {
        await PrepareJournal();
        var cal = await ReaderFor(Company).GetAsync(Company.Id);
        Assert.NotNull(cal);
        Assert.Equal("UTC", cal!.TimeZoneId);
        Assert.Equal(12, cal.Periods.Count);
        Assert.Equal(new DateOnly(2026, 1, 1), cal.Periods[0].StartDate);
        Assert.Equal(new DateOnly(2026, 12, 31), cal.Periods[^1].EndDate);
        Assert.All(cal.Periods, p => Assert.Equal(FiscalPeriodStatus.Open, p.Status));
    }

    [PostgresFact]
    public async Task Soft_closed_and_final_closed_periods_map_to_closed_and_locked()
    {
        await PrepareJournal();
        await SetStatus(Company, new DateOnly(2026, 1, 1), 2);
        await SetStatus(Company, new DateOnly(2026, 2, 1), 3);
        var cal = (await ReaderFor(Company).GetAsync(Company.Id))!;
        Assert.Equal([FiscalPeriodStatus.Closed, FiscalPeriodStatus.Locked], cal.Periods.Take(2).Select(p => p.Status));
        Assert.All(cal.Periods.Skip(2), p => Assert.Equal(FiscalPeriodStatus.Open, p.Status));
    }

    [PostgresFact]
    public async Task A_cutover_inside_a_closed_period_is_refused_by_the_cutover_rules_over_the_read_calendar()
    {
        await PrepareJournal();
        await SetStatus(Company, new DateOnly(2026, 3, 1), 2);
        var cal = (await ReaderFor(Company).GetAsync(Company.Id))!;
        Assert.Equal("cutover_period_not_open", MigrationCutoverRules.ValidateCutover(new DateOnly(2026, 3, 1), cal.Periods));
        Assert.Equal("cutover_not_period_start", MigrationCutoverRules.ValidateCutover(new DateOnly(2026, 4, 15), cal.Periods));
        Assert.Null(MigrationCutoverRules.ValidateCutover(new DateOnly(2026, 4, 1), cal.Periods));
        Assert.Equal("cutover_period_unknown", MigrationCutoverRules.ValidateCutover(new DateOnly(2027, 1, 1), cal.Periods));
    }

    [PostgresFact]
    public async Task Reading_changes_nothing()
    {
        await PrepareJournal();
        await SetStatus(Company, new DateOnly(2026, 5, 1), 2);
        var before = await Digest(Company);
        var settingsRevision = await InCompany<long>(Company.PhysicalDatabaseName, "SELECT count(*) FROM " + CompanySchema.ConfigRevision.Table);
        _ = await ReaderFor(Company).GetAsync(Company.Id);
        _ = await ReaderFor(Company).GetAsync(Company.Id);
        Assert.Equal(before, await Digest(Company));
        Assert.Equal(settingsRevision, await InCompany<long>(Company.PhysicalDatabaseName, "SELECT count(*) FROM " + CompanySchema.ConfigRevision.Table));
    }

    [PostgresFact]
    public async Task A_company_without_a_time_zone_has_no_calendar()
    {
        await PrepareJournal();
        var other = await ReadyCompany();      // provisioned, never configured: no settings row, so no business time zone
        Assert.Null(await ReaderFor(other).GetAsync(other.Id));
    }

    [PostgresFact]
    public async Task A_company_with_a_time_zone_but_no_fiscal_year_has_no_calendar()
    {
        await PrepareJournal();
        var other = await ReadyCompany();
        var adminOther = await NewAdminOf(other);
        Ok(await MakeService(other).PutSettingsAsync(adminOther.Id, other.Id, 0, new SettingsInput("en", "yyyy-MM-dd", "latin", "Asia/Damascus")));
        Assert.Null(await ReaderFor(other).GetAsync(other.Id));
    }

    [PostgresFact]
    public async Task Two_companies_never_see_each_others_zone_or_periods()
    {
        await PrepareJournal();                                   // A: UTC, FY2026
        var b = await ReadyCompany();
        var adminB = await NewAdminOf(b);
        Ok(await MakeService(b).PutSettingsAsync(adminB.Id, b.Id, 0, new SettingsInput("en", "yyyy-MM-dd", "latin", "Asia/Damascus")));
        Ok(await Cal.CreateYearAsync(adminB.Id, b.Id, new FiscalYearInput("FY2027", new DateOnly(2027, 1, 1), "monthly")));
        await SetStatus(b, new DateOnly(2027, 1, 1), 3);

        var a = (await ReaderFor(Company).GetAsync(Company.Id))!;
        var bCal = (await ReaderFor(b).GetAsync(b.Id))!;
        Assert.Equal("UTC", a.TimeZoneId);
        Assert.Equal("Asia/Damascus", bCal.TimeZoneId);
        Assert.Equal(new DateOnly(2026, 1, 1), a.Periods[0].StartDate);
        Assert.Equal(new DateOnly(2027, 1, 1), bCal.Periods[0].StartDate);
        Assert.All(a.Periods, p => Assert.Equal(FiscalPeriodStatus.Open, p.Status));
        Assert.Equal(FiscalPeriodStatus.Locked, bCal.Periods[0].Status);
    }
}
