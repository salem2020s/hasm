using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using FP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.FiscalPeriod;

namespace Hasm.Infrastructure.DataMigration.Reader;

/// <summary>The company facts the cutover rules need: the company business time zone id and every fiscal period with its state. Never defaulted: a missing time zone or an empty calendar is "not available".</summary>
public sealed record MigrationCalendar(string TimeZoneId, IReadOnlyList<FiscalPeriodInfo> Periods);

/// <summary>Port: the company calendar (read-only). Returns null when the time zone is not configured or no fiscal period exists (fail closed: the runner then answers <c>migration_calendar_not_available</c>).</summary>
public interface IMigrationCalendarSource { Task<MigrationCalendar?> GetAsync(Guid companyId, CancellationToken ct = default); }

/// <summary>
/// DATA-09 (T-MIG-001): the production source of <see cref="MigrationCalendar"/>, derived ONLY from existing state: the company business time zone (company settings, the same source every business-date feature uses; never
/// assumed) and the fiscal periods (existing table, SELECT only, in a READ ONLY transaction). Writes nothing, checks no permission (the caller authorizes first).
/// </summary>
public sealed class CompanyMigrationCalendarReader(CompanyConfigurationService settings, CompanyDatabaseResolver resolver) : IMigrationCalendarSource
{
    public async Task<MigrationCalendar?> GetAsync(Guid companyId, CancellationToken ct = default)
    {
        string zone;
        try { zone = (await settings.RequireBusinessTimeZoneAsync(companyId, ct)).Id; }
        catch (CompanyTimeZoneNotConfiguredException) { return null; }
        catch (TimeZoneNotFoundException) { return null; }
        catch (InvalidTimeZoneException) { return null; }

        var rows = new List<(DateOnly Start, DateOnly End, short Status)>();
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var tx = await conn.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        await using (var ro = new NpgsqlCommand("SET TRANSACTION READ ONLY", conn, tx)) await ro.ExecuteNonQueryAsync(ct);
        await using (var q = new NpgsqlCommand($"SELECT {FP.StartDate}, {FP.EndDate}, {FP.Status} FROM {FP.Table} ORDER BY {FP.StartDate}", conn, tx))
        await using (var r = await q.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) rows.Add((DateOnly.FromDateTime(r.GetDateTime(0)), DateOnly.FromDateTime(r.GetDateTime(1)), r.GetInt16(2)));
        await tx.RollbackAsync(ct);
        return Build(zone, rows);
    }

    /// <summary>Pure assembly (unit-tested). Fiscal period states map one to one: Open to <see cref="FiscalPeriodStatus.Open"/>, SoftClosed to Closed, FinalClosed to Locked; an unknown state or an empty calendar gives null (never "open").</summary>
    public static MigrationCalendar? Build(string timeZoneId, IReadOnlyList<(DateOnly Start, DateOnly End, short Status)> rows)
    {
        if (string.IsNullOrWhiteSpace(timeZoneId) || rows.Count == 0) return null;
        var periods = new List<FiscalPeriodInfo>(rows.Count);
        foreach (var (start, end, status) in rows)
        {
            if (end < start) return null;
            FiscalPeriodStatus? s = status switch { (short)FiscalPeriodState.Open => FiscalPeriodStatus.Open, (short)FiscalPeriodState.SoftClosed => FiscalPeriodStatus.Closed, (short)FiscalPeriodState.FinalClosed => FiscalPeriodStatus.Locked, _ => null };
            if (s is null) return null;
            periods.Add(new FiscalPeriodInfo(start, end, s.Value));
        }
        return new MigrationCalendar(timeZoneId, periods);
    }
}
