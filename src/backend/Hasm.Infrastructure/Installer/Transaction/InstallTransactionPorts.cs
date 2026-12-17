namespace Hasm.Infrastructure.Installer.Transaction;

/// <summary>What a probe observed about one path. Null from <see cref="IInstallFileSystem.Probe"/> means the answer could not be obtained (fail closed).</summary>
public sealed record FsFacts(bool Exists, bool IsDirectory, bool IsReparsePoint, bool IsEmptyDirectory);

/// <summary>
/// Q-L20 (recovered from the LW-M12 installer branch, reconciled): the file system as the install transaction sees it. To be implemented by the OS slice (handle-based, no reparse traversal, create-NEW semantics; NOT VERIFIED on Windows); faked in tests.
/// It extends <see cref="IExistingAreaProbe"/> so the existing gate classes read through the same port. Mutating members return false when the operation did not happen; they never throw for an expected refusal.
/// The uninstall has its own port family (<see cref="IUninstallOps"/>, <see cref="UninstallRunner"/>); there is no second uninstall here.
/// </summary>
public interface IInstallFileSystem : IExistingAreaProbe
{
    FsFacts? Probe(string path);
    /// <summary>True when any directory between the drive root and the path (exclusive) is a junction or symbolic link; null when unknown.</summary>
    bool? AncestorReparsePoint(string path);
    /// <summary>Creates the directory only when nothing exists at the path (create-new). False when it exists or cannot be created.</summary>
    bool CreateDirectoryExclusive(string path);
    /// <summary>Creates the file only when nothing exists at the path (create-new). Preserved-set markers and program files only: the settings file goes through <see cref="IInstallConfigFiles"/>.</summary>
    bool WriteFileExclusive(string path, byte[] content);
    /// <summary>Replaces the content of an existing plain file (program tree only; the transaction decides first).</summary>
    bool OverwriteFile(string path, byte[] content);
    /// <summary>Removes the plain file at <paramref name="path"/> only when its content hash equals <paramref name="sha256Hex"/> (lower-case hex), deciding and deleting through the SAME open handle (no window between the check and the delete). False when anything differs, is a link or a folder, or cannot be established.</summary>
    bool RemoveFileIfSha256(string path, string sha256Hex);
    bool RemoveFile(string path);
    bool RemoveEmptyDirectory(string path);
    /// <summary>All bytes of a plain file up to <paramref name="maxBytes"/>, or null when unreadable or larger.</summary>
    byte[]? ReadAllBytes(string path, int maxBytes);
}

/// <summary>Applies one planned ACL (create nothing; break inheritance, set owner and entries) and reads it back. Read-back is the only evidence an apply worked.</summary>
public interface IAclApplier : IAclReader
{
    bool Apply(string path, DirectoryAcl plan);
}

public sealed record ServiceSpec(string Name, string Account, string BinaryPath, string LogDirectory);

public interface IServiceController
{
    /// <summary>True, false, or null when unknown (fail closed).</summary>
    bool? Exists(string name);
    /// <summary>True when the service is running, false when stopped, null when unknown (fail closed). Read before an upgrade or repair stops the service so that the prior state can be restored (review M2).</summary>
    bool? IsRunning(string name);
    /// <summary>The current registration (binary path, account, log directory) or null when unknown; read before <see cref="Configure"/> so a failed upgrade restores it (review M2).</summary>
    ServiceSpec? Current(string name);
    bool Register(ServiceSpec spec);
    bool Configure(ServiceSpec spec);
    bool Start(string name);
    bool Stop(string name);
    bool Unregister(string name);
}

/// <summary>The append-only install journal (a hash chain, <see cref="InstallJournalChain"/>), stored OUTSIDE the preserved areas by the OS slice. Entries() is null when unreadable.</summary>
public interface IInstallJournal
{
    IReadOnlyList<InstallJournalEntry>? Entries();
    bool Append(InstallJournalEntry entry);
}

/// <summary>The ports as one bundle. <paramref name="Config"/> is the C22 settings-file port: the only writer of the settings file.</summary>
public sealed record InstallPorts(IInstallFileSystem Files, IAclApplier Acls, IServiceController Services, IInstallJournal Journal, IInstallConfigFiles Config, IInstallLock? Lock = null);

/// <summary>The outcome of trying to take the install lock: <see cref="Held"/> is the lock (dispose to release); null with <see cref="Busy"/> true means another install holds it, null with Busy false means the lock could not be established (fail closed).</summary>
public sealed record InstallLockAttempt(IDisposable? Held, bool Busy);

/// <summary>
/// Q-L32: the cross-process lock of the install journal. <see cref="InstallTransaction.Apply"/> and <see cref="InstallTransaction.Recover"/> take it before the first read of the journal and hold it for the whole transaction,
/// so two installers can never interleave appends or mutations. A crashed holder releases it (the OS closes its handle). When no lock port is supplied the transaction runs without one: production wiring must supply it.
/// </summary>
public interface IInstallLock
{
    InstallLockAttempt TryAcquire();
}

public sealed record ProgramFile(string RelativePath, byte[] Content);

/// <summary>
/// What to install. <see cref="Settings"/> and <see cref="Preflight"/> feed the C22 <see cref="InstallConfigurator"/> (E3 preflight with validated TLS, content guard, read-back, rollback of a partial create); both are required for a fresh install and ignored by upgrade and repair (they write no settings); there is no raw settings-bytes input and no
/// second settings writer. There is no key, credential or licence input: the installer creates no key material.
/// </summary>
public sealed record InstallRequest(InstallLayout Layout, InstallOperation Operation, IReadOnlyList<ProgramFile> ProgramFiles, InstallSettingsRequest? Settings, IReadOnlyList<PreflightCheck>? Preflight, Guid SetId, string ProgramVersion);

public sealed record InstallResult(bool Success, string Code, string Step, bool RolledBack, IReadOnlyList<string> Problems, InstallJournalEntry? JournalHead);
