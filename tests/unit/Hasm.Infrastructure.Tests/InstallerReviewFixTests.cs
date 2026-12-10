using System.Security.Cryptography;
using System.Text;
using Hasm.Infrastructure.Installer;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 4.5 E4 S1 review fixes (PR 713): service SID binding, data root and ancestors, fail-closed preservation facts, profile roots, Lows.</summary>
public sealed class InstallerReviewFixTests
{
    private const string Svc = @"NT SERVICE\HASM";
    private static InstallLayout Layout(Func<LayoutRequest, LayoutRequest>? tweak = null) => InstallLayout.Resolve(InstallerLayoutTests.Default(tweak)).Layout!;

    private const AceRights R = AceRights.Read | AceRights.Execute;
    private const AceRights M = R | AceRights.Write | AceRights.Delete;
    private const AceRights F = M | AceRights.ChangePermissions | AceRights.TakeOwnership;
    private static AclEntry Allow(string who, AceRights r, AceInheritance i = AceInheritance.All) => new(who, AceType.Allow, r, i);
    private static readonly AclEntry Sys = Allow("NT AUTHORITY\\SYSTEM", F), Adm = Allow(@"BUILTIN\Administrators", F);
    private static DirectoryAcl GoodSecrets(string svc = Svc) => new("S-1-5-18", true, [Sys, Adm, Allow(svc, M)]);

    // ---- H1: independent reference implementation of the NT SERVICE virtual-account SID (byte arithmetic, no BinaryPrimitives) ----
    private static string ReferenceSid(string name)
    {
        var h = SHA1.HashData(Encoding.Unicode.GetBytes(name.ToUpperInvariant()));
        var sb = new StringBuilder("S-1-5-80");
        for (var i = 0; i < 20; i += 4)
        {
            uint v = h[i] | ((uint)h[i + 1] << 8) | ((uint)h[i + 2] << 16) | ((uint)h[i + 3] << 24);
            sb.Append('-').Append(v);
        }
        return sb.ToString();
    }

    [Theory]
    [InlineData("MSSQLSERVER", "S-1-5-80-3880718306-3832830129-1677859214-2598158968-1052248003")] // published SID of NT SERVICE\MSSQLSERVER
    [InlineData("TrustedInstaller", "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464")] // published SID of NT SERVICE\TrustedInstaller
    [InlineData("mssqlserver", "S-1-5-80-3880718306-3832830129-1677859214-2598158968-1052248003")] // case-insensitive
    public void Virtual_service_sid_matches_published_vectors(string name, string sid) => Assert.Equal(sid, InstallLayout.VirtualServiceSid(name));

    [Theory]
    [InlineData("HASM")]
    [InlineData("hasm")]
    [InlineData("HASM2")]
    [InlineData("Hasm.Prod-1")]
    public void Virtual_service_sid_equals_the_independent_reference(string name) => Assert.Equal(ReferenceSid(name), InstallLayout.VirtualServiceSid(name));

    [Fact]
    public void Layout_binds_the_trusted_sid_to_the_service_name()
    {
        Assert.Equal(ReferenceSid("HASM"), Layout().ServiceAccountSid);
        Assert.NotEqual(Layout().ServiceAccountSid, Layout(r => r with { ServiceName = "HASM2" }).ServiceAccountSid);
        // Restating the derived SID is accepted; any other SID for a virtual account is a mismatch.
        Assert.True(InstallLayout.Resolve(InstallerLayoutTests.Default(r => r with { ServiceAccountSid = ReferenceSid("HASM").ToLowerInvariant() })).Ok);
        Assert.Contains(InstallLayout.Resolve(InstallerLayoutTests.Default(r => r with { ServiceAccountSid = "S-1-5-6" })).Problems, p => p.Code == "service_account_sid_mismatch");
        Assert.Contains(InstallLayout.Resolve(InstallerLayoutTests.Default(r => r with { ServiceAccountSid = ReferenceSid("OTHER") })).Problems, p => p.Code == "service_account_sid_mismatch");
    }

    public static TheoryData<string> BroadSids() =>
    [
        "S-1-5-6", "S-1-5-80-0", "S-1-5-19", "S-1-5-20", "S-1-5-32-551", "S-1-5-32-555", "S-1-5-32-568", "S-1-5-113", "S-1-5-114", "S-1-5-1", "S-1-5-9",
        "S-1-5-21-1-2-3-513", "S-1-5-21-1-2-3-500", "S-1-5-21-1-2-3-512", "S-1-5-21-1-2-3-519", "S-1-5-21-1-2-3-502", "S-1-5-21-1-2-3-999",
        "S-1-5-21-1-2-3", "S-1-5-21-1-2-3-4-1105", "S-1-5-32-1-2-3-1105", "S-1-5-80-1-2-3-1105", "S-1-5-83-1-2-3-1105", "S-1-5-32-544", "S-1-1-0", "S-1-5-18", "S-1-5-80-1-2-3-4-5", "S-1-5-82-1-2-3-4-5", "S-1-12-1-1-2-3-4",
    ];

    [Theory]
    [MemberData(nameof(BroadSids))]
    public void Configured_sid_for_a_non_virtual_account_must_be_one_specific_account(string sid)
    {
        var res = InstallLayout.Resolve(InstallerLayoutTests.Default(r => r with { ServiceAccount = @"CORP\svc-hasm", ServiceAccountSid = sid }));
        Assert.False(res.Ok);
        Assert.Contains(res.Problems, p => p.Subject == "service_account" && p.Code.StartsWith("service_account_", StringComparison.Ordinal));
    }

    [Fact]
    public void Specific_domain_account_sid_is_accepted_and_trusted()
    {
        const string sid = "S-1-5-21-1111-2222-3333-1105";
        var l = InstallLayout.Resolve(InstallerLayoutTests.Default(r => r with { ServiceAccount = @"CORP\svc-hasm", ServiceAccountSid = sid })).Layout!;
        Assert.Equal(sid, l.ServiceAccountSid);
        Assert.Empty(AclPolicy.Evaluate(LayoutArea.Secrets, GoodSecrets(sid), l).Findings);
        Assert.Empty(AclPolicy.Evaluate(LayoutArea.Secrets, GoodSecrets(@"CORP\svc-hasm"), l).Findings);
        // Without a configured SID the account is matched by name only.
        var byName = InstallLayout.Resolve(InstallerLayoutTests.Default(r => r with { ServiceAccount = @"CORP\svc-hasm" })).Layout!;
        Assert.Null(byName.ServiceAccountSid);
    }

    [Theory]
    [MemberData(nameof(BroadSids))]
    public void A_secrets_acl_granting_a_broad_sid_modify_is_never_compliant(string sid)
    {
        if (AclPrincipals.Classify(sid, "", null) is PrincipalClass.System or PrincipalClass.Administrators) return; // legitimate principals of the area
        var r = AclPolicy.Evaluate(LayoutArea.Secrets, new DirectoryAcl("S-1-5-18", true, [Sys, Adm, Allow(Svc, M), Allow(sid, M)]), Layout());
        Assert.False(r.Compliant);
        // And the broad SID cannot stand in for the service account either.
        var swapped = AclPolicy.Evaluate(LayoutArea.Secrets, new DirectoryAcl("S-1-5-18", true, [Sys, Adm, Allow(sid, M)]), Layout());
        Assert.Contains(swapped.Findings, f => f.Code == "required_grant_missing");
    }

    [Fact]
    public void The_derived_sid_form_of_the_service_account_is_recognised()
    {
        var l = Layout();
        Assert.Empty(AclPolicy.Evaluate(LayoutArea.Secrets, GoodSecrets(l.ServiceAccountSid!), l).Findings);
        Assert.NotEmpty(AclPolicy.Evaluate(LayoutArea.Secrets, GoodSecrets(InstallLayout.VirtualServiceSid("HASM2")), l).Findings);
    }

    // ---- CLI (H1, M1, M3) ----
    private static readonly Func<string, string?> Env = n => n switch { "ProgramFiles" => @"C:\Program Files", "ProgramFiles(x86)" => @"C:\Program Files (x86)", _ => null };

    private static (int code, string output, string error) Check(LayoutCheckOptions o)
    {
        var so = new StringWriter(); var se = new StringWriter();
        var c = LayoutCheck.Run(o, Env, so, se);
        return (c, so.ToString().Replace("\r\n", "\n"), se.ToString().Replace("\r\n", "\n"));
    }

    private static string Dir(string owner, bool prot, params string[] aces) =>
        $$"""{ "owner": "{{owner}}", "inheritanceProtected": {{(prot ? "true" : "false")}}, "entries": [ {{string.Join(",", aces)}} ] }""";
    private static string Ace(string who, string rights, string inh = "\"thisFolder\",\"subfolders\",\"files\"") => $$"""{ "principal": "{{who}}", "type": "allow", "rights": [{{rights}}], "inheritance": [{{inh}}] }""";
    private const string All = "\"read\",\"execute\",\"write\",\"delete\",\"changePermissions\",\"takeOwnership\"";

    private static string Snapshot(string? sid = null, string? dataRoot = null, string? ancestor = null, string svc = @"NT SERVICE\\HASM", bool includeAncestor = true, bool includeDataRoot = true)
    {
        var sys = Ace("NT AUTHORITY\\\\SYSTEM", All); var adm = Ace("BUILTIN\\\\Administrators", All);
        var areas = new List<string>
        {
            "\"program\": " + Dir("NT SERVICE\\\\TrustedInstaller", true, sys, adm, Ace(svc, "\"read\",\"execute\"")),
            "\"config\": " + Dir("BUILTIN\\\\Administrators", true, sys, adm, Ace(svc, "\"read\"")),
            "\"secrets\": " + Dir("BUILTIN\\\\Administrators", true, sys, adm, Ace(svc, "\"read\"")),
            "\"data\": " + Dir("BUILTIN\\\\Administrators", true, sys, adm, Ace(svc, "\"read\",\"write\",\"delete\"")),
            "\"logs\": " + Dir("NT AUTHORITY\\\\SYSTEM", true, sys, adm, Ace(svc, "\"read\",\"write\"")),
        };
        if (includeDataRoot) areas.Add("\"dataRoot\": " + (dataRoot ?? Dir("BUILTIN\\\\Administrators", true, sys, adm, Ace("BUILTIN\\\\Users", "\"read\",\"execute\"", "\"thisFolder\""))));
        var anc = includeAncestor ? ",\"ancestors\": { \"C:\\\\ProgramData\": " + (ancestor ?? Dir("NT AUTHORITY\\\\SYSTEM", false, sys, Ace("BUILTIN\\\\Users", "\"read\",\"execute\"", "\"thisFolder\""))) + " }" : "";
        return "{ " + (sid is null ? "" : $"\"serviceAccountSid\": \"{sid}\",") + " \"areas\": { " + string.Join(",", areas) + " }" + anc + " }";
    }

    private static (int code, string output, string error) CheckJson(string json, string? configuredSid = null)
    {
        var f = Path.Combine(Path.GetTempPath(), "hasm-fix-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(f, json);
        try { return Check(new LayoutCheckOptions(@"C:\ProgramData\HASM", null, "HASM", null, f, configuredSid)); }
        finally { File.Delete(f); }
    }

    [Fact]
    public void Reference_snapshot_is_compliant_and_prints_the_trusted_sid()
    {
        var (code, output, _) = CheckJson(Snapshot());
        Assert.Equal(0, code);
        Assert.Contains("Service account SID: " + ReferenceSid("HASM"), output);
        Assert.Contains("ACL result: compliant", output);
        Assert.Equal(0, CheckJson(Snapshot(sid: ReferenceSid("HASM"))).code); // restating the trusted SID is fine
    }

    [Theory]
    [MemberData(nameof(BroadSids))]
    public void Snapshot_supplied_service_sid_cannot_replace_the_trusted_sid(string sid)
    {
        var snap = Snapshot(sid: sid).Replace(@"""NT SERVICE\\HASM"", ""type"": ""allow"", ""rights"": [""read"",""write""]", $@"""{sid}"", ""type"": ""allow"", ""rights"": [""read"",""write""]");
        var (code, output, _) = CheckJson(snap);
        Assert.Equal(1, code);
        Assert.Contains("service_account_sid_mismatch", output);
    }

    [Fact]
    public void Broad_sid_granted_instead_of_service_account_is_reported_by_the_cli()
    {
        var (code, output, _) = CheckJson(Snapshot(svc: "S-1-5-6"));
        Assert.Equal(1, code);
        Assert.Contains("code=principal_not_allowed principal=S-1-5-6", output);
        Assert.Contains("code=required_grant_missing", output);
    }

    [Fact]
    public void Cli_configured_sid_is_validated_for_virtual_and_domain_accounts()
    {
        var f = Path.Combine(Path.GetTempPath(), "hasm-fix-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(f, Snapshot());
        try
        {
            var (code, output, _) = Check(new LayoutCheckOptions(@"C:\ProgramData\HASM", null, "HASM", null, f, "S-1-5-6"));
            Assert.Equal(1, code);
            Assert.Contains("service_account_sid_mismatch", output);
            var (code2, output2, _) = Check(new LayoutCheckOptions(@"C:\ProgramData\HASM", null, "HASM", @"CORP\svc", null, "S-1-5-21-1-2-3-513"));
            Assert.Equal(1, code2);
            Assert.Contains("service_account_sid_not_specific", output2);
            var (code3, output3, _) = Check(new LayoutCheckOptions(@"C:\ProgramData\HASM", null, "HASM", @"CORP\svc", null, "S-1-5-21-1-2-3-1105"));
            Assert.Equal(0, code3);
            Assert.Contains("Service account SID: S-1-5-21-1-2-3-1105", output3);
        }
        finally { File.Delete(f); }
    }

    // ---- M1: data root and ancestors ----
    private static DirectoryAcl Root(params AclEntry[] e) => new(@"BUILTIN\Administrators", true, e);
    private static DirectoryAcl Anc(params AclEntry[] e) => new("S-1-5-18", false, e);

    [Fact]
    public void Ancestors_of_the_data_root_are_listed_without_the_drive_root()
    {
        Assert.Equal([@"C:\ProgramData"], Layout().DataRootAncestors);
        Assert.Equal([@"D:\A", @"D:\A\B"], Layout(r => r with { DataRoot = @"D:\A\B\HASM" }).DataRootAncestors);
        Assert.Empty(Layout(r => r with { DataRoot = @"D:\HASM" }).DataRootAncestors);
    }

    [Fact]
    public void Data_root_that_lets_users_modify_or_delete_children_is_not_compliant()
    {
        var l = Layout();
        Assert.Empty(AclPolicy.Evaluate(LayoutArea.DataRoot, Root(Sys, Adm, Allow(@"BUILTIN\Users", R, AceInheritance.ThisFolder)), l).Findings);
        foreach (var who in new[] { @"BUILTIN\Users", "Everyone", "Authenticated Users", Svc })
        {
            var r = AclPolicy.Evaluate(LayoutArea.DataRoot, Root(Sys, Adm, Allow(who, M)), l);
            Assert.Contains(r.Findings, f => f.Code is "rights_exceed_allowed" or "broad_principal_not_allowed");
        }
        Assert.Contains("broad_principal_not_allowed", AclPolicy.Evaluate(LayoutArea.DataRoot, Root(Sys, Adm, Allow("Everyone", R)), l).Findings.Select(f => f.Code));
        Assert.Contains("inheritance_not_protected", AclPolicy.Evaluate(LayoutArea.DataRoot, Root(Sys, Adm) with { InheritanceProtected = false }, l).Findings.Select(f => f.Code));
        Assert.Contains("required_grant_missing", AclPolicy.Evaluate(LayoutArea.DataRoot, Root(Sys), l).Findings.Select(f => f.Code));
        Assert.Contains("owner_not_trusted", AclPolicy.Evaluate(LayoutArea.DataRoot, Root(Sys, Adm) with { Owner = @"CORP\alice" }, l).Findings.Select(f => f.Code));
    }

    [Fact]
    public void Ancestor_rules_follow_e2_only_trusted_writers_and_only_aces_for_the_folder_itself()
    {
        var l = Layout();
        Assert.Empty(AclPolicy.Evaluate(LayoutArea.Ancestor, Anc(Sys, Allow(@"BUILTIN\Users", R)), l, @"C:\ProgramData").Findings);
        var bad = AclPolicy.Evaluate(LayoutArea.Ancestor, Anc(Sys, Allow(@"BUILTIN\Users", AceRights.Write)), l, @"C:\ProgramData");
        Assert.Contains(bad.Findings, f => f.Code == "rights_exceed_allowed" && f.Subject == @"C:\ProgramData");
        Assert.Contains("path=C:\\ProgramData", bad.Render());
        Assert.Contains(AclPolicy.Evaluate(LayoutArea.Ancestor, Anc(Sys, Allow("Everyone", AceRights.Delete)), l).Findings, f => f.Code == "broad_principal_not_allowed");
        // inherit-only grants never apply to the ancestor itself
        Assert.Empty(AclPolicy.Evaluate(LayoutArea.Ancestor, Anc(Sys, Allow(@"BUILTIN\Users", M, AceInheritance.Subfolders | AceInheritance.Files)), l).Findings);
        Assert.Contains(AclPolicy.Evaluate(LayoutArea.Ancestor, Anc(Sys) with { Owner = @"CORP\alice" }, l).Findings, f => f.Code == "owner_not_trusted");
    }

    [Fact]
    public void Evaluate_all_requires_the_data_root_and_every_ancestor_snapshot()
    {
        var l = Layout();
        var acls = AclPolicy.RequiredAreas.ToDictionary(a => a, a => a switch
        {
            LayoutArea.Program => new DirectoryAcl("S-1-5-18", true, [Sys, Adm, Allow(Svc, R)]),
            LayoutArea.Config => new DirectoryAcl("S-1-5-18", true, [Sys, Adm, Allow(Svc, R)]),
            LayoutArea.DataRoot => Root(Sys, Adm),
            LayoutArea.Data or LayoutArea.Logs => new DirectoryAcl("S-1-5-18", true, [Sys, Adm, Allow(Svc, M)]),
            _ => GoodSecrets(),
        });
        var anc = new Dictionary<string, DirectoryAcl> { [@"c:\programdata"] = Anc(Sys) };
        Assert.True(AclPolicy.EvaluateAll(l, acls, anc).Compliant);
        var noAnc = AclPolicy.EvaluateAll(l, acls, null);
        Assert.Contains(noAnc.Findings, f => f.Area == LayoutArea.Ancestor && f.Code == "acl_snapshot_missing" && f.Subject == @"C:\ProgramData");
        var noRoot = acls.Where(kv => kv.Key != LayoutArea.DataRoot).ToDictionary(kv => kv.Key, kv => kv.Value);
        Assert.Contains(AclPolicy.EvaluateAll(l, noRoot, anc).Findings, f => f.Area == LayoutArea.DataRoot && f.Code == "acl_snapshot_missing");
    }

    [Fact]
    public void Cli_reports_data_root_and_ancestor_problems()
    {
        var sys = Ace("NT AUTHORITY\\\\SYSTEM", All); var adm = Ace("BUILTIN\\\\Administrators", All);
        var badRoot = Dir("BUILTIN\\\\Administrators", true, sys, adm, Ace("BUILTIN\\\\Users", "\"read\",\"write\",\"delete\""));
        var (code, output, _) = CheckJson(Snapshot(dataRoot: badRoot));
        Assert.Equal(1, code);
        Assert.Contains("area=dataroot code=rights_exceed_allowed principal=BUILTIN\\Users", output);
        var badAnc = Dir("NT AUTHORITY\\\\SYSTEM", false, sys, Ace("Everyone", "\"read\",\"write\"", "\"thisFolder\""));
        var (code2, output2, _) = CheckJson(Snapshot(ancestor: badAnc));
        Assert.Equal(1, code2);
        Assert.Contains("area=ancestor code=broad_principal_not_allowed principal=Everyone path=C:\\ProgramData", output2);
        Assert.Contains("code=acl_snapshot_missing principal=- path=C:\\ProgramData", CheckJson(Snapshot(includeAncestor: false)).output);
        Assert.Contains("area=dataroot code=acl_snapshot_missing", CheckJson(Snapshot(includeDataRoot: false)).output);
    }

    [Theory]
    [InlineData("""{ "areas": {}, "ancestors": { "..\\x": { "owner": "x", "inheritanceProtected": false, "entries": [] } } }""")]
    [InlineData("""{ "areas": { "ancestor": { "owner": "x", "inheritanceProtected": false, "entries": [] } } }""")]
    [InlineData("""{ "areas": { "secrets": null } }""")]
    [InlineData("""{ "areas": {}, "ancestors": { "C:\\A": { "owner": "x", "inheritanceProtected": false, "entries": [] }, "c:\\a\\": { "owner": "x", "inheritanceProtected": false, "entries": [] } } }""")]
    public void Malformed_ancestor_or_area_entries_are_refused(string json)
    {
        var (code, _, error) = CheckJson(json);
        Assert.Equal(1, code);
        Assert.Contains("acl_file_malformed", error);
    }

    // ---- L4: duplicate JSON keys ----
    [Fact]
    public void Duplicate_json_keys_are_refused_not_last_wins()
    {
        var dup = """{ "areas": { "secrets": { "owner": "Everyone", "inheritanceProtected": false, "entries": [] }, "secrets": { "owner": "x", "inheritanceProtected": true, "entries": [] } } }""";
        var (code, _, error) = CheckJson(dup);
        Assert.Equal(1, code);
        Assert.Contains("acl_file_malformed", error);
        Assert.Contains("acl_file_malformed", CheckJson("""{ "areas": {}, "areas": {} }""").error);
    }

    // ---- M3, L1, L2 ----
    [Theory]
    [InlineData(@"C:\Users\svc\HASM")]
    [InlineData(@"D:\users\Alice\AppData\HASM")]
    public void User_profile_roots_are_refused_until_the_owner_decides(string root)
    {
        var res = InstallLayout.Resolve(InstallerLayoutTests.Default(r => r with { DataRoot = root }));
        Assert.False(res.Ok);
        Assert.Contains(res.Problems, p => p.Code == "user_profile_root" && p.Subject == "data_root");
        var (code, output, _) = Check(new LayoutCheckOptions(root, null, "HASM", null, null));
        Assert.Equal(1, code);
        Assert.Contains("user_profile_root", output);
    }

    [Theory]
    [InlineData(@"C:\Program Files\HASMData")]
    [InlineData(@"D:\program files (x86)\HASM\data")]
    [InlineData(@"E:\PROGRAM FILES")]
    public void Data_under_program_files_is_refused_by_name_even_without_bases(string root)
    {
        var res = InstallLayout.Resolve(new LayoutRequest(@"C:\Apps\HASM", root));
        Assert.Contains(res.Problems, p => p.Code == "data_root_under_program_files");
        Assert.True(InstallLayout.Resolve(new LayoutRequest(@"C:\Apps\HASM", @"C:\Program Filesx\HASM")).Ok); // whole segment only
    }

    [Theory]
    [InlineData(@"PC1\Administrator")]
    [InlineData(@"CORP\Domain Admins")]
    [InlineData(@"CORP\enterprise admins")]
    [InlineData(@"CORP\Schema Admins")]
    [InlineData(@"CORP\krbtgt")]
    [InlineData(@"PC1\Guest")]
    [InlineData(@"PC1\Backup Operators")]
    public void Privileged_service_account_names_are_refused(string account) =>
        Assert.Contains(InstallLayout.Resolve(InstallerLayoutTests.Default(r => r with { ServiceAccount = account })).Problems, p => p.Code == "service_account_privileged");

    // ---- L3: minimums need real bits ----
    [Fact]
    public void Execute_only_is_not_read_and_delete_only_is_not_modify_for_minimums()
    {
        var l = Layout();
        Assert.Contains("required_grant_missing", AclPolicy.Evaluate(LayoutArea.Config, new DirectoryAcl("S-1-5-18", true, [Sys, Adm, Allow(Svc, AceRights.Execute)]), l).Findings.Select(f => f.Code));
        Assert.Contains("required_grant_missing", AclPolicy.Evaluate(LayoutArea.Data, new DirectoryAcl("S-1-5-18", true, [Sys, Adm, Allow(Svc, AceRights.Delete)]), l).Findings.Select(f => f.Code));
        Assert.Contains("required_grant_missing", AclPolicy.Evaluate(LayoutArea.Data, new DirectoryAcl("S-1-5-18", true, [Sys, Adm, Allow(Svc, AceRights.Write)]), l).Findings.Select(f => f.Code)); // Write without Read
        Assert.Contains("required_grant_missing", AclPolicy.Evaluate(LayoutArea.Logs, new DirectoryAcl("S-1-5-18", true, [Sys, Adm, Allow(Svc, AceRights.Read | AceRights.Delete)]), l).Findings.Select(f => f.Code));
        // Full needs every bit: WRITE_DAC alone does not make SYSTEM "Full".
        Assert.Contains("required_grant_missing", AclPolicy.Evaluate(LayoutArea.Config, new DirectoryAcl("S-1-5-18", true, [Allow("NT AUTHORITY\\SYSTEM", AceRights.ChangePermissions), Adm, Allow(Svc, R)]), l).Findings.Select(f => f.Code));
        Assert.Empty(AclPolicy.Evaluate(LayoutArea.Data, new DirectoryAcl("S-1-5-18", true, [Sys, Adm, Allow(Svc, AceRights.Read | AceRights.Write)]), l).Findings);
    }

    // ---- M2: preservation facts fail closed ----
    private static readonly InstallLayout PLayout = Layout();
    private static PathFacts Facts(bool? dir = true, bool? rp = false, bool created = false, bool empty = false, bool? anc = false) => new(dir, rp, created, empty, anc, true);
    private static readonly InstallOperation[] Ops = [InstallOperation.FreshInstall, InstallOperation.Upgrade, InstallOperation.Repair, InstallOperation.Uninstall, InstallOperation.FailedInstallRollback];
    private static readonly PathAction[] Actions = [PathAction.Create, PathAction.Overwrite, PathAction.Remove];

    [Fact]
    public void Unknown_facts_are_refused_for_every_operation_and_path()
    {
        var paths = new[] { PLayout.ProgramRoot + @"\backend\x.dll", PLayout.ProgramRoot, PLayout.SecretsDir, PLayout.DataRoot };
        foreach (var p in paths)
            foreach (var op in Ops)
                foreach (var a in Actions)
                {
                    Assert.Equal("facts_unknown", PreservationRules.Decide(PLayout, op, a, p, Facts(dir: null, created: true, empty: true)).Code);
                    Assert.Equal("facts_unknown", PreservationRules.Decide(PLayout, op, a, p, Facts(anc: null, created: true, empty: true)).Code);
                    Assert.Equal("facts_unknown", PreservationRules.Decide(PLayout, op, a, p, Facts(rp: null, created: true, empty: true)).Code);
                }
    }

    [Fact]
    public void Remove_under_a_junctioned_ancestor_is_refused()
    {
        var leaf = PLayout.ProgramRoot + @"\web\secret.key";
        Assert.True(PreservationRules.Decide(PLayout, InstallOperation.Uninstall, PathAction.Remove, leaf, Facts()).Allowed);
        foreach (var op in Ops)
            foreach (var a in Actions)
            {
                var d = PreservationRules.Decide(PLayout, op, a, leaf, Facts(anc: true, created: true, empty: true));
                Assert.False(d.Allowed);
                Assert.Equal("ancestor_reparse_point", d.Code);
            }
        Assert.False(PreservationRules.Decide(PLayout, InstallOperation.FreshInstall, PathAction.Create, PLayout.SecretsDir, Facts(anc: true)).Allowed);
        Assert.False(PreservationRules.Decide(PLayout, InstallOperation.FreshInstall, PathAction.Create, PLayout.DataRoot, Facts(anc: true)).Allowed);
    }

    [Fact]
    public void Create_must_state_the_leaf_is_not_a_reparse_point()
    {
        Assert.True(PreservationRules.Decide(PLayout, InstallOperation.FreshInstall, PathAction.Create, PLayout.ProgramRoot, Facts(rp: false)).Allowed);
        Assert.Equal("facts_unknown", PreservationRules.Decide(PLayout, InstallOperation.FreshInstall, PathAction.Create, PLayout.ProgramRoot, Facts(rp: null)).Code);
        Assert.False(PreservationRules.Decide(PLayout, InstallOperation.FreshInstall, PathAction.Create, PLayout.ProgramRoot, Facts(rp: true)).Allowed);
    }

    // ---- re-review N1: an empty or absent inheritance list must not hide a grant on an ancestor ----
    [Theory]
    [InlineData("")]
    [InlineData("\"none\"")]
    public void Ancestor_ace_with_empty_or_none_inheritance_counts_as_this_folder(string inheritance)
    {
        var ace = Ace("Everyone", "\"read\",\"write\"", inheritance);
        var badAnc = Dir("NT AUTHORITY\\\\SYSTEM", false, Ace("NT AUTHORITY\\\\SYSTEM", All), ace);
        var (code, output, _) = CheckJson(Snapshot(ancestor: badAnc));
        Assert.Equal(1, code);
        Assert.Contains("area=ancestor code=broad_principal_not_allowed principal=Everyone path=C:\\ProgramData", output);
        var l = Layout();
        Assert.Contains(AclPolicy.Evaluate(LayoutArea.Ancestor, Anc(Sys, new AclEntry("Everyone", AceType.Allow, AceRights.Write, AceInheritance.None)), l).Findings, f => f.Code == "broad_principal_not_allowed");
        Assert.Contains(AclPolicy.Evaluate(LayoutArea.DataRoot, Root(Sys, Adm, new AclEntry("CREATOR OWNER", AceType.Allow, AceRights.Write, AceInheritance.None)), l).Findings, f => f.Code == "principal_not_allowed");
    }

    [Theory]
    [InlineData("""{ "principal": "Everyone", "type": "allow", "rights": ["write"] }""")]
    [InlineData("""{ "principal": "Everyone", "type": "allow", "inheritance": ["thisFolder"] }""")]
    public void Ace_without_inheritance_or_rights_field_is_malformed(string ace)
    {
        var anc = $$"""{ "owner": "NT AUTHORITY\\SYSTEM", "inheritanceProtected": false, "entries": [ {{ace}} ] }""";
        var (code, _, error) = CheckJson(Snapshot(ancestor: anc));
        Assert.Equal(1, code);
        Assert.Contains("acl_file_malformed", error);
    }

    // ---- re-review N2: the service account may only read an ancestor of the data root ----
    [Fact]
    public void Service_account_may_not_write_an_ancestor_of_the_data_root()
    {
        var l = Layout();
        Assert.Contains(AclPolicy.Evaluate(LayoutArea.Ancestor, Anc(Sys, Allow(Svc, M)), l).Findings, f => f.Code == "rights_exceed_allowed");
        Assert.Empty(AclPolicy.Evaluate(LayoutArea.Ancestor, Anc(Sys, Allow(Svc, R)), l).Findings);
    }
}
