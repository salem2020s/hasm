using System.Text.RegularExpressions;
using Xunit;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// LW-M20 M-C (T-QA-006): pins the drill procedure file to the repository. It does not run any drill and proves nothing about a real backup or restore.
/// Checked: every admin command the procedure names exists in the CLI reference and as a string literal in the admin tool source; every existing test class it reuses exists
/// and still contains the tests the procedure relies on; the three SRS 21.8 to 21.10 drills are present.
/// </summary>
public sealed class RestoreDrillProcedurePinTests
{
    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "src", "backend", "Hasm.slnx"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repository root not found");
    }

    private static string Drills() => File.ReadAllText(Path.Combine(RepoRoot(), "docs", "evidence", "lw-batch1", "lw-m20", "T-QA-006-DRILLS.md"));

    [Fact]
    public void The_three_drills_are_present_and_state_that_nothing_was_executed()
    {
        var d = Drills();
        Assert.Contains("## Drill D-1 (21.8)", d);
        Assert.Contains("## Drill D-2 (21.9)", d);
        Assert.Contains("## Drill D-3 (21.10)", d);
        Assert.Contains("no drill below has been executed by Local", d);
    }

    [Fact]
    public void Every_admin_command_of_the_procedure_exists_in_the_cli_reference_and_in_source()
    {
        var root = RepoRoot();
        var cli = File.ReadAllText(Path.Combine(root, "docs", "admin-guide", "cli-reference.md"));
        var adminSource = string.Concat(Directory.EnumerateFiles(Path.Combine(root, "src", "backend"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar) && !f.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar))
            .Select(File.ReadAllText));
        var commands = Regex.Matches(Drills(), "`((?:backup-company|trial-restore-company|migrate-companies)) ").Select(m => m.Groups[1].Value).Distinct().ToList();
        Assert.Contains("backup-company", commands);
        Assert.Contains("trial-restore-company", commands);
        foreach (var c in commands)
        {
            Assert.Contains("`" + c + "`", cli);
            Assert.Contains("\"" + c + "\"", adminSource);
        }
    }

    [Theory]
    [InlineData("tests/integration/Hasm.Database.IntegrationTests/CompanyRestoreIsolationTests.cs", "A_trial_restore_of_one_company_leaves_the_other_company_the_system_database_and_every_live_file_byte_identical_and_the_copy_holds_only_its_own_company")]
    [InlineData("tests/integration/Hasm.Database.IntegrationTests/CompanyRestoreIsolationTests.cs", "A_trial_restore_of_an_inconsistent_set_fails_closed_with_the_exact_findings_and_nothing_anywhere_changes")]
    [InlineData("tests/integration/Hasm.Database.IntegrationTests/PhysicalNamingAcceptanceTests.cs", "A_new_database_has_only_opaque_mapped_physical_names_and_its_integrity_rules_hold_against_a_name_aware_principal")]
    [InlineData("tests/integration/Hasm.Database.IntegrationTests/PhysicalNamingAcceptanceTests.cs", "An_existing_populated_company_database_upgraded_from_level_3_keeps_its_data_and_becomes_identical_to_a_new_one")]
    [InlineData("tests/integration/Hasm.Database.IntegrationTests/PhysicalNamingAcceptanceTests.cs", "A_backup_restored_on_the_trial_path_has_the_same_opaque_names_schema_data_and_integrity_rules")]
    [InlineData("src/frontend/apps/web/src/App.test.tsx", "navigates only by click: hovering a menu expands it without changing the page")]
    public void The_reused_automated_evidence_still_exists(string relativePath, string testName)
    {
        var path = Path.Combine(RepoRoot(), relativePath.Replace('/', Path.DirectorySeparatorChar));
        Assert.True(File.Exists(path), relativePath);
        Assert.Contains(testName, File.ReadAllText(path));
    }
}
