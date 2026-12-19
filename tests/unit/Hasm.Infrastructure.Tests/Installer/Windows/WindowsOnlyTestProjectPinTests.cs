using System.Text.RegularExpressions;

namespace Hasm.Infrastructure.Tests.Installer.Windows;

/// <summary>
/// Owner decision 2026-12-19 (PR 827 item H, option 2): the nine installer tests that need a real Windows host live in the Windows-only project
/// tests/windows/Hasm.Installer.WindowsTests, outside src/backend/Hasm.slnx, instead of skipping here. This cross-platform pin keeps them present and
/// discoverable: exactly these nine [Fact] tests, no skip marker anywhere in the project, a fail-closed host check, and the project never silently
/// joining the Linux solution (where it would fail) or leaving the repository.
/// </summary>
public sealed class WindowsOnlyTestProjectPinTests
{
    private static string Root()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "src", "backend", "Hasm.slnx"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("repository root not found");
    }

    private static readonly string[] Expected =
    [
        "Acl_port_on_real_ntfs_applies_a_protected_dacl_for_the_current_user_and_reads_it_back",
        "Config_files_on_real_ntfs_create_new_exclusive_read_and_delete_links_not_targets",
        "File_system_port_on_real_ntfs_creates_new_overwrites_in_place_lists_and_removes_links_not_targets",
        "Hash_checked_removal_on_real_ntfs_deletes_only_the_exact_content_and_never_through_a_junction",
        "Hash_checked_removal_on_real_ntfs_refuses_while_another_handle_is_open_for_write_and_deletes_after_it_closes",
        "Journal_on_real_ntfs_appends_a_chain_flushes_and_detects_tampering",
        "Lock_on_real_ntfs_excludes_a_second_instance_and_a_second_process_until_released",
        "Overwrite_on_real_ntfs_is_an_atomic_replace_that_leaves_no_temporary_file_and_never_replaces_a_directory",
        "Uninstall_ops_on_real_ntfs_probe_junctions_and_remove_links_without_touching_targets_and_service_control_for_a_missing_service_is_a_noop",
    ];

    [Fact]
    public void The_windows_only_project_holds_exactly_the_nine_real_host_tests_without_any_skip_and_stays_out_of_the_linux_solution()
    {
        var dir = Path.Combine(Root(), "tests", "windows", "Hasm.Installer.WindowsTests");
        Assert.True(File.Exists(Path.Combine(dir, "Hasm.Installer.WindowsTests.csproj")));
        var sources = Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")).ToList();
        var text = string.Join("\n", sources.Select(File.ReadAllText));
        var facts = Regex.Matches(text, @"\[Fact\]\s*public\s+(?:async\s+Task|void)\s+(\w+)\s*\(").Select(m => m.Groups[1].Value).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(Expected, facts);
        Assert.DoesNotMatch(@"\bSkip\s*=|\[Theory|SkippableFact|Assert\.Skip", text);
        foreach (var f in sources.Where(f => Path.GetFileName(f).EndsWith("Tests.cs", StringComparison.Ordinal)))
            Assert.Contains("WindowsHostRequired.Check()", File.ReadAllText(f));                   // every class fails, never skips, off Windows
        Assert.DoesNotContain("Hasm.Installer.WindowsTests", File.ReadAllText(Path.Combine(Root(), "src", "backend", "Hasm.slnx")));
        Assert.DoesNotMatch(@"\[WindowsOnly" + @"Fact\b|class WindowsOnly" + @"FactAttribute", string.Join("\n", Directory.GetFiles(Path.Combine(Root(), "tests", "unit"), "*.cs", SearchOption.AllDirectories).Select(File.ReadAllText)));
    }
}
