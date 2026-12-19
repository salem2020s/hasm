using Hasm.Infrastructure.Installer;

namespace Hasm.Installer.WindowsTests;

/// <summary>Fail closed: this project runs only on a real Windows host; run anywhere else, every test FAILS with this message instead of passing or skipping.</summary>
internal static class WindowsHostRequired
{
    public static void Check() => Assert.True(OperatingSystem.IsWindows(), "Hasm.Installer.WindowsTests requires a real Windows host (handle semantics, junctions, service control manager); run it in the Windows target validation.");

    /// <summary>The default installer layout request, identical to <c>InstallerLayoutTests.Default()</c> of the unit project (copied so this project needs no test-project reference).</summary>
    public static LayoutRequest DefaultLayoutRequest() => LayoutRequest.FromDefaults(@"C:\Program Files", @"C:\ProgramData", [@"C:\Program Files", @"C:\Program Files (x86)"]);
}
