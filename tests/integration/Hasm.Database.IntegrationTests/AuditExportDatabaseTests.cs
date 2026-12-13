using System.Text;
using Hasm.Infrastructure.Audit;
using Ev = Hasm.Infrastructure.SystemDatabase.SystemSchema.AuditEvent;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 4.6 S3b/S4 against a real PostgreSQL system database: the READ-ONLY snapshot source feeds audit-export, audit-export-verify and the retention report. Written locally, NOT run there; the PostgreSQL registry
/// runs it on the Cloud side. A company export never carries another company's rows, the stream is not changed by an export, and a database tamper shows up as a failed export verification.
/// </summary>
public class AuditExportDatabaseTests : AuditTestBase
{
    private PostgresAuditRecordSource Source => new(Options.BuildSystemConnectionString(admin: true));

    [PostgresFact]
    public async Task An_export_of_a_company_stream_equals_the_stored_rows_and_verifies_against_the_checkpoints()
    {
        var (_, _, stream) = await Scenario(3);
        var stored = await Events(stream);
        var records = await Source.ReadRangeAsync(stream, null, null, CancellationToken.None);
        Assert.Equal(stored.Count, records.Count);
        Assert.Equal(stored.Select(r => r.Hash.ToArray()), records.Select(r => r.Hash.ToArray()));

        var text = AuditExport.Write(stream, records, DateTimeOffset.UtcNow);
        var report = await AuditExportCommands.VerifyBytesAsync(Encoding.UTF8.GetBytes(text), AuditKeys, AuditCheckpoints);
        Assert.True(report.Verdict == AuditVerdict.Verified, string.Join(", ", report.Findings.Select(f => f.Code)));
        Assert.Equal(stored.Count, report.Count);
    }

    [PostgresFact]
    public async Task A_company_export_never_contains_another_companys_rows()
    {
        var (_, _, streamA) = await Scenario(2);
        var companyB = await NewCompany();
        await NewAdmin(companyB);
        var streamB = AuditStream.ForCompany(companyB);
        Assert.True(await EventCount(streamB) > 0);

        var records = await Source.ReadRangeAsync(streamA, null, null, CancellationToken.None);
        Assert.All(records, r => { Assert.Equal(streamA.Key, r.StreamKey); Assert.Equal(streamA.CompanyId, r.CompanyId); });
        var text = AuditExport.Write(streamA, records, DateTimeOffset.UtcNow);
        Assert.DoesNotContain(streamB.Key, text);
        Assert.DoesNotContain(companyB.ToString("D"), text);

        var system = await Source.ReadRangeAsync(AuditStream.System, null, null, CancellationToken.None);
        Assert.All(system, r => Assert.Equal(AuditStream.SystemKey, r.StreamKey));   // the system stream stays separate from company streams
    }

    [PostgresFact]
    public async Task Exporting_and_reporting_never_change_the_stream_and_a_range_is_a_linked_slice()
    {
        var (_, _, stream) = await Scenario(4);
        var before = await Hashes(stream);
        var count = await EventCount(stream);

        var slice = await Source.ReadRangeAsync(stream, 2, 4, CancellationToken.None);
        Assert.Equal([2L, 3L, 4L], slice.Select(r => r.Seq));
        _ = AuditExport.Write(stream, slice, DateTimeOffset.UtcNow);   // throws when the slice is not linked
        // the rows carry the timestamps of the test's FakeClock (the application supplies every timestamp), so "now" for the retention math is that clock, not the wall clock
        var acc = new AuditRetentionAccumulator(Clock.GetUtcNow(), 1);
        await foreach (var row in Source.ReadRowInfoAsync(stream, CancellationToken.None)) acc.Add(row);
        Assert.Equal(count, acc.Report().Count);
        Assert.Equal(1L, acc.Report().FirstSeq); Assert.Equal(count, acc.Report().LastSeq);
        Assert.Equal(0, acc.Preview().WouldRemoveCount);   // everything is fresh
        var later = new AuditRetentionAccumulator(new[] { Clock.GetUtcNow(), DateTimeOffset.UtcNow }.Max().AddDays(30), 1);   // a month after both clocks every row is old: the preview would remove all but the newest record, never the head
        await foreach (var row in Source.ReadRowInfoAsync(stream, CancellationToken.None)) later.Add(row);
        Assert.Equal(count - 1, later.Preview().WouldRemoveCount);

        Assert.Equal(count, await EventCount(stream));
        Assert.Equal(before, await Hashes(stream));
    }

    [PostgresFact]
    public async Task A_row_changed_directly_in_the_database_makes_the_export_verification_fail()
    {
        var (_, _, stream) = await Scenario(3);
        await Tamper($"UPDATE {Ev.Table} SET {Ev.Detail} = 'tampered' WHERE {Ev.StreamKey} = @s AND {Ev.Seq} = 2", ("s", stream.Key));
        var records = await Source.ReadRangeAsync(stream, null, null, CancellationToken.None);
        var text = AuditExport.Write(stream, records, DateTimeOffset.UtcNow);   // the export reproduces what is stored, including the tamper
        var report = await AuditExportCommands.VerifyBytesAsync(Encoding.UTF8.GetBytes(text), AuditKeys, AuditCheckpoints);
        Assert.Equal(AuditVerdict.Failed, report.Verdict);
    }

    [PostgresFact]
    public async Task The_retention_report_of_a_real_stream_counts_every_row_by_year()
    {
        var (_, _, stream) = await Scenario(2);
        var acc = new AuditRetentionAccumulator(DateTimeOffset.UtcNow);
        await foreach (var row in Source.ReadRowInfoAsync(stream, CancellationToken.None)) acc.Add(row);
        var r = acc.Report();
        Assert.Equal(await EventCount(stream), r.Count);
        Assert.Equal(r.Count, r.PerYear.Values.Sum());
        Assert.True(r.ApproxBytes >= r.Count * AuditRetentionAccumulator.FixedRowBytes);
    }
}
