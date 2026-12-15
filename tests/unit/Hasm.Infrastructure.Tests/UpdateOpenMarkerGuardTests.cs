using Hasm.Infrastructure.Updates;
using Xunit;

namespace Hasm.Infrastructure.Tests;

public sealed class UpdateOpenMarkerGuardTests : IDisposable
{
    private readonly string dir = Path.Combine(Path.GetTempPath(), "hasm-guard-" + Guid.NewGuid().ToString("N"));

    public UpdateOpenMarkerGuardTests() => Directory.CreateDirectory(dir);
    public void Dispose() { try { Directory.Delete(dir, true); } catch (IOException) { } }

    [Fact]
    public void No_marker_means_no_refusal_and_a_missing_directory_is_not_open()
    {
        Assert.False(UpdateOpenMarkerGuard.IsOpen(dir));
        Assert.Null(UpdateOpenMarkerGuard.Check(dir));
        UpdateOpenMarkerGuard.Require(dir);
        Assert.False(UpdateOpenMarkerGuard.IsOpen(Path.Combine(dir, "absent")));
    }

    [Fact]
    public void An_open_marker_refuses_with_update_in_progress_and_is_neither_changed_nor_removed()
    {
        var marker = Path.Combine(dir, UpdateFileSteps.MarkerName);
        File.WriteAllText(marker, "abc123\n");
        Assert.Equal("update_in_progress", UpdateOpenMarkerGuard.Check(dir));
        var ex = Assert.Throws<UpdateApplyException>(() => UpdateOpenMarkerGuard.Require(dir));
        Assert.Equal("update_in_progress", ex.Code);
        Assert.Equal("abc123\n", File.ReadAllText(marker));
    }

    [Fact]
    public void The_refusal_ends_when_the_marker_is_released()
    {
        var marker = Path.Combine(dir, UpdateFileSteps.MarkerName);
        File.WriteAllText(marker, "abc123\n");
        Assert.Throws<UpdateApplyException>(() => UpdateOpenMarkerGuard.Require(dir));
        File.Delete(marker);
        UpdateOpenMarkerGuard.Require(dir);
    }

    [Fact]
    public void A_relative_state_directory_is_refused()
    {
        Assert.ThrowsAny<Exception>(() => UpdateOpenMarkerGuard.IsOpen("relative/dir"));
    }

    [Fact]
    public void The_guard_marker_name_is_the_one_the_open_marker_step_writes()
    {
        Assert.Equal("update.open", UpdateFileSteps.MarkerName);
    }

    [Fact]
    public void A_state_path_that_is_not_a_readable_directory_fails_closed_with_update_state_unreadable()
    {
        var file = Path.Combine(dir, "not-a-directory");
        File.WriteAllText(file, "x");
        Assert.Equal("update_state_unreadable", Assert.Throws<UpdateApplyException>(() => UpdateOpenMarkerGuard.IsOpen(file)).Code);
        Assert.Equal("update_state_unreadable", Assert.Throws<UpdateApplyException>(() => UpdateOpenMarkerGuard.Require(file)).Code);
    }

    [Fact]
    public void Every_Program_cs_command_is_classified_exactly_once_guarded_by_default_or_on_the_read_only_allow_list()
    {
        var program = File.ReadAllText(Path.Combine(RepositoryRoot(), "src", "backend", "Hasm.Admin", "Program.cs"));
        var commands = System.Text.RegularExpressions.Regex.Matches(program, "case \"([a-z][a-z0-9-]*)\"")
            .Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
        Assert.NotEmpty(commands);
        var guarded = UpdateOpenMarkerGuard.GuardRequired; var readOnly = UpdateOpenMarkerGuard.ReadOnly;
        Assert.Empty(guarded.Intersect(readOnly));                                              // never both
        Assert.Equal(guarded.Count, guarded.Distinct().Count()); Assert.Equal(readOnly.Count, readOnly.Distinct().Count());
        var classified = guarded.Concat(readOnly).ToHashSet(StringComparer.Ordinal);
        Assert.Equal(commands.OrderBy(c => c, StringComparer.Ordinal), classified.OrderBy(c => c, StringComparer.Ordinal));   // a new command fails until classified; a name that is not a command fails too
        Assert.DoesNotContain("provision-company", classified);
        foreach (var w in UpdateOpenMarkerGuard.WiredCommands) Assert.Contains(w, guarded);
    }

    [Fact]
    public void Pins_the_CURRENT_wiring_state_no_command_calls_the_guard_yet_PENDING_CLOUD()
    {
        // Changes deliberately when Cloud wires a command: it moves from PendingCommands to WiredCommands with its refusal test.
        Assert.Empty(UpdateOpenMarkerGuard.WiredCommands);
        Assert.Equal(UpdateOpenMarkerGuard.GuardRequired, UpdateOpenMarkerGuard.PendingCommands);
        var root = RepositoryRoot();
        var program = File.ReadAllText(Path.Combine(root, "src", "backend", "Hasm.Admin", "Program.cs"));
        Assert.DoesNotContain("UpdateOpenMarkerGuard", program);
        foreach (var f in Directory.EnumerateFiles(Path.Combine(root, "src", "backend", "Hasm.Infrastructure"), "*.cs", SearchOption.AllDirectories))
        {
            if (f.Contains(Path.DirectorySeparatorChar + "Updates" + Path.DirectorySeparatorChar)) continue;
            Assert.DoesNotContain("UpdateOpenMarkerGuard", File.ReadAllText(f));
        }
    }

    private static string RepositoryRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "CLAUDE.md"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("repository root not found");
    }
}
