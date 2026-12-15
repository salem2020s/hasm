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
}
