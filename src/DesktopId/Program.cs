namespace DesktopId;

internal static class Program
{
    private const string SingleInstanceMutexName = @"Local\DesktopId_SingleInstance";
    internal const int MinimumSupportedWindowsBuild = 14393; // Windows 10 version 1607

    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();

        if (!IsSupportedWindowsVersion())
        {
            MessageBox.Show(
                "Desktop ID requires Windows 10 (version 1607) or newer.",
                "Unsupported Windows Version",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            return;
        }

        using var mutex = new Mutex(
            initiallyOwned: true,
            name: SingleInstanceMutexName,
            out bool createdNew);

        if (!createdNew)
        {
            return;
        }

        Application.SetColorMode(SystemColorMode.System);
        using var virtualDesktopMonitor = new RegistryVirtualDesktopMonitor();
        Application.Run(new TrayApplicationContext(virtualDesktopMonitor));
    }

    internal static bool IsSupportedWindowsVersion(Version? osVersion = null)
    {
        if (osVersion is null)
        {
            return OperatingSystem.IsWindowsVersionAtLeast(10, 0, MinimumSupportedWindowsBuild);
        }

        return osVersion.Major > 10
            || (osVersion.Major == 10 && osVersion.Minor > 0)
            || (osVersion.Major == 10 && osVersion.Minor == 0 && osVersion.Build >= MinimumSupportedWindowsBuild);
    }
}
