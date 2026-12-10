using System.Text.RegularExpressions;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.SystemDatabase;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// Phase 3.14 follow-up PA-7 (D-254 Option A, ODP-03 C): the Cash Approver preset (DRAFT system migration 0046, branch-only, NOT authorized). Least privilege and separation of duties are pinned
/// at the definition AND at the migration text; the preset is granted to no existing role and Company Administrator is not widened. Nothing here activates the cash voucher or transfer posting gate (D-214).
/// </summary>
public class CashApproverPresetTests
{
    private static IReadOnlySet<string> Of(Guid id) => PresetRoles.Definitions[id].Permissions;
    private static readonly string[] Expected =
    [
        "company.cashtransfers.approve", "company.cashtransfers.reverse", "company.cashtransfers.view",
        "company.cashvouchers.approve", "company.cashvouchers.reverse", "company.cashvouchers.view",
    ];

    [Fact]
    public void The_approver_holds_exactly_approve_reverse_and_view_of_vouchers_and_transfers()
    {
        Assert.Equal("5c1b0f6e-0000-4a00-8000-00000000000d", PresetRoles.CashApproverId.ToString());
        Assert.Equal("cash-approver", PresetRoles.Definitions[PresetRoles.CashApproverId].Key);
        Assert.Equal(Expected, Of(PresetRoles.CashApproverId).Order(StringComparer.Ordinal));
        Assert.Equal(PresetRoles.Definitions.Count, PresetRoles.Definitions.Keys.Distinct().Count());
        Assert.Equal(PresetRoles.Definitions.Count, PresetRoles.Definitions.Values.Select(v => v.Key).Distinct().Count());
    }

    [Fact]
    public void Segregation_of_duties_the_approver_can_create_edit_submit_or_cancel_nothing_and_holds_no_cash_account_code()
    {
        Assert.DoesNotContain(Of(PresetRoles.CashApproverId), c => Regex.IsMatch(c, @"\.(create|update|submit|cancel|activate)$"));
        Assert.DoesNotContain(Of(PresetRoles.CashApproverId), c => c.StartsWith("company.cashaccounts", StringComparison.Ordinal));
        Assert.All(Of(PresetRoles.CashApproverId), c => Assert.Matches(@"^company\.cash(vouchers|transfers)\.(view|approve|reverse)$", c));
    }

    [Fact]
    public void The_preset_is_privileged_so_mandatory_mfa_applies()
    {
        Assert.True(PrivilegedAccess.IsPrivilegedRole(PresetRoles.CashApproverId, Of(PresetRoles.CashApproverId)));
    }

    [Fact]
    public void No_existing_role_gains_a_cash_approval_code_and_only_the_approver_holds_them()
    {
        foreach (var code in new[] { "company.cashvouchers.approve", "company.cashvouchers.reverse", "company.cashtransfers.approve", "company.cashtransfers.reverse" })
        {
            Assert.DoesNotContain(code, Of(PresetRoles.CompanyAdministratorId));
            Assert.Equal(PresetRoles.CashApproverId, Assert.Single(PresetRoles.Definitions, d => d.Value.Permissions.Contains(code)).Key);
        }
        foreach (var id in new[] { PresetRoles.CashAccountManagerId, PresetRoles.CashAccountSensitiveViewerId, PresetRoles.CommercialDocumentCloserId })
            Assert.DoesNotContain(Of(id), c => c.StartsWith("company.cashvouchers", StringComparison.Ordinal) || c.StartsWith("company.cashtransfers", StringComparison.Ordinal));
    }

    [Fact]
    public void The_migration_seeds_exactly_the_definition_assigns_nobody_and_touches_no_other_role()
    {
        var script = MigrationScript.LoadEmbedded().Single(s => s.Version == 46);
        Assert.Equal("0046_cash_approver_preset.sql", script.Name);
        var sql = Regex.Replace(script.Sql, "--[^\n]*", "");
        var id = PresetRoles.CashApproverId.ToString();
        var seeded = Regex.Matches(sql, @"\('([0-9a-f-]{36})', '([a-z.]+)'\)").Select(m => (Role: m.Groups[1].Value, Code: m.Groups[2].Value)).ToList();
        Assert.All(seeded, s => Assert.Equal(id, s.Role));
        Assert.Equal(Expected, seeded.Select(s => s.Code).Order(StringComparer.Ordinal));
        Assert.Equal(2, Regex.Matches(sql, @"\bINSERT\s+INTO\b").Count);                               // the role row and its permission rows: no assignment, no membership
        Assert.Single(Regex.Matches(sql, Regex.Escape(SystemSchema.Role.Table) + @" \("));
        Assert.DoesNotMatch(@"\b(UPDATE|DELETE|DROP|GRANT|CREATE|TRUNCATE)\b", sql);
        Assert.Contains("'cash-approver', 'Cash Approver', true", sql);
        Assert.Equal(2, Regex.Matches(sql, @"\bDISABLE TRIGGER\b").Count);
        Assert.Equal(2, Regex.Matches(sql, @"\bENABLE TRIGGER\b").Count);
        var entry = Assert.Single(MigrationGuard.ApprovedTriggerSwitches, a => a.Version == 46);
        Assert.Equal((MigrationSet.System, script.Name, script.Checksum), (entry.Set, entry.Name, entry.Checksum));
        Assert.Equal(["t_359332ac/r_d3408f58", "t_3e3d4119/r_2601e368"], entry.Triggers);
    }
}
