using Hasm.Infrastructure.Installer.Transaction;

namespace Hasm.Infrastructure.Installer.Windows;

/// <summary>
/// Q-L32: OS slice of <see cref="IInstallLock"/>: an exclusive handle (no sharing) of a small lock file next to the install journal, held for the whole transaction. A second process (or a second instance in the same process) that tries to
/// open it fails with a sharing violation and is reported as busy; when the holder dies the OS closes its handle and the lock is free again (the file stays, it holds nothing). The lock file is created new by the first holder (create-new, location
/// verified); anything else that prevents opening it (access denied, a link, a directory, an unexpected location) is reported as "not established" and the transaction refuses. The path may not lie in the program, config, secrets, data or
/// logs folder. The file itself carries no data and is never read, so a planted file can at worst stop an install (fail closed). Not verified on a real host except by the guarded test.
/// </summary>
public sealed class WindowsInstallLock : IInstallLock
{
    private readonly IWinFs _fs;
    private readonly string _path;

    public WindowsInstallLock(IWinFs fs, InstallLayout layout, string lockFile)
    {
        _fs = fs ?? throw new ArgumentNullException(nameof(fs));
        ArgumentNullException.ThrowIfNull(layout);
        var n = WinPaths.Normalize(lockFile) ?? throw new ArgumentException("The lock path is not an acceptable local path.", nameof(lockFile));
        foreach (var protectedDir in new[] { layout.ProgramRoot, layout.ConfigDir, layout.SecretsDir, layout.DataDir, layout.LogsDir })
            if (WindowsPathRules.IsSameOrUnderNormalized(protectedDir, n)) throw new ArgumentException("The lock file must live outside the preserved areas and the program folder.", nameof(lockFile));
        _path = n;
    }

    public InstallLockAttempt TryAcquire()
    {
        if (!AncestorsPlain()) return new InstallLockAttempt(null, false);                         // nothing is opened or created below a link
        var (st, h) = _fs.Open(_path, WinAccess.Read | WinAccess.Write, WinOpenMode.OpenExistingExclusive);
        if (h is null && st is WinStatus.NotFound)
            (st, h) = _fs.Open(_path, WinAccess.Read | WinAccess.Write, WinOpenMode.CreateNew);
        if (h is null) return new InstallLockAttempt(null, st is WinStatus.SharingViolation or WinStatus.AlreadyExists);      // someone else holds it (or just created it): busy
        if (h.Facts() is not { IsReparsePoint: false, IsDirectory: false } || h.FinalPath() is not { } fp || !WinPaths.SameLocation(fp, _path))
        {
            h.Dispose();
            return new InstallLockAttempt(null, false);
        }
        return new InstallLockAttempt(h, false);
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
