using Hasm.Infrastructure.Installer;
using Hasm.Infrastructure.Installer.Transaction;
using Hasm.Infrastructure.Installer.Windows;
using Xunit;

namespace Hasm.Infrastructure.Tests.Installer.Windows;

/// <summary>Q-L22: the guarantees of <see cref="WindowsInstallFileSystem"/> over the in-memory seam, one test per guarantee (mutation-checked).</summary>
public sealed class WindowsInstallFileSystemTests
{
    private const string Root = @"C:\hasm";

    private static (WindowsInstallFileSystem Sut, FakeWinFs Fs) Make()
    {
        var fs = new FakeWinFs(); fs.Tree(Root);
        return (new WindowsInstallFileSystem(fs), fs);
    }

    // ---- Probe ----
    [Fact]
    public void Probe_reports_missing_file_directory_and_empty_directory_facts()
    {
        var (sut, fs) = Make();
        fs.File(Root + @"\f.txt"); fs.Dir(Root + @"\empty"); fs.Dir(Root + @"\full"); fs.File(Root + @"\full\a");
        Assert.Equal(new FsFacts(false, false, false, false), sut.Probe(Root + @"\none"));
        Assert.Equal(new FsFacts(true, false, false, false), sut.Probe(Root + @"\f.txt"));
        Assert.Equal(new FsFacts(true, true, false, true), sut.Probe(Root + @"\empty"));
        Assert.Equal(new FsFacts(true, true, false, false), sut.Probe(Root + @"\full"));
    }

    [Fact]
    public void Probe_reports_a_leaf_link_as_a_link_and_does_not_follow_it()
    {
        var (sut, fs) = Make();
        fs.Dir(Root + @"\t"); fs.File(Root + @"\t\x"); fs.Link(Root + @"\j", Root + @"\t");
        var f = sut.Probe(Root + @"\j");
        Assert.Equal(new FsFacts(true, true, true, false), f);              // the link itself; not "non-empty directory" of its target
    }

    [Fact]
    public void Probe_is_null_when_the_truth_is_not_established()
    {
        var (sut, fs) = Make();
        fs.Dir(Root + @"\d"); fs.File(Root + @"\d\f"); fs.Dir(Root + @"\real"); fs.Link(Root + @"\jn", Root + @"\real");
        fs.OpenError[Root + @"\denied"] = WinStatus.AccessDenied; fs.OpenError[Root + @"\busy"] = WinStatus.SharingViolation;
        Assert.Null(sut.Probe(Root + @"\denied")); Assert.Null(sut.Probe(Root + @"\busy"));
        Assert.Null(sut.Probe(@"relative\path")); Assert.Null(sut.Probe(Root + @"\..\x")); Assert.Null(sut.Probe(@"\\server\share\x"));
        fs.File(Root + @"\real\inside");
        fs.FinalPathOverride[Root + @"\real\inside"] = Root + @"\elsewhere\inside";               // resolved somewhere else without a provable link
        Assert.Null(sut.Probe(Root + @"\jn\inside"));
        fs.FailList = true;
        Assert.Null(sut.Probe(Root + @"\d"));                                                      // a directory whose listing failed: emptiness unknown
        var (sut2, fs2) = Make(); fs2.NullFinalPath = true; fs2.File(Root + @"\f");
        Assert.Null(sut2.Probe(Root + @"\f"));
    }

    // ---- AncestorReparsePoint ----
    [Fact]
    public void Ancestor_check_finds_a_link_anywhere_above_the_leaf_and_not_in_a_plain_tree()
    {
        var (sut, fs) = Make();
        fs.Tree(Root + @"\a\b"); fs.Tree(Root + @"\real"); fs.Link(Root + @"\lk", Root + @"\real"); fs.Dir(Root + @"\real\c");
        Assert.False(sut.AncestorReparsePoint(Root + @"\a\b\leaf"));
        Assert.True(sut.AncestorReparsePoint(Root + @"\lk\c\leaf"));
        Assert.True(sut.AncestorReparsePoint(Root + @"\lk\leaf"));
        Assert.False(sut.AncestorReparsePoint(Root + @"\missing\deeper\leaf"));                   // nothing there: no link above
        fs.OpenError[Root + @"\a"] = WinStatus.AccessDenied;
        Assert.Null(sut.AncestorReparsePoint(Root + @"\a\b\leaf"));
        Assert.Null(sut.AncestorReparsePoint(@"x:relative"));
    }

    // ---- CreateDirectoryExclusive ----
    [Fact]
    public void A_directory_is_created_exclusively_and_never_when_something_exists()
    {
        var (sut, fs) = Make();
        Assert.True(sut.CreateDirectoryExclusive(Root + @"\new"));
        Assert.True(fs.Nodes.ContainsKey(Root + @"\new"));
        Assert.False(sut.CreateDirectoryExclusive(Root + @"\new"));
        fs.File(Root + @"\afile");
        Assert.False(sut.CreateDirectoryExclusive(Root + @"\afile"));
        Assert.Equal(FakeWinFs.NodeKind.File, fs.Nodes[Root + @"\afile"].Kind);
    }

    [Fact]
    public void A_directory_is_not_created_below_a_link_or_a_missing_parent()
    {
        var (sut, fs) = Make();
        fs.Dir(Root + @"\target"); fs.Link(Root + @"\lk", Root + @"\target");
        Assert.False(sut.CreateDirectoryExclusive(Root + @"\lk\child"));
        Assert.False(fs.Nodes.ContainsKey(Root + @"\target\child"));
        Assert.False(sut.CreateDirectoryExclusive(Root + @"\nope\child"));
    }

    [Fact]
    public void A_directory_that_turns_out_to_be_somewhere_else_is_removed_again()
    {
        var (sut, fs) = Make();
        fs.AfterCreateDirectory = key => fs.FinalPathOverride[key] = Root + @"\other";            // the OS resolved the new directory elsewhere
        Assert.False(sut.CreateDirectoryExclusive(Root + @"\x"));
        Assert.False(fs.Nodes.ContainsKey(Root + @"\x"));
    }

    // ---- WriteFileExclusive ----
    [Fact]
    public void A_file_is_created_new_flushed_and_never_overwritten()
    {
        var (sut, fs) = Make();
        Assert.True(sut.WriteFileExclusive(Root + @"\a.bin", [1, 2, 3]));
        Assert.Equal(new byte[] { 1, 2, 3 }, fs.Nodes[Root + @"\a.bin"].Content); Assert.True(fs.Flushes >= 1);
        Assert.False(sut.WriteFileExclusive(Root + @"\a.bin", [9]));
        Assert.Equal(new byte[] { 1, 2, 3 }, fs.Nodes[Root + @"\a.bin"].Content);
    }

    [Fact]
    public void A_file_is_not_created_below_a_link()
    {
        var (sut, fs) = Make();
        fs.Dir(Root + @"\target"); fs.Link(Root + @"\lk", Root + @"\target");
        Assert.False(sut.WriteFileExclusive(Root + @"\lk\f", [1]));
        Assert.False(fs.Nodes.ContainsKey(Root + @"\target\f"));
    }

    [Fact]
    public void A_file_that_could_not_be_written_or_flushed_or_sits_at_another_location_is_removed_again()
    {
        var (sut, fs) = Make();
        fs.FailWrite = true; Assert.False(sut.WriteFileExclusive(Root + @"\w", [1])); Assert.False(fs.Nodes.ContainsKey(Root + @"\w")); fs.FailWrite = false;
        fs.FailFlush = true; Assert.False(sut.WriteFileExclusive(Root + @"\fl", [1])); Assert.False(fs.Nodes.ContainsKey(Root + @"\fl")); fs.FailFlush = false;
        fs.NullFinalPath = true; Assert.False(sut.WriteFileExclusive(Root + @"\np", [1])); Assert.False(fs.Nodes.ContainsKey(Root + @"\np"));
    }

    // ---- OverwriteFile ----
    [Fact]
    public void Overwrite_replaces_a_plain_file_completely_including_a_shorter_content()
    {
        var (sut, fs) = Make();
        fs.File(Root + @"\p.dll", "long-original-content");
        Assert.True(sut.OverwriteFile(Root + @"\p.dll", System.Text.Encoding.UTF8.GetBytes("short")));
        Assert.Equal("short", fs.Text(Root + @"\p.dll")); Assert.True(fs.Flushes >= 1);
        Assert.True(sut.OverwriteFile(Root + @"\p.dll", System.Text.Encoding.UTF8.GetBytes("a-much-longer-new-content")));
        Assert.Equal("a-much-longer-new-content", fs.Text(Root + @"\p.dll"));
    }

    [Fact]
    public void Overwrite_refuses_a_link_a_directory_a_missing_file_and_a_path_below_a_link()
    {
        var (sut, fs) = Make();
        fs.File(Root + @"\victim", "keep"); fs.Link(Root + @"\fl", Root + @"\victim", dirLink: false); fs.Dir(Root + @"\d");
        fs.Dir(Root + @"\t"); fs.File(Root + @"\t\x", "keep"); fs.Link(Root + @"\lk", Root + @"\t");
        Assert.False(sut.OverwriteFile(Root + @"\fl", [1]));
        Assert.False(sut.OverwriteFile(Root + @"\d", [1]));
        Assert.False(sut.OverwriteFile(Root + @"\none", [1]));
        fs.FinalPathOverride[Root + @"\t\x"] = Root + @"\t\x";
        Assert.False(sut.OverwriteFile(Root + @"\lk\x", [1]));
        Assert.Equal("keep", fs.Text(Root + @"\victim")); Assert.Equal("keep", fs.Text(Root + @"\t\x"));
    }

    [Fact]
    public void Overwrite_is_one_atomic_rename_of_a_flushed_temporary_file_from_the_same_directory()
    {
        var (sut, fs) = Make();
        fs.File(Root + @"\p.dll", "old");
        var flushesBefore = fs.Flushes;
        Assert.True(sut.OverwriteFile(Root + @"\p.dll", System.Text.Encoding.UTF8.GetBytes("new")));
        var (from, to) = Assert.Single(fs.Renames);
        Assert.Equal(Root + @"\p.dll", to); Assert.StartsWith(Root + @"\.hasm-new-", from); Assert.False(fs.Has(from));
        Assert.True(fs.Flushes > flushesBefore);
        Assert.Equal("new", fs.Text(Root + @"\p.dll")); Assert.Empty(fs.Nodes.Keys.Where(k => k.Contains(".hasm-new-")));
        Assert.Equal(0, fs.OpenHandles);
    }

    [Fact]
    public void A_content_is_flushed_before_it_becomes_visible_under_the_target_name()
    {
        var (sut, fs) = Make();
        fs.File(Root + @"\p", "old");
        var flushedAtRename = -1; var before = 0;
        fs.BeforeRename = _ => { flushedAtRename = fs.Flushes - before; Assert.Equal("old", fs.Text(Root + @"\p")); };      // at the moment of the rename the target still holds the old content
        before = fs.Flushes;
        Assert.True(sut.OverwriteFile(Root + @"\p", [1]));
        Assert.True(flushedAtRename >= 1);
    }

    [Fact]
    public void A_failure_at_any_step_leaves_the_target_untouched_and_no_temporary_file_behind()
    {
        var (sut, fs) = Make();
        fs.File(Root + @"\p", "old");
        fs.FailWrite = true; Assert.False(sut.OverwriteFile(Root + @"\p", [1])); fs.FailWrite = false;
        fs.FailFlush = true; Assert.False(sut.OverwriteFile(Root + @"\p", [1])); fs.FailFlush = false;
        fs.FailRename = true; Assert.False(sut.OverwriteFile(Root + @"\p", [1])); fs.FailRename = false;
        fs.NullFinalPath = true; Assert.False(sut.OverwriteFile(Root + @"\p", [1])); fs.NullFinalPath = false;
        Assert.Equal("old", fs.Text(Root + @"\p")); Assert.Empty(fs.Nodes.Keys.Where(k => k.Contains(".hasm-new-"))); Assert.Equal(0, fs.OpenHandles);
    }

    [Fact]
    public void A_target_that_becomes_a_directory_or_link_before_the_rename_is_never_written_through()
    {
        var (sut, fs) = Make();
        fs.File(Root + @"\p", "old"); fs.Dir(Root + @"ictimdir"); fs.File(Root + @"ictim", "keep");
        fs.BeforeRename = _ => { fs.Nodes.Remove(Root + @"\p"); fs.Dir(Root + @"\p"); };                      // swapped for a directory after the check
        Assert.False(sut.OverwriteFile(Root + @"\p", [1]));
        Assert.Equal(FakeWinFs.NodeKind.Dir, fs.Nodes[Root + @"\p"].Kind); Assert.Empty(fs.Nodes.Keys.Where(k => k.Contains(".hasm-new-")));
        fs.Nodes.Remove(Root + @"\p"); fs.File(Root + @"\p", "old");
        fs.BeforeRename = _ => { fs.Nodes.Remove(Root + @"\p"); fs.Link(Root + @"\p", Root + @"ictim", dirLink: false); };   // swapped for a link after the check
        Assert.True(sut.OverwriteFile(Root + @"\p", [9]));                                                    // the link NAME is replaced by the new file ...
        Assert.Equal(FakeWinFs.NodeKind.File, fs.Nodes[Root + @"\p"].Kind); Assert.Equal("keep", fs.Text(Root + @"ictim"));   // ... and the link target is untouched
    }

    [Fact]
    public void Overwrite_does_not_replace_an_existing_temporary_name_and_a_missing_target_is_not_created()
    {
        var (sut, fs) = Make();
        Assert.False(sut.OverwriteFile(Root + @"bsent", [1])); Assert.False(fs.Has(Root + @"bsent")); Assert.Empty(fs.Renames);
        fs.File(Root + @"\p", "old");
        fs.BeforeOpen = (path, mode) => { if (mode == WinOpenMode.CreateNew && path.Contains(".hasm-new-")) fs.File(path, "squatter"); };
        Assert.False(sut.OverwriteFile(Root + @"\p", [1]));
        Assert.Equal("old", fs.Text(Root + @"\p")); Assert.Equal("squatter", fs.Text(fs.Nodes.Keys.Single(k => k.Contains(".hasm-new-"))));    // someone else's file is neither used nor deleted
    }

    [Fact]
    public void The_ancestor_check_alone_refuses_an_overwrite_below_a_link_even_when_the_leaf_reports_the_requested_location()
    {
        var (sut, fs) = Make();
        fs.Dir(Root + @"\t"); fs.File(Root + @"\t\x", "keep"); fs.Link(Root + @"\lk", Root + @"\t");
        fs.FinalPathOverride[Root + @"\t\x"] = Root + @"\lk\x";                                    // every per-handle location check would pass: only the top-down ancestor check can refuse
        Assert.False(sut.OverwriteFile(Root + @"\lk\x", [1]));
        Assert.Equal("keep", fs.Text(Root + @"\t\x")); Assert.Empty(fs.Renames);
        Assert.Empty(fs.Deleted);                                                                  // nothing was even created and removed again: the refusal came before any temporary file
    }

    private static string Sha(string text) => Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)));

    [Fact]
    public void Hash_checked_removal_deletes_only_a_plain_file_with_exactly_that_content_through_one_handle()
    {
        var (sut, fs) = Make();
        fs.File(Root + @"\f", "ours"); fs.File(Root + @"\g", "theirs");
        Assert.False(sut.RemoveFileIfSha256(Root + @"\g", Sha("ours"))); Assert.True(fs.Has(Root + @"\g"));
        Assert.False(sut.RemoveFileIfSha256(Root + @"\f", Sha("ours").ToUpperInvariant())); Assert.True(fs.Has(Root + @"\f"));
        Assert.False(sut.RemoveFileIfSha256(Root + @"\f", "short"));
        var opensBefore = fs.TotalOpens;
        Assert.True(sut.RemoveFileIfSha256(Root + @"\f", Sha("ours"))); Assert.False(fs.Has(Root + @"\f"));
        Assert.Equal(1, fs.TotalOpens - opensBefore - AncestorOpens(Root + @"\f"));                // hash and delete on ONE open of the file itself
        Assert.Equal(0, fs.OpenHandles);
    }

    private static int AncestorOpens(string path) => path.Count(c => c == '\\') - 1;              // one probe open per ancestor below the drive root

    [Fact]
    public void Hash_checked_removal_refuses_a_link_a_folder_a_missing_file_a_path_below_a_link_and_a_failing_delete()
    {
        var (sut, fs) = Make();
        fs.File(Root + @"\t", "same"); fs.Link(Root + @"\fl", Root + @"\t", dirLink: false); fs.Dir(Root + @"\d");
        fs.Dir(Root + @"\td"); fs.File(Root + @"\td\x", "same"); fs.Link(Root + @"\lk", Root + @"\td");
        Assert.False(sut.RemoveFileIfSha256(Root + @"\fl", Sha("same")));
        Assert.False(sut.RemoveFileIfSha256(Root + @"\d", Sha("same")));
        Assert.False(sut.RemoveFileIfSha256(Root + @"\none", Sha("same")));
        Assert.False(sut.RemoveFileIfSha256(Root + @"\lk\x", Sha("same")));
        fs.FailMarkDelete = true; Assert.False(sut.RemoveFileIfSha256(Root + @"\t", Sha("same"))); fs.FailMarkDelete = false;
        Assert.True(fs.Has(Root + @"\t")); Assert.True(fs.Has(Root + @"\td\x"));
        fs.NullFinalPath = true; Assert.False(sut.RemoveFileIfSha256(Root + @"\t", Sha("same")));
    }

    [Fact]
    public void Hash_checked_removal_refuses_a_link_or_folder_whose_own_bytes_match_and_a_file_at_another_location()
    {
        var (sut, fs) = Make();
        fs.File(Root + @"\t", "same"); fs.Link(Root + @"\fl", Root + @"\t", dirLink: false); fs.Nodes[Root + @"\fl"].Content = System.Text.Encoding.UTF8.GetBytes("same");   // the link's OWN bytes equal the expected content
        fs.Dir(Root + @"\d"); fs.Nodes[Root + @"\d"].Content = System.Text.Encoding.UTF8.GetBytes("same");
        fs.File(Root + @"\moved", "same"); fs.FinalPathOverride[Root + @"\moved"] = Root + @"\elsewhere";                                                                             // plain file, matching bytes, but the OS says it lives elsewhere
        Assert.False(sut.RemoveFileIfSha256(Root + @"\fl", Sha("same"))); Assert.True(fs.Has(Root + @"\fl"));
        Assert.False(sut.RemoveFileIfSha256(Root + @"\d", Sha("same"))); Assert.True(fs.Has(Root + @"\d"));
        Assert.False(sut.RemoveFileIfSha256(Root + @"\moved", Sha("same"))); Assert.True(fs.Has(Root + @"\moved"));
        Assert.Empty(fs.Deleted);
    }

    [Fact]
    public void Hash_checked_removal_opens_with_read_sharing_only_and_refuses_when_a_writer_is_open()
    {
        var (sut, fs) = Make();
        fs.File(Root + @"\f", "ours");
        var (_, writer) = fs.Open(Root + @"\f", WinAccess.Write, WinOpenMode.OpenExistingNoFollow);
        Assert.NotNull(writer);
        Assert.False(sut.RemoveFileIfSha256(Root + @"\f", Sha("ours"))); Assert.True(fs.Has(Root + @"\f")); Assert.Empty(fs.Deleted);        // a clear refusal, nothing deleted
        writer!.Dispose();
        Assert.True(sut.RemoveFileIfSha256(Root + @"\f", Sha("ours")));                                                                      // the same call succeeds once the writer is gone
    }

    // ---- Remove ----
    [Fact]
    public void Remove_deletes_a_plain_file_and_an_empty_directory_and_reports_false_for_anything_else()
    {
        var (sut, fs) = Make();
        fs.File(Root + @"\f"); fs.Dir(Root + @"\e"); fs.Dir(Root + @"\ne"); fs.File(Root + @"\ne\x");
        Assert.True(sut.RemoveFile(Root + @"\f")); Assert.False(fs.Has(Root + @"\f"));
        Assert.True(sut.RemoveEmptyDirectory(Root + @"\e")); Assert.False(fs.Has(Root + @"\e"));
        Assert.False(sut.RemoveEmptyDirectory(Root + @"\ne")); Assert.True(fs.Has(Root + @"\ne"));
        Assert.False(sut.RemoveFile(Root + @"\gone"));
        Assert.False(sut.RemoveFile(Root + @"\ne"));                                              // a directory is not a file
        fs.File(Root + @"\g"); Assert.False(sut.RemoveEmptyDirectory(Root + @"\g")); Assert.True(fs.Has(Root + @"\g"));
    }

    [Fact]
    public void Remove_of_a_link_removes_the_link_itself_and_never_its_target()
    {
        var (sut, fs) = Make();
        fs.Dir(Root + @"\t"); fs.File(Root + @"\t\keep", "precious"); fs.Link(Root + @"\lk", Root + @"\t");
        fs.File(Root + @"\ft", "precious"); fs.Link(Root + @"\fl", Root + @"\ft", dirLink: false);
        Assert.True(sut.RemoveEmptyDirectory(Root + @"\lk")); Assert.False(fs.Has(Root + @"\lk"));
        Assert.True(sut.RemoveFile(Root + @"\fl")); Assert.False(fs.Has(Root + @"\fl"));
        Assert.Equal("precious", fs.Text(Root + @"\t\keep")); Assert.Equal("precious", fs.Text(Root + @"\ft"));
    }

    [Fact]
    public void Remove_refuses_a_path_below_a_link()
    {
        var (sut, fs) = Make();
        fs.Dir(Root + @"\t"); fs.File(Root + @"\t\x", "keep"); fs.Link(Root + @"\lk", Root + @"\t");
        Assert.False(sut.RemoveFile(Root + @"\lk\x"));
        Assert.Equal("keep", fs.Text(Root + @"\t\x"));
    }

    // ---- reads ----
    [Fact]
    public void Reads_are_size_capped_plain_file_only_and_location_checked()
    {
        var (sut, fs) = Make();
        fs.File(Root + @"\f", "0123456789"); fs.Link(Root + @"\fl", Root + @"\f", dirLink: false); fs.Dir(Root + @"\d");
        Assert.Equal(System.Text.Encoding.UTF8.GetBytes("0123456789"), sut.ReadAllBytes(Root + @"\f", 10));
        Assert.Null(sut.ReadAllBytes(Root + @"\f", 9));                                           // larger than the cap: null, never truncated
        Assert.Null(sut.ReadAllBytes(Root + @"\fl", 100)); Assert.Null(sut.ReadAllBytes(Root + @"\d", 100)); Assert.Null(sut.ReadAllBytes(Root + @"\none", 100)); Assert.Null(sut.ReadAllBytes(Root + @"\f", -1));
        Assert.Equal(System.Text.Encoding.UTF8.GetBytes("0123456789"), sut.ReadFile(Root + @"\f", 9));      // the probe reads at most max+1 bytes: exactly max+1 here
        Assert.Null(sut.ReadFile(Root + @"\f", 8));
        Assert.Null(sut.ReadFile(Root + @"\f", int.MaxValue));
        fs.NullFinalPath = true; Assert.Null(sut.ReadAllBytes(Root + @"\f", 100));
    }

    // ---- IExistingAreaProbe ----
    [Fact]
    public void DirectoryExists_never_reports_a_reparse_point_as_a_directory()
    {
        var (sut, fs) = Make();
        fs.Dir(Root + @"\d"); fs.File(Root + @"\f"); fs.Link(Root + @"\lk", Root + @"\d");
        Assert.True(sut.DirectoryExists(Root + @"\d"));
        Assert.False(sut.DirectoryExists(Root + @"\none")); Assert.False(sut.DirectoryExists(Root + @"\f"));
        Assert.Null(sut.DirectoryExists(Root + @"\lk"));
        fs.OpenError[Root + @"\denied"] = WinStatus.AccessDenied; Assert.Null(sut.DirectoryExists(Root + @"\denied"));
    }

    [Fact]
    public void ListEntries_lists_kinds_without_following_links_and_is_null_when_unreadable()
    {
        var (sut, fs) = Make();
        fs.Dir(Root + @"\d"); fs.File(Root + @"\d\f"); fs.Dir(Root + @"\d\sub"); fs.Link(Root + @"\d\lk", Root + @"\sub-target"); fs.Dir(Root + @"\lkdir"); fs.Link(Root + @"\jn", Root + @"\lkdir");
        var l = sut.ListEntries(Root + @"\d")!;
        Assert.Equal(3, l.Count);
        Assert.Contains(new DirEntry("f", false, false), l); Assert.Contains(new DirEntry("sub", true, false), l); Assert.Contains(new DirEntry("lk", true, true), l);
        Assert.Null(sut.ListEntries(Root + @"\jn"));                                              // a link is not listed (it is not "a directory exists")
        Assert.Null(sut.ListEntries(Root + @"\nope")); Assert.Null(sut.ListEntries(Root + @"\d\f"));
        fs.FailList = true; Assert.Null(sut.ListEntries(Root + @"\d"));
    }

    [Fact]
    public void The_port_implements_the_whole_contract_including_the_area_probe_so_the_existing_gate_classes_read_through_it()
    {
        var (sut, fs) = Make();
        Assert.IsAssignableFrom<IExistingAreaProbe>(sut);
        var layout = InstallLayout.Resolve(InstallerLayoutTests.Default()).Layout!;
        fs.Tree(layout.DataRoot); fs.Dir(layout.DataDir);
        var snap = ExistingAreaClassifier.Snapshot(layout.DataDir, sut);
        Assert.True(snap.Exists); Assert.Empty(snap.Entries!);
    }
}
