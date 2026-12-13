using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Hasm.Infrastructure.Updates;

/// <summary>
/// The journal could not be written, read or trusted. Deliberately NOT an <see cref="UpdateApplyException"/> subtype the engine rolls back on: when the journal cannot record a step the engine STOPS at once (a process that cannot
/// journal must not act), and the next run resumes from what the journal and the observed state say. Tests derive from it to simulate a power loss at an exact point.
/// </summary>
public class UpdateJournalException(string code) : Exception("The update journal failed.")
{
    public string Code { get; } = code;
}

public enum UpdateJournalPhase { Begin, Intent, Done, Failed, RollbackIntent, RollbackDone, RollbackFailed, Applied, RolledBack, Committed }

/// <summary>One record: sequence, the hash of the previous record, the step, the phase and the fixed-format detail (facts needed to undo; ids and versions only, never a secret).</summary>
public sealed record UpdateJournalRecord(int N, string Prev, string Step, UpdateJournalPhase Phase, string Detail, string Hash);

public enum UpdateOutcome { None, InProgress, RollingBack, Applied, RolledBack, RollbackFailed, Committed, ForwardFailed }

/// <summary>What the journal says. <see cref="InFlight"/> is a step with an intent and no done (the process stopped in it): it may be half done, so rollback compensates it too.</summary>
public sealed record UpdateJournalState(UpdateOutcome Outcome, IReadOnlyList<string> IntentSteps, IReadOnlySet<string> DoneSteps, IReadOnlySet<string> RolledBackSteps, string? InFlight, string? FailedStep, string? FailureCode, bool PastPointOfNoReturn, bool TornTail, int Records,
    IReadOnlyDictionary<string, string> IntentDetails);

/// <summary>
/// Append-only, owner-only, hash-chained update journal (a file; D-175, no migration). Every record is written whole and flushed to disk (fsync) BEFORE the next action. A record is <c>sha256(prev || step || phase || detail || n)</c> chained to its
/// predecessor; any edit, deletion, reorder or splice of a record that is not the final one is <c>journal_corrupt</c> and the engine refuses to act. A torn FINAL line (a power loss in the middle of an append) is the only damage tolerated: it is
/// ignored (never trusted) and overwritten by the next append, so the file is never left with a half record in the middle.
/// </summary>
public sealed class UpdateApplyJournal
{
    public const string FileName = "update-journal.jsonl";
    private const string Genesis = "0000000000000000000000000000000000000000000000000000000000000000";
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private readonly string path;
    /// <summary>Test seam for power-loss simulation: called with (record number, true before the bytes are written / false after they are durable); it may throw an <see cref="UpdateJournalException"/>.</summary>
    internal Action<int, bool>? Fault { get; set; }

    public const string LockFileName = "update.lock";
    private readonly string stateDir;
    private FileStream? lockStream;
    private int lockDepth;

    /// <param name="createDirectory">False for a read-only observer (<c>update-status</c>): the state directory is then never created (a missing one reads as an empty journal).</param>
    public UpdateApplyJournal(string stateDirectory, bool createDirectory = true)
    {
        UpdateWorkspace.RequireAbsolute(stateDirectory);
        stateDir = Path.GetFullPath(stateDirectory);
        if (createDirectory) UpdateWorkspace.CreatePrivateDirectory(stateDir);
        path = Path.Combine(stateDir, FileName);
    }

    /// <summary>
    /// The single-writer lock of the state directory: an exclusive open (no sharing) of <c>update.lock</c>, released by the operating system when the process dies, so a crash never leaves a stale lock. Another holder, in this or another process, is refused
    /// <c>update_in_progress</c>. Re-entrant for the SAME journal object (the engine and the command that wraps it); every mutating command and every journal append holds it, and the "journal is empty" check is made inside it.
    /// </summary>
    public IDisposable AcquireLock()
    {
        if (lockDepth == 0)
        {
            // L-C: with file locking switched off the exclusive open would silently not exclude another process: refuse (fail closed)
            var off = Environment.GetEnvironmentVariable("DOTNET_SYSTEM_IO_DISABLEFILELOCKING");
            if (off is "1" or "true" or "TRUE" or "True") throw new UpdateApplyException("file_locking_disabled");
            UpdateWorkspace.CreatePrivateDirectory(stateDir);
            try { lockStream = new FileStream(Path.Combine(stateDir, LockFileName), UpdateWorkspace.PrivateFile(FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None)); }
            catch (IOException) { throw new UpdateApplyException("update_in_progress"); }
        }
        lockDepth++;
        return new LockHandle(this);
    }

    private void ReleaseLock()
    {
        if (--lockDepth > 0) return;
        lockStream?.Dispose(); lockStream = null;
    }

    private sealed class LockHandle(UpdateApplyJournal owner) : IDisposable
    {
        private bool done;
        public void Dispose() { if (done) return; done = true; owner.ReleaseLock(); }
    }

    public string FilePath => path;
    public bool Exists => File.Exists(path);

    public static string Hash(string prev, int n, string step, UpdateJournalPhase phase, string detail) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{prev}\n{n}\n{step}\n{(int)phase}\n{detail}")));

    /// <summary>Reads and verifies the whole chain. Returns the records and whether a torn final line was ignored; anything else wrong is <c>journal_corrupt</c>.</summary>
    public (List<UpdateJournalRecord> Records, bool TornTail, long ValidLength) Read()
    {
        var records = new List<UpdateJournalRecord>();
        if (!File.Exists(path)) return (records, false, 0);
        byte[] bytes;
        try { bytes = File.ReadAllBytes(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { throw new UpdateJournalException("journal_unreadable"); }
        var prev = Genesis;
        long valid = 0, pos = 0;
        var torn = false;
        while (pos < bytes.Length)
        {
            var nl = Array.IndexOf(bytes, (byte)'\n', (int)pos);
            var isLast = nl < 0 || nl == bytes.Length - 1;
            if (nl < 0) { torn = true; break; }          // no terminator: the append was cut
            UpdateJournalRecord? rec = null;
            try { rec = JsonSerializer.Deserialize<UpdateJournalRecord>(bytes.AsSpan((int)pos, nl - (int)pos), Json); } catch (JsonException) { }
            var good = rec is not null && rec.N == records.Count + 1 && rec.Prev == prev && rec.Step is not null && rec.Detail is not null && Enum.IsDefined(rec.Phase)
                && rec.Hash == Hash(rec.Prev, rec.N, rec.Step, rec.Phase, rec.Detail);
            if (!good)
            {
                if (isLast) { torn = true; break; }       // damaged final record: only the last line may be damaged by a power loss
                throw new UpdateJournalException("journal_corrupt");
            }
            records.Add(rec!); prev = rec!.Hash; pos = nl + 1; valid = pos;
        }
        return (records, torn, valid);
    }

    public UpdateJournalRecord Append(string step, UpdateJournalPhase phase, string detail = "")
    {
        if (detail.Contains('\n') || detail.Contains('\r') || detail.Length > 2000) throw new UpdateJournalException("journal_detail_invalid");
        using var held = AcquireLock();                   // read-modify-write of the chain under the exclusive state lock
        var (records, torn, valid) = Read();
        var n = records.Count + 1;
        var prev = records.Count == 0 ? Genesis : records[^1].Hash;
        var rec = new UpdateJournalRecord(n, prev, step, phase, detail, Hash(prev, n, step, phase, detail));
        var line = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(rec, Json) + "\n");
        Fault?.Invoke(n, true);
        try
        {
            using var fs = new FileStream(path, UpdateWorkspace.PrivateFile(FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read));
            if (torn) fs.SetLength(valid);                // drop the torn tail BEFORE appending after it
            fs.Seek(0, SeekOrigin.End);
            fs.Write(line);
            fs.Flush(true);                               // durable before the action it records
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { throw new UpdateJournalException("journal_write_failed"); }
        Fault?.Invoke(n, false);
        return rec;
    }

    public UpdateJournalState Observe()
    {
        var (records, torn, _) = Read();
        var intents = new List<string>(); var done = new HashSet<string>(); var rolled = new HashSet<string>(); var details = new Dictionary<string, string>();
        string? inFlight = null, failedStep = null, failureCode = null;
        var outcome = records.Count == 0 ? UpdateOutcome.None : UpdateOutcome.InProgress;
        var pastPnr = false; var rollingBack = false; var forwardFailed = false;
        foreach (var r in records)
        {
            switch (r.Phase)
            {
                case UpdateJournalPhase.Intent: if (!intents.Contains(r.Step)) intents.Add(r.Step); details[r.Step] = r.Detail; inFlight = r.Step; break;
                case UpdateJournalPhase.Done: done.Add(r.Step); if (inFlight == r.Step) inFlight = null; if (r.Detail == "pnr") pastPnr = true; break;
                case UpdateJournalPhase.Failed: failedStep = r.Step; failureCode = r.Detail; if (pastPnr) forwardFailed = true; else rollingBack = true; break;   // after the point of no return a failure never starts a rollback (D-176)
                case UpdateJournalPhase.RollbackIntent: rollingBack = true; break;
                case UpdateJournalPhase.RollbackDone: rolled.Add(r.Step); break;
                case UpdateJournalPhase.RollbackFailed: outcome = UpdateOutcome.RollbackFailed; break;
                case UpdateJournalPhase.Applied: outcome = UpdateOutcome.Applied; break;
                case UpdateJournalPhase.RolledBack: outcome = UpdateOutcome.RolledBack; break;
                case UpdateJournalPhase.Committed: outcome = UpdateOutcome.Committed; break;
            }
        }
        if (outcome == UpdateOutcome.InProgress && rollingBack) outcome = UpdateOutcome.RollingBack;
        if (outcome == UpdateOutcome.InProgress && forwardFailed) outcome = UpdateOutcome.ForwardFailed;
        return new UpdateJournalState(outcome, intents, done, rolled, inFlight, failedStep, failureCode, pastPnr, torn, records.Count, details);
    }
}
