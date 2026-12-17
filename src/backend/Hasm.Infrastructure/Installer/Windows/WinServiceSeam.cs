using System.Runtime.InteropServices;

namespace Hasm.Infrastructure.Installer.Windows;

public enum WinServiceState { NotInstalled = 0, Stopped, StartPending, StopPending, Running, Other }

/// <summary>Result of one service-control call: either a state or a Win32 error number. Error is 0 when the call succeeded.</summary>
public readonly record struct WinServiceOutcome(WinServiceState State, int Error)
{
    public bool Ok => Error == 0;
}

/// <summary>Service control manager access for ONE service name. Faked in unit tests; <see cref="Win32Services"/> is production. Never starts a service.</summary>
public interface IWinServices
{
    WinServiceOutcome Query(string name);
    /// <summary>Requests a stop (SERVICE_CONTROL_STOP) and reports the state returned by the manager.</summary>
    WinServiceOutcome RequestStop(string name);
    /// <summary>Marks the service for deletion (DeleteService).</summary>
    WinServiceOutcome Delete(string name);
    /// <summary>Creates the service (own process, demand start) under the given account with NO password (a virtual account). Q-L22.</summary>
    WinServiceOutcome Create(string name, string quotedBinaryPath, string account);
    /// <summary>Changes the binary path and the account of an existing service (a null password, never a password). Q-L22.</summary>
    WinServiceOutcome ChangeConfig(string name, string quotedBinaryPath, string account);
    /// <summary>Reads the registered binary path (as stored, possibly quoted) and account. Error is non-zero when it could not be read. Q-L22.</summary>
    WinServiceConfig QueryConfig(string name);
    /// <summary>Requests a start (StartService) without waiting. Q-L22.</summary>
    WinServiceOutcome RequestStart(string name);
}

public readonly record struct WinServiceConfig(string? Binary, string? Account, int Error)
{
    public bool Ok => Error == 0;
}

/// <summary>Production seam over advapi32. Opens the manager with connect rights only and the service with only the right each call needs. NOT VERIFIED except by the guarded Windows test (non-existent service name only).</summary>
public sealed class Win32Services : IWinServices
{
    internal const int ErrorServiceDoesNotExist = 1060, ErrorServiceCannotAcceptCtrl = 1061, ErrorServiceNotActive = 1062, ErrorServiceMarkedForDelete = 1072, ErrorServiceAlreadyRunning = 1056, ErrorServiceExists = 1073;
    private const uint ScManagerConnect = 1, ScManagerCreateService = 2, ServiceQueryStatus = 4, ServiceQueryConfig = 1, ServiceChangeConfig = 2, ServiceStart = 0x10, ServiceStop = 0x20, DeleteRight = 0x10000;
    private const uint ServiceWin32OwnProcess = 0x10, ServiceDemandStart = 3, ServiceNoChange = 0xFFFFFFFF, ServiceErrorNormal = 1;

    public WinServiceOutcome Query(string name) => With(name, ServiceQueryStatus, h => ReadState(h));

    public WinServiceOutcome RequestStop(string name) => With(name, ServiceStop | ServiceQueryStatus, h =>
    {
        if (!Native.ControlService(h, 1 /* SERVICE_CONTROL_STOP */, out var st)) return new(WinServiceState.Other, Marshal.GetLastWin32Error());
        return new(MapState(st.CurrentState), 0);
    });

    public WinServiceOutcome Delete(string name) => With(name, DeleteRight, h => Native.DeleteService(h) ? new(WinServiceState.Other, 0) : new(WinServiceState.Other, Marshal.GetLastWin32Error()));

    public WinServiceOutcome Create(string name, string quotedBinaryPath, string account)
    {
        if (!OperatingSystem.IsWindows()) return new(WinServiceState.Other, -1);
        var scm = Native.OpenSCManagerW(null, null, ScManagerCreateService);
        if (scm == IntPtr.Zero) return new(WinServiceState.Other, Marshal.GetLastWin32Error());
        try
        {
            var svc = Native.CreateServiceW(scm, name, name, ServiceQueryStatus | DeleteRight, ServiceWin32OwnProcess, ServiceDemandStart, ServiceErrorNormal, quotedBinaryPath, null, IntPtr.Zero, null, account, null);
            if (svc == IntPtr.Zero) return new(WinServiceState.Other, Marshal.GetLastWin32Error());
            Native.CloseServiceHandle(svc);
            return new(WinServiceState.Stopped, 0);
        }
        finally { Native.CloseServiceHandle(scm); }
    }

    public WinServiceOutcome ChangeConfig(string name, string quotedBinaryPath, string account) => With(name, ServiceChangeConfig, h =>
        Native.ChangeServiceConfigW(h, ServiceNoChange, ServiceNoChange, ServiceNoChange, quotedBinaryPath, null, IntPtr.Zero, null, account, null, null) ? new(WinServiceState.Other, 0) : new(WinServiceState.Other, Marshal.GetLastWin32Error()));

    public WinServiceOutcome RequestStart(string name) => With(name, ServiceStart | ServiceQueryStatus, h =>
        Native.StartServiceW(h, 0, IntPtr.Zero) ? new(WinServiceState.StartPending, 0) : new(WinServiceState.Other, Marshal.GetLastWin32Error()));

    public WinServiceConfig QueryConfig(string name)
    {
        string? bin = null, acct = null; var err = 0;
        var o = With(name, ServiceQueryConfig, h =>
        {
            Native.QueryServiceConfigW(h, IntPtr.Zero, 0, out var needed);
            if (needed == 0 || needed > 1 << 16) return new(WinServiceState.Other, Marshal.GetLastWin32Error());
            var buf = Marshal.AllocHGlobal((int)needed);
            try
            {
                if (!Native.QueryServiceConfigW(h, buf, needed, out _)) return new(WinServiceState.Other, Marshal.GetLastWin32Error());
                var cfg = Marshal.PtrToStructure<QueryServiceConfig>(buf);
                bin = Marshal.PtrToStringUni(cfg.BinaryPathName); acct = Marshal.PtrToStringUni(cfg.ServiceStartName);
                return new(WinServiceState.Other, 0);
            }
            finally { Marshal.FreeHGlobal(buf); }
        });
        err = o.Error;
        if (o.State == WinServiceState.NotInstalled) err = ErrorServiceDoesNotExist;
        return new(bin, acct, err);
    }

    /// <summary>QUERY_SERVICE_CONFIGW (x64 layout through the marshaller).</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct QueryServiceConfig { public uint ServiceType, StartType, ErrorControl; public IntPtr BinaryPathName, LoadOrderGroup; public uint TagId; public IntPtr Dependencies, ServiceStartName, DisplayName; }

    private static WinServiceOutcome ReadState(IntPtr h)
    {
        if (!Native.QueryServiceStatusEx(h, 0 /* SC_STATUS_PROCESS_INFO */, out var s, (uint)Marshal.SizeOf<ServiceStatusProcess>(), out _)) return new(WinServiceState.Other, Marshal.GetLastWin32Error());
        return new(MapState(s.CurrentState), 0);
    }

    internal static WinServiceState MapState(uint s) => s switch { 1 => WinServiceState.Stopped, 2 => WinServiceState.StartPending, 3 => WinServiceState.StopPending, 4 => WinServiceState.Running, _ => WinServiceState.Other };

    private static WinServiceOutcome With(string name, uint serviceRights, Func<IntPtr, WinServiceOutcome> body)
    {
        if (!OperatingSystem.IsWindows()) return new(WinServiceState.Other, -1);
        var scm = Native.OpenSCManagerW(null, null, ScManagerConnect);
        if (scm == IntPtr.Zero) return new(WinServiceState.Other, Marshal.GetLastWin32Error());
        try
        {
            var svc = Native.OpenServiceW(scm, name, serviceRights);
            if (svc == IntPtr.Zero)
            {
                var err = Marshal.GetLastWin32Error();
                return err == ErrorServiceDoesNotExist ? new(WinServiceState.NotInstalled, 0) : new(WinServiceState.Other, err);
            }
            try { return body(svc); } finally { Native.CloseServiceHandle(svc); }
        }
        finally { Native.CloseServiceHandle(scm); }
    }

    /// <summary>SERVICE_STATUS_PROCESS (nine 32-bit fields, 36 bytes), pinned by a unit test.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct ServiceStatusProcess { public uint ServiceType, CurrentState, ControlsAccepted, Win32ExitCode, ServiceSpecificExitCode, CheckPoint, WaitHint, ProcessId, ServiceFlags; }

    /// <summary>SERVICE_STATUS (seven 32-bit fields, 28 bytes), pinned by a unit test.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct ServiceStatus { public uint ServiceType, CurrentState, ControlsAccepted, Win32ExitCode, ServiceSpecificExitCode, CheckPoint, WaitHint; }

    private static class Native
    {
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern IntPtr OpenSCManagerW(string? machine, string? database, uint access);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern IntPtr OpenServiceW(IntPtr scm, string name, uint access);

        [DllImport("advapi32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool QueryServiceStatusEx(IntPtr service, int infoLevel, out ServiceStatusProcess status, uint size, out uint needed);

        [DllImport("advapi32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool ControlService(IntPtr service, uint control, out ServiceStatus status);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern IntPtr CreateServiceW(IntPtr scm, string name, string displayName, uint access, uint serviceType, uint startType, uint errorControl, string binaryPath, string? loadOrderGroup, IntPtr tagId, string? dependencies, string? startName, string? password);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool ChangeServiceConfigW(IntPtr service, uint serviceType, uint startType, uint errorControl, string? binaryPath, string? loadOrderGroup, IntPtr tagId, string? dependencies, string? startName, string? password, string? displayName);

        [DllImport("advapi32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool StartServiceW(IntPtr service, uint argc, IntPtr argv);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool QueryServiceConfigW(IntPtr service, IntPtr config, uint size, out uint needed);

        [DllImport("advapi32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool DeleteService(IntPtr service);

        [DllImport("advapi32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool CloseServiceHandle(IntPtr handle);
    }
}
