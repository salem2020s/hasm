using Hasm.Infrastructure.Security;
using Xunit;

namespace Hasm.Infrastructure.Tests;

/// <summary>F-392 (operator in the offline grant audit detail) and F-393 (report file safety) of Hasm.Admin.</summary>
public class OfflineAdminHelpersTests
{
    [Theory]
    [InlineData("runtime_account_unknown", "runtime_account_unknown")]
    [InlineData("a;b", "refused")]
    [InlineData("a b", "refused")]
    [InlineData("a\nb", "refused")]
    [InlineData("", "refused")]
    [InlineData(null, "refused")]
    public void The_refusal_code_of_a_runtime_grant_event_is_a_safe_token(string? code, string expected) =>
        Assert.Equal($"runtime grant scope: system; outcome: refused; code: {expected}; operator: os:x", Hasm.Infrastructure.Security.OfflineRuntimeGrantAudit.RefusedDetail("system", code, "os:x"));

    [Fact]
    public void An_over_long_refusal_code_is_replaced_and_the_partial_and_unverified_outcomes_are_labelled()
    {
        Assert.Contains("code: refused;", Hasm.Infrastructure.Security.OfflineRuntimeGrantAudit.RefusedDetail("company", new string('a', 65), "os:x"));
        Assert.Contains("code: " + new string('a', 64) + ";", Hasm.Infrastructure.Security.OfflineRuntimeGrantAudit.RefusedDetail("company", new string('a', 64), "os:x"));
        Assert.Equal("runtime grant scope: company; outcome: failed_partial; code: credential_install_failed; operator: os:x", Hasm.Infrastructure.Security.OfflineRuntimeGrantAudit.RefusedDetail("company", "credential_install_failed", "os:x", "failed_partial"));
        Assert.StartsWith("runtime grant scope: company; outcome: granted_login_not_verified;", Hasm.Infrastructure.Security.OfflineRuntimeGrantAudit.GrantedDetail("company", 0, "os:x", false, true, false));
        Assert.StartsWith("runtime grant scope: company; outcome: granted;", Hasm.Infrastructure.Security.OfflineRuntimeGrantAudit.GrantedDetail("company", 0, "os:x", false, true, true));
    }

    [Theory]
    [InlineData(null, "unknown")]
    [InlineData("", "unknown")]
    [InlineData("   ", "unknown")]
    [InlineData("os:alice", "os:alice")]
    [InlineData("os:bob.smith-2", "os:bob.smith-2")]
    [InlineData("eve; operator: root", "eve__operator:_root")]
    [InlineData("a\nb\r\tc", "a_b__c")]
    [InlineData("x'; DROP TABLE users;--", "x___DROP_TABLE_users_--")]
    public void Operator_names_are_reduced_to_a_safe_character_set(string? raw, string expected) => Assert.Equal(expected, OfflineOperator.Sanitize(raw));

    [Fact]
    public void Oversize_operator_names_are_bounded() => Assert.Equal(OfflineOperator.MaxLength, OfflineOperator.Sanitize(new string('a', 5000)).Length);

    [Fact]
    public void Non_ascii_letters_are_not_passed_through() => Assert.Equal("____", OfflineOperator.Sanitize("\u0633\u0627\u0644\u0645"));

    [Fact]
    public void Detail_is_unchanged_without_an_operator_and_carries_it_with_one()
    {
        Assert.Equal("scope: company; bootstrap", OfflineOperator.Append("scope: company; bootstrap", null));
        Assert.Equal("scope: company; bootstrap; operator: os:alice", OfflineOperator.Append("scope: company; bootstrap", "os:alice"));
        Assert.Equal("d; operator: unknown", OfflineOperator.Append("d", " "));
    }

    [Fact]
    public void The_operator_uses_the_one_existing_backup_audit_format() => Assert.Equal(Hasm.Infrastructure.Backup.BackupAudit.Operator(), OfflineOperator.Current());

    private static string TempDir()
    {
        var d = Path.Combine(Path.GetTempPath(), "hasm-report-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(d);
        return d;
    }

    private static UnixFileMode Mode(string p) => File.GetUnixFileMode(p);
    private const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    [Fact]
    public async Task A_new_report_file_is_written_with_owner_only_permissions_from_creation()
    {
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "r.txt");
            Assert.Equal(ReportFileWriter.Outcome.Written, (await ReportFileWriter.WriteAsync(path, "hello", overwrite: false)).Outcome);
            Assert.Equal("hello", await File.ReadAllTextAsync(path));
            if (!OperatingSystem.IsWindows()) Assert.Equal(OwnerOnly, Mode(path));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task An_existing_file_is_never_overwritten_without_the_flag_and_is_replaced_by_a_fresh_owner_only_file_with_it()
    {
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "r.txt");
            await File.WriteAllTextAsync(path, "original-long-content");
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(path, OwnerOnly | UnixFileMode.GroupRead | UnixFileMode.OtherRead | UnixFileMode.GroupWrite);
            Assert.Equal(ReportFileWriter.Outcome.AlreadyExists, (await ReportFileWriter.WriteAsync(path, "new", overwrite: false)).Outcome);
            Assert.Equal("original-long-content", await File.ReadAllTextAsync(path));
            Assert.Equal(ReportFileWriter.Outcome.Written, (await ReportFileWriter.WriteAsync(path, "new", overwrite: true)).Outcome);
            Assert.Equal("new", await File.ReadAllTextAsync(path));
            if (!OperatingSystem.IsWindows()) Assert.Equal(OwnerOnly, Mode(path));
            Assert.Single(Directory.GetFileSystemEntries(dir));                                      // no temporary file is left behind
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task Missing_folder_directory_target_nul_and_blank_paths_are_refused_and_create_nothing()
    {
        var dir = TempDir();
        try
        {
            Assert.Equal(ReportFileWriter.Outcome.Refused, (await ReportFileWriter.WriteAsync(Path.Combine(dir, "nope", "r.txt"), "x", false)).Outcome);
            Assert.False(Directory.Exists(Path.Combine(dir, "nope")));
            Assert.Equal(ReportFileWriter.Outcome.Refused, (await ReportFileWriter.WriteAsync(dir, "x", true)).Outcome);
            Assert.Equal(ReportFileWriter.Outcome.Refused, (await ReportFileWriter.WriteAsync(Path.Combine(dir, "a\0b"), "x", false)).Outcome);
            Assert.Equal(ReportFileWriter.Outcome.Refused, (await ReportFileWriter.WriteAsync("  ", "x", false)).Outcome);
            Assert.Empty(Directory.GetFileSystemEntries(dir));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task A_symbolic_link_is_never_written_through_with_or_without_overwrite_even_when_dangling()
    {
        if (OperatingSystem.IsWindows()) return;
        var dir = TempDir();
        try
        {
            var victim = Path.Combine(dir, "victim.txt");
            await File.WriteAllTextAsync(victim, "keep");
            var link = Path.Combine(dir, "link.txt");
            File.CreateSymbolicLink(link, victim);
            Assert.Equal(ReportFileWriter.Outcome.AlreadyExists, (await ReportFileWriter.WriteAsync(link, "pwn", overwrite: false)).Outcome);
            Assert.Equal("keep", await File.ReadAllTextAsync(victim));
            Assert.Equal(ReportFileWriter.Outcome.Written, (await ReportFileWriter.WriteAsync(link, "mine", overwrite: true)).Outcome);   // the link entry is replaced, the victim untouched
            Assert.Equal("keep", await File.ReadAllTextAsync(victim));
            Assert.Null(new FileInfo(link).LinkTarget);
            Assert.Equal("mine", await File.ReadAllTextAsync(link));
            var dangling = Path.Combine(dir, "dangling.txt");
            File.CreateSymbolicLink(dangling, Path.Combine(dir, "not-yet.txt"));
            Assert.Equal(ReportFileWriter.Outcome.AlreadyExists, (await ReportFileWriter.WriteAsync(dangling, "pwn", overwrite: false)).Outcome);
            Assert.False(File.Exists(Path.Combine(dir, "not-yet.txt")));                                // O_EXCL: a planted dangling link is never created through
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task Concurrent_overwrites_and_a_link_planted_during_them_never_touch_the_victim_and_never_leave_a_loose_mode()
    {
        if (OperatingSystem.IsWindows()) return;
        var dir = TempDir();
        try
        {
            var victim = Path.Combine(dir, "victim.txt");
            await File.WriteAllTextAsync(victim, "keep");
            var victimMode = Mode(victim);
            var path = Path.Combine(dir, "r.txt");
            var plant = Task.Run(() => { for (var i = 0; i < 200; i++) { try { File.Delete(path); File.CreateSymbolicLink(path, victim); } catch (IOException) { } Thread.Yield(); } });
            var writers = Enumerable.Range(0, 4).Select(_ => Task.Run(async () => { for (var i = 0; i < 50; i++) await ReportFileWriter.WriteAsync(path, "report", overwrite: true); })).ToArray();
            await Task.WhenAll(writers.Append(plant));
            Assert.Equal("keep", await File.ReadAllTextAsync(victim));
            Assert.Equal(victimMode, Mode(victim));
            Assert.DoesNotContain(Directory.GetFileSystemEntries(dir), e => e.EndsWith(".tmp", StringComparison.Ordinal));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task A_relative_path_is_resolved_against_the_current_directory()
    {
        var dir = TempDir();
        var old = Directory.GetCurrentDirectory();
        try
        {
            Directory.SetCurrentDirectory(dir);
            Assert.Equal(ReportFileWriter.Outcome.Written, (await ReportFileWriter.WriteAsync("rel.txt", "x", false)).Outcome);
            Assert.True(File.Exists(Path.Combine(dir, "rel.txt")));
        }
        finally { Directory.SetCurrentDirectory(old); Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task An_unwritable_folder_is_reported_as_refused_not_as_already_exists()
    {
        if (OperatingSystem.IsWindows() || Environment.UserName == "root") return;
        var dir = TempDir();
        try
        {
            File.SetUnixFileMode(dir, UnixFileMode.UserRead | UnixFileMode.UserExecute);
            var r = await ReportFileWriter.WriteAsync(Path.Combine(dir, "r.txt"), "x", false);
            Assert.Equal(ReportFileWriter.Outcome.Refused, r.Outcome);
            var o = await ReportFileWriter.WriteAsync(Path.Combine(dir, "r.txt"), "x", true);
            Assert.Equal(ReportFileWriter.Outcome.Refused, o.Outcome);
        }
        finally { File.SetUnixFileMode(dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute); Directory.Delete(dir, true); }
    }
}
