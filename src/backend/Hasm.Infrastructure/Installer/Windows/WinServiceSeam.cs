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
}

/// <summary>Production seam over advapi32. Opens the manager with connect rights only and the service with only the right each call needs. NOT VERIFIED except by the guarded Windows test (non-existent service name only).</summary>
public sealed class Win32Services : IWinServices
{
    internal const int ErrorServiceDoesNotExist = 1060, ErrorServiceCannotAcceptCtrl = 1061, ErrorServiceNotActive = 1062, ErrorServiceMarkedForDelete = 1072;
    private const uint ScManagerConnect = 1, ServiceQueryStatus = 4, ServiceStop = 0x20, DeleteRight = 0x10000;

    public WinServiceOutcome Query(string name) => With(name, ServiceQueryStatus, h => ReadState(h));

    public WinServiceOutcome RequestStop(string name) => With(name, ServiceStop | ServiceQueryStatus, h =>
    {
        if (!Native.ControlService(h, 1 /* SERVICE_CONTROL_STOP */, out var st)) return new(WinServiceState.Other, Marshal.GetLastWin32Error());
        return new(MapState(st.CurrentState), 0);
    });

    public WinServiceOutcome Delete(string name) => With(name, DeleteRight, h => Native.DeleteService(h) ? new(WinServiceState.Other, 0) : new(WinServiceState.Other, Marshal.GetLastWin32Error()));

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

        [DllImport("advapi32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool DeleteService(IntPtr service);

        [DllImport("advapi32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool CloseServiceHandle(IntPtr handle);
    }
}
