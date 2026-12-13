using System.Runtime.CompilerServices;
using Hasm.Infrastructure.Audit;

namespace Hasm.Infrastructure.Tests;

/// <summary>Shared fixtures of the Phase 4.6 S3b/S4 tests: a private temporary directory (mode 0700), sealed in-memory chains and an in-memory record source.</summary>
internal sealed class AuditTempDir : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "hasm-lw46-" + Guid.NewGuid().ToString("N"));

    public AuditTempDir()
    {
        Directory.CreateDirectory(Path);
        if (!OperatingSystem.IsWindows()) System.IO.File.SetUnixFileMode(Path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    public string File(string name) => System.IO.Path.Combine(Path, name);

    public string SubDir(string name, UnixFileMode mode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute)
    {
        var d = File(name);
        Directory.CreateDirectory(d);
        if (!OperatingSystem.IsWindows()) System.IO.File.SetUnixFileMode(d, mode);
        return d;
    }

    public void Dispose() { try { Directory.Delete(Path, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
}

internal sealed class TestChain
{
    public readonly InMemoryAuditKeyRing Keys = new("k1", Enumerable.Repeat((byte)9, 32).ToArray());
    public readonly AuditStream Stream;
    public readonly List<AuditRecord> Records = [];

    public TestChain(AuditStream stream, int n, long startMicros = 1_700_000_000_000_000L, long stepMicros = 1000)
    {
        Stream = stream;
        var prev = AuditCanonical.GenesisHash(stream.Key);
        for (var i = 0; i < n; i++)
        {
            var r = AuditCanonical.Seal(new AuditRecord(stream.Key, 1 + i, Guid.NewGuid(), startMicros + i * stepMicros, (short)(1 + i % 5), stream.CompanyId, Guid.NewGuid(), null, null, null, i % 2 == 0 ? "d" + i : null, 1, "k1", prev, [], []), Keys.GetActive());
            Records.Add(r); prev = r.Hash;
        }
    }

    public string HeadHex(int count) => Convert.ToHexString(Records[count - 1].Hash).ToLowerInvariant();
    public string Export(int? count = null) => AuditExport.Write(Stream, Records.Take(count ?? Records.Count).ToList(), new DateTimeOffset(2026, 12, 12, 0, 0, 0, TimeSpan.Zero));

    public async Task<InMemoryCheckpointStore> AnchorAsync(params int[] seqs)
    {
        var store = new InMemoryCheckpointStore();
        foreach (var s in seqs) await store.AppendAsync(Stream.Key, s, Records[s - 1].Hash, Records[s - 1].OccurredMicros, Keys.GetActive());
        return store;
    }
}

internal sealed class FakeAuditSource(params AuditRecord[] rows) : IAuditRecordSource
{
    public int Reads;
    public bool IgnoreStreamFilter;
    public Task<IReadOnlyList<AuditRecord>> ReadRangeAsync(AuditStream stream, long? fromSeq, long? toSeq, CancellationToken ct)
    {
        Reads++;
        IReadOnlyList<AuditRecord> r = [.. rows.Where(x => (IgnoreStreamFilter || x.StreamKey == stream.Key) && (fromSeq is null || x.Seq >= fromSeq) && (toSeq is null || x.Seq <= toSeq)).OrderBy(x => x.Seq)];
        return Task.FromResult(r);
    }

    public async IAsyncEnumerable<AuditRowInfo> ReadRowInfoAsync(AuditStream stream, [EnumeratorCancellation] CancellationToken ct)
    {
        Reads++;
        foreach (var x in rows.Where(x => x.StreamKey == stream.Key).OrderBy(x => x.Seq)) { await Task.Yield(); yield return new AuditRowInfo(x.Seq, x.OccurredMicros, AuditRetentionAccumulator.FixedRowBytes + (x.Detail?.Length ?? 0)); }
    }
}

internal sealed class FixedTime(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}
