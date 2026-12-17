using Hasm.Infrastructure.Installer.Transaction;

namespace Hasm.Infrastructure.Installer.Windows;

/// <summary>
/// Q-L22: OS slice of <see cref="IAclApplier"/> (and so of <see cref="IAclReader"/>) over the Q-L8 file seam. Both operations work on an open handle of the DIRECTORY itself (opened without reparse traversal, resolved location checked), so
/// there is no gap between the check and the use: <see cref="Apply"/> writes the plan's owner and a PROTECTED DACL (no inheritance from the parent) to that handle and nothing else; <see cref="Read"/> returns the canonical snapshot
/// (principals as SID strings, locale independent) and null for anything it cannot judge. Apply only touches an existing plain directory: a file, a link, a path below a link, an unresolvable principal or a plan that does not map
/// to a descriptor is refused and nothing is changed. The caller (the transaction) still reads the ACL back and evaluates it against the policy: the read-back is the only evidence an apply worked. Principals of a plan are resolved by
/// <c>resolveSid</c> (SID strings pass through; names go to the OS in production). NOT verified on a real host except by the guarded test, which uses a temporary directory of the current user only.
/// </summary>
public sealed class WindowsAclApplier : IAclApplier
{
    private readonly IWinFs _fs;
    private readonly Func<string, string?> _resolve;

    public WindowsAclApplier(IWinFs fs, Func<string, string?>? resolveSid = null)
    {
        _fs = fs ?? throw new ArgumentNullException(nameof(fs));
        _resolve = resolveSid ?? DefaultResolve;
    }

    public bool Apply(string path, DirectoryAcl plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var n = WinPaths.Normalize(path);
        if (n is null) return false;
        if (WinAclCodec.Encode(plan, _resolve) is not { } enc) return false;
        var (st, h) = _fs.Open(n, WinAccess.Read | WinAccess.WriteSecurity, WinOpenMode.OpenExistingNoFollow);
        if (h is null) return false;
        using (h)
        {
            if (h.Facts() is not { IsDirectory: true, IsReparsePoint: false }) return false;
            if (h.FinalPath() is not { } fp || !WinPaths.SameLocation(fp, n)) return false;
            return h.WriteSecurity(enc.Owner, enc.Dacl) == WinStatus.Ok;
        }
    }

    public DirectoryAcl? Read(string path)
    {
        var n = WinPaths.Normalize(path);
        if (n is null) return null;
        var (st, h) = _fs.Open(n, WinAccess.ReadSecurity, WinOpenMode.OpenExistingNoFollow);
        if (h is null) return null;
        using (h)
        {
            if (h.Facts() is not { IsDirectory: true, IsReparsePoint: false }) return null;
            if (h.FinalPath() is not { } fp || !WinPaths.SameLocation(fp, n)) return null;
            return WinAclCodec.Decode(h.ReadSecurity());
        }
    }

    /// <summary>A SID string is used as is; any other principal is translated by the operating system (null when it cannot be resolved, which refuses the apply, and always null off Windows).</summary>
    internal static string? DefaultResolve(string principal)
    {
        if (string.IsNullOrWhiteSpace(principal)) return null;
        if (AclPrincipals.IsSid(principal)) return principal.Trim();
        return OperatingSystem.IsWindows() ? TranslateOnWindows(principal.Trim()) : null;
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static string? TranslateOnWindows(string account)
    {
        try { return ((System.Security.Principal.SecurityIdentifier)new System.Security.Principal.NTAccount(account).Translate(typeof(System.Security.Principal.SecurityIdentifier))).Value; }
        catch (Exception ex) when (ex is ArgumentException or System.Security.Principal.IdentityNotMappedException or SystemException) { return null; }
    }
}
