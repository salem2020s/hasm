using System.Text.RegularExpressions;
using Hasm.Infrastructure.Audit;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 4.6 S4: read-only retention report and preview (math with an in-memory source), and the source scan proving the read side issues no write statement and no deletion path exists.</summary>
public class AuditRetentionReportTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 0, 0, 0, TimeSpan.Zero);
    private static long Micros(int y, int m, int d) => AuditCanonical.ToMicros(new DateTimeOffset(y, m, d, 12, 0, 0, TimeSpan.Zero));
    private static readonly AuditStream Stream = AuditStream.ForBusiness(Guid.Parse("aaaaaaaa-0000-0000-0000-00000000000a"));

    private static AuditRecord Row(long seq, long micros, string? detail = null) =>
        new(Stream.Key, seq, Guid.NewGuid(), micros, 1, Stream.CompanyId, null, null, null, null, detail, 1, "k1", new byte[32], new byte[32], new byte[32]);

    private static FakeAuditSource Source() => new(Row(1, Micros(2024, 12, 31)), Row(2, Micros(2025, 1, 1), "abcd"), Row(3, Micros(2025, 6, 1)), Row(4, Micros(2026, 12, 1), "xy"));

    [Fact]
    public async Task The_report_gives_count_range_oldest_newest_size_and_a_count_per_year()
    {
        var (o, e) = (new StringWriter(), new StringWriter());
        Assert.Equal(0, await AuditExportCommands.RunRetentionReportAsync(Stream, Source(), new FixedTime(Now), o, e));
        var text = o.ToString();
        Assert.Contains("Records: 4 (sequence 1..4)", text);
        Assert.Contains("Oldest: 2024-12-31T12:00:00Z", text); Assert.Contains("Newest: 2026-12-01T12:00:00Z", text);
        Assert.Contains($"Approximate size: {4 * AuditRetentionAccumulator.FixedRowBytes + 4 + 2} bytes", text);
        Assert.Contains("2024: 1 record(s)", text); Assert.Contains("2025: 2 record(s)", text); Assert.Contains("2026: 1 record(s)", text);
        Assert.Contains("INDEFINITE", text); Assert.Contains("deletion is DISABLED", text);
        Assert.Equal("", e.ToString());
    }

    [Fact]
    public async Task An_empty_stream_reports_zero_records_without_error()
    {
        var (o, e) = (new StringWriter(), new StringWriter());
        Assert.Equal(0, await AuditExportCommands.RunRetentionReportAsync(Stream, new FakeAuditSource(), new FixedTime(Now), o, e));
        Assert.Contains("Records: 0", o.ToString()); Assert.Contains("Oldest: none", o.ToString());
    }

    [Fact]
    public void The_report_accumulator_handles_per_year_grouping_in_utc_at_the_year_boundary()
    {
        var acc = new AuditRetentionAccumulator(Now);
        acc.Add(new(1, AuditCanonical.ToMicros(new DateTimeOffset(2025, 12, 31, 23, 59, 59, TimeSpan.Zero)), 10));
        acc.Add(new(2, AuditCanonical.ToMicros(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)), 10));
        var r = acc.Report();
        Assert.Equal(1, r.PerYear[2025]); Assert.Equal(1, r.PerYear[2026]); Assert.Equal(20, r.ApproxBytes);
    }

    [Fact]
    public async Task The_preview_counts_the_old_contiguous_prefix_and_says_nothing_is_deleted()
    {
        var (o, e) = (new StringWriter(), new StringWriter());
        Assert.Equal(0, await AuditExportCommands.RunRetentionPreviewAsync(new(Stream, 365), Source(), new FixedTime(Now), o, e));
        // cutoff 2025-12-12: rows 1..3 are older, row 4 is newer
        var text = o.ToString();
        Assert.Contains("WOULD remove 3 record(s), sequence 1..3", text);
        Assert.Contains("NOTHING IS DELETED", text); Assert.Contains("NOT IMPLEMENTED", text); Assert.Contains("4.6-Q1", text);
    }

    [Fact]
    public void The_preview_never_selects_the_newest_record_even_when_everything_is_older()
    {
        var acc = new AuditRetentionAccumulator(Now, 1);
        for (var i = 1; i <= 3; i++) acc.Add(new(i, Micros(2020, 1, i), 100));
        var p = acc.Preview();
        Assert.Equal((2L, 1L, 2L, 200L, 1L), (p.WouldRemoveCount, p.WouldRemoveFirstSeq, p.WouldRemoveLastSeq, p.WouldRemoveApproxBytes, p.OlderButKept));
    }

    [Fact]
    public void The_preview_of_a_single_old_record_removes_nothing_and_an_old_row_after_a_new_one_stays()
    {
        var one = new AuditRetentionAccumulator(Now, 1); one.Add(new(1, Micros(2020, 1, 1), 100));
        Assert.Equal(0, one.Preview().WouldRemoveCount); Assert.Null(one.Preview().WouldRemoveFirstSeq);
        var skew = new AuditRetentionAccumulator(Now, 30);
        skew.Add(new(1, Micros(2020, 1, 1), 10)); skew.Add(new(2, Micros(2026, 12, 10), 10)); skew.Add(new(3, Micros(2020, 1, 2), 10)); skew.Add(new(4, Micros(2026, 12, 11), 10));
        var p = skew.Preview();
        Assert.Equal((1L, 1L, 1L, 1L), (p.WouldRemoveCount, p.WouldRemoveFirstSeq, p.WouldRemoveLastSeq, p.OlderButKept));
    }

    [Fact]
    public void A_policy_that_keeps_everything_removes_nothing()
    {
        var acc = new AuditRetentionAccumulator(Now, 100000);
        foreach (var r in new[] { 1, 2, 3 }) acc.Add(new(r, Micros(2025, 1, r), 10));
        Assert.Equal(0, acc.Preview().WouldRemoveCount);
    }

    [Fact]
    public void Preview_without_keep_days_is_a_programming_error()
    {
        Assert.Throws<InvalidOperationException>(() => new AuditRetentionAccumulator(Now).Preview());
    }

    // ---- source scan ----

    private static string Root()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !Directory.Exists(Path.Combine(root.FullName, "src", "backend", "Hasm.Infrastructure"))) root = root.Parent;
        Assert.NotNull(root);
        return root!.FullName;
    }

    private static readonly string[] ReadSideFiles = ["AuditExportSource.cs", "AuditRetention.cs", "AuditExportCommands.cs"];

    [Fact]
    public void The_read_side_issues_no_write_statement_and_uses_a_read_only_transaction()
    {
        var dir = Path.Combine(Root(), "src", "backend", "Hasm.Infrastructure", "Audit");
        var write = new Regex(@"\b(INSERT|UPDATE|DELETE|TRUNCATE|ALTER|DROP|CREATE|GRANT|REVOKE|MERGE|COPY|VACUUM|LOCK|NEXTVAL|SETVAL)\b|\bFOR\s+UPDATE\b|InsertSql", RegexOptions.CultureInvariant);   // upper case only: SQL keywords are written in upper case in this code base (a lower-case word such as "copy" in a command name is not SQL)
        foreach (var name in ReadSideFiles)
        {
            var text = File.ReadAllText(Path.Combine(dir, name));
            var code = string.Join('\n', text.Split('\n').Where(l => !l.TrimStart().StartsWith("//") && !l.TrimStart().StartsWith("///")));
            // only SQL string content and identifiers matter: strip nothing else, the words must simply not occur in code
            foreach (Match m in write.Matches(code))
                Assert.Fail($"{name}: forbidden write-side token '{m.Value}'");
        }
        var source = File.ReadAllText(Path.Combine(dir, "AuditExportSource.cs"));
        Assert.Contains("SET TRANSACTION READ ONLY", source);
        Assert.Contains("RepeatableRead", source);
        Assert.Equal(source.Split("ExecuteReaderAsync").Length - 1 + source.Split("ExecuteNonQueryAsync").Length - 1, 3);   // 2 readers + the single READ ONLY switch
        Assert.DoesNotContain("AuditTrail", source); Assert.DoesNotContain("AppendAsync", source);
    }

    [Fact]
    public void No_audit_deletion_path_exists_and_the_admin_wires_none()
    {
        var infra = Path.Combine(Root(), "src", "backend", "Hasm.Infrastructure", "Audit");
        foreach (var f in ReadSideFiles)
        {
            var code = File.ReadAllText(Path.Combine(infra, f));
            Assert.DoesNotMatch(new Regex(@"\bDELETE\b|DROP\s+TABLE|TRUNCATE|\.Delete\(|\.DeleteAsync\("), string.Join('\n', code.Split('\n').Where(l => !l.TrimStart().StartsWith("//"))));
        }
        var admin = File.ReadAllText(Path.Combine(Root(), "src", "backend", "Hasm.Admin", "Program.cs"));
        Assert.DoesNotContain("audit-retention-apply", admin);
        Assert.DoesNotContain("audit-delete", admin);
        Assert.DoesNotContain("audit-purge", admin);
    }

    [Fact]
    public void The_admin_wires_the_new_commands_and_the_read_commands_use_the_least_privilege_account()
    {
        var admin = File.ReadAllText(Path.Combine(Root(), "src", "backend", "Hasm.Admin", "Program.cs"));
        foreach (var c in new[] { "audit-export", "audit-export-verify", "audit-copy", "audit-retention-report", "audit-retention-preview" })
            Assert.Contains($"\"{c}\" =>", admin);
        Assert.Contains("or \"audit-export\" or \"audit-retention-report\" or \"audit-retention-preview\"", admin);   // requireAdmin is false for them
    }
}
