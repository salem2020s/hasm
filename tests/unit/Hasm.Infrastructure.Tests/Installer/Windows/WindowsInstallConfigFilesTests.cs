using Hasm.Infrastructure.Installer;
using Hasm.Infrastructure.Installer.Windows;
using Xunit;

namespace Hasm.Infrastructure.Tests.Installer.Windows;

/// <summary>Q-L8: the config-file adapter over the fake OS seam (create-new race, junction at the leaf and at an ancestor, handle hygiene).</summary>
public sealed class WindowsInstallConfigFilesTests
{
    private const string Cfg = @"C:\HASM\config", File1 = @"C:\HASM\config\hasm.settings.json";
    private static readonly byte[] Bytes = [1, 2, 3, 4];

    private static (FakeWinFs Fs, WindowsInstallConfigFiles Sut) Make()
    {
        var fs = new FakeWinFs(); fs.Dir(@"C:\HASM"); fs.Dir(Cfg);
        return (fs, new WindowsInstallConfigFiles(fs));
    }

    [Fact]
    public void CreateNew_creates_the_file_once_and_never_overwrites_an_existing_one()
    {
        var (fs, sut) = Make();
        Assert.False(sut.Exists(File1));
        Assert.Equal(InstallCreateOutcome.Created, sut.CreateNew(File1, Bytes));
        Assert.True(sut.Exists(File1)); Assert.Equal(Bytes, fs.Nodes[File1].Content);
        Assert.Equal(InstallCreateOutcome.AlreadyExisted, sut.CreateNew(File1, [9, 9]));
        Assert.Equal(Bytes, fs.Nodes[File1].Content);
        Assert.Equal(0, fs.OpenHandles);
    }

    [Fact]
    public void Exists_is_false_when_the_parent_directory_is_missing()
    {
        // Review L2 (M7): PathNotFound (a missing parent) is a positive "not there", like NotFound.
        var (_, sut) = Make();
        Assert.False(sut.Exists(@"C:\HASM\missing\hasm.settings.json"));
        Assert.True(sut.Exists(@"C:\HASM\config"));
    }

    [Theory]
    [InlineData("elsewhere")]       // an ancestor resolved at another location without a reparse flag (M5)
    [InlineData("link")]            // an ancestor that is a junction (the post-create check alone would also catch it, after a create)
    [InlineData("file")]            // an ancestor that is not a directory (M9)
    public void CreateNew_refuses_an_unverifiable_ancestor_before_any_create_is_attempted(string kind)
    {
        // Review L1 (M5, M9): the ancestor pre-check alone must refuse; no CreateNew open is attempted below such an ancestor.
        var fs = new FakeWinFs(); fs.Dir(@"C:\HASM"); fs.Dir(@"D:\target");
        switch (kind)
        {
            case "elsewhere": fs.Dir(Cfg); fs.FinalPathOverride[Cfg] = @"D:\target"; break;
            case "link": fs.Link(Cfg, @"D:\target"); break;
            default: fs.File(Cfg); break;
        }
        var creates = 0;
        fs.BeforeOpen = (_, mode) => { if (mode == WinOpenMode.CreateNew) creates++; };
        var sut = new WindowsInstallConfigFiles(fs);
        var ex = Assert.Throws<IOException>(() => sut.CreateNew(File1, Bytes));
        Assert.Contains("parent directory", ex.Message);
        Assert.Equal(0, creates);
        Assert.False(fs.Has(@"D:\target\hasm.settings.json"));
        Assert.Equal(0, fs.OpenHandles);
    }

    [Fact]
    public void CreateNew_race_a_foreign_file_that_appears_after_the_existence_check_is_never_touched()
    {
        var (fs, sut) = Make();
        Assert.False(sut.Exists(File1));
        fs.File(File1, "foreign");          // appears between the check and the create
        Assert.Equal(InstallCreateOutcome.AlreadyExisted, sut.CreateNew(File1, Bytes));
        Assert.Equal("foreign", fs.Text(File1)); Assert.Empty(fs.Deleted); Assert.Equal(0, fs.OpenHandles);
    }

    [Fact]
    public void CreateNew_race_the_file_appears_during_the_create_itself_and_the_os_decides()
    {
        var (fs, sut) = Make();
        fs.BeforeOpen = (p, m) => { if (m == WinOpenMode.CreateNew) fs.File(File1, "foreign"); };
        Assert.Equal(InstallCreateOutcome.AlreadyExisted, sut.CreateNew(File1, Bytes));
        Assert.Equal("foreign", fs.Text(File1));
    }

    [Fact]
    public void CreateNew_at_a_leaf_that_is_a_link_reports_already_existed_and_leaves_the_target_alone()
    {
        var (fs, sut) = Make();
        fs.Dir(@"C:\elsewhere"); fs.File(@"C:\elsewhere\t.json", "target");
        fs.Link(File1, @"C:\elsewhere\t.json", dirLink: false);
        Assert.Equal(InstallCreateOutcome.AlreadyExisted, sut.CreateNew(File1, Bytes));
        Assert.Equal("target", fs.Text(@"C:\elsewhere\t.json")); Assert.True(sut.Exists(File1));
    }

    [Fact]
    public void CreateNew_below_an_ancestor_junction_throws_and_creates_nothing()
    {
        var (fs, sut) = Make();
        fs.Dir(@"C:\elsewhere"); fs.Nodes.Remove(Cfg); fs.Link(Cfg, @"C:\elsewhere");
        Assert.Throws<IOException>(() => sut.CreateNew(File1, Bytes));
        Assert.DoesNotContain(fs.Nodes.Keys, k => k.EndsWith("hasm.settings.json", StringComparison.OrdinalIgnoreCase)); Assert.Equal(0, fs.OpenHandles);
    }

    [Fact]
    public void CreateNew_when_an_ancestor_becomes_a_junction_after_the_pre_check_removes_what_it_created_there()
    {
        var (fs, sut) = Make();
        fs.Dir(@"C:\elsewhere");
        var opens = 0;
        // ancestors are probed first (C:\HASM, C:\HASM\config = 2 opens); the swap happens right before the create itself
        fs.BeforeOpen = (p, m) => { if (m == WinOpenMode.CreateNew && opens++ == 0) { fs.Nodes.Remove(Cfg); fs.Link(Cfg, @"C:\elsewhere"); } };
        Assert.Throws<IOException>(() => sut.CreateNew(File1, Bytes));
        Assert.False(fs.Has(@"C:\elsewhere\hasm.settings.json"));      // created through the link, then removed again by handle
        Assert.Equal(0, fs.OpenHandles);
    }

    [Fact]
    public void CreateNew_when_the_created_file_below_a_link_cannot_be_removed_still_throws_and_the_caller_sees_it_exists()
    {
        var (fs, sut) = Make();
        fs.Dir(@"C:\elsewhere");
        fs.BeforeOpen = (p, m) => { if (m == WinOpenMode.CreateNew) { fs.Nodes.Remove(Cfg); fs.Link(Cfg, @"C:\elsewhere"); fs.FailMarkDelete = true; } };
        Assert.Throws<IOException>(() => sut.CreateNew(File1, Bytes));
        Assert.True(sut.Exists(File1)); Assert.Equal(0, fs.OpenHandles);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void CreateNew_write_or_flush_failure_after_creation_is_the_positive_ownership_signal(bool failWrite, bool failFlush)
    {
        var (fs, sut) = Make(); fs.FailWrite = failWrite; fs.FailFlush = failFlush;
        Assert.Throws<InstallPartialCreateException>(() => sut.CreateNew(File1, Bytes));
        Assert.Equal(0, fs.OpenHandles);
    }

    [Theory]
    [InlineData(WinStatus.AccessDenied)]
    [InlineData(WinStatus.SharingViolation)]
    [InlineData(WinStatus.PathNotFound)]
    [InlineData(WinStatus.Other)]
    public void CreateNew_other_open_failures_are_plain_io_errors_not_partial_creates(WinStatus s)
    {
        var (fs, sut) = Make(); fs.OpenError[File1] = s;
        var ex = Assert.Throws<IOException>(() => sut.CreateNew(File1, Bytes));
        Assert.IsNotType<InstallPartialCreateException>(ex);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(@"relative\x")]
    [InlineData(@"\\server\share\x")]
    [InlineData(@"C:\HASM\..\x")]
    public void An_unacceptable_path_is_refused_by_every_member(string? path)
    {
        var (_, sut) = Make();
        Assert.Throws<IOException>(() => sut.CreateNew(path!, Bytes));
        Assert.Throws<IOException>(() => sut.Delete(path!));
        Assert.Null(sut.ReadAll(path!));
        Assert.True(sut.Exists(path!));            // never claimed free
    }

    [Fact]
    public void Exists_is_false_only_for_a_positive_not_found()
    {
        var (fs, sut) = Make();
        Assert.False(sut.Exists(File1));
        foreach (var s in new[] { WinStatus.AccessDenied, WinStatus.SharingViolation, WinStatus.Other, WinStatus.AlreadyExists })
        { fs.OpenError[File1] = s; Assert.True(sut.Exists(File1), s.ToString()); }
        fs.OpenError.Clear(); fs.Link(File1, @"C:\nowhere\x", dirLink: false);
        Assert.True(sut.Exists(File1));            // a dangling link exists
        Assert.Equal(0, fs.OpenHandles);
    }

    [Fact]
    public void ReadAll_returns_a_plain_files_bytes_and_null_for_everything_else()
    {
        var (fs, sut) = Make();
        fs.File(File1, "hello");
        Assert.Equal("hello"u8.ToArray(), sut.ReadAll(File1));
        Assert.Null(sut.ReadAll(@"C:\HASM\config\missing.json"));
        fs.Dir(@"C:\HASM\config\d"); Assert.Null(sut.ReadAll(@"C:\HASM\config\d"));
        fs.Dir(@"C:\elsewhere"); fs.File(@"C:\elsewhere\t", "secret"); fs.Link(@"C:\HASM\config\l", @"C:\elsewhere\t", dirLink: false);
        Assert.Null(sut.ReadAll(@"C:\HASM\config\l"));                       // a link is never read through
        fs.Nodes[File1].Content = new byte[WindowsInstallConfigFiles.MaxReadBytes + 1]; Assert.Null(sut.ReadAll(File1));
        fs.NullFinalPath = true; fs.Nodes[File1].Content = [1]; Assert.Null(sut.ReadAll(File1));      // location unknown
        Assert.Equal(0, fs.OpenHandles);
    }

    [Fact]
    public void ReadAll_below_an_ancestor_junction_is_null()
    {
        var (fs, sut) = Make();
        fs.Dir(@"C:\elsewhere"); fs.File(@"C:\elsewhere\hasm.settings.json", "secret"); fs.Nodes.Remove(Cfg); fs.Link(Cfg, @"C:\elsewhere");
        Assert.Null(sut.ReadAll(File1)); Assert.Equal(0, fs.OpenHandles);
    }

    [Fact]
    public void Delete_removes_a_plain_file_and_is_idempotent_when_nothing_is_there()
    {
        var (fs, sut) = Make();
        fs.File(File1); sut.Delete(File1); Assert.False(fs.Has(File1));
        sut.Delete(File1);                                                  // already gone: rollback is idempotent
        fs.Nodes.Remove(Cfg); sut.Delete(File1);                           // parent gone too
        Assert.Equal(0, fs.OpenHandles);
    }

    [Fact]
    public void Delete_of_a_link_removes_the_link_itself_and_never_its_target()
    {
        var (fs, sut) = Make();
        fs.Dir(@"C:\elsewhere"); fs.File(@"C:\elsewhere\t.json", "target");
        fs.Link(File1, @"C:\elsewhere\t.json", dirLink: false);
        sut.Delete(File1);
        Assert.False(fs.Has(File1)); Assert.Equal("target", fs.Text(@"C:\elsewhere\t.json"));
        fs.Link(@"C:\HASM\config\jd", @"C:\elsewhere");                     // a directory junction at the leaf
        sut.Delete(@"C:\HASM\config\jd");
        Assert.False(fs.Has(@"C:\HASM\config\jd")); Assert.True(fs.Has(@"C:\elsewhere")); Assert.True(fs.Has(@"C:\elsewhere\t.json"));
        Assert.Equal(0, fs.OpenHandles);
    }

    [Fact]
    public void Delete_refuses_a_directory_a_path_below_a_link_and_unknown_facts()
    {
        var (fs, sut) = Make();
        fs.Dir(@"C:\HASM\config\d"); Assert.Throws<IOException>(() => sut.Delete(@"C:\HASM\config\d")); Assert.True(fs.Has(@"C:\HASM\config\d"));
        fs.Dir(@"C:\elsewhere"); fs.File(@"C:\elsewhere\hasm.settings.json", "target"); fs.Nodes.Remove(@"C:\HASM\config\d"); fs.Nodes.Remove(Cfg); fs.Link(Cfg, @"C:\elsewhere");
        Assert.Throws<IOException>(() => sut.Delete(File1)); Assert.Equal("target", fs.Text(@"C:\elsewhere\hasm.settings.json"));
        fs.NullFinalPath = true; fs.Nodes.Remove(Cfg); fs.Dir(Cfg); fs.File(File1);
        Assert.Throws<IOException>(() => sut.Delete(File1)); Assert.True(fs.Has(File1));
        fs.NullFinalPath = false; fs.OpenError[File1] = WinStatus.SharingViolation;
        Assert.Throws<IOException>(() => sut.Delete(File1));
        fs.OpenError.Clear(); fs.FailMarkDelete = true; Assert.Throws<IOException>(() => sut.Delete(File1)); Assert.True(fs.Has(File1));
        Assert.Equal(0, fs.OpenHandles);
    }

    [Fact]
    public void The_settings_step_over_the_adapter_reports_a_lost_race_as_settings_exists_and_a_partial_write_is_rolled_back()
    {
        var layout = InstallLayout.Resolve(InstallerLayoutTests.Default()).Layout!;
        var req = new InstallSettingsRequest(["hasm.example.com"], "0.0.0.0", 7241, "hasm.example.com", false, "db.example.com", 5432, "hasm_system", "VerifyFull", null);
        IReadOnlyList<PreflightCheck> ok = [new("configuration", PreflightStatus.Pass, "configuration_valid"), new("reachability", PreflightStatus.Pass, "reachable"), new("server_version", PreflightStatus.Pass, "version_ok"), new("tls", PreflightStatus.Pass, "tls_ok"),
            new("admin_privileges", PreflightStatus.Pass, "admin_ok"), new("role_admin_privileges", PreflightStatus.Warn, "role_admin_not_configured"), new("system_database", PreflightStatus.Pass, "database_empty")];
        var path = layout.ConfigDir + "\\" + InstallerWritablePaths.SettingsFileName;

        var fs = new FakeWinFs(); fs.Tree(layout.ConfigDir);
        fs.BeforeOpen = (p, m) => { if (m == WinOpenMode.CreateNew) fs.File(path, "foreign"); };
        var res = InstallConfigurator.Apply(layout, req, ok, new WindowsInstallConfigFiles(fs));
        Assert.Equal("settings_exists", res.Code); Assert.Equal("foreign", fs.Text(path));

        var fs2 = new FakeWinFs(); fs2.Tree(layout.ConfigDir); fs2.FailWrite = true;
        var res2 = InstallConfigurator.Apply(layout, req, ok, new WindowsInstallConfigFiles(fs2));
        Assert.Equal("settings_write_failed", res2.Code); Assert.False(fs2.Has(path)); Assert.Equal(0, fs2.OpenHandles);
    }
}
