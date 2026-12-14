using Hasm.Infrastructure.Installer;
using Hasm.Infrastructure.Installer.Uninstall;

namespace Hasm.Infrastructure.Tests;

/// <summary>Preservation guarantees of the uninstall (LW-M12 M-D P2): a property test over random path facts, and source scans proving that no data-removal path, no key material and no wiring exist.</summary>
public sealed class UninstallPreservationTests
{
    private static readonly InstallLayout Layout = InstallLayout.Resolve(InstallerLayoutTests.Default()).Layout!;

    private static string Root()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !Directory.Exists(Path.Combine(d.FullName, "src", "backend"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("repository root not found");
    }

    private static IEnumerable<(string Name, string Text)> Sources(params string[] folders) =>
        folders.SelectMany(f => Directory.EnumerateFiles(Path.Combine(Root(), f), "*.cs", SearchOption.AllDirectories)).Select(p => (p, File.ReadAllText(p)));

    [Fact]
    public void No_preserved_path_is_ever_a_removal_target_for_an_uninstall_over_random_facts()
    {
        var rng = new Random(20261214);
        var areas = new[] { Layout.DataRoot, Layout.ConfigDir, Layout.SecretsDir, Layout.DataDir, Layout.LogsDir };
        bool? Tri() => rng.Next(3) switch { 0 => null, 1 => true, _ => false };
        var allowedOnProgram = 0;
        for (var i = 0; i < 20000; i++)
        {
            var depth = rng.Next(0, 4);
            var path = areas[rng.Next(areas.Length)] + string.Concat(Enumerable.Range(0, depth).Select(_ => "\\" + new string(Enumerable.Range(0, rng.Next(1, 8)).Select(_ => (char)('a' + rng.Next(26))).ToArray())));
            if (rng.Next(4) == 0) path = path.ToUpperInvariant();
            var facts = new PathFacts(Tri(), Tri(), rng.Next(2) == 0, rng.Next(2) == 0, Tri(), rng.Next(2) == 0);
            foreach (var action in new[] { PathAction.Remove, PathAction.Overwrite, PathAction.Create })
            {
                var d = PreservationRules.Decide(Layout, InstallOperation.Uninstall, action, path, facts);
                Assert.False(d.Allowed, $"{action} {path} was allowed ({d.Code})");
            }
        }
        // control: the program tree IS removable by an uninstall with plain facts, so the property is not vacuous
        for (var i = 0; i < 100; i++)
        {
            var p = Layout.ProgramRoot + "\\lib" + i + "\\x.dll";
            if (PreservationRules.Decide(Layout, InstallOperation.Uninstall, PathAction.Remove, p, new PathFacts(false, false, false, false, false)).Allowed) allowedOnProgram++;
        }
        Assert.Equal(100, allowedOnProgram);
    }

    [Fact]
    public void An_uninstall_request_has_no_member_that_could_authorise_data_removal()
    {
        var props = typeof(UninstallRequest).GetProperties().Select(p => p.Name).ToList();
        Assert.Equal(["Layout"], props);
        Assert.Equal(["Layout"], typeof(UninstallRequest).GetConstructors().Single().GetParameters().Select(p => p.Name!).ToArray());
    }

    [Fact]
    public void The_execution_sources_contain_no_data_removal_path_no_key_material_and_no_direct_file_system_call()
    {
        var forbidden = new[] { "Directory.Delete", "File.Delete", "RemoveTree", "RemoveData", "PurgeData", "WipeData", "DeleteData", "RemoveAll", "RandomNumberGenerator", "Aes.", "RSA.", "GenerateKey", "ECDsa", "System.Diagnostics.Process", "HttpClient", "Socket" };
        var sources = Sources("src/backend/Hasm.Infrastructure/Installer/Execution", "src/backend/Hasm.Infrastructure/Installer/Uninstall").ToList();
        Assert.True(sources.Count >= 3);
        foreach (var (name, text) in sources)
            foreach (var f in forbidden) Assert.False(text.Contains(f, StringComparison.Ordinal), $"{Path.GetFileName(name)} contains {f}");
        // the uninstall removes only what its own plan listed from the program tree
        var uninstall = sources.Single(s => s.Name.EndsWith("UninstallExecutor.cs")).Text;
        Assert.DoesNotContain("LayoutArea.Data", uninstall); Assert.DoesNotContain("LayoutArea.Secrets", uninstall); Assert.DoesNotContain("LayoutArea.Config", uninstall); Assert.DoesNotContain("LayoutArea.Logs", uninstall);
        Assert.DoesNotContain("DataRoot", uninstall); Assert.DoesNotContain("SecretsDir", uninstall); Assert.DoesNotContain("ConfigDir", uninstall); Assert.DoesNotContain("DataDir", uninstall); Assert.DoesNotContain("LogsDir", uninstall);
    }

    [Fact]
    public void Nothing_is_wired_registered_or_started()
    {
        foreach (var (name, text) in Sources("src/backend/Hasm.Api", "src/backend/Hasm.Admin"))
        {
            Assert.False(text.Contains("InstallExecutor") || text.Contains("UninstallExecutor") || text.Contains("Installer.Execution") || text.Contains("Installer.Uninstall"), Path.GetFileName(name));
        }
    }
}
