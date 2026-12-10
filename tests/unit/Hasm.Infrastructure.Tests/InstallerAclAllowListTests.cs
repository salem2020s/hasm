using Hasm.Infrastructure.Installer;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 4.5 E4 slice S1: the ACL allow-list evaluator on plain-data ACE sets (no OS call).</summary>
public sealed class InstallerAclAllowListTests
{
    private const string Svc = @"NT SERVICE\HASM";
    private static readonly InstallLayout Layout = InstallLayout.Resolve(InstallerLayoutTests.Default()).Layout!;

    private const AceRights R = AceRights.Read | AceRights.Execute;
    private const AceRights M = R | AceRights.Write | AceRights.Delete;
    private const AceRights F = M | AceRights.ChangePermissions | AceRights.TakeOwnership;

    private static AclEntry Allow(string who, AceRights rights, AceInheritance inh = AceInheritance.All) => new(who, AceType.Allow, rights, inh);
    private static AclEntry Deny(string who, AceRights rights) => new(who, AceType.Deny, rights, AceInheritance.All);

    private static DirectoryAcl Acl(string owner, bool protectedInheritance, params AclEntry[] entries) => new(owner, protectedInheritance, entries);

    private static readonly AclEntry Sys = Allow("NT AUTHORITY\\SYSTEM", F), Adm = Allow(@"BUILTIN\Administrators", F);

    private static DirectoryAcl GoodProgram() => Acl("NT SERVICE\\TrustedInstaller", true, Allow("NT SERVICE\\TrustedInstaller", F), Sys, Adm, Allow(Svc, R), Allow(@"BUILTIN\Users", R));
    private static DirectoryAcl GoodConfig() => Acl(@"BUILTIN\Administrators", true, Sys, Adm, Allow(Svc, R));
    private static DirectoryAcl GoodSecrets() => Acl("NT AUTHORITY\\SYSTEM", true, Sys, Adm, Allow(Svc, M));
    private static DirectoryAcl GoodData() => Acl(@"BUILTIN\Administrators", true, Sys, Adm, Allow(Svc, M));
    private static DirectoryAcl GoodLogs() => Acl("NT AUTHORITY\\SYSTEM", true, Sys, Adm, Allow(Svc, M));

    public static TheoryData<LayoutArea> AreaData() => [.. InstallLayout.Areas];

    private static DirectoryAcl Good(LayoutArea a) => a switch
    {
        LayoutArea.Program => GoodProgram(), LayoutArea.Config => GoodConfig(), LayoutArea.Secrets => GoodSecrets(), LayoutArea.Data => GoodData(), LayoutArea.DataRoot => Acl(@"BUILTIN\Administrators", true, Sys, Adm), _ => GoodLogs(),
    };

    private static string[] Codes(LayoutArea a, DirectoryAcl acl) => [.. AclPolicy.Evaluate(a, acl, Layout).Findings.Select(f => f.Code)];

    [Theory]
    [MemberData(nameof(AreaData))]
    public void Reference_acl_of_each_area_is_compliant(LayoutArea area)
    {
        var r = AclPolicy.Evaluate(area, Good(area), Layout);
        Assert.True(r.Compliant, r.Render());
        Assert.Empty(r.Findings);
    }

    [Fact]
    public void Whole_layout_reference_set_is_compliant_and_missing_snapshot_is_a_finding()
    {
        var all = AclPolicy.RequiredAreas.ToDictionary(a => a, Good);
        var ancestors = new Dictionary<string, DirectoryAcl> { [@"C:\ProgramData"] = Acl("NT AUTHORITY\\SYSTEM", false, Sys) };
        Assert.True(AclPolicy.EvaluateAll(Layout, all, ancestors).Compliant);
        foreach (var missing in AclPolicy.RequiredAreas)
        {
            var partial = all.Where(kv => kv.Key != missing).ToDictionary(kv => kv.Key, kv => kv.Value);
            var r = AclPolicy.EvaluateAll(Layout, partial, ancestors);
            Assert.False(r.Compliant);
            Assert.Equal(new AclFinding(missing, "acl_snapshot_missing", ""), Assert.Single(r.Findings));
        }
        Assert.False(AclPolicy.EvaluateAll(Layout, new Dictionary<LayoutArea, DirectoryAcl>(), ancestors).Compliant);
    }

    [Theory]
    [InlineData("Everyone")]
    [InlineData("S-1-1-0")]
    [InlineData(@"BUILTIN\Users")]
    [InlineData("S-1-5-32-545")]
    [InlineData("NT AUTHORITY\\Authenticated Users")]
    [InlineData("S-1-5-11")]
    [InlineData(@"BUILTIN\Guests")]
    [InlineData("NT AUTHORITY\\ANONYMOUS LOGON")]
    [InlineData("NT AUTHORITY\\INTERACTIVE")]
    [InlineData(@"CORP\Domain Users")]
    [InlineData("ALL APPLICATION PACKAGES")]
    public void Broad_principals_never_pass_on_protected_areas_even_with_read_only(string broad)
    {
        foreach (var area in new[] { LayoutArea.Config, LayoutArea.Secrets, LayoutArea.Data, LayoutArea.Logs })
        {
            var acl = Good(area);
            var with = acl with { Entries = [.. acl.Entries, Allow(broad, AceRights.Read)] };
            Assert.Contains("broad_principal_not_allowed", Codes(area, with));
        }
    }

    [Fact]
    public void Users_read_is_allowed_on_program_only_and_write_is_not()
    {
        Assert.Empty(Codes(LayoutArea.Program, GoodProgram()));
        var withWrite = GoodProgram() with { Entries = [.. GoodProgram().Entries.Where(e => e.Principal != @"BUILTIN\Users"), Allow(@"BUILTIN\Users", M)] };
        Assert.Contains("rights_exceed_allowed", Codes(LayoutArea.Program, withWrite));
        // Everyone / Authenticated Users are not in the design table even for read on the program tree.
        foreach (var who in new[] { "Everyone", "Authenticated Users", "ALL APPLICATION PACKAGES" })
            Assert.Contains("broad_principal_not_allowed", Codes(LayoutArea.Program, GoodProgram() with { Entries = [.. GoodProgram().Entries, Allow(who, R)] }));
    }

    [Fact]
    public void Program_service_account_read_only_and_never_owner()
    {
        Assert.Contains("rights_exceed_allowed", Codes(LayoutArea.Program, GoodProgram() with { Entries = [.. GoodProgram().Entries.Where(e => e.Principal != Svc), Allow(Svc, M)] }));
        Assert.Contains("owner_not_trusted", Codes(LayoutArea.Program, GoodProgram() with { Owner = Svc }));
    }

    [Fact]
    public void Secrets_are_reachable_only_by_service_system_and_administrators()
    {
        foreach (var other in new[] { @"CORP\alice", "S-1-5-21-1-2-3-1001", @"NT SERVICE\TrustedInstaller", "CREATOR OWNER", "S-1-3-0", @"NT SERVICE\OtherService" })
            Assert.Contains(Codes(LayoutArea.Secrets, GoodSecrets() with { Entries = [.. GoodSecrets().Entries, Allow(other, AceRights.Read)] }), c => c == "principal_not_allowed");
        // Service account may not hold WRITE_DAC / WRITE_OWNER on secrets.
        Assert.Contains("rights_exceed_allowed", Codes(LayoutArea.Secrets, GoodSecrets() with { Entries = [Sys, Adm, Allow(Svc, F)] }));
        Assert.Contains("rights_exceed_allowed", Codes(LayoutArea.Secrets, GoodSecrets() with { Entries = [Sys, Adm, Allow(Svc, AceRights.Read | AceRights.ChangePermissions)] }));
        // A separate WRITE_OWNER-only ACE is Full level.
        Assert.Contains("rights_exceed_allowed", Codes(LayoutArea.Secrets, GoodSecrets() with { Entries = [.. GoodSecrets().Entries, Allow(Svc, AceRights.TakeOwnership)] }));
    }

    [Fact]
    public void Config_service_account_is_read_only()
    {
        Assert.Contains("rights_exceed_allowed", Codes(LayoutArea.Config, GoodConfig() with { Entries = [Sys, Adm, Allow(Svc, M)] }));
        Assert.Contains("rights_exceed_allowed", Codes(LayoutArea.Config, GoodConfig() with { Entries = [Sys, Adm, Allow(Svc, AceRights.Write)] }));
        Assert.Contains("rights_exceed_allowed", Codes(LayoutArea.Config, GoodConfig() with { Entries = [Sys, Adm, Allow(Svc, R), Allow(Svc, AceRights.Delete)] }));
    }

    [Fact]
    public void Data_requires_service_modify_and_not_full()
    {
        Assert.Contains("required_grant_missing", Codes(LayoutArea.Data, GoodData() with { Entries = [Sys, Adm, Allow(Svc, R)] }));
        Assert.Contains("rights_exceed_allowed", Codes(LayoutArea.Data, GoodData() with { Entries = [Sys, Adm, Allow(Svc, F)] }));
    }

    [Fact]
    public void Logs_follow_the_e2_rule_writers_are_system_admins_trustedinstaller_and_service()
    {
        var withTi = GoodLogs() with { Entries = [.. GoodLogs().Entries, Allow("NT SERVICE\\TrustedInstaller", F)] };
        Assert.Empty(Codes(LayoutArea.Logs, withTi));
        Assert.Contains("principal_not_allowed", Codes(LayoutArea.Logs, GoodLogs() with { Entries = [.. GoodLogs().Entries, Allow(@"CORP\operator", AceRights.Write)] }));
        Assert.Contains("broad_principal_not_allowed", Codes(LayoutArea.Logs, GoodLogs() with { Entries = [.. GoodLogs().Entries, Allow("Users", AceRights.Write)] }));
        Assert.Contains("owner_not_trusted", Codes(LayoutArea.Logs, GoodLogs() with { Owner = Svc }));
        Assert.Contains("owner_not_trusted", Codes(LayoutArea.Logs, GoodLogs() with { Owner = @"CORP\alice" }));
        Assert.Contains("required_grant_missing", Codes(LayoutArea.Logs, GoodLogs() with { Entries = [Sys, Adm, Allow(Svc, R)] }));
    }

    [Theory]
    [InlineData(LayoutArea.Config)]
    [InlineData(LayoutArea.Secrets)]
    [InlineData(LayoutArea.Data)]
    [InlineData(LayoutArea.Logs)]
    public void Protected_areas_require_broken_inheritance(LayoutArea area)
    {
        var acl = Good(area) with { InheritanceProtected = false };
        Assert.Equal(["inheritance_not_protected"], Codes(area, acl));
    }

    [Fact]
    public void Program_requires_broken_inheritance_too_q4()
    {
        Assert.Empty(Codes(LayoutArea.Program, GoodProgram() with { InheritanceProtected = true }));
        Assert.Equal(["inheritance_not_protected"], Codes(LayoutArea.Program, GoodProgram() with { InheritanceProtected = false }));
    }

    [Theory]
    [MemberData(nameof(AreaData))]
    public void Unknown_or_missing_owner_fails_closed(LayoutArea area)
    {
        Assert.Contains("owner_unknown", Codes(area, Good(area) with { Owner = null }));
        Assert.Contains("owner_not_trusted", Codes(area, Good(area) with { Owner = "" }));
        Assert.Contains("owner_not_trusted", Codes(area, Good(area) with { Owner = "S-1-5-21-9-9-9-500" }));
    }

    [Theory]
    [MemberData(nameof(AreaData))]
    public void Empty_acl_is_never_compliant(LayoutArea area)
    {
        var r = AclPolicy.Evaluate(area, new DirectoryAcl(@"BUILTIN\Administrators", true, []), Layout);
        Assert.False(r.Compliant);
        Assert.Contains(r.Findings, f => f.Code == "required_grant_missing");
    }

    [Theory]
    [MemberData(nameof(AreaData))]
    public void Removing_any_required_grant_is_detected(LayoutArea area)
    {
        var acl = Good(area);
        foreach (var rule in AclPolicy.RulesFor(area).Where(r => r.Min > AclLevel.None))
        {
            var cls = rule.Who;
            var remaining = acl.Entries.Where(e => AclPrincipals.Classify(e.Principal, Layout.ServiceAccount, null) != cls).ToList();
            var r = AclPolicy.Evaluate(area, acl with { Entries = remaining }, Layout);
            Assert.Contains(r.Findings, f => f.Code == "required_grant_missing");
        }
    }

    [Theory]
    [MemberData(nameof(AreaData))]
    public void Required_grant_that_does_not_propagate_is_reported(LayoutArea area)
    {
        foreach (var narrow in new[] { AceInheritance.ThisFolder, AceInheritance.Subfolders | AceInheritance.Files, AceInheritance.ThisFolder | AceInheritance.Files, AceInheritance.ThisFolder | AceInheritance.Subfolders, AceInheritance.None })
        {
            var entries = Good(area).Entries.Select(e => e.Principal == "NT AUTHORITY\\SYSTEM" ? e with { Inheritance = narrow } : e).ToList();
            var r = AclPolicy.Evaluate(area, Good(area) with { Entries = entries }, Layout);
            Assert.Contains(r.Findings, f => f.Code == "required_grant_not_inherited" && f.Principal == "SYSTEM");
        }
    }

    [Fact]
    public void Rights_split_across_fully_propagating_aces_are_combined_for_the_minimum()
    {
        var split = GoodData() with { Entries = [Sys, Adm, Allow(Svc, R), Allow(Svc, AceRights.Write | AceRights.Delete)] };
        Assert.Empty(Codes(LayoutArea.Data, split));
        var splitNarrow = GoodData() with { Entries = [Sys, Adm, Allow(Svc, R), Allow(Svc, AceRights.Write | AceRights.Delete, AceInheritance.ThisFolder)] };
        Assert.Contains("required_grant_not_inherited", Codes(LayoutArea.Data, splitNarrow));
    }

    [Fact]
    public void Inherited_aces_are_evaluated_like_explicit_ones()
    {
        var acl = GoodSecrets() with { Entries = [.. GoodSecrets().Entries, new AclEntry(@"BUILTIN\Users", AceType.Allow, R, AceInheritance.All, Inherited: true)] };
        Assert.Contains("broad_principal_not_allowed", Codes(LayoutArea.Secrets, acl));
    }

    [Fact]
    public void Deny_aces_only_matter_when_they_lock_out_a_required_principal()
    {
        Assert.Empty(Codes(LayoutArea.Secrets, GoodSecrets() with { Entries = [.. GoodSecrets().Entries, Deny("Everyone", F)] }));
        Assert.Empty(Codes(LayoutArea.Secrets, GoodSecrets() with { Entries = [.. GoodSecrets().Entries, Deny(@"CORP\alice", F)] }));
        Assert.Contains("required_principal_denied", Codes(LayoutArea.Secrets, GoodSecrets() with { Entries = [.. GoodSecrets().Entries, Deny(Svc, AceRights.Write)] }));
        Assert.Contains("required_principal_denied", Codes(LayoutArea.Secrets, GoodSecrets() with { Entries = [.. GoodSecrets().Entries, Deny(@"BUILTIN\Administrators", AceRights.Read)] }));
        // A deny never rescues a broad allow: the allow itself is still reported.
        Assert.Contains("broad_principal_not_allowed", Codes(LayoutArea.Secrets, GoodSecrets() with { Entries = [.. GoodSecrets().Entries, Allow("Everyone", R), Deny("Everyone", AceRights.Write)] }));
    }

    [Fact]
    public void Zero_rights_ace_for_unlisted_principal_is_ignored()
    {
        Assert.Empty(Codes(LayoutArea.Secrets, GoodSecrets() with { Entries = [.. GoodSecrets().Entries, Allow("Everyone", AceRights.None)] }));
    }

    [Fact]
    public void Inherit_only_grant_to_an_unlisted_principal_is_still_non_compliant()
    {
        var acl = GoodSecrets() with { Entries = [.. GoodSecrets().Entries, Allow("Users", R, AceInheritance.Subfolders | AceInheritance.Files)] };
        Assert.Contains("broad_principal_not_allowed", Codes(LayoutArea.Secrets, acl));
    }

    [Fact]
    public void Principal_matching_is_case_insensitive_sid_aware_and_not_a_substring_match()
    {
        Assert.Empty(Codes(LayoutArea.Config, Acl("s-1-5-32-544", true, Allow("s-1-5-18", F), Allow("S-1-5-32-544", F), Allow("nt service\\hasm", R))));
        // Look-alikes of the service account are NOT the service account.
        foreach (var fake in new[] { @"NT SERVICE\HASM2", @"CORP\NT SERVICE\HASM", @"NT SERVICE\HASM\x" })
        {
            var r = Codes(LayoutArea.Config, GoodConfig() with { Entries = [Sys, Adm, Allow(Svc, R), Allow(fake, R)] });
            Assert.Contains("principal_not_allowed", r);
        }
        Assert.Contains("principal_not_allowed", Codes(LayoutArea.Config, GoodConfig() with { Entries = [.. GoodConfig().Entries, Allow("", R)] }));
        Assert.Contains("principal_not_allowed", Codes(LayoutArea.Config, GoodConfig() with { Entries = [.. GoodConfig().Entries, Allow("Administrators2", R)] }));
    }

    [Fact]
    public void Changed_service_identity_gets_no_access_until_regranted()
    {
        // Stable identity rule: the ACL was applied for HASM; the layout now names another account: the old principal is foreign and the new one lacks its grant.
        var other = InstallLayout.Resolve(InstallerLayoutTests.Default(r => r with { ServiceName = "HASM9" })).Layout!;
        var r = AclPolicy.Evaluate(LayoutArea.Secrets, GoodSecrets(), other);
        Assert.Contains(r.Findings, f => f.Code == "principal_not_allowed" && f.Principal == Svc);
        Assert.Contains(r.Findings, f => f.Code == "required_grant_missing" && f.Principal == @"NT SERVICE\HASM9");
    }

    [Fact]
    public void Service_account_sid_is_matched_when_configured()
    {
        const string sid = "S-1-5-21-111-222-333-1105";
        var withSid = InstallLayout.Resolve(InstallerLayoutTests.Default(r => r with { ServiceAccount = @"CORP\svc-hasm", ServiceAccountSid = sid })).Layout!;
        var acl = Acl("S-1-5-18", true, Sys, Adm, Allow(sid, M));
        Assert.Empty(AclPolicy.Evaluate(LayoutArea.Secrets, acl, withSid).Findings);
        Assert.NotEmpty(AclPolicy.Evaluate(LayoutArea.Secrets, acl, Layout).Findings);
    }

    [Fact]
    public void Report_is_deterministic_ordered_and_stable_in_text()
    {
        var bad = GoodSecrets() with { InheritanceProtected = false, Owner = @"CORP\alice", Entries = [Allow("Users", R), Allow("Everyone", F), Sys] };
        var a = AclPolicy.Evaluate(LayoutArea.Secrets, bad, Layout);
        var reversed = bad with { Entries = [.. bad.Entries.Reverse()] };
        var b = AclPolicy.Evaluate(LayoutArea.Secrets, reversed, Layout);
        Assert.Equal(a.Findings, b.Findings);
        Assert.Equal(a.Render(), b.Render());
        Assert.Equal(a.Findings.OrderBy(f => f.Code, StringComparer.Ordinal).ThenBy(f => f.Principal, StringComparer.Ordinal), a.Findings);
        Assert.Contains("ACL result: NOT compliant", a.Render());
        Assert.Equal("ACL result: compliant\n", AclPolicy.Evaluate(LayoutArea.Secrets, GoodSecrets(), Layout).Render());
    }

    [Fact]
    public void Level_derivation_table()
    {
        AclLevel L(AceRights r) => new AclEntry("x", AceType.Allow, r, AceInheritance.All).Level;
        Assert.Equal(AclLevel.None, L(AceRights.None));
        Assert.Equal(AclLevel.Read, L(AceRights.Read));
        Assert.Equal(AclLevel.Read, L(AceRights.Execute));
        Assert.Equal(AclLevel.Modify, L(AceRights.Write));
        Assert.Equal(AclLevel.Modify, L(AceRights.Delete));
        Assert.Equal(AclLevel.Modify, L(R | AceRights.Write));
        Assert.Equal(AclLevel.Full, L(AceRights.ChangePermissions));
        Assert.Equal(AclLevel.Full, L(AceRights.TakeOwnership));
        Assert.Equal(AclLevel.Full, L(F));
    }

    [Fact]
    public void Policy_table_has_no_broad_principal_for_any_area_except_users_read_on_program()
    {
        foreach (var area in InstallLayout.Areas)
            foreach (var rule in AclPolicy.RulesFor(area))
            {
                if (rule.Who is PrincipalClass.Everyone or PrincipalClass.AuthenticatedUsers or PrincipalClass.OtherBroad or PrincipalClass.Unknown or PrincipalClass.CreatorOwner) Assert.Fail($"{area} lists {rule.Who}");
                if (rule.Who == PrincipalClass.Users) { Assert.Equal(LayoutArea.Program, area); Assert.Equal(AclLevel.Read, rule.Max); }
                Assert.True(rule.Min <= rule.Max);
            }
        // Only the trusted principals may reach Full anywhere; the service account never does.
        foreach (var area in InstallLayout.Areas)
            Assert.DoesNotContain(AclPolicy.RulesFor(area), r => r.Who == PrincipalClass.ServiceAccount && r.Max == AclLevel.Full);
        // Secrets directory: exactly the three principals of the design.
        Assert.Equal([PrincipalClass.System, PrincipalClass.Administrators, PrincipalClass.ServiceAccount], AclPolicy.RulesFor(LayoutArea.Secrets).Select(r => r.Who).Order());
    }

    [Theory]
    [InlineData("SYSTEM", PrincipalClass.System)]
    [InlineData("LocalSystem", PrincipalClass.System)]
    [InlineData("administrators", PrincipalClass.Administrators)]
    [InlineData("S-1-5-32-544", PrincipalClass.Administrators)]
    [InlineData("S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464", PrincipalClass.TrustedInstaller)]
    [InlineData("Everyone", PrincipalClass.Everyone)]
    [InlineData("S-1-5-32-545", PrincipalClass.Users)]
    [InlineData("CORP\\Domain Computers", PrincipalClass.OtherBroad)]
    [InlineData("CORP\\alice", PrincipalClass.Unknown)]
    [InlineData(null, PrincipalClass.Unknown)]
    [InlineData("  ", PrincipalClass.Unknown)]
    public void Principal_classification(string? name, PrincipalClass expected) => Assert.Equal(expected, AclPrincipals.Classify(name, Svc, null));
}
