namespace DesktopId;

internal sealed record AppSettings(TrayIconStyle IconStyle = AppSettings.DefaultIconStyle)
{
    public const TrayIconStyle DefaultIconStyle = TrayIconStyle.DesktopTaskbar;
}
