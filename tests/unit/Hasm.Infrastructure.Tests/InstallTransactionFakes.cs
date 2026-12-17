using System.Security.Cryptography;
using System.Text;
using Hasm.Infrastructure.Installer;
using Hasm.Infrastructure.Installer.Transaction;

namespace Hasm.Infrastructure.Tests;

/// <summary>Counts every MUTATING port operation and fails exactly the Nth one (returns false, changes nothing): table-driven fail injection after each step. Throw=true makes it throw instead.</summary>
public sealed class FaultPlan
{
    public int Count { get; private set; }
    public int? FailAt { get; set; }
    public bool Throw { get; set; }
    public List<string> Log { get; } = [];
    public Action<int, string>? Hook { get; set; }
    public void Reset() { Count = 0; Log.Clear(); }
    public bool Tick(string what)
    {
        Count++; Log.Add(what);
        Hook?.Invoke(Count, what);
        if (FailAt == Count) { if (Throw) throw new IOException("injected"); return false; }
        return true;
    }
}

public sealed class FakeFs(FaultPlan fault) : IInstallFileSystem
{
    public sealed class Node { public string Name = ""; public bool IsDir; public byte[] Bytes = []; public bool Reparse; }
    public Dictionary<string, Node> Nodes { get; } = new(StringComparer.OrdinalIgnoreCase);
    public bool UnknownFacts { get; set; }
    /// <summary>Test-only: the port does NOT repeat the link/ancestor safety checks, so a test can pin the transaction's own checks (the real port refuses these too: defense in depth).</summary>
    public bool PortSkipsSafetyChecks { get; set; }
    public List<string> Removed { get; } = [];

    private static string Parent(string p) => p[..p.LastIndexOf('\\')];
    private static string Leaf(string p) => p[(p.LastIndexOf('\\') + 1)..];

    public void Dir(string path, bool reparse = false) { Nodes[path] = new Node { Name = Leaf(path), IsDir = true, Reparse = reparse }; }
    public void File(string path, string text) { Nodes[path] = new Node { Name = Leaf(path), Bytes = Encoding.UTF8.GetBytes(text) }; }
    public void FileBytes(string path, byte[] bytes) { Nodes[path] = new Node { Name = Leaf(path), Bytes = bytes }; }
    public void DirWithParents(string path) { var parts = path.Split('\\'); for (var i = 2; i <= parts.Length; i++) { var p = string.Join('\\', parts.Take(i)); if (!Nodes.ContainsKey(p) && p.Length > 3) Dir(p); } }

    private IEnumerable<Node> Children(string path) => Nodes.Where(kv => kv.Key.Length > path.Length && kv.Key.StartsWith(path + "\\", StringComparison.OrdinalIgnoreCase) && kv.Key.IndexOf('\\', path.Length + 1) < 0).Select(kv => kv.Value);

    public FsFacts? Probe(string path)
    {
        if (UnknownFacts) return null;
        if (!Nodes.TryGetValue(path, out var n)) return new FsFacts(false, false, false, false);
        return new FsFacts(true, n.IsDir, n.Reparse, n.IsDir && !Children(path).Any());
    }
    public bool? AncestorReparsePoint(string path)
    {
        if (UnknownFacts) return null;
        for (var p = Parent(path); p.Length > 3; p = Parent(p)) if (Nodes.TryGetValue(p, out var n) && n.Reparse) return true;
        return false;
    }
    public bool CreateDirectoryExclusive(string path) { if (!fault.Tick("mkdir " + path)) return false; if (Nodes.ContainsKey(path) || !Nodes.ContainsKey(Parent(path))) return false; Dir(path); return true; }
    public bool WriteFileExclusive(string path, byte[] content) { if (!fault.Tick("write " + path)) return false; if (Nodes.ContainsKey(path) || !Nodes.ContainsKey(Parent(path))) return false; FileBytes(path, content); return true; }
    public bool OverwriteFile(string path, byte[] content) { if (!fault.Tick("overwrite " + path)) return false; if (!Nodes.TryGetValue(path, out var n) || n.IsDir) return false; n.Bytes = content; return true; }
    public bool RemoveFile(string path) { if (!fault.Tick("rmfile " + path)) return false; if (!Nodes.TryGetValue(path, out var n) || n.IsDir) return false; Nodes.Remove(path); Removed.Add(path); return true; }
    public bool RemoveEmptyDirectory(string path) { if (!fault.Tick("rmdir " + path)) return false; if (!Nodes.TryGetValue(path, out var n) || !n.IsDir || Children(path).Any()) return false; Nodes.Remove(path); Removed.Add(path); return true; }
    public bool RemoveFileIfSha256(string path, string sha256Hex)
    {
        if (!fault.Tick("rmfile " + path)) return false;
        if (!Nodes.TryGetValue(path, out var n) || n.IsDir || (!PortSkipsSafetyChecks && (n.Reparse || AncestorReparsePoint(path) != false))) return false;
        if (Convert.ToHexStringLower(SHA256.HashData(n.Bytes)) != sha256Hex) return false;
        Nodes.Remove(path); Removed.Add(path); return true;
    }
    public byte[]? ReadAllBytes(string path, int maxBytes) => Nodes.TryGetValue(path, out var n) && !n.IsDir && n.Bytes.Length <= maxBytes ? n.Bytes : null;

    // IExistingAreaProbe
    public bool? DirectoryExists(string path) => UnknownFacts ? null : Nodes.TryGetValue(path, out var n) && n.IsDir;
    public IReadOnlyList<DirEntry>? ListEntries(string path) => UnknownFacts || !Nodes.TryGetValue(path, out var n) || !n.IsDir ? null : [.. Children(path).Select(c => new DirEntry(c.Name, c.IsDir, c.Reparse))];
    public byte[]? ReadFile(string path, int maxBytes) => Nodes.TryGetValue(path, out var n) && !n.IsDir ? n.Bytes.Take(maxBytes + 1).ToArray() : null;

    public string Snapshot() => string.Join("\n", Nodes.OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase).Select(kv => $"{kv.Key}|{(kv.Value.IsDir ? "D" : "F")}|{(kv.Value.Reparse ? "R" : "-")}|{Convert.ToHexString(SHA256.HashData(kv.Value.Bytes))}"));
}

public sealed class FakeAcls(FaultPlan fault) : IAclApplier
{
    public Dictionary<string, DirectoryAcl> Map { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>When set, Read returns this ACL (a broad grant) for the path whatever was applied: the read-back mismatch case.</summary>
    public Dictionary<string, DirectoryAcl> Tamper { get; } = new(StringComparer.OrdinalIgnoreCase);
    public bool Apply(string path, DirectoryAcl plan) { if (!fault.Tick("acl " + path)) return false; Map[path] = plan; return true; }
    public DirectoryAcl? Read(string path) => Tamper.TryGetValue(path, out var t) ? t : Map.GetValueOrDefault(path);
    /// <summary>An ACL lives with its directory: only paths that still exist are part of the state.</summary>
    public string Snapshot(Func<string, bool> exists) => string.Join("\n", Map.Where(kv => exists(kv.Key)).OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase).Select(kv => kv.Key + "|" + kv.Value.Owner + "|" + string.Join(",", kv.Value.Entries.Select(e => e.Principal + ":" + e.Rights + ":" + e.Inheritance))));
}

public sealed class FakeServices(FaultPlan fault) : IServiceController
{
    public HashSet<string> Registered { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> Running { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, ServiceSpec> Current_ { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<ServiceSpec> Specs { get; } = [];
    public bool Unknown { get; set; }
    public bool? Exists(string name) => Unknown ? null : Registered.Contains(name);
    public bool FailStop { get; set; }
    public bool UnknownRunning { get; set; }
    public List<string> StopCalls { get; } = [];
    public bool? IsRunning(string name) => Unknown || UnknownRunning ? null : Running.Contains(name);
    public ServiceSpec? Current(string name) => Unknown ? null : Current_.GetValueOrDefault(name);
    public bool Register(ServiceSpec spec) { if (!fault.Tick("svc-register")) return false; if (!Registered.Add(spec.Name)) return false; Specs.Add(spec); Current_[spec.Name] = spec; return true; }
    public bool Configure(ServiceSpec spec) { if (!fault.Tick("svc-configure")) return false; if (!Registered.Contains(spec.Name)) return false; Specs.Add(spec); Current_[spec.Name] = spec; return true; }
    public bool Start(string name) { if (!fault.Tick("svc-start")) return false; if (!Registered.Contains(name)) return false; Running.Add(name); return true; }
    public bool Stop(string name) { StopCalls.Add(name); if (FailStop || !fault.Tick("svc-stop")) return false; Running.Remove(name); return true; }
    public bool Unregister(string name) { if (!fault.Tick("svc-unregister")) return false; Running.Remove(name); Current_.Remove(name); return Registered.Remove(name); }
    public string Snapshot() => string.Join(",", Registered.OrderBy(x => x)) + "|run:" + string.Join(",", Running.OrderBy(x => x)) + "|cfg:" + string.Join(",", Current_.OrderBy(kv => kv.Key).Select(kv => kv.Key + "=" + kv.Value.BinaryPath + ";" + kv.Value.Account + ";" + kv.Value.LogDirectory));
}

/// <summary>The C22 settings port over the same in-memory file system, counting its mutations in the shared fault plan (a failing Create throws, as an IO error with unknown ownership; Delete failing throws).</summary>
public sealed class FakeConfigFiles(FakeFs fs, FaultPlan fault) : IInstallConfigFiles
{
    public bool RefuseAll { get; set; }
    public bool CorruptOnCreate { get; set; }
    public bool Exists(string path) => fs.Nodes.ContainsKey(path);
    public InstallCreateOutcome CreateNew(string path, byte[] bytes)
    {
        if (RefuseAll) return InstallCreateOutcome.AlreadyExisted;
        if (!fault.Tick("write " + path)) throw new IOException("injected");
        if (fs.Nodes.ContainsKey(path) || !fs.Nodes.ContainsKey(path[..path.LastIndexOf('\\')])) return InstallCreateOutcome.AlreadyExisted;
        fs.FileBytes(path, CorruptOnCreate ? [.. bytes, (byte)32] : bytes); return InstallCreateOutcome.Created;
    }
    public byte[]? ReadAll(string path) => fs.Nodes.TryGetValue(path, out var n) && !n.IsDir ? n.Bytes : null;
    public void Delete(string path) { if (!fault.Tick("rmfile " + path)) throw new IOException("injected"); fs.Nodes.Remove(path); fs.Removed.Add(path); }
}

public sealed class FakeJournal(FaultPlan fault) : IInstallJournal
{
    public List<InstallJournalEntry> List { get; } = [];
    public bool Unreadable { get; set; }
    public IReadOnlyList<InstallJournalEntry>? Entries() => Unreadable ? null : List.ToList();
    public bool Append(InstallJournalEntry entry) { if (!fault.Tick("journal")) return false; List.Add(entry); return true; }
}

/// <summary>A world with the layout's ancestors in place and compliant, the four ports and the fault plan.</summary>
public sealed class InstallWorld
{
    public InstallLayout Layout { get; } = InstallLayout.Resolve(InstallerLayoutTests.Default()).Layout!;
    public FaultPlan Fault { get; } = new();
    public FakeFs Fs { get; }
    public FakeAcls Acls { get; }
    public FakeServices Services { get; }
    public FakeJournal Journal { get; }
    public FakeConfigFiles Config { get; }
    public InstallPorts Ports => new(Fs, Acls, Services, Journal, Config);

    public InstallWorld()
    {
        Fs = new FakeFs(Fault); Config = new FakeConfigFiles(Fs, Fault); Acls = new FakeAcls(Fault); Services = new FakeServices(Fault); Journal = new FakeJournal(Fault);
        Fs.DirWithParents(@"C:\Program Files"); Fs.DirWithParents(@"C:\ProgramData");
        var ancestor = new DirectoryAcl(@"NT AUTHORITY\SYSTEM", false, [new AclEntry(@"NT AUTHORITY\SYSTEM", AceType.Allow, AclPlan.RightsFor(AclLevel.Full), AceInheritance.All), new AclEntry(@"BUILTIN\Administrators", AceType.Allow, AclPlan.RightsFor(AclLevel.Full), AceInheritance.All)]);
        foreach (var a in Layout.DataRootAncestors) Acls.Map[a] = ancestor;
    }

    public static InstallSettingsRequest SettingsRequest() => new(["Hasm.Example.com"], "0.0.0.0", 7241, "hasm.example.com", false, "db.example.com", 5432, "hasm_system", "VerifyFull", null);
    public static IReadOnlyList<PreflightCheck> Passing() =>
        [new("configuration", PreflightStatus.Pass, "configuration_valid"), new("reachability", PreflightStatus.Pass, "reachable"), new("server_version", PreflightStatus.Pass, "version_ok"), new("tls", PreflightStatus.Pass, "tls_encrypted"),
         new("admin_privileges", PreflightStatus.Pass, "admin_ok"), new("role_admin_privileges", PreflightStatus.Warn, "role_admin_not_configured"), new("system_database", PreflightStatus.Pass, "database_empty")];

    public InstallRequest Request(InstallOperation op = InstallOperation.FreshInstall, string content = "v1", Guid? setId = null) => new(Layout, op,
        [new ProgramFile("Hasm.Api.exe", Encoding.UTF8.GetBytes("api-" + content)), new ProgramFile(@"lib\a.dll", Encoding.UTF8.GetBytes("a-" + content)), new ProgramFile(@"lib\deep\b.dll", Encoding.UTF8.GetBytes("b-" + content))],
        SettingsRequest(), Passing(), setId ?? Guid.Parse("11111111-2222-4333-8444-555555555555"), content);

    public string State() => Fs.Snapshot() + "\n#ACL\n" + Acls.Snapshot(Fs.Nodes.ContainsKey) + "\n#SVC\n" + Services.Snapshot();

    /// <summary>The bytes of every file in the preserved areas (config, secrets, data, logs), for byte-identical comparisons.</summary>
    public Dictionary<string, string> PreservedBytes() => Fs.Nodes.Where(kv => !kv.Value.IsDir && new[] { Layout.ConfigDir, Layout.SecretsDir, Layout.DataDir, Layout.LogsDir }.Any(a => kv.Key.StartsWith(a + "\\", StringComparison.OrdinalIgnoreCase)))
        .ToDictionary(kv => kv.Key, kv => Convert.ToHexString(SHA256.HashData(kv.Value.Bytes)), StringComparer.OrdinalIgnoreCase);

    public static bool ChainValid(IReadOnlyList<InstallJournalEntry> entries)
    {
        for (var i = 0; i < entries.Count; i++)
        {
            var prev = i == 0 ? InstallJournalChain.Genesis : entries[i - 1].HashSha256;
            if (entries[i].Sequence != i || entries[i].PreviousHashSha256 != prev || InstallJournalChain.ComputeHash(entries[i].Sequence, prev, entries[i].PayloadSha256) != entries[i].HashSha256) return false;
        }
        return true;
    }
}
