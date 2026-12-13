using Hasm.Infrastructure.Updates;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 4.4 check 7 (D-173): the free space is measured on the volume that actually holds the install directory (M-1 of the batch 9 review), fail closed, read-only.</summary>
public sealed class UpdateInstallVolumeTests : IDisposable
{
    private readonly string temp = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "hasm-ivol-" + Guid.NewGuid().ToString("N"))).FullName;
    public void Dispose() { try { Directory.Delete(temp, true); } catch (Exception) { } }

    private static readonly char S = Path.DirectorySeparatorChar;

    [Fact]
    public void The_longest_matching_mount_prefix_wins()
    {
        string[] roots = [S.ToString(), S + "mnt", S + "mnt" + S + "data", S + "mnt" + S + "data" + S + "deep"];
        Assert.Equal(S + "mnt" + S + "data", UpdateLivePreflightReader.SelectMountRoot(S + "mnt" + S + "data" + S + "hasm", roots, StringComparison.Ordinal));
        Assert.Equal(S + "mnt" + S + "data" + S + "deep", UpdateLivePreflightReader.SelectMountRoot(S + "mnt" + S + "data" + S + "deep", roots, StringComparison.Ordinal));
        Assert.Equal(S.ToString(), UpdateLivePreflightReader.SelectMountRoot(S + "opt" + S + "hasm", roots, StringComparison.Ordinal));
    }

    [Fact]
    public void A_prefix_must_end_on_a_path_component_boundary()
    {
        string[] roots = [S.ToString(), S + "mnt" + S + "data"];
        Assert.Equal(S.ToString(), UpdateLivePreflightReader.SelectMountRoot(S + "mnt" + S + "data2" + S + "x", roots, StringComparison.Ordinal));
    }

    [Fact]
    public void No_matching_root_is_null()
    {
        Assert.Null(UpdateLivePreflightReader.SelectMountRoot(S + "opt", [S + "mnt"], StringComparison.Ordinal));
        Assert.Null(UpdateLivePreflightReader.SelectMountRoot(S + "opt", [], StringComparison.Ordinal));
        Assert.Null(UpdateLivePreflightReader.SelectMountRoot(S + "opt", [""], StringComparison.Ordinal));
    }

    [Fact]
    public void A_missing_install_dir_resolves_to_its_deepest_existing_ancestor()
    {
        var real = UpdateLivePreflightReader.ResolveRealExistingPath(Path.Combine(temp, "not", "yet", "there"));
        Assert.Equal(Path.GetFullPath(temp).TrimEnd(S), real!.TrimEnd(S), ignoreCase: OperatingSystem.IsWindows());
    }

    [Fact]
    public void An_existing_directory_resolves_to_itself()
    {
        var sub = Directory.CreateDirectory(Path.Combine(temp, "a")).FullName;
        Assert.Equal(sub, UpdateLivePreflightReader.ResolveRealExistingPath(sub), ignoreCase: OperatingSystem.IsWindows());
    }

    [Fact]
    public void A_symbolic_link_is_resolved_to_the_directory_that_holds_the_data()
    {
        if (!OperatingSystem.IsLinux()) return; // creating symlinks needs a privilege on Windows; exercised on Linux (CI and WSL) only
        var target = Directory.CreateDirectory(Path.Combine(temp, "target")).FullName;
        var link = Path.Combine(temp, "link");
        Directory.CreateSymbolicLink(link, target);
        Assert.Equal(target, UpdateLivePreflightReader.ResolveRealExistingPath(Path.Combine(link, "sub")));
    }

    [Fact]
    public void Free_bytes_of_an_existing_directory_and_of_a_not_yet_created_child_come_from_the_same_volume()
    {
        var existing = UpdateLivePreflightReader.FreeBytes(temp);
        var child = UpdateLivePreflightReader.FreeBytes(Path.Combine(temp, "new", "install"));
        Assert.NotNull(existing);
        Assert.NotNull(child);
        Assert.True(existing > 0 && child > 0);
        Assert.True(Math.Abs(existing.Value - child.Value) < 1L << 30, "same volume: the two readings differ only by concurrent activity");
    }

    [Fact]
    public void A_relative_path_is_refused()
    {
        Assert.Null(UpdateLivePreflightReader.FreeBytes("relative" + S + "dir"));
        Assert.Null(UpdateLivePreflightReader.FreeBytes(""));
    }

    [Fact]
    public void FreeBytes_creates_nothing()
    {
        var missing = Path.Combine(temp, "must", "not", "appear");
        _ = UpdateLivePreflightReader.FreeBytes(missing);
        Assert.False(Directory.Exists(Path.Combine(temp, "must")));
    }
}
