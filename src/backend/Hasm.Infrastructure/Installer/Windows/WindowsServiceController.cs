using Hasm.Infrastructure.Installer.Transaction;

namespace Hasm.Infrastructure.Installer.Windows;

/// <summary>
/// Q-L22: OS slice of <see cref="IServiceController"/> for the ONE service of the layout (over <see cref="IWinServices"/>, <see cref="Win32Services"/> in production). Registration runs under the VIRTUAL service account
/// <c>NT SERVICE\&lt;name&gt;</c> with NO password (a spec with any other account, name or an unusable binary path is refused: false, nothing changed); the binary path is validated by <see cref="WindowsPathRules"/> and quoted.
/// <see cref="Exists"/>, <see cref="IsRunning"/> and <see cref="Current"/> answer null when the truth is not established (fail closed; a stop or start pending state is "unknown", not a guess). <see cref="Stop"/> and
/// <see cref="Unregister"/> reuse the reviewed polling logic of <see cref="WindowsUninstallOps"/> (one implementation). <see cref="Start"/> requests a start only for a stopped service and waits a bounded number of polls
/// for Running. The log directory is not service-manager state (the service reads it from its settings): <see cref="Current"/> reports the layout's value and <see cref="Configure"/> ignores it. Real service creation needs
/// administrator rights and is NOT RUN anywhere in the tests (fake seam only). Not verified on a real host.
/// </summary>
public sealed class WindowsServiceController : IServiceController
{
    private readonly IWinServices _services;
    private readonly InstallLayout _layout;
    private readonly WindowsUninstallOps _ops;
    private readonly int _startPolls;
    private readonly TimeSpan _pollInterval;
    private readonly Action<TimeSpan> _delay;

    public WindowsServiceController(IWinFs fs, IWinServices services, InstallLayout layout, int startPolls = WindowsUninstallOps.DefaultStopPolls, TimeSpan? pollInterval = null, Action<TimeSpan>? delay = null)
    {
        _services = services ?? throw new ArgumentNullException(nameof(services));
        _layout = layout ?? throw new ArgumentNullException(nameof(layout));
        if (startPolls < 1) throw new ArgumentOutOfRangeException(nameof(startPolls));
        _pollInterval = pollInterval ?? WindowsUninstallOps.DefaultPollInterval; _delay = delay ?? Thread.Sleep; _startPolls = startPolls;
        _ops = new WindowsUninstallOps(fs, services, layout.ServiceName, startPolls, _pollInterval, _delay);
    }

    /// <summary>The virtual account of a service name: the only account the installer registers a service under.</summary>
    public static string VirtualAccount(string serviceName) => @"NT SERVICE\" + serviceName;

    private bool OwnService(string name) => string.Equals(name, _layout.ServiceName, StringComparison.Ordinal);

    public bool? Exists(string name)
    {
        if (!OwnService(name)) return null;
        var q = _services.Query(name);
        if (!q.Ok) return null;
        return q.State != WinServiceState.NotInstalled;
    }

    public bool? IsRunning(string name)
    {
        if (!OwnService(name)) return null;
        var q = _services.Query(name);
        if (!q.Ok) return null;
        return q.State switch { WinServiceState.Running => true, WinServiceState.Stopped => false, _ => null };     // not installed, pending or unknown: not established
    }

    public ServiceSpec? Current(string name)
    {
        if (!OwnService(name)) return null;
        var c = _services.QueryConfig(name);
        if (!c.Ok || c.Binary is null || c.Account is null) return null;
        return new ServiceSpec(name, c.Account, StripQuotes(c.Binary), _layout.LogsDir);
    }

    public bool Register(ServiceSpec spec) => Acceptable(spec) is { } binary && _services.Create(spec.Name, binary, spec.Account).Ok;

    public bool Configure(ServiceSpec spec) => Acceptable(spec) is { } binary && _services.ChangeConfig(spec.Name, binary, spec.Account).Ok;

    public bool Start(string name)
    {
        if (!OwnService(name)) return false;
        var q = _services.Query(name);
        if (!q.Ok) return false;
        if (q.State == WinServiceState.Running) return true;
        if (q.State != WinServiceState.Stopped && q.State != WinServiceState.StartPending) return false;
        if (q.State == WinServiceState.Stopped)
        {
            var r = _services.RequestStart(name);
            if (!r.Ok && r.Error != Win32Services.ErrorServiceAlreadyRunning) return false;
        }
        for (var i = 0; i < _startPolls; i++)
        {
            var s = _services.Query(name);
            if (!s.Ok) return false;
            if (s.State == WinServiceState.Running) return true;
            if (s.State != WinServiceState.StartPending) return false;                                  // fell back to stopped or anything else: the start failed
            _delay(_pollInterval);
        }
        return false;
    }

    public bool Stop(string name)
    {
        if (!OwnService(name)) return false;
        try { _ops.StopService(); return true; } catch (InvalidOperationException) { return false; }
    }

    public bool Unregister(string name)
    {
        if (!OwnService(name)) return false;
        try { _ops.UnregisterService(); return true; } catch (InvalidOperationException) { return false; }
    }

    /// <summary>The quoted binary path when the spec is one this layout may register, else null.</summary>
    private string? Acceptable(ServiceSpec? spec)
    {
        if (spec is null || !OwnService(spec.Name)) return null;
        if (!string.Equals(spec.Account, VirtualAccount(_layout.ServiceName), StringComparison.OrdinalIgnoreCase)) return null;      // virtual account only, never a user account, never a password
        var bin = WindowsPathRules.Validate(spec.BinaryPath);
        if (!bin.Ok || !WindowsPathRules.IsSameOrUnderNormalized(_layout.ProgramRoot, bin.Normalized) || WindowsPathRules.IsSame(_layout.ProgramRoot, bin.Normalized)) return null;
        return "\"" + bin.Normalized + "\"";
    }

    private static string StripQuotes(string s) => s.Length >= 2 && s[0] == '"' && s[^1] == '"' ? s[1..^1] : s;
}
