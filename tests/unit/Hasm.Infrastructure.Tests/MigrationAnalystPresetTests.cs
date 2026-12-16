using System.Text.RegularExpressions;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.SystemDatabase;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// M2b (Phase 3.27, Q-MIG-002 option A, D-640/D-659): the Migration Analyst preset (system migration 0049). One permission, privileged, granted to nobody, Company Administrator not widened;
/// the definition and the migration text agree. Nothing here activates a migration duty (D-214).
/// </summary>
public class MigrationAnalystPresetTests
{
    private static IReadOnlySet<string> Of(Guid id) => PresetRoles.Definitions[id].Permissions;

    [Fact]
    public void The_analyst_holds_exactly_the_analyze_code()
    {
        Assert.Equal("5c1b0f6e-0000-4a00-8000-00000000000e", PresetRoles.MigrationAnalystId.ToString());
        Assert.Equal("migration-analyst", PresetRoles.Definitions[PresetRoles.MigrationAnalystId].Key);
        Assert.Equal(["company.migration.analyze"], Of(PresetRoles.MigrationAnalystId).ToArray());
        Assert.Equal(PresetRoles.Definitions.Count, PresetRoles.Definitions.Keys.Distinct().Count());
        Assert.Equal(PresetRoles.Definitions.Count, PresetRoles.Definitions.Values.Select(v => v.Key).Distinct().Count());
    }

    [Fact]
    public void The_preset_is_privileged_and_only_it_holds_the_code_and_the_administrator_is_not_widened()
    {
        Assert.True(PrivilegedAccess.IsPrivilegedRole(PresetRoles.MigrationAnalystId, Of(PresetRoles.MigrationAnalystId)));
        Assert.DoesNotContain("company.migration.analyze", Of(PresetRoles.CompanyAdministratorId));
        Assert.Equal(PresetRoles.MigrationAnalystId, Assert.Single(PresetRoles.Definitions, d => d.Value.Permissions.Contains("company.migration.analyze")).Key);
    }

    [Fact]
    public void The_migration_seeds_exactly_the_definition_assigns_nobody_and_touches_no_other_role()
    {
        var script = MigrationScript.LoadEmbedded().Single(s => s.Version == 49);
        Assert.Equal("0049_migration_analyst_preset.sql", script.Name);
        var sql = Regex.Replace(script.Sql, "--[^\n]*", "");
        var seeded = Regex.Matches(sql, @"\('([0-9a-f-]{36})', '([a-z.]+)'\)").Select(m => (Role: m.Groups[1].Value, Code: m.Groups[2].Value)).ToList();
        Assert.Equal([(PresetRoles.MigrationAnalystId.ToString(), "company.migration.analyze")], seeded);
        Assert.Equal(2, Regex.Matches(sql, @"\bINSERT\s+INTO\b").Count);
        Assert.DoesNotMatch(@"\b(UPDATE|DELETE|DROP|GRANT|CREATE|TRUNCATE)\b", sql);
        Assert.Contains("'migration-analyst', 'Migration Analyst', true", sql);
        Assert.Equal(2, Regex.Matches(sql, @"\bDISABLE TRIGGER\b").Count);
        Assert.Equal(2, Regex.Matches(sql, @"\bENABLE TRIGGER\b").Count);
        var entry = Assert.Single(MigrationGuard.ApprovedTriggerSwitches, a => a.Version == 49);
        Assert.Equal((MigrationSet.System, script.Name, script.Checksum), (entry.Set, entry.Name, entry.Checksum));
        Assert.Equal(["t_359332ac/r_d3408f58", "t_3e3d4119/r_2601e368"], entry.Triggers);
    }
}
