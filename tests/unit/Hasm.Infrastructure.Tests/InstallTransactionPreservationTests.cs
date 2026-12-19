using Hasm.Infrastructure.Installer;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// Q-L20: preservation guarantees ported from the LW-M12 UninstallPreservationTests onto the ONE uninstall implementation (UninstallPlanner/UninstallRunner over IUninstallOps) and the install transaction: a property test over random path facts, and
/// source scans proving that no data-removal path, no key material, no direct file-system call and no wiring exists in the pure installer code.
/// </summary>
public sealed class InstallTransactionPreservationTests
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

    private static string RandomPreservedPath(Random rng)
    {
        var areas = new[] { Layout.DataRoot, Layout.ConfigDir, Layout.SecretsDir, Layout.DataDir, Layout.LogsDir };
        var depth = rng.Next(0, 4);
        var path = areas[rng.Next(areas.Length)] + string.Concat(Enumerable.Range(0, depth).Select(_ => "\\" + new string(Enumerable.Range(0, rng.Next(1, 8)).Select(_ => (char)('a' + rng.Next(26))).ToArray())));
        return rng.Next(4) == 0 ? path.ToUpperInvariant() : path;
    }

    [Fact]
    public void No_preserved_path_is_ever_a_removal_target_for_an_uninstall_over_random_facts()
    {
        var rng = new Random(20261214);
        bool? Tri() => rng.Next(3) switch { 0 => null, 1 => true, _ => false };
        for (var i = 0; i < 20000; i++)
        {
            var path = RandomPreservedPath(rng);
            var facts = new PathFacts(Tri(), Tri(), rng.Next(2) == 0, rng.Next(2) == 0, Tri(), rng.Next(2) == 0);
            foreach (var action in new[] { PathAction.Remove, PathAction.Overwrite, PathAction.Create })
            {
                var d = PreservationRules.Decide(Layout, InstallOperation.Uninstall, action, path, facts);
                Assert.False(d.Allowed, $"{action} {path} was allowed ({d.Code})");
            }
        }
        // control: the program tree IS removable by an uninstall with plain facts, so the property is not vacuous
        var allowed = 0;
        for (var i = 0; i < 100; i++)
            if (PreservationRules.Decide(Layout, InstallOperation.Uninstall, PathAction.Remove, Layout.ProgramRoot + "\\lib" + i + "\\x.dll", new PathFacts(false, false, false, false, false)).Allowed) allowed++;
        Assert.Equal(100, allowed);
    }

    [Fact]
    public void The_planner_refuses_any_plan_that_contains_a_preserved_path_and_the_runner_never_acts_on_one()
    {
        var rng = new Random(20261215);
        for (var i = 0; i < 2000; i++)
        {
            var preserved = RandomPreservedPath(rng);
            var entries = new List<ProgramEntry> { new(Layout.ProgramRoot + "\\Hasm.Api.exe", false, false, false), new(preserved, rng.Next(2) == 0, false, false) };
            var plan = UninstallPlanner.Build(Layout, entries, serviceRegistered: false);
            Assert.False(plan.Ok, preserved);
            Assert.StartsWith("uninstall_refused_", plan.Code);
        }
    }

    [Fact]
    public void The_installer_sources_contain_no_data_removal_path_no_key_material_and_no_direct_file_system_call()
    {
        var forbidden = new[] { "Directory.Delete", "File.Delete", "RemoveTree", "RemoveData", "PurgeData", "WipeData", "DeleteData", "RemoveAll", "RandomNumberGenerator", "Aes.", "RSA.", "GenerateKey", "ECDsa", "System.Diagnostics.Process", "HttpClient", "Socket" };
        // the pure code and the transaction (the OS adapters under Installer/Windows legitimately call the OS and are excluded)
        var sources = Sources("src/backend/Hasm.Infrastructure/Installer/Transaction").ToList();
        sources.Add((UninstallFile(), File.ReadAllText(UninstallFile())));
        Assert.True(sources.Count >= 3);
        foreach (var (name, text) in sources)
            foreach (var f in forbidden) Assert.False(text.Contains(f, StringComparison.Ordinal), $"{Path.GetFileName(name)} contains {f}");
        // the planner names the preserved areas only to REPORT them (the Preserved list); no removal action is ever built from them (the property tests above)
        var uninstall = File.ReadAllText(UninstallFile());
        Assert.DoesNotContain("PathAction.Overwrite", uninstall); Assert.DoesNotContain("PathAction.Create", uninstall);
    }

    private static string UninstallFile() => Path.Combine(Root(), "src", "backend", "Hasm.Infrastructure", "Installer", "UninstallPlanner.cs");

    [Fact]
    public void Nothing_is_wired_registered_or_started()
    {
        foreach (var (name, text) in Sources("src/backend/Hasm.Api", "src/backend/Hasm.Admin"))
            Assert.False(text.Contains("InstallTransaction") || text.Contains("Installer.Transaction") || text.Contains("UninstallRunner") || text.Contains("InstallConfigurator"), Path.GetFileName(name));
    }
}
