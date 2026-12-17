using Hasm.Infrastructure.Installer.Windows;

namespace Hasm.Infrastructure.Tests.Installer.Windows;

/// <summary>In-memory file system with files, directories and links (a link is a node whose ancestors-follow semantics model junctions and symbolic links). Open never follows a LEAF link; links met as ancestors ARE followed, like the real OS.</summary>
internal sealed class FakeWinFs : IWinFs
{
    internal enum NodeKind { File, Dir, Link }
    internal sealed class Node { public NodeKind Kind; public byte[] Content = []; public string Target = ""; public bool IsDirLink = true; }

    public readonly Dictionary<string, Node> Nodes = new(StringComparer.OrdinalIgnoreCase);
    public readonly Dictionary<string, WinStatus> OpenError = new(StringComparer.OrdinalIgnoreCase);
    public Action<string, WinOpenMode>? BeforeOpen;
    public bool FailWrite, FailFlush, FailMarkDelete, NullFinalPath;
    /// <summary>Final path a handle of that node reports instead of its own key: a location that differs WITHOUT a reparse flag (e.g. a mount point or a rename seen by the OS).</summary>
    public readonly Dictionary<string, string> FinalPathOverride = new(StringComparer.OrdinalIgnoreCase);
    public int OpenHandles, TotalOpens;
    public readonly List<string> Deleted = [];

    public void Dir(string path) { Nodes[path] = new() { Kind = NodeKind.Dir }; }
    public void File(string path, string content = "x") { Nodes[path] = new() { Kind = NodeKind.File, Content = System.Text.Encoding.UTF8.GetBytes(content) }; }
    public void Link(string path, string target, bool dirLink = true) { Nodes[path] = new() { Kind = NodeKind.Link, Target = target, IsDirLink = dirLink }; }
    public void Tree(string path) { for (var i = 3; i <= path.Length; i++) if (i == path.Length || path[i] == '\\') Nodes.TryAdd(path[..i], new() { Kind = NodeKind.Dir }); }
    public bool Has(string path) => Nodes.ContainsKey(path);
    public string Text(string path) => System.Text.Encoding.UTF8.GetString(Nodes[path].Content);

    /// <summary>Resolves a path the way the OS does: links met before the last segment are followed. Returns the node key (= final location) or a failure.</summary>
    private (WinStatus Status, string Key) Resolve(string path)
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
        OpenHandles++;
        return (WinStatus.Ok, new H(this, key));
    }

    private sealed class H(FakeWinFs fs, string key) : IWinFileHandle
    {
        private bool _disposed;
        private Node N => fs.Nodes[key];
        public WinHandleFacts? Facts() => !fs.Nodes.TryGetValue(key, out var n) ? null : n.Kind switch { NodeKind.File => new(false, false), NodeKind.Dir => new(true, false), _ => new(n.IsDirLink, true) };
        public string? FinalPath() => fs.NullFinalPath ? null : fs.FinalPathOverride.TryGetValue(key, out var o) ? @"\\?\" + o : @"\\?\" + key;
        public long? Length() => N.Content.Length;
        public WinStatus Write(byte[] bytes) { if (fs.FailWrite) return WinStatus.Other; N.Content = [.. bytes]; return WinStatus.Ok; }
        public WinStatus Flush() => fs.FailFlush ? WinStatus.Other : WinStatus.Ok;
        public byte[]? ReadAll(int maxBytes) => N.Content.Length > maxBytes ? null : [.. N.Content];
        public WinStatus MarkDelete()
        {
            if (fs.FailMarkDelete) return WinStatus.AccessDenied;
            var n = N;
            if (n.Kind == NodeKind.Dir && fs.Nodes.Keys.Any(k => k.StartsWith(key + "\\", StringComparison.OrdinalIgnoreCase))) return WinStatus.DirectoryNotEmpty;
            fs.Nodes.Remove(key); fs.Deleted.Add(key);       // a link node is removed alone: its target node is untouched
            return WinStatus.Ok;
        }
        public void Dispose() { if (_disposed) return; _disposed = true; fs.OpenHandles--; }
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
}

/// <summary>A test that runs only on a real Windows host; elsewhere it is reported as skipped with this reason (never as passed).</summary>
internal sealed class WindowsOnlyFactAttribute : FactAttribute
{
    public WindowsOnlyFactAttribute() { if (!OperatingSystem.IsWindows()) Skip = "Requires a real Windows host (handle semantics, junctions, service control manager); NOT RUN elsewhere."; }
}
