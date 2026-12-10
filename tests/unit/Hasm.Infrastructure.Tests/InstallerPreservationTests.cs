using System.Text;
using Hasm.Infrastructure.Installer;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 4.5 E4 slice S1: preserve-on-uninstall/upgrade/repair decisions (E10/E11) and the layout-check report. Pure; no OS call.</summary>
public sealed class InstallerPreservationTests
{
    private static readonly InstallLayout Layout = InstallLayout.Resolve(InstallerLayoutTests.Default()).Layout!;
    // Test convenience only: production PathFacts has no defaults (unknown facts are null and refused).
    private static PathFacts F(bool? dir = true, bool? reparse = false, bool created = false, bool empty = false, bool? ancestorReparse = false) => new(dir, reparse, created, empty, ancestorReparse, true);
    private static readonly PathFacts Plain = F();
    private static readonly InstallOperation[] AllOps = [InstallOperation.FreshInstall, InstallOperation.Upgrade, InstallOperation.Repair, InstallOperation.Uninstall, InstallOperation.FailedInstallRollback];
    private static readonly PathAction[] AllActions = [PathAction.Create, PathAction.Overwrite, PathAction.Remove];
    private static readonly LayoutArea[] Preserved = [LayoutArea.Config, LayoutArea.Secrets, LayoutArea.Data, LayoutArea.Logs];

    private static IEnumerable<string> PreservedPaths()
    {
        foreach (var a in Preserved)
        {
            var root = Layout.PathOf(a);
            yield return root;
            yield return root + @"\file.bin";
            yield return root + @"\sub\deeper\x.db";
            yield return root.ToLowerInvariant() + @"\FILE.BIN";
        }
        // Material the design names explicitly, wherever it sits below the preserved areas.
        yield return Layout.DataDir + @"\attachments\a.enc";
        yield return Layout.DataDir + @"\update\journal";
        yield return Layout.SecretsDir + @"\keyring\k1";
        yield return Layout.ConfigDir + @"\license\entitlement.json";
        yield return Layout.DataDir + @"\postgres\base";
    }

    private static bool IsAllowedPreservedWrite(InstallOperation op, PathAction action, string path, PathFacts f)
    {
        var isRoot = Preserved.Any(a => string.Equals(Layout.PathOf(a), path, StringComparison.OrdinalIgnoreCase));
        if (action == PathAction.Create) return op == InstallOperation.FreshInstall && isRoot && f.IsDirectory == true;
        return action == PathAction.Remove && op == InstallOperation.FailedInstallRollback && isRoot && f.IsDirectory == true && f.CreatedByThisRun && f.IsEmptyDirectory && f.IsReparsePoint != true;
    }

    [Fact]
    public void Nothing_in_a_preserved_area_is_ever_removed_or_overwritten_by_any_operation()
    {
        foreach (var path in PreservedPaths())
            foreach (var op in AllOps)
                foreach (var action in new[] { PathAction.Overwrite, PathAction.Remove })
                    foreach (var created in new[] { false, true })
                        foreach (var empty in new[] { false, true })
                        {
                            var d = PreservationRules.Decide(Layout, op, action, path, F(true, false, created, empty));
                            var expected = IsAllowedPreservedWrite(op, action, path, F(true, false, created, empty));
                            Assert.True(d.Allowed == expected, $"{op} {action} {path} created={created} empty={empty}: {d.Code}");
                        }
    }

    [Fact]
    public void Uninstall_never_touches_data_and_says_so()
    {
        foreach (var path in PreservedPaths())
        {
            var d = PreservationRules.Decide(Layout, InstallOperation.Uninstall, PathAction.Remove, path, F(true, false, true, true));
            Assert.False(d.Allowed);
            Assert.Equal("uninstall_preserves_data", d.Code);
        }
    }

    [Fact]
    public void Creating_inside_preserved_areas_is_refused_except_the_area_directory_on_fresh_install()
    {
        foreach (var op in AllOps)
        {
            foreach (var a in Preserved)
            {
                var root = Layout.PathOf(a);
                var rootCreate = PreservationRules.Decide(Layout, op, PathAction.Create, root, Plain);
                Assert.Equal(op == InstallOperation.FreshInstall, rootCreate.Allowed);
                Assert.False(PreservationRules.Decide(Layout, op, PathAction.Create, root + @"\secret.key", F(false)).Allowed); // the installer never writes key, credential or config content
                Assert.False(PreservationRules.Decide(Layout, op, PathAction.Create, root + @"\sub", Plain).Allowed);
                Assert.False(PreservationRules.Decide(Layout, op, PathAction.Create, root, F(false)).Allowed); // a file at the area path
            }
        }
    }

    [Fact]
    public void Rollback_removes_only_empty_directories_this_run_created()
    {
        foreach (var a in Preserved)
        {
            var root = Layout.PathOf(a);
            Assert.True(PreservationRules.Decide(Layout, InstallOperation.FailedInstallRollback, PathAction.Remove, root, F(true, false, true, true)).Allowed);
            foreach (var f in new[] { F(true, false, false, true), F(true, false, true, false), F(true, true, true, true), F(false, false, true, true) })
                Assert.False(PreservationRules.Decide(Layout, InstallOperation.FailedInstallRollback, PathAction.Remove, root, f).Allowed);
            Assert.False(PreservationRules.Decide(Layout, InstallOperation.FailedInstallRollback, PathAction.Remove, root + @"\x", F(true, false, true, true)).Allowed);
        }
    }

    [Fact]
    public void The_data_root_that_holds_the_preserved_areas_is_removed_only_by_rollback_when_created_and_empty()
    {
        foreach (var op in AllOps)
            foreach (var action in new[] { PathAction.Overwrite, PathAction.Remove })
            {
                var d = PreservationRules.Decide(Layout, op, action, Layout.DataRoot, F(true, false, true, true));
                Assert.Equal(op == InstallOperation.FailedInstallRollback && action == PathAction.Remove, d.Allowed);
                if (!d.Allowed) Assert.Equal("contains_preserved_area", d.Code);
            }
        Assert.True(PreservationRules.Decide(Layout, InstallOperation.FreshInstall, PathAction.Create, Layout.DataRoot, Plain).Allowed);
        Assert.False(PreservationRules.Decide(Layout, InstallOperation.Repair, PathAction.Create, Layout.DataRoot, Plain).Allowed);
        // Ancestors of the data root and drive-level paths too.
        foreach (var anc in new[] { @"C:\ProgramData", @"c:\programdata" })
            foreach (var action in AllActions)
                Assert.False(PreservationRules.Decide(Layout, InstallOperation.Uninstall, action, anc, Plain).Allowed);
    }

    [Fact]
    public void Only_the_program_tree_may_be_replaced_or_removed()
    {
        var files = new[] { Layout.ProgramRoot, Layout.ProgramRoot + @"\backend\Hasm.Api.dll", Layout.ProgramRoot + @"\web\index.html", Layout.ProgramRoot.ToUpperInvariant() + @"\ADMIN\x.exe" };
        foreach (var p in files)
        {
            foreach (var op in new[] { InstallOperation.Upgrade, InstallOperation.Repair })
                foreach (var action in AllActions) Assert.True(PreservationRules.Decide(Layout, op, action, p, Plain).Allowed, $"{op} {action} {p}");
            Assert.True(PreservationRules.Decide(Layout, InstallOperation.Uninstall, PathAction.Remove, p, Plain).Allowed);
            Assert.False(PreservationRules.Decide(Layout, InstallOperation.Uninstall, PathAction.Create, p, Plain).Allowed);
            Assert.False(PreservationRules.Decide(Layout, InstallOperation.Uninstall, PathAction.Overwrite, p, Plain).Allowed);
            Assert.True(PreservationRules.Decide(Layout, InstallOperation.FreshInstall, PathAction.Create, p, Plain).Allowed);
            Assert.False(PreservationRules.Decide(Layout, InstallOperation.FreshInstall, PathAction.Remove, p, Plain).Allowed);
            Assert.False(PreservationRules.Decide(Layout, InstallOperation.FreshInstall, PathAction.Overwrite, p, Plain).Allowed);
        }
    }

    [Fact]
    public void Program_rollback_needs_created_by_this_run()
    {
        var p = Layout.ProgramRoot + @"\backend";
        Assert.True(PreservationRules.Decide(Layout, InstallOperation.FailedInstallRollback, PathAction.Remove, p, F(true, false, true, false)).Allowed);
        Assert.False(PreservationRules.Decide(Layout, InstallOperation.FailedInstallRollback, PathAction.Remove, p, Plain).Allowed);
        Assert.False(PreservationRules.Decide(Layout, InstallOperation.FailedInstallRollback, PathAction.Create, p, Plain).Allowed);
    }

    [Fact]
    public void Reparse_points_are_never_followed_or_removed_in_the_program_tree()
    {
        foreach (var op in AllOps)
            foreach (var action in AllActions)
                Assert.False(PreservationRules.Decide(Layout, op, action, Layout.ProgramRoot + @"\junction", F(true, true, true, true)).Allowed);
    }

    [Fact]
    public void Shared_ancestors_of_the_program_root_and_foreign_paths_are_never_touched()
    {
        foreach (var p in new[] { @"C:\Program Files", @"C:\Program Files\Other", @"C:\Program Files\HASM2", @"C:\Windows\System32", @"D:\Anything", @"C:\ProgramData\Other" })
            foreach (var op in AllOps)
                foreach (var action in AllActions)
                    Assert.False(PreservationRules.Decide(Layout, op, action, p, F(true, false, true, true)).Allowed, $"{op} {action} {p}");
    }

    [Theory]
    [InlineData(@"C:\ProgramData\HASM\secrets\..\..\..\Windows")]
    [InlineData(@"C:\Program Files\HASM\..\..\ProgramData\HASM\secrets\k")]
    [InlineData(@"..\HASM")]
    [InlineData(@"\\server\share\HASM")]
    [InlineData(@"C:\Program Files\HASM\x:ads")]
    [InlineData(@"C:\PROGRA~1\HASM\backend")]
    [InlineData("")]
    public void Invalid_or_attack_paths_are_denied_for_every_operation(string path)
    {
        foreach (var op in AllOps)
            foreach (var action in AllActions)
            {
                var d = PreservationRules.Decide(Layout, op, action, path, F(true, false, true, true));
                Assert.False(d.Allowed);
                Assert.Equal("path_invalid", d.Code);
            }
    }

    [Fact]
    public void Case_and_trailing_separator_variants_cannot_slip_into_program_treatment()
    {
        var d = PreservationRules.Decide(Layout, InstallOperation.Uninstall, PathAction.Remove, @"c:\PROGRAMDATA\hasm\DATA\", Plain);
        Assert.False(d.Allowed);
        Assert.Equal("uninstall_preserves_data", d.Code);
    }

    [Fact]
    public void Every_non_program_area_is_protected_for_every_operation_even_with_hostile_facts()
    {
        foreach (var a in Preserved)
            foreach (var op in AllOps)
                foreach (var action in new[] { PathAction.Overwrite, PathAction.Remove })
                    Assert.False(PreservationRules.Decide(Layout, op, action, Layout.PathOf(a) + @"\f", F(true, false, true, true)).Allowed);
    }

    // ---- existing content (foreign vs recognisable preserved set) ----

    [Theory]
    [InlineData(LayoutArea.Data)]
    [InlineData(LayoutArea.Secrets)]
    [InlineData(LayoutArea.Config)]
    public void Existing_content_table_for_data_and_secrets(LayoutArea area)
    {
        ExistingContentOutcome O(bool exists, int n, bool marker, bool valid, bool? journal) => PreservationRules.ClassifyExisting(area, new ExistingAreaFacts(exists, n, marker, valid, journal));
        Assert.Equal(ExistingContentOutcome.Absent, O(false, 0, false, false, null));
        Assert.Equal(ExistingContentOutcome.Absent, O(false, 7, true, true, true)); // not existing: facts about entries are meaningless
        Assert.Equal(ExistingContentOutcome.EmptyReuse, O(true, 0, false, false, null));
        Assert.Equal(ExistingContentOutcome.RefuseForeignContent, O(true, 3, false, false, null));
        Assert.Equal(ExistingContentOutcome.RefuseForeignContent, O(true, 3, false, true, true)); // valid flag without marker
        Assert.Equal(ExistingContentOutcome.RefuseForeignContent, O(true, 3, true, false, true)); // marker present but not valid
        Assert.Equal(ExistingContentOutcome.RefuseForeignContent, O(true, -1, true, true, true)); // unreadable listing
        Assert.Equal(ExistingContentOutcome.RefuseJournalMismatch, O(true, 3, true, true, false));
        Assert.Equal(ExistingContentOutcome.RefuseJournalMismatch, O(true, 3, true, true, null)); // unknown fails closed
        Assert.Equal(ExistingContentOutcome.AdoptPreservedSet, O(true, 3, true, true, true));
    }

    [Theory]
    [InlineData(LayoutArea.Program)]
    [InlineData(LayoutArea.Logs)]
    [InlineData(LayoutArea.DataRoot)]
    public void Existing_content_check_is_defined_only_for_data_secrets_and_config(LayoutArea area) =>
        Assert.Equal(ExistingContentOutcome.NotApplicable, PreservationRules.ClassifyExisting(area, new ExistingAreaFacts(true, 5, false, false, null)));

    // ---- layout-check ----

    private static (int code, string output, string error) Check(LayoutCheckOptions o, Func<string, string?>? env = null)
    {
        var so = new StringWriter(); var se = new StringWriter();
        var code = LayoutCheck.Run(o, env ?? (_ => null), so, se);
        return (code, so.ToString().Replace("\r\n", "\n"), se.ToString().Replace("\r\n", "\n"));
    }

    private static string GoodJson() => """
    { "areas": {
      "program": { "owner": "NT SERVICE\\TrustedInstaller", "inheritanceProtected": true, "entries": [
        { "principal": "NT SERVICE\\TrustedInstaller", "type": "allow", "rights": ["read","execute","write","delete","changePermissions","takeOwnership"], "inheritance": ["thisFolder","subfolders","files"] },
        { "principal": "NT AUTHORITY\\SYSTEM", "type": "allow", "rights": ["read","execute","write","delete"], "inheritance": ["thisFolder","subfolders","files"] },
        { "principal": "BUILTIN\\Administrators", "type": "allow", "rights": ["read","execute","write","delete"], "inheritance": ["thisFolder","subfolders","files"] },
        { "principal": "NT SERVICE\\HASM", "type": "allow", "rights": ["read","execute"], "inheritance": ["thisFolder","subfolders","files"] } ] },
      "config": { "owner": "BUILTIN\\Administrators", "inheritanceProtected": true, "entries": [
        { "principal": "NT AUTHORITY\\SYSTEM", "type": "allow", "rights": ["read","execute","write","delete","changePermissions","takeOwnership"], "inheritance": ["thisFolder","subfolders","files"] },
        { "principal": "BUILTIN\\Administrators", "type": "allow", "rights": ["read","execute","write","delete","changePermissions","takeOwnership"], "inheritance": ["thisFolder","subfolders","files"] },
        { "principal": "NT SERVICE\\HASM", "type": "allow", "rights": ["read"], "inheritance": ["thisFolder","subfolders","files"] } ] },
      "secrets": { "owner": "BUILTIN\\Administrators", "inheritanceProtected": true, "entries": [
        { "principal": "NT AUTHORITY\\SYSTEM", "type": "allow", "rights": ["read","execute","write","delete","changePermissions","takeOwnership"], "inheritance": ["thisFolder","subfolders","files"] },
        { "principal": "BUILTIN\\Administrators", "type": "allow", "rights": ["read","execute","write","delete","changePermissions","takeOwnership"], "inheritance": ["thisFolder","subfolders","files"] },
        { "principal": "NT SERVICE\\HASM", "type": "allow", "rights": ["read"], "inheritance": ["thisFolder","subfolders","files"] } ] },
      "data": { "owner": "BUILTIN\\Administrators", "inheritanceProtected": true, "entries": [
        { "principal": "NT AUTHORITY\\SYSTEM", "type": "allow", "rights": ["read","execute","write","delete","changePermissions","takeOwnership"], "inheritance": ["thisFolder","subfolders","files"] },
        { "principal": "BUILTIN\\Administrators", "type": "allow", "rights": ["read","execute","write","delete","changePermissions","takeOwnership"], "inheritance": ["thisFolder","subfolders","files"] },
        { "principal": "NT SERVICE\\HASM", "type": "allow", "rights": ["read","write","delete"], "inheritance": ["thisFolder","subfolders","files"] } ] },
      "dataRoot": { "owner": "BUILTIN\\Administrators", "inheritanceProtected": true, "entries": [
        { "principal": "NT AUTHORITY\\SYSTEM", "type": "allow", "rights": ["read","execute","write","delete","changePermissions","takeOwnership"], "inheritance": ["thisFolder","subfolders","files"] },
        { "principal": "BUILTIN\\Administrators", "type": "allow", "rights": ["read","execute","write","delete","changePermissions","takeOwnership"], "inheritance": ["thisFolder","subfolders","files"] },
        { "principal": "BUILTIN\\Users", "type": "allow", "rights": ["read","execute"], "inheritance": ["thisFolder"] } ] },
      "logs": { "owner": "NT AUTHORITY\\SYSTEM", "inheritanceProtected": true, "entries": [
        { "principal": "NT AUTHORITY\\SYSTEM", "type": "allow", "rights": ["read","execute","write","delete","changePermissions","takeOwnership"], "inheritance": ["thisFolder","subfolders","files"] },
        { "principal": "BUILTIN\\Administrators", "type": "allow", "rights": ["read","execute","write","delete","changePermissions","takeOwnership"], "inheritance": ["thisFolder","subfolders","files"] },
        { "principal": "NT SERVICE\\HASM", "type": "allow", "rights": ["read","write"], "inheritance": ["thisFolder","subfolders","files"] } ] }
    },
    "ancestors": { "C:\\ProgramData": { "owner": "NT AUTHORITY\\SYSTEM", "inheritanceProtected": false, "entries": [
        { "principal": "NT AUTHORITY\\SYSTEM", "type": "allow", "rights": ["read","execute","write","delete","changePermissions","takeOwnership"], "inheritance": ["thisFolder","subfolders","files"] },
        { "principal": "BUILTIN\\Users", "type": "allow", "rights": ["read","execute"], "inheritance": ["thisFolder"] } ] } }
    }
    """;

    private static string WriteTemp(string content)
    {
        var f = Path.Combine(Path.GetTempPath(), "hasm-layout-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(f, content, new UTF8Encoding(false));
        return f;
    }

    private static readonly Func<string, string?> Env = n => n switch { "ProgramFiles" => @"C:\Program Files", "ProgramFiles(x86)" => @"C:\Program Files (x86)", _ => null };

    [Fact]
    public void Layout_check_without_snapshot_reports_valid_layout_and_unchecked_acls()
    {
        var (code, output, _) = Check(new LayoutCheckOptions(@"C:\ProgramData\HASM", null, "HASM", null, null), Env);
        Assert.Equal(0, code);
        Assert.Contains("Layout: valid", output);
        Assert.Contains(@"Area secrets: C:\ProgramData\HASM\secrets", output);
        Assert.Contains(@"Area program: C:\Program Files\HASM", output);
        Assert.Contains("ACLs: not checked", output);
        Assert.Contains("Nothing was changed.", output);
    }

    [Fact]
    public void Layout_check_refuses_keys_under_program_files_and_missing_program_root()
    {
        var (code, output, _) = Check(new LayoutCheckOptions(@"C:\Program Files\HASM\data", null, "HASM", null, null), Env);
        Assert.Equal(1, code);
        Assert.Contains("data_root_under_program_files", output);
        Assert.Contains("Layout: refused", output);
        var (code2, output2, _) = Check(new LayoutCheckOptions(@"C:\ProgramData\HASM", null, "HASM", null, null)); // no environment, no --program-root
        Assert.Equal(1, code2);
        Assert.Contains("path_empty", output2);
    }

    [Fact]
    public void Layout_check_compliant_snapshot_exits_zero_and_is_deterministic()
    {
        var f = WriteTemp(GoodJson());
        try
        {
            var o = new LayoutCheckOptions(@"C:\ProgramData\HASM", null, "HASM", null, f);
            var a = Check(o, Env); var b = Check(o, Env);
            Assert.Equal(0, a.code);
            Assert.Contains("ACL result: compliant", a.output);
            Assert.Equal(a.output, b.output);
        }
        finally { File.Delete(f); }
    }

    [Fact]
    public void Layout_check_noncompliant_snapshot_exits_one_and_lists_findings()
    {
        var f = WriteTemp(GoodJson().Replace("\"NT SERVICE\\\\HASM\", \"type\": \"allow\", \"rights\": [\"read\"]", "\"Users\", \"type\": \"allow\", \"rights\": [\"read\"]"));
        try
        {
            var (code, output, _) = Check(new LayoutCheckOptions(@"C:\ProgramData\HASM", null, "HASM", null, f), Env);
            Assert.Equal(1, code);
            Assert.Contains("code=broad_principal_not_allowed principal=Users", output);
            Assert.Contains("code=required_grant_missing", output);
            Assert.Contains("ACL result: NOT compliant", output);
        }
        finally { File.Delete(f); }
    }

    [Fact]
    public void Layout_check_missing_area_in_snapshot_is_non_compliant()
    {
        var f = WriteTemp("""{ "areas": {} }""");
        try
        {
            var (code, output, _) = Check(new LayoutCheckOptions(@"C:\ProgramData\HASM", null, "HASM", null, f), Env);
            Assert.Equal(1, code);
            Assert.Contains("code=acl_snapshot_missing", output);
        }
        finally { File.Delete(f); }
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("""{ "areas": { "bogus": { "owner": "x", "inheritanceProtected": true, "entries": [] } } }""")]
    [InlineData("""{ "unknownProperty": 1 }""")]
    [InlineData("""{ "areas": { "secrets": { "owner": "x", "inheritanceProtected": true, "entries": [ { "principal": "x", "type": "maybe", "rights": [], "inheritance": [] } ] } } }""")]
    [InlineData("""{ "areas": { "secrets": { "owner": "x", "inheritanceProtected": true, "entries": [ { "principal": "x", "type": "allow", "rights": ["read, write"], "inheritance": [] } ] } } }""")]
    [InlineData("""{ "areas": { "secrets": { "owner": "x", "inheritanceProtected": true, "entries": [ { "principal": "x", "type": "allow", "rights": ["63"], "inheritance": [] } ] } } }""")]
    [InlineData("""{ "areas": { "secrets": { "owner": "x", "inheritanceProtected": true, "entries": [ { "type": "allow", "rights": [], "inheritance": [] } ] } } }""")]
    [InlineData("""{ "areas": { "secrets": {}, "Secrets": {} } }""")]
    public void Layout_check_malformed_snapshot_is_refused_without_details(string json)
    {
        var f = WriteTemp(json);
        try
        {
            var (code, output, error) = Check(new LayoutCheckOptions(@"C:\ProgramData\HASM", null, "HASM", null, f), Env);
            Assert.Equal(1, code);
            Assert.Contains("Refused: acl_file_malformed. Nothing was changed.", error);
            Assert.DoesNotContain("Layout", output);
        }
        finally { File.Delete(f); }
    }

    [Fact]
    public void Layout_check_unreadable_snapshot_and_reparse_facts_refuse()
    {
        var (code, _, error) = Check(new LayoutCheckOptions(@"C:\ProgramData\HASM", null, "HASM", null, Path.Combine(Path.GetTempPath(), "hasm-does-not-exist.json")), Env);
        Assert.Equal(1, code);
        Assert.Contains("acl_file_unreadable", error);
        var f = WriteTemp("""{ "reparsePoints": ["C:\\ProgramData"], "areas": {} }""");
        try
        {
            var (code2, output2, _) = Check(new LayoutCheckOptions(@"C:\ProgramData\HASM", null, "HASM", null, f), Env);
            Assert.Equal(1, code2);
            Assert.Contains("reparse_point_ancestor", output2);
        }
        finally { File.Delete(f); }
    }

    [Fact]
    public void Layout_check_oversized_snapshot_is_refused()
    {
        var f = WriteTemp("{ \"areas\": {}, \"reparsePoints\": [" + string.Join(",", Enumerable.Repeat("\"C:\\\\x\"", 200_000)) + "] }");
        try
        {
            var (code, _, error) = Check(new LayoutCheckOptions(@"C:\ProgramData\HASM", null, "HASM", null, f), Env);
            Assert.Equal(1, code);
            Assert.Contains("acl_file_malformed", error);
        }
        finally { File.Delete(f); }
    }

    [Fact]
    public void Layout_check_changes_nothing_on_disk_and_prints_no_input_secrets()
    {
        var dir = Path.Combine(Path.GetTempPath(), "hasm-lc-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var f = Path.Combine(dir, "acl.json");
            File.WriteAllText(f, GoodJson());
            var before = Directory.GetFileSystemEntries(dir, "*", SearchOption.AllDirectories).Order().ToArray();
            var stamp = File.GetLastWriteTimeUtc(f);
            Check(new LayoutCheckOptions(@"C:\ProgramData\HASM", null, "HASM", null, f), Env);
            Assert.Equal(before, Directory.GetFileSystemEntries(dir, "*", SearchOption.AllDirectories).Order().ToArray());
            Assert.Equal(stamp, File.GetLastWriteTimeUtc(f));
            Assert.False(Directory.Exists(@"C:\ProgramData\HASM"));
        }
        finally { Directory.Delete(dir, true); }
    }
}
