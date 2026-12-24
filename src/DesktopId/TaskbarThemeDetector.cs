using Microsoft.Win32;

namespace DesktopId;

internal static class TaskbarThemeDetector
{
    private const string PersonalizeRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const string SystemUsesLightThemeValue = "SystemUsesLightTheme";

    /// <summary>
    /// Returns true when the Windows taskbar is configured to use the light theme.
    /// Defaults to false (dark taskbar) if the registry value is unavailable.
    /// </summary>
    public static bool IsLightTaskbar()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(PersonalizeRegistryPath);
            object? value = key?.GetValue(SystemUsesLightThemeValue);
            return value is int intValue && intValue == 1;
        }
        catch
        {
            return false;
        }
    }
}
