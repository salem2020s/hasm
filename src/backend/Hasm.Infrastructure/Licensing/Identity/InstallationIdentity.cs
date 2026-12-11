using System.Security.Cryptography;
using System.Text;

namespace Hasm.Infrastructure.Licensing.Identity;

// Phase 4.2 slice L2. INERT. Installation identity record and the stale-state / clone detection hooks (doc 6.1, 8 T-7, T-9, T-17).

/// <summary>Public identity of this installation: the public key and the id derived from it. Contains no secret.</summary>
public sealed record InstallationIdentity(string InstallationId, byte[] PublicKeySpki, KeyProtection KeyProtection)
{
    public static InstallationIdentity From(IInstallationKeyHandle key)
    {
        var spki = key.PublicKeySpki;
        return new InstallationIdentity(InstallationProofCodec.DeriveInstallationId(spki), spki, key.Protection);
    }
}

public enum StateVerdict { Ok, FirstUse, StateTampered, StateMissing, WrongInstallation, ClockRegressed, RestoreEpochRegressed, StaleVersusServer }

/// <summary>
/// Persistent non-secret local state, MACed (HMAC-SHA256) with a key derived inside the protected store, so it cannot be forged or swapped from another installation.
/// Fields: installation id, monotone state counter (incremented on every Observe), time high-water, highest restore epoch seen. Format (ASCII, one line):
/// "HST1|id|counter|highWaterUnix|restoreEpoch|hexMac". Written atomically (temp + rename).
/// Detections: tampered or foreign MAC; the state file deleted while the key exists (StateMissing, not silently treated as new); clock earlier than the high-water; restore epoch (from the database, slice S7) lower than seen;
/// and CompareWithServer: the central service has seen a higher counter than the local file (disk snapshot/VM restore rolled the state back, or a clone ran in parallel and advanced the service view).
/// None of these is a licensing decision here: callers (L4/L6) map a verdict to a policy; this type only reports it. A clone with an intact copy of key and state is undetectable locally (residual 8.1).
/// </summary>
public sealed class InstallationStateTracker
{
    private const string Purpose = "state-mac-v1";
    private readonly string _path;
    private readonly IInstallationKeyHandle _key;
    private readonly string _id;
    private readonly object _gate = new();

    private readonly IFileProbe _probe;

    public InstallationStateTracker(string stateFilePath, IInstallationKeyHandle key, IFileProbe? probe = null)
    {
        _path = Path.GetFullPath(stateFilePath); _key = key; _id = InstallationProofCodec.DeriveInstallationId(key.PublicKeySpki);
        _probe = probe ?? (OperatingSystem.IsWindows() ? new NoProbe() : new LinuxFileProbe());
    }

    private sealed class NoProbe : IFileProbe
    {
        public FileFacts Stat(string path) => new(false, false, false, false, 0, 0, default);
        public uint EffectiveUid => 0;
    }

    public sealed record State(long Counter, DateTimeOffset HighWater, long RestoreEpoch);

    /// <summary>Records one observation. A missing state file ALWAYS reports StateMissing (never first use): the file is created only by InstallationBootstrap, right after the key store reports that it created the key.</summary>
    public (StateVerdict Verdict, State? State) Observe(DateTimeOffset nowUtc, long restoreEpoch)
    {
        lock (_gate)
        using (ProcessLock())
        {
            var cur = Read(out var readVerdict);
            if (readVerdict != StateVerdict.Ok || cur is null) return (readVerdict, null);
            var verdict = StateVerdict.Ok;
            if (nowUtc.ToUnixTimeSeconds() < cur.HighWater.ToUnixTimeSeconds()) verdict = StateVerdict.ClockRegressed;
            else if (restoreEpoch < cur.RestoreEpoch) verdict = StateVerdict.RestoreEpochRegressed;
            // high-waters only ever move forward, even when a regression is reported
            var next = new State(cur.Counter + 1, nowUtc > cur.HighWater ? nowUtc : cur.HighWater, Math.Max(restoreEpoch, cur.RestoreEpoch));
            Write(next);
            return (verdict, next);
        }
    }

    /// <summary>Writes the very first state. Internal on purpose: only InstallationBootstrap calls it, and only when the store created the key. Refuses when a state file already exists.</summary>
    internal (StateVerdict Verdict, State? State) InitializeFirstUse(DateTimeOffset nowUtc, long restoreEpoch)
    {
        lock (_gate)
        using (ProcessLock())
        {
            Read(out var v);
            if (v != StateVerdict.StateMissing) return (v == StateVerdict.Ok ? StateVerdict.StateTampered : v, null);
            var first = new State(1, nowUtc, restoreEpoch);
            Write(first);
            return (StateVerdict.FirstUse, first);
        }
    }

    /// <summary>Cross-process serialisation of read-modify-write (advisory file lock beside the state file).</summary>
    private FileStream ProcessLock()
    {
        var dir = Path.GetDirectoryName(_path)!;
        Directory.CreateDirectory(dir);
        var lockPath = _path + ".lock";
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (true)
        {
            // Like the key store's creation lock: a lock file that is a symlink, not a regular file or owned by someone else is refused (no redirection, no pre-created blocker); POSIX only (Windows relies on the ACL of the directory).
            if (!OperatingSystem.IsWindows())
            {
                var f = _probe.Stat(lockPath);
                if (f.Exists && (f.IsSymlink || !f.IsRegular || f.OwnerUid != _probe.EffectiveUid)) throw new KeyStoreException("state_lock_permissions");
            }
            try { return new FileStream(lockPath, new FileStreamOptions { Mode = FileMode.OpenOrCreate, Access = FileAccess.ReadWrite, Share = FileShare.None, UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite }); }
            catch (IOException) when (DateTime.UtcNow < deadline) { Thread.Sleep(10); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new KeyStoreException(e is IOException ? "state_lock_timeout" : "state_lock_unavailable"); }
        }
    }

    /// <summary>Hook for L6: the service reports the highest counter it has seen for this installation; a local counter below it means the local state was rolled back or a clone advanced the service view.</summary>
    public StateVerdict CompareWithServer(long serverCounter)
    {
        lock (_gate)
        using (ProcessLock())
        {
            var cur = Read(out var v);
            if (v != StateVerdict.Ok || cur is null) return v;
            return cur.Counter < serverCounter ? StateVerdict.StaleVersusServer : StateVerdict.Ok;
        }
    }

    private string Mac(string body) => Convert.ToHexString(HMACSHA256.HashData(_key.DeriveSubKey(Purpose), Encoding.ASCII.GetBytes(body)));

    private State? Read(out StateVerdict verdict)
    {
        verdict = StateVerdict.Ok;
        string text;
        try
        {
            var fi = new FileInfo(_path);
            if (!fi.Exists) { verdict = StateVerdict.StateMissing; return null; }
            if (fi.LinkTarget is not null || fi.Length > 512) { verdict = StateVerdict.StateTampered; return null; }
            text = File.ReadAllText(_path, Encoding.ASCII);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { verdict = StateVerdict.StateTampered; return null; }
        var p = text.Split('|');
        if (p.Length != 6 || p[0] != "HST1") { verdict = StateVerdict.StateTampered; return null; }
        var body = string.Join('|', p[..5]);
        var expected = Encoding.ASCII.GetBytes(Mac(body));
        if (!CryptographicOperations.FixedTimeEquals(expected, Encoding.ASCII.GetBytes(p[5].ToUpperInvariant())) || p[5] != p[5].ToUpperInvariant()) { verdict = StateVerdict.StateTampered; return null; }
        if (p[1] != _id) { verdict = StateVerdict.WrongInstallation; return null; }
        if (!long.TryParse(p[2], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var counter)
            || !long.TryParse(p[3], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var hw)
            || !long.TryParse(p[4], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var epoch)) { verdict = StateVerdict.StateTampered; return null; }
        return new State(counter, DateTimeOffset.FromUnixTimeSeconds(hw), epoch);
    }

    private void Write(State s)
    {
        var body = $"HST1|{_id}|{s.Counter}|{s.HighWater.ToUnixTimeSeconds()}|{s.RestoreEpoch}";
        var dir = Path.GetDirectoryName(_path)!;
        Directory.CreateDirectory(dir);
        var tmp = Path.Combine(dir, ".state." + Guid.NewGuid().ToString("N") + ".tmp");
        using (var fs = new FileStream(tmp, new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None, UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite }))
        {
            fs.Write(Encoding.ASCII.GetBytes(body + "|" + Mac(body)));
            fs.Flush(true);
        }
        File.Move(tmp, _path, overwrite: true);
    }
}

/// <summary>The only way first-use state comes into existence: the state file is initialised exactly when the key store reports that it created the key. An existing key with a missing state file is StateMissing (fail closed, support-assisted recovery), so deleting the state file never resets the high-waters.</summary>
public static class InstallationBootstrap
{
    public sealed record Result(IInstallationKeyHandle Key, InstallationStateTracker Tracker, StateVerdict Verdict, bool KeyCreated);

    public static Result OpenOrCreate(IProtectedKeyStore store, string stateFilePath, DateTimeOffset nowUtc, long restoreEpoch)
    {
        var c = store.GetOrCreate();
        var tracker = new InstallationStateTracker(stateFilePath, c.Handle);
        var verdict = c.Created ? tracker.InitializeFirstUse(nowUtc, restoreEpoch).Verdict : tracker.Observe(nowUtc, restoreEpoch).Verdict;
        return new Result(c.Handle, tracker, verdict, c.Created);
    }
}
