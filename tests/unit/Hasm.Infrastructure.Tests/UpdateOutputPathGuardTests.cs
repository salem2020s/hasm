using Hasm.Infrastructure.Updates;
using Xunit;

namespace Hasm.Infrastructure.Tests;

public sealed class UpdateOutputPathGuardTests : IDisposable
{
    private readonly string tmp = Path.Combine(Path.GetTempPath(), "hasm-opg-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { try { Directory.Delete(tmp, true); } catch (IOException) { } }

    private sealed class Fs(bool ci) : IOutputPathFileSystem
    {
        public readonly Dictionary<string, string> Links = new(StringComparer.Ordinal);      // link path -> target
        public readonly HashSet<string> Unresolvable = new(StringComparer.Ordinal);
        public string Cwd = "/work";
        public bool CaseInsensitive => ci;
        public string? Resolve(string path)
        {
            if (Unresolvable.Contains(path)) return null;
            var p = path.StartsWith('/') || path.StartsWith('\\') || (path.Length > 1 && path[1] == ':') ? path : Cwd + "/" + path;
            foreach (var (l, t) in Links) if (p == l || p.StartsWith(l + "/", StringComparison.Ordinal)) p = t + p[l.Length..];
            return p;
        }
    }

    private static readonly string[] Roots = ["/var/hasm/state", "/opt/hasm/install"];

    [Theory]
    [InlineData("/var/hasm/state/report.txt")]
    [InlineData("/var/hasm/state")]
    [InlineData("/var/hasm/state/sub/dir/out.json")]
    [InlineData("/opt/hasm/install/versions/1.0/api.bin")]
    [InlineData("/var/hasm/state/update-journal.jsonl")]
    [InlineData("/var/hasm/state/update.open")]
    [InlineData("/var/hasm/state/update.lock")]
    public void An_output_path_inside_a_protected_root_is_refused(string path) => Assert.Equal(UpdateOutputPathGuard.InsideCode, UpdateOutputPathGuard.Check(path, Roots, new Fs(false)));

    [Theory]
    [InlineData("/var/hasm/state-reports/out.txt")]          // a sibling that merely shares the prefix
    [InlineData("/var/hasm/out.txt")]
    [InlineData("/home/admin/out.txt")]
    [InlineData("/opt/hasm/installer/out.txt")]
    public void An_output_path_outside_every_protected_root_is_accepted(string path) => Assert.Null(UpdateOutputPathGuard.Check(path, Roots, new Fs(false)));

    [Theory]
    [InlineData("/var/hasm/state/../state/out.txt")]
    [InlineData("/home/admin/../../var/hasm/state/out.txt")]
    [InlineData("../var/hasm/out.txt")]
    [InlineData("")]
    [InlineData("  ")]
    public void A_traversal_segment_or_an_empty_path_fails_closed(string path) => Assert.Equal(UpdateOutputPathGuard.UnresolvableCode, UpdateOutputPathGuard.Check(path, Roots, new Fs(false)));

    [Fact]
    public void A_NUL_path_and_an_unresolvable_path_or_root_fail_closed()
    {
        Assert.Equal(UpdateOutputPathGuard.UnresolvableCode, UpdateOutputPathGuard.Check("/home/a\0b", Roots, new Fs(false)));
        var fs = new Fs(false); fs.Unresolvable.Add("/home/admin/out.txt");
        Assert.Equal(UpdateOutputPathGuard.UnresolvableCode, UpdateOutputPathGuard.Check("/home/admin/out.txt", Roots, fs));
        var fs2 = new Fs(false); fs2.Unresolvable.Add("/opt/hasm/install");                      // a protected root that cannot be resolved proves nothing
        Assert.Equal(UpdateOutputPathGuard.UnresolvableCode, UpdateOutputPathGuard.Check("/home/admin/out.txt", Roots, fs2));
        Assert.Equal(UpdateOutputPathGuard.UnresolvableCode, UpdateOutputPathGuard.Check("/home/admin/out.txt", [], new Fs(false)));
    }

    [Fact]
    public void A_relative_path_is_resolved_against_the_current_directory()
    {
        var fs = new Fs(false) { Cwd = "/var/hasm/state" };
        Assert.Equal(UpdateOutputPathGuard.InsideCode, UpdateOutputPathGuard.Check("out.txt", Roots, fs));
        fs.Cwd = "/home/admin";
        Assert.Null(UpdateOutputPathGuard.Check("out.txt", Roots, fs));
    }

    [Fact]
    public void A_symlink_or_junction_that_points_into_a_protected_root_is_refused_and_a_link_out_of_it_is_accepted()
    {
        var fs = new Fs(false); fs.Links["/home/admin/reports"] = "/var/hasm/state";
        Assert.Equal(UpdateOutputPathGuard.InsideCode, UpdateOutputPathGuard.Check("/home/admin/reports/out.txt", Roots, fs));
        var fs2 = new Fs(false); fs2.Links["/var/hasm/state/outlink"] = "/home/admin/elsewhere";   // the path LOOKS inside the state directory but resolves outside; the resolved path decides
        Assert.Null(UpdateOutputPathGuard.Check("/var/hasm/state/outlink/out.txt", Roots, fs2));
        var fs3 = new Fs(false); fs3.Links["/opt/hasm/current"] = "/opt/hasm/install/versions/1.0";
        Assert.Equal(UpdateOutputPathGuard.InsideCode, UpdateOutputPathGuard.Check("/opt/hasm/current/api.bin", Roots, fs3));
    }

    [Fact]
    public void Case_differences_matter_only_on_a_case_insensitive_platform()
    {
        Assert.Null(UpdateOutputPathGuard.Check("/VAR/HASM/STATE/out.txt", Roots, new Fs(false)));
        Assert.Equal(UpdateOutputPathGuard.InsideCode, UpdateOutputPathGuard.Check("/VAR/HASM/STATE/out.txt", Roots, new Fs(true)));
    }

    [Fact]
    public void Windows_shaped_drive_and_UNC_paths_compare_by_resolved_text_ignoring_case_and_separator_kind()
    {
        string[] roots = [@"D:\Hasm\State", @"\\srv\share\Hasm\Install"];
        var fs = new Fs(true);
        Assert.Equal(UpdateOutputPathGuard.InsideCode, UpdateOutputPathGuard.Check(@"d:\hasm\state\Out.txt", roots, fs));
        Assert.Equal(UpdateOutputPathGuard.InsideCode, UpdateOutputPathGuard.Check(@"D:/Hasm/State/Out.txt", roots, fs));
        Assert.Equal(UpdateOutputPathGuard.InsideCode, UpdateOutputPathGuard.Check(@"\\SRV\Share\hasm\install\x.bin", roots, fs));
        Assert.Null(UpdateOutputPathGuard.Check(@"\\srv\other\Hasm\Install\x.bin", roots, fs));
        Assert.Null(UpdateOutputPathGuard.Check(@"D:\Hasm\StateReports\Out.txt", roots, fs));
    }

    [Fact]
    public void ProtectedRoots_names_the_state_directory_the_installation_and_the_journal_marker_and_lock_files()
    {
        var roots = UpdateOutputPathGuard.ProtectedRoots("/var/hasm/state", "/opt/hasm/install");
        Assert.Contains("/var/hasm/state", roots); Assert.Contains("/opt/hasm/install", roots);
        Assert.Contains(roots, r => r.EndsWith(UpdateApplyJournal.FileName)); Assert.Contains(roots, r => r.EndsWith(UpdateFileSteps.MarkerName)); Assert.Contains(roots, r => r.EndsWith(UpdateApplyJournal.LockFileName));
    }

    [Fact]
    public void Require_throws_the_stable_code_and_changes_nothing()
    {
        var ex = Assert.Throws<UpdateApplyException>(() => UpdateOutputPathGuard.Require("/var/hasm/state/o.txt", Roots, new Fs(false)));
        Assert.Equal(UpdateOutputPathGuard.InsideCode, ex.Code);
        UpdateOutputPathGuard.Require("/home/admin/o.txt", Roots, new Fs(false));
    }

    [Fact]
    public void The_real_file_system_seam_resolves_a_real_symlink_into_the_state_directory_and_a_not_yet_existing_file()
    {
        var state = Path.Combine(tmp, "state"); var outside = Path.Combine(tmp, "outside"); var install = Path.Combine(tmp, "install");
        Directory.CreateDirectory(state); Directory.CreateDirectory(outside); Directory.CreateDirectory(install);
        string[] roots = [state, install];
        Assert.Equal(UpdateOutputPathGuard.InsideCode, UpdateOutputPathGuard.Check(Path.Combine(state, "new-report.txt"), roots));          // a file that does not exist yet
        Assert.Equal(UpdateOutputPathGuard.InsideCode, UpdateOutputPathGuard.Check(Path.Combine(state, UpdateApplyJournal.FileName), roots));
        Assert.Null(UpdateOutputPathGuard.Check(Path.Combine(outside, "new-report.txt"), roots));
        if (OperatingSystem.IsWindows()) return;                                                                                              // creating a symlink needs a privilege there
        var link = Path.Combine(outside, "link");
        Directory.CreateSymbolicLink(link, state);
        Assert.Equal(UpdateOutputPathGuard.InsideCode, UpdateOutputPathGuard.Check(Path.Combine(link, "x", "report.txt"), roots));
        var loopA = Path.Combine(outside, "a"); var loopB = Path.Combine(outside, "b");
        Directory.CreateSymbolicLink(loopA, loopB); Directory.CreateSymbolicLink(loopB, loopA);
        Assert.Equal(UpdateOutputPathGuard.UnresolvableCode, UpdateOutputPathGuard.Check(Path.Combine(loopA, "x.txt"), roots));              // a link loop proves nothing
    }

    // ---- CLOUD-OPS-1 C02: closes G-1..G-4 of docs/review-records/lb1-followups-opus-review-2026-12-15.md ----

    [Fact]
    public void G1_a_link_whose_target_lies_beneath_itself_is_unresolvable_through_the_depth_bound_not_a_stack_overflow()
    {
        if (OperatingSystem.IsWindows()) return;
        var state = Path.Combine(tmp, "state"); var outside = Path.Combine(tmp, "outside"); Directory.CreateDirectory(state); Directory.CreateDirectory(outside);
        var a = Path.Combine(outside, "a");
        Directory.CreateSymbolicLink(a, Path.Combine(a, "sub"));                                    // a -> a/sub: each resolution re-enters a (the depth bound is the only stop)
        Assert.Equal(UpdateOutputPathGuard.UnresolvableCode, UpdateOutputPathGuard.Check(Path.Combine(a, "x.txt"), [state]));
    }

    [Fact]
    public void G2_the_final_component_is_the_directory_entry_a_planted_final_link_is_judged_by_where_the_entry_lives()
    {
        if (OperatingSystem.IsWindows()) return;
        var state = Path.Combine(tmp, "state"); var outside = Path.Combine(tmp, "outside"); Directory.CreateDirectory(state); Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "target.txt"), "x");
        File.CreateSymbolicLink(Path.Combine(state, "x"), Path.Combine(outside, "target.txt"));   // an existing link INSIDE the state dir that points outside
        // an overwrite renames over the entry: the new file would be created INSIDE the state directory, so it is refused (the old resolve-through semantics accepted it)
        Assert.Equal(UpdateOutputPathGuard.InsideCode, UpdateOutputPathGuard.Check(Path.Combine(state, "x"), [state]));
        // a link OUTSIDE the state dir pointing into it: the entry itself lives outside, CreateNew fails on it and an overwrite replaces the link, never the target
        File.CreateSymbolicLink(Path.Combine(outside, "into"), Path.Combine(state, "journal.jsonl"));
        Assert.Null(UpdateOutputPathGuard.Check(Path.Combine(outside, "into"), [state]));
        // the parent directory is still fully resolved
        var dirLink = Path.Combine(outside, "dl"); Directory.CreateSymbolicLink(dirLink, state);
        Assert.Equal(UpdateOutputPathGuard.InsideCode, UpdateOutputPathGuard.Check(Path.Combine(dirLink, "y"), [state]));
    }

    [Theory]
    [InlineData(@"\\?\D:\Hasm\State\x")]
    [InlineData(@"\\.\D:\Hasm\State\x")]
    [InlineData(@"D:\HASM~1\State\x")]
    [InlineData(@"D:\Hasm\State\x:stream")]
    [InlineData(@"D:\Hasm\State.\x")]
    [InlineData(@"D:\Hasm\State \x")]
    [InlineData(@"D:\Hasm\NUL")]
    [InlineData(@"D:\Hasm\com1.txt")]
    public void G3_windows_aliases_the_text_comparison_cannot_canonicalise_are_refused_not_guessed(string path) =>
        Assert.Equal(UpdateOutputPathGuard.UnresolvableCode, UpdateOutputPathGuard.Check(path, [@"D:\Hasm\State"], new Fs(true)));

    [Fact]
    public void G3_the_alias_refusal_is_a_windows_rule_only_and_ordinary_windows_paths_are_not_caught()
    {
        Assert.Null(UpdateOutputPathGuard.Check("/home/a~1/out.txt", Roots, new Fs(false)));                       // a Linux file name that merely contains ~1
        Assert.Null(UpdateOutputPathGuard.Check(@"E:\Reports\audit.json", [@"D:\Hasm\State"], new Fs(true)));
        Assert.Null(UpdateOutputPathGuard.Check(@"E:\Reports\console.txt", [@"D:\Hasm\State"], new Fs(true)));    // "console" is not a device name
    }

    [Fact]
    public void G4_a_protected_root_of_slash_or_a_drive_root_refuses_everything_below_it()
    {
        Assert.Equal(UpdateOutputPathGuard.InsideCode, UpdateOutputPathGuard.Check("/etc/x", ["/"], new Fs(false)));
        Assert.Equal(UpdateOutputPathGuard.InsideCode, UpdateOutputPathGuard.Check("/", ["/"], new Fs(false)));
        Assert.Equal(UpdateOutputPathGuard.InsideCode, UpdateOutputPathGuard.Check(@"D:\any\x", [@"D:\"], new Fs(true)));
        Assert.Null(UpdateOutputPathGuard.Check(@"E:\any\x", [@"D:\"], new Fs(true)));
    }

    [Fact]
    public void C02_the_command_gate_refuses_only_the_five_writing_commands_for_a_path_in_the_configured_roots()
    {
        var fs = new Fs(false);
        foreach (var c in UpdateOutputPathCommandGate.Commands)
        {
            Assert.Equal(UpdateOutputPathGuard.InsideCode, UpdateOutputPathCommandGate.Evaluate(c, "/var/hasm/state/o.txt", "/var/hasm/state", "/opt/hasm/install", false, fs));
            Assert.Equal(UpdateOutputPathGuard.InsideCode, UpdateOutputPathCommandGate.Evaluate(c, "/opt/hasm/install/o.txt", "/var/hasm/state", "/opt/hasm/install", true, fs));
            Assert.Null(UpdateOutputPathCommandGate.Evaluate(c, "/home/admin/o.txt", "/var/hasm/state", "/opt/hasm/install", true, fs));
            Assert.Null(UpdateOutputPathCommandGate.Evaluate(c, null, "/var/hasm/state", "/opt/hasm/install", true, fs));          // no output requested
        }
        Assert.Null(UpdateOutputPathCommandGate.Evaluate("backup-status", "/var/hasm/state/o.txt", "/var/hasm/state", "/opt/hasm/install", true, fs));
        // unconfigured: nothing to protect, except that the activation switch makes a missing root fail closed
        Assert.Null(UpdateOutputPathCommandGate.Evaluate("audit-export", "/var/hasm/state/o.txt", null, null, false, fs));
        Assert.Equal(UpdateMarkerCommandGate.NotConfiguredCode, UpdateOutputPathCommandGate.Evaluate("audit-export", "/home/a/o.txt", null, null, true, fs));
        Assert.Equal(UpdateMarkerCommandGate.NotConfiguredCode, UpdateOutputPathCommandGate.Evaluate("audit-export", "/home/a/o.txt", "/var/hasm/state", null, true, fs));
        Assert.Equal(UpdateOutputPathGuard.InsideCode, UpdateOutputPathCommandGate.Evaluate("audit-export", "/var/hasm/state/o.txt", "/var/hasm/state", null, false, fs));   // a single configured root still protects
    }

    [Fact]
    public void C02_Program_cs_evaluates_the_output_path_gate_before_dispatch_with_every_writing_command_mapped()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "CLAUDE.md"))) d = d.Parent;
        var program = File.ReadAllText(Path.Combine(d!.FullName, "src", "backend", "Hasm.Admin", "Program.cs")).Replace("\r\n", "\n");
        var gate = program.IndexOf("UpdateOutputPathCommandGate.Evaluate(command, outputPathOfCommand", StringComparison.Ordinal);
        Assert.True(gate > 0);
        foreach (var later in new[] { "if (command == \"support-bundle\")", "switch (command)", "if (command is \"audit-export-verify\" or \"audit-copy\")" }) Assert.True(gate < program.IndexOf(later, StringComparison.Ordinal), later);
        foreach (var c in UpdateOutputPathCommandGate.Commands) Assert.Contains($"\"{c}\"", program[program.IndexOf("var outputPathOfCommand", StringComparison.Ordinal)..gate]);
    }

    [Fact]
    public void L3_a_final_symlinked_directory_into_a_protected_root_is_refused_for_directory_outputs_only()
    {
        if (OperatingSystem.IsWindows()) return;
        var state = Path.Combine(tmp, "state"); var install = Path.Combine(tmp, "install"); var outside = Path.Combine(tmp, "outside");
        Directory.CreateDirectory(state); Directory.CreateDirectory(install); Directory.CreateDirectory(outside);
        var link = Path.Combine(tmp, "linkdir"); Directory.CreateSymbolicLink(link, state);
        // support-bundle --out / audit-copy --dest are directories the writer creates a file INSIDE: the final link is followed
        Assert.Equal(UpdateOutputPathGuard.InsideCode, UpdateOutputPathCommandGate.Evaluate("support-bundle", link, state, install, true));
        Assert.Equal(UpdateOutputPathGuard.InsideCode, UpdateOutputPathCommandGate.Evaluate("audit-copy", link, state, install, true));
        // a file output keeps its final entry unresolved (the writers never write through a final link)
        Assert.Null(UpdateOutputPathCommandGate.Evaluate("audit-export", link, state, install, true));
        Assert.Null(UpdateOutputPathCommandGate.Evaluate("support-bundle", outside, state, install, true));
    }
}
