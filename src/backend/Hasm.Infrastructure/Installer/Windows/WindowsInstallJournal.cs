using System.Text;
using Hasm.Infrastructure.Installer.Transaction;

namespace Hasm.Infrastructure.Installer.Windows;

/// <summary>
/// Q-L22: OS slice of <see cref="IInstallJournal"/> over the Q-L8 file seam, in the pattern of <c>UpdateApplyJournal</c>: an append-only text file with one record per line (<c>sequence previousHash payloadHash hash</c>, lower-case hex, ASCII),
/// every append written whole and flushed to disk before it reports success, the whole chain re-verified on every read and on every append. The file lives OUTSIDE the preserved areas AND outside the program root (an uninstall removes the
/// program tree; the journal must survive it): the constructor refuses a path inside the config, secrets, data, logs or program folder of the layout. Semantics: a missing file reads as an empty journal; ANY malformed or
/// inconsistent line before the last newline (wrong field count, non-hex, broken link, wrong hash, a sequence gap, a bare carriage return, a byte above 0x7E) makes <see cref="Entries"/> null (corrupt, never trusted); the only tolerated damage is a
/// torn FINAL line without its newline (a power loss in the middle of an append), which is ignored on read and overwritten by the next append. <see cref="Append"/> accepts exactly the next entry of the chain
/// (<see cref="InstallJournalChain.Next"/>), re-reads the file through the handle it writes to, and returns false for anything else; a failed flush also returns false (the caller may then find the entry already durable; a retry of the same entry is refused because it would no longer be the next one).
/// Not covered (documented, M1 and the owner anchoring item): the journal is not anchored outside the file (a whole-file replacement by a valid shorter chain is not detected here), concurrent writers are not excluded by a lock, and the directory ACL of the journal folder
/// is the caller's. Not verified on a real host except by the guarded test.
/// </summary>
public sealed class WindowsInstallJournal : IInstallJournal
{
    public const int MaxBytes = 16 * 1024 * 1024;
    private readonly IWinFs _fs;
    private readonly string _path;

    public WindowsInstallJournal(IWinFs fs, InstallLayout layout, string journalFile)
    {
        _fs = fs ?? throw new ArgumentNullException(nameof(fs));
        ArgumentNullException.ThrowIfNull(layout);
        var n = WinPaths.Normalize(journalFile) ?? throw new ArgumentException("The journal path is not an acceptable local path.", nameof(journalFile));
        foreach (var protectedDir in new[] { layout.ProgramRoot, layout.ConfigDir, layout.SecretsDir, layout.DataDir, layout.LogsDir })
            if (WindowsPathRules.IsSameOrUnderNormalized(protectedDir, n)) throw new ArgumentException("The journal must live outside the preserved areas and the program folder.", nameof(journalFile));
        _path = n;
    }

    public IReadOnlyList<InstallJournalEntry>? Entries()
    {
        var (st, h) = _fs.Open(_path, WinAccess.Read, WinOpenMode.OpenExistingNoFollow);
        if (h is null) return st is WinStatus.NotFound or WinStatus.PathNotFound ? [] : null;
        using (h) return ReadFrom(h)?.Entries;
    }

    public bool Append(InstallJournalEntry entry)
    {
        if (entry is null) return false;
        var (st, h) = _fs.Open(_path, WinAccess.Read | WinAccess.Write, WinOpenMode.OpenExistingNoFollow);
        if (h is null)
        {
            if (st is not (WinStatus.NotFound or WinStatus.PathNotFound)) return false;
            if (entry.Sequence != 0 || !AncestorsPlain()) return false;
            (st, h) = _fs.Open(_path, WinAccess.Read | WinAccess.Write | WinAccess.Delete, WinOpenMode.CreateNew);
            if (h is null) return false;
        }
        using (h)
        {
            if (h.Facts() is not { IsReparsePoint: false, IsDirectory: false }) return false;
            if (h.FinalPath() is not { } fp || !WinPaths.SameLocation(fp, _path)) return false;
            var state = ReadFrom(h);
            if (state is null) return false;                                                           // corrupt: nothing is appended to a journal that cannot be trusted
            var expected = InstallJournalChain.Next(state.Entries.Count == 0 ? null : state.Entries[^1], entry.PayloadSha256);
            if (expected != entry) return false;                                                       // only the exact next link of the chain
            var line = Encoding.ASCII.GetBytes(Format(entry) + "\n");
            if (state.ValidLength + line.Length > MaxBytes) return false;
            return h.WriteAt(state.ValidLength, line) == WinStatus.Ok && h.SetLength(state.ValidLength + line.Length) == WinStatus.Ok && h.Flush() == WinStatus.Ok;
        }
    }

    internal static string Format(InstallJournalEntry e) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{e.Sequence} {e.PreviousHashSha256} {e.PayloadSha256} {e.HashSha256}");

    private sealed record State(IReadOnlyList<InstallJournalEntry> Entries, int ValidLength);

    private static State? ReadFrom(IWinFileHandle h)
    {
        if (h.Facts() is not { IsReparsePoint: false, IsDirectory: false }) return null;
        var bytes = h.ReadAll(MaxBytes);
        if (bytes is null) return null;
        var lastNewline = Array.LastIndexOf(bytes, (byte)'\n');
        var valid = lastNewline + 1;                                                                   // everything after the last newline is a torn tail: ignored, overwritten by the next append
        var entries = new List<InstallJournalEntry>();
        var start = 0;
        for (var i = 0; i < valid; i++)
        {
            if (bytes[i] != '\n') { if (bytes[i] is < 0x20 or > 0x7E) return null; continue; }
            var line = Encoding.ASCII.GetString(bytes, start, i - start);
            start = i + 1;
            var f = line.Split(' ');
            if (f.Length != 4 || !long.TryParse(f[0], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var seq) || f[0] != seq.ToString(System.Globalization.CultureInfo.InvariantCulture)) return null;
            if (!PreservedSetMarker.IsLowerHex64(f[1]) || !PreservedSetMarker.IsLowerHex64(f[2]) || !PreservedSetMarker.IsLowerHex64(f[3])) return null;
            var e = new InstallJournalEntry(seq, f[1], f[2], f[3]);
            var expected = InstallJournalChain.Next(entries.Count == 0 ? null : entries[^1], e.PayloadSha256);
            if (expected != e) return null;                                                            // sequence gap, broken link or wrong hash
            entries.Add(e);
        }
        return new State(entries, valid);
    }

    private bool AncestorsPlain()
    {
        foreach (var anc in WinPaths.Ancestors(_path))
        {
            var a = WinInspect.Leaf(_fs, anc);
            if (a.Status != WinStatus.Ok || a.Facts is not { IsReparsePoint: false, IsDirectory: true } || a.SameLocation != true) return false;
        }
        return true;
    }
}
