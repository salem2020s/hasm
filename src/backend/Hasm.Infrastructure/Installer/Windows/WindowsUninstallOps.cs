namespace Hasm.Infrastructure.Installer.Windows;

/// <summary>
/// OS slice of <see cref="IUninstallOps"/> (Q-L8) for the ONE service of the layout. The runner maps <see cref="IOException"/>, <see cref="UnauthorizedAccessException"/> and <see cref="InvalidOperationException"/> to its stable step-failure code; this class throws
/// exactly those and invents no code of its own. Files: handle-based, no reparse traversal on the leaf, refusal when the resolved location differs from the path (an ancestor link), a link is removed as the link itself and its target is never touched.
/// <see cref="ProbeReparse"/> answers null for whatever it could not establish (the runner then refuses): a leaf that cannot be opened (including a missing one), an ancestor that cannot be opened, an unacceptable path, or a resolved location that differs without a
/// provable link. Service: Stop is idempotent (already stopped or not installed is success), waits a bounded number of polls and fails on timeout; Unregister requires a stopped (or absent) service and treats "already marked for deletion" as done.
/// Not verified on a real Windows host except by the guarded test.
/// </summary>
public sealed class WindowsUninstallOps : IUninstallOps
{
    public const int DefaultStopPolls = 60;
    public static readonly TimeSpan DefaultPollInterval = TimeSpan.FromSeconds(1);

    private readonly IWinFs _fs;
    private readonly IWinServices _services;
    private readonly string _serviceName;
    private readonly int _stopPolls;
    private readonly TimeSpan _pollInterval;
    private readonly Action<TimeSpan> _delay;

    public WindowsUninstallOps(IWinFs fs, IWinServices services, string serviceName, int stopPolls = DefaultStopPolls, TimeSpan? pollInterval = null, Action<TimeSpan>? delay = null)
    {
        _fs = fs ?? throw new ArgumentNullException(nameof(fs));
        _services = services ?? throw new ArgumentNullException(nameof(services));
        if (string.IsNullOrWhiteSpace(serviceName) || serviceName.Length > 256 || serviceName.Any(c => c is '\\' or '/' || char.IsControl(c))) throw new ArgumentException("The service name is not acceptable.", nameof(serviceName));
        if (stopPolls < 1) throw new ArgumentOutOfRangeException(nameof(stopPolls));
        _serviceName = serviceName; _stopPolls = stopPolls; _pollInterval = pollInterval ?? DefaultPollInterval; _delay = delay ?? Thread.Sleep;
    }

    public void StopService()
    {
        // The stop control is sent ONCE: re-sending it on every poll to a service that already accepted it is noise. A service that is still starting (StartPending)
        // cannot accept a control yet (Windows answers ERROR_SERVICE_CANNOT_ACCEPT_CTRL), so it is waited for within the same bounded polls; the same answer to a
        // request is treated as "not yet" and the request is repeated on a later poll. Every other refusal and the timeout fail closed.
        var stopAccepted = false;
        for (var i = 0; i <= _stopPolls; i++)
        {
            var q = _services.Query(_serviceName);
            if (!q.Ok) throw new InvalidOperationException("The service state could not be read (error " + q.Error + ").");
            switch (q.State)
            {
                case WinServiceState.NotInstalled or WinServiceState.Stopped: return;
                case WinServiceState.StopPending or WinServiceState.StartPending: break;
                default:
                    if (stopAccepted) break;
                    var r = _services.RequestStop(_serviceName);
                    if (r.Ok || r.Error == Win32Services.ErrorServiceNotActive) stopAccepted = true;
                    else if (r.Error != Win32Services.ErrorServiceCannotAcceptCtrl) throw new InvalidOperationException("The service refused the stop request (error " + r.Error + ").");
                    break;
            }
            if (i < _stopPolls) _delay(_pollInterval);
        }
        throw new InvalidOperationException("The service did not stop in time.");
    }

    public void UnregisterService()
    {
        var q = _services.Query(_serviceName);
        if (!q.Ok) throw new InvalidOperationException("The service state could not be read (error " + q.Error + ").");
        if (q.State == WinServiceState.NotInstalled) return;
        if (q.State != WinServiceState.Stopped) throw new InvalidOperationException("The service is not stopped; it is not unregistered.");
        var d = _services.Delete(_serviceName);
        if (d.Ok || d.Error is Win32Services.ErrorServiceMarkedForDelete or Win32Services.ErrorServiceDoesNotExist) return;
        throw new InvalidOperationException("The service could not be unregistered (error " + d.Error + ").");
    }

    public void DeleteFile(string path) => WinDelete.Run(_fs, WinPaths.Normalize(path) ?? throw new IOException("The path is not an acceptable local path."), WinDelete.Kind.File, missingIsSuccess: false);

    public void DeleteEmptyDirectory(string path) => WinDelete.Run(_fs, WinPaths.Normalize(path) ?? throw new IOException("The path is not an acceptable local path."), WinDelete.Kind.EmptyDirectory, missingIsSuccess: false);

    public (bool? IsReparsePoint, bool? AncestorReparsePoint) ProbeReparse(string path)
    {
        var n = WinPaths.Normalize(path);
        if (n is null) return (null, null);
        bool? leaf = null; var leafSameLocation = false;
        var li = WinInspect.Leaf(_fs, n);
        if (li.Status == WinStatus.Ok && li.Facts is { } lf) { leaf = lf.IsReparsePoint; leafSameLocation = li.SameLocation == true; }

        bool? ancestor = false;
        foreach (var anc in WinPaths.Ancestors(n))
        {
            var a = WinInspect.Leaf(_fs, anc);
            if (a.Status != WinStatus.Ok || a.Facts is not { } af) { ancestor = null; break; }
            if (af.IsReparsePoint) { ancestor = true; break; }
            if (a.SameLocation != true) { ancestor = null; break; }      // resolved elsewhere without a provable link: unknown
        }
        // a leaf that resolved to another location was reached through something that was not proven: unknown, not "no link"
        if (ancestor == false && leaf is not null && !leafSameLocation) ancestor = null;
        return (leaf, ancestor);
    }
}
