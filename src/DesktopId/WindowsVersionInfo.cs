using Microsoft.Win32;

namespace DesktopId;

internal static class WindowsVersionInfo
{
    private const string CurrentVersionRegistryPath = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";
    private const int Windows11MinimumBuild = 22000;

    public static string GetDetectedWindowsVersion()
    {
        Version osVersion = Environment.OSVersion.Version;
        string? displayVersion = null;
        int? ubr = null;

        try
        {
            using RegistryKey? key = Registry.LocalMachine.OpenSubKey(CurrentVersionRegistryPath);
            displayVersion = key?.GetValue("DisplayVersion") as string;
            if (key?.GetValue("UBR") is int ubrValue && ubrValue >= 0)
            {
                ubr = ubrValue;
            }
        }
        catch
        {
            // Fall back to Environment.OSVersion.Version only.
        }

        return Format(osVersion, displayVersion, ubr);
    }

    internal static string Format(Version osVersion, string? displayVersion = null, int? ubr = null)
    {
        ArgumentNullException.ThrowIfNull(osVersion);

        string? normalizedDisplay = string.IsNullOrWhiteSpace(displayVersion) ? null : displayVersion.Trim();
        string buildPart = ubr is int revision
            ? $"{osVersion.Build}.{revision}"
            : osVersion.Build.ToString();

        if (osVersion.Major == 10 && osVersion.Minor == 0)
        {
            string edition = osVersion.Build >= Windows11MinimumBuild ? "Windows 11" : "Windows 10";
            return normalizedDisplay is not null
                ? $"{edition} {normalizedDisplay} (Build {buildPart})"
                : $"{edition} (Build {buildPart})";
        }

        string versionString = ubr is int futureRevision
            ? $"{osVersion.Major}.{osVersion.Minor}.{osVersion.Build}.{futureRevision}"
            : $"{osVersion.Major}.{osVersion.Minor}.{osVersion.Build}";

        return normalizedDisplay is not null
            ? $"Windows {normalizedDisplay} ({versionString})"
            : $"Windows ({versionString})";
    }
}
