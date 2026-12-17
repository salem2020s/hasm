using Hasm.Infrastructure.Installer.Windows;

namespace Hasm.Infrastructure.Tests.Installer.Windows;

/// <summary>In-memory file system with files, directories and links (a link is a node whose ancestors-follow semantics model junctions and symbolic links). Open never follows a LEAF link; links met as ancestors ARE followed, like the real OS.</summary>
internal sealed class FakeWinFs : IWinFs
{
    internal enum NodeKind { File, Dir, Link }
    internal sealed class Node { public NodeKind Kind; public byte[] Content = []; public byte[]? Sd; public string Target = ""; public bool IsDirLink = true; }

    public readonly Dictionary<string, Node> Nodes = new(StringComparer.OrdinalIgnoreCase);
    public readonly Dictionary<string, WinStatus> OpenError = new(StringComparer.OrdinalIgnoreCase);
    public Action<string, WinOpenMode>? BeforeOpen;
    public bool FailWrite, FailFlush, FailMarkDelete, NullFinalPath, FailWriteAt, FailSetLength, FailList, FailReadSecurity, FailWriteSecurity;
    public Action<string>? AfterCreateDirectory;
    public int Flushes;
    public bool FailRename;
    public Action<string>? BeforeRename;
    public readonly List<(string From, string To)> Renames = [];
    /// <summary>Final path a handle of that node reports instead of its own key: a location that differs WITHOUT a reparse flag (e.g. a mount point or a rename seen by the OS).</summary>
    public readonly Dictionary<string, string> FinalPathOverride = new(StringComparer.OrdinalIgnoreCase);
    public int OpenHandles, TotalOpens;
    private readonly Dictionary<string, int> _opens = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _writers = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _denyWrite = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _exclusive = new(StringComparer.OrdinalIgnoreCase);
    public readonly List<string> Deleted = [];

    public void Dir(string path) { Nodes[path] = new() { Kind = NodeKind.Dir }; }
    public void File(string path, string content = "x") { Nodes[path] = new() { Kind = NodeKind.File, Content = System.Text.Encoding.UTF8.GetBytes(content) }; }
    public void Link(string path, string target, bool dirLink = true) { Nodes[path] = new() { Kind = NodeKind.Link, Target = target, IsDirLink = dirLink }; }
    public void Tree(string path) { for (var i = 3; i <= path.Length; i++) if (i == path.Length || path[i] == '\\') Nodes.TryAdd(path[..i], new() { Kind = NodeKind.Dir }); }
    public bool Has(string path) => Nodes.ContainsKey(path);
    public string Text(string path) => System.Text.Encoding.UTF8.GetString(Nodes[path].Content);

    /// <summary>Resolves a path the way the OS does: links met before the last segment are followed. Returns the node key (= final location) or a failure.</summary>
    internal (WinStatus Status, string Key) Resolve(string path)
    {
        var segs = path[3..].Split('\\');
        var prefix = path[..2];
        for (var i = 0; i < segs.Length; i++)
        {
            var key = prefix + "\\" + segs[i];
            if (i == segs.Length - 1) return (WinStatus.Ok, key);
            if (!Nodes.TryGetValue(key, out var n)) return (WinStatus.PathNotFound, key);
            if (n.Kind == NodeKind.Link) { key = n.Target; if (!Nodes.TryGetValue(key, out var t) || t.Kind != NodeKind.Dir) return (WinStatus.PathNotFound, key); }
            else if (n.Kind != NodeKind.Dir) return (WinStatus.PathNotFound, key);
            prefix = key;
        }
        return (WinStatus.Other, path);
    }

    public (WinStatus Status, IWinFileHandle? Handle) Open(string path, WinAccess access, WinOpenMode mode)
    {
        TotalOpens++;
        BeforeOpen?.Invoke(path, mode);
        if (OpenError.TryGetValue(path, out var injected)) return (injected, null);
        var (rs, key) = Resolve(path);
        if (rs != WinStatus.Ok) return (rs, null);
        if (mode == WinOpenMode.CreateNew)
        {
            if (Nodes.ContainsKey(key)) return (WinStatus.AlreadyExists, null);
            Nodes[key] = new() { Kind = NodeKind.File };
        }
        else if (!Nodes.ContainsKey(key)) return (WinStatus.NotFound, null);
        if (_exclusive.Contains(key)) return (WinStatus.SharingViolation, null);
        if (mode == WinOpenMode.OpenExistingExclusive && _opens.GetValueOrDefault(key) > 0) return (WinStatus.SharingViolation, null);
        var wantsWrite = (access & WinAccess.Write) != 0;
        if (mode == WinOpenMode.OpenExistingNoFollowDenyWrite && _writers.GetValueOrDefault(key) > 0) return (WinStatus.SharingViolation, null);   // an open writer refuses read-only sharing
        if (wantsWrite && _denyWrite.Contains(key)) return (WinStatus.SharingViolation, null);
        var excl = mode != WinOpenMode.OpenExistingNoFollow && mode != WinOpenMode.OpenExistingNoFollowDenyWrite;                                   // create-new and the exclusive open share nothing (as on Windows)
        if (excl) _exclusive.Add(key);
        _opens[key] = _opens.GetValueOrDefault(key) + 1;
        if (wantsWrite) _writers[key] = _writers.GetValueOrDefault(key) + 1;
        if (mode == WinOpenMode.OpenExistingNoFollowDenyWrite) _denyWrite.Add(key);
        OpenHandles++;
        return (WinStatus.Ok, new H(this, key, excl, wantsWrite, mode == WinOpenMode.OpenExistingNoFollowDenyWrite));
    }

    public WinStatus CreateDirectory(string path)
    {
        var (rs, key) = Resolve(path);
        if (rs != WinStatus.Ok) return rs;
        if (Nodes.ContainsKey(key)) return WinStatus.AlreadyExists;
        Nodes[key] = new() { Kind = NodeKind.Dir };
        AfterCreateDirectory?.Invoke(key);
        return WinStatus.Ok;
    }

    public IReadOnlyList<WinDirEntry>? List(string path)
    {
        if (FailList) return null;
        var (rs, key) = Resolve(path);
        if (rs != WinStatus.Ok || !Nodes.TryGetValue(key, out var n) || n.Kind != NodeKind.Dir) return null;
        return [.. Nodes.Where(kv => kv.Key.Length > key.Length && kv.Key.StartsWith(key + "\\", StringComparison.OrdinalIgnoreCase) && kv.Key.IndexOf('\\', key.Length + 1) < 0)
            .Select(kv => new WinDirEntry(kv.Key[(key.Length + 1)..], kv.Value.Kind == NodeKind.Dir || (kv.Value.Kind == NodeKind.Link && kv.Value.IsDirLink), kv.Value.Kind == NodeKind.Link))];
    }

    private sealed class H(FakeWinFs fs, string key, bool exclusive = false, bool writer = false, bool denyWrite = false) : IWinFileHandle
    {
        public string Key => key;
        private bool _disposed;
        private Node N => fs.Nodes[key];
        public WinHandleFacts? Facts() => !fs.Nodes.TryGetValue(key, out var n) ? null : n.Kind switch { NodeKind.File => new(false, false), NodeKind.Dir => new(true, false), _ => new(n.IsDirLink, true) };
        public string? FinalPath() => fs.NullFinalPath ? null : fs.FinalPathOverride.TryGetValue(key, out var o) ? @"\\?\" + o : @"\\?\" + key;
        public long? Length() => N.Content.Length;
        public WinStatus Write(byte[] bytes) { if (fs.FailWrite) return WinStatus.Other; N.Content = [.. bytes]; return WinStatus.Ok; }
        public WinStatus WriteAt(long offset, byte[] bytes)
        {
            if (fs.FailWriteAt) return WinStatus.Other;
            var c = N.Content.ToList(); while (c.Count < offset) c.Add(0);
            for (var i = 0; i < bytes.Length; i++) { if (offset + i < c.Count) c[(int)offset + i] = bytes[i]; else c.Add(bytes[i]); }
            N.Content = [.. c]; return WinStatus.Ok;
        }
        public WinStatus SetLength(long length)
        {
            if (fs.FailSetLength) return WinStatus.Other;
            var c = N.Content.ToList(); if (c.Count > length) c.RemoveRange((int)length, c.Count - (int)length); else while (c.Count < length) c.Add(0);
            N.Content = [.. c]; return WinStatus.Ok;
        }
        public WinStatus Flush() { fs.Flushes++; return fs.FailFlush ? WinStatus.Other : WinStatus.Ok; }
        public byte[]? ReadSecurity() => fs.FailReadSecurity ? null : N.Sd;
        public WinStatus WriteSecurity(byte[] ownerSid, byte[] dacl)
        {
            if (fs.FailWriteSecurity) return WinStatus.AccessDenied;
            N.Sd = WinAclCodec.BuildDescriptor(ownerSid, dacl, daclProtected: true); return WinStatus.Ok;
        }
        public byte[]? ReadAll(int maxBytes) => N.Content.Length > maxBytes ? null : [.. N.Content];
        public WinStatus RenameReplace(string normalizedTarget)
        {
            fs.BeforeRename?.Invoke(normalizedTarget);
            if (fs.FailRename) return WinStatus.AccessDenied;
            var (rs, to) = fs.Resolve(normalizedTarget);
            if (rs != WinStatus.Ok) return rs;
            if (!fs.Nodes.TryGetValue(to, out var existing)) { fs.Nodes[to] = N; }
            else if (existing.Kind == NodeKind.Dir) return WinStatus.AccessDenied;
            else fs.Nodes[to] = N;                                  // a file or a link NAME is replaced; a link's target is never touched
            if (!string.Equals(to, key, StringComparison.OrdinalIgnoreCase)) fs.Nodes.Remove(key);
            fs.Renames.Add((key, to));
            return WinStatus.Ok;
        }

        public WinStatus MarkDelete()
        {
            if (fs.FailMarkDelete) return WinStatus.AccessDenied;
            var n = N;
            if (n.Kind == NodeKind.Dir && fs.Nodes.Keys.Any(k => k.StartsWith(key + "\\", StringComparison.OrdinalIgnoreCase))) return WinStatus.DirectoryNotEmpty;
            fs.Nodes.Remove(key); fs.Deleted.Add(key);       // a link node is removed alone: its target node is untouched
            return WinStatus.Ok;
        }
        public void Dispose() { if (_disposed) return; _disposed = true; fs.OpenHandles--; fs._opens[key] = fs._opens.GetValueOrDefault(key) - 1; if (exclusive) fs._exclusive.Remove(key); if (writer) fs._writers[key] = fs._writers.GetValueOrDefault(key) - 1; if (denyWrite) fs._denyWrite.Remove(key); }
    }
}

internal sealed class FakeWinServices : IWinServices
{
    public WinServiceOutcome[] QuerySequence = [new(WinServiceState.Stopped, 0)];
    public WinServiceOutcome StopResult = new(WinServiceState.StopPending, 0);
    public WinServiceOutcome DeleteResult = new(WinServiceState.Other, 0);
    public int QueryCalls, StopCalls, DeleteCalls;
    public WinServiceOutcome Query(string name) { var r = QuerySequence[Math.Min(QueryCalls, QuerySequence.Length - 1)]; QueryCalls++; return r; }
    /// <summary>When set, the n-th stop request answers the n-th entry (the last one repeats); otherwise every request answers <see cref="StopResult"/>.</summary>
    public WinServiceOutcome[]? StopSequence;
    /// <summary>Number of state queries made before each stop request (which poll sent it).</summary>
    public readonly List<int> StopAtQuery = [];
    public WinServiceOutcome RequestStop(string name) { StopAtQuery.Add(QueryCalls); var r = StopSequence is { Length: > 0 } q ? q[Math.Min(StopCalls, q.Length - 1)] : StopResult; StopCalls++; return r; }
    public WinServiceOutcome Delete(string name) { DeleteCalls++; return DeleteResult; }

    // Q-L22: registration, configuration and start (all in memory; no real service is ever touched)
    public WinServiceOutcome CreateResult = new(WinServiceState.Stopped, 0), ChangeResult = new(WinServiceState.Other, 0), StartResult = new(WinServiceState.StartPending, 0);
    public WinServiceConfig ConfigResult = new(null, null, 1060);
    public readonly List<(string Name, string Binary, string Account)> Created = [], Changed = [];
    public int StartCalls;
    public WinServiceOutcome Create(string name, string quotedBinaryPath, string account) { Created.Add((name, quotedBinaryPath, account)); return CreateResult; }
    public WinServiceOutcome ChangeConfig(string name, string quotedBinaryPath, string account) { Changed.Add((name, quotedBinaryPath, account)); return ChangeResult; }
    public WinServiceConfig QueryConfig(string name) => ConfigResult;
    public WinServiceOutcome RequestStart(string name) { StartCalls++; return StartResult; }
}

/// <summary>A test that runs only on a real Windows host; elsewhere it is reported as skipped with this reason (never as passed).</summary>
internal sealed class WindowsOnlyFactAttribute : FactAttribute
{
    public WindowsOnlyFactAttribute() { if (!OperatingSystem.IsWindows()) Skip = "Requires a real Windows host (handle semantics, junctions, service control manager); NOT RUN elsewhere."; }
}
