using Hasm.Infrastructure.Security;
using Xunit;

namespace Hasm.Infrastructure.Tests;

/// <summary>F-392 (operator in the offline grant audit detail) and F-393 (report file safety) of Hasm.Admin.</summary>
public class OfflineAdminHelpersTests
{
    [Theory]
    [InlineData(null, "unknown")]
    [InlineData("", "unknown")]
    [InlineData("   ", "unknown")]
    [InlineData("alice", "alice")]
    [InlineData("DOMAIN\\bob.smith-2", "DOMAIN\\bob.smith-2")]
    [InlineData("eve; operator: root", "eve__operator__root")]
    [InlineData("a\nb\r\tc", "a_b__c")]
    [InlineData("x'; DROP TABLE users;--", "x___DROP_TABLE_users_--")]
    public void Operator_names_are_reduced_to_a_safe_character_set(string? raw, string expected) => Assert.Equal(expected, OfflineOperator.Sanitize(raw));

    [Fact]
    public void Oversize_operator_names_are_bounded() => Assert.Equal(OfflineOperator.MaxLength, OfflineOperator.Sanitize(new string('a', 5000)).Length);

    [Fact]
    public void Non_ascii_letters_are_not_passed_through() => Assert.Equal("____", OfflineOperator.Sanitize("سالم"));

    [Fact]
    public void Detail_is_unchanged_without_an_operator_and_carries_it_with_one()
    {
        Assert.Equal("scope: company; bootstrap", OfflineOperator.Append("scope: company; bootstrap", null));
        Assert.Equal("scope: company; bootstrap; operator: alice", OfflineOperator.Append("scope: company; bootstrap", "alice"));
        Assert.Equal("d; operator: unknown", OfflineOperator.Append("d", " "));
    }

    [Fact]
    public void Current_operator_is_never_empty_and_always_safe() => Assert.Equal(OfflineOperator.Current(), OfflineOperator.Sanitize(OfflineOperator.Current()));

    private static string TempDir()
    {
        var d = Path.Combine(Path.GetTempPath(), "hasm-report-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(d);
        return d;
    }

    [Fact]
    public async Task A_new_report_file_is_written_with_owner_only_permissions()
    {
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "r.txt");
            Assert.Equal(ReportFileWriter.Outcome.Written, await ReportFileWriter.WriteAsync(path, "hello", overwrite: false));
            Assert.Equal("hello", await File.ReadAllTextAsync(path));
            if (!OperatingSystem.IsWindows()) Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task An_existing_file_is_never_overwritten_without_the_explicit_flag_and_is_tightened_when_it_is()
    {
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "r.txt");
            await File.WriteAllTextAsync(path, "original-long-content");
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
            Assert.Equal(ReportFileWriter.Outcome.AlreadyExists, await ReportFileWriter.WriteAsync(path, "new", overwrite: false));
            Assert.Equal("original-long-content", await File.ReadAllTextAsync(path));
            Assert.Equal(ReportFileWriter.Outcome.Written, await ReportFileWriter.WriteAsync(path, "new", overwrite: true));
            Assert.Equal("new", await File.ReadAllTextAsync(path));                                  // truncated, not appended over the old tail
            if (!OperatingSystem.IsWindows()) Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task Missing_folder_directory_target_nul_and_blank_paths_are_refused_and_create_nothing()
    {
        var dir = TempDir();
        try
        {
            Assert.Equal(ReportFileWriter.Outcome.Refused, await ReportFileWriter.WriteAsync(Path.Combine(dir, "nope", "r.txt"), "x", false));
            Assert.False(Directory.Exists(Path.Combine(dir, "nope")));
            Assert.Equal(ReportFileWriter.Outcome.Refused, await ReportFileWriter.WriteAsync(dir, "x", true));
            Assert.Equal(ReportFileWriter.Outcome.Refused, await ReportFileWriter.WriteAsync(Path.Combine(dir, "a\0b"), "x", false));
            Assert.Equal(ReportFileWriter.Outcome.Refused, await ReportFileWriter.WriteAsync("  ", "x", false));
            Assert.Empty(Directory.GetFileSystemEntries(dir));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task A_symbolic_link_is_never_followed_even_with_overwrite()
    {
        if (OperatingSystem.IsWindows()) return;
        var dir = TempDir();
        try
        {
            var victim = Path.Combine(dir, "victim.txt");
            await File.WriteAllTextAsync(victim, "keep");
            var link = Path.Combine(dir, "link.txt");
            File.CreateSymbolicLink(link, victim);
            Assert.Equal(ReportFileWriter.Outcome.Refused, await ReportFileWriter.WriteAsync(link, "pwn", overwrite: true));
            Assert.Equal(ReportFileWriter.Outcome.Refused, await ReportFileWriter.WriteAsync(link, "pwn", overwrite: false));
            Assert.Equal("keep", await File.ReadAllTextAsync(victim));
        }
        finally { Directory.Delete(dir, true); }
    }
}
