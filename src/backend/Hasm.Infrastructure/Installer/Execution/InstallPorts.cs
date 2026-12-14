namespace Hasm.Infrastructure.Installer.Execution;

/// <summary>What a probe observed about one path. Null from <see cref="IInstallFileSystem.Probe"/> means the answer could not be obtained (fail closed).</summary>
public sealed record FsFacts(bool Exists, bool IsDirectory, bool IsReparsePoint, bool IsEmptyDirectory);

/// <summary>
/// Phase 4.5 E4 execution slice: the file system as the install and uninstall executors see it. Implemented by the OS slice (handle-based, no reparse traversal, create-NEW semantics, NOT VERIFIED on Windows); faked in tests.
/// It extends <see cref="IExistingAreaProbe"/> so the existing gate classes can read through the same port. Mutating members return false when the operation did not happen; they never throw for an expected refusal.
/// </summary>
public interface IInstallFileSystem : IExistingAreaProbe
{
    FsFacts? Probe(string path);
    /// <summary>True when any directory between the drive root and the path (exclusive) is a junction or symbolic link; null when unknown.</summary>
    bool? AncestorReparsePoint(string path);
    /// <summary>Creates the directory only when nothing exists at the path (create-new). False when it exists or cannot be created.</summary>
    bool CreateDirectoryExclusive(string path);
    /// <summary>Creates the file only when nothing exists at the path (create-new).</summary>
    bool WriteFileExclusive(string path, byte[] content);
    /// <summary>Replaces the content of an existing plain file (program tree only; the executor decides first).</summary>
    bool OverwriteFile(string path, byte[] content);
    bool RemoveFile(string path);
    bool RemoveEmptyDirectory(string path);
    /// <summary>All bytes of a plain file up to <paramref name="maxBytes"/>, or null when unreadable or larger.</summary>
    byte[]? ReadAllBytes(string path, int maxBytes);
    /// <summary>Atomic same-volume rename of a directory to a path that does not exist (used by the uninstall to move the program tree aside). False when it did not happen.</summary>
    bool MoveDirectory(string from, string to);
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
    bool Register(ServiceSpec spec);
    bool Configure(ServiceSpec spec);
    bool Stop(string name);
    bool Unregister(string name);
}

/// <summary>The append-only install journal (a hash chain, <see cref="InstallJournalChain"/>), stored OUTSIDE the preserved areas by the OS slice. Entries() is null when unreadable.</summary>
public interface IInstallJournal
{
    IReadOnlyList<InstallJournalEntry>? Entries();
    bool Append(InstallJournalEntry entry);
}

/// <summary>The four ports as one bundle.</summary>
public sealed record InstallPorts(IInstallFileSystem Files, IAclApplier Acls, IServiceController Services, IInstallJournal Journal);

public sealed record ProgramFile(string RelativePath, byte[] Content);

/// <summary>
/// What to install. <see cref="SettingsFile"/> is the initial non-secret settings content (checked by <see cref="SettingsContentGuard"/>). There is no key, credential or licence input: the installer creates no key material.
/// </summary>
public sealed record InstallRequest(InstallLayout Layout, InstallOperation Operation, IReadOnlyList<ProgramFile> ProgramFiles, byte[] SettingsFile, Guid SetId, string ProgramVersion);

public sealed record InstallResult(bool Success, string Code, string Step, bool RolledBack, IReadOnlyList<string> Problems, InstallJournalEntry? JournalHead);
