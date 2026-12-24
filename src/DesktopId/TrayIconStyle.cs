namespace DesktopId;

public enum TrayIconStyle
{
    DesktopTaskbar,
    StackedDesktops,
    Monitor,
    RoundedBadge,
    Carousel,
    Laptop,
    PlainNumber,
}

internal static class TrayIconStyleExtensions
{
    public static string GetDisplayName(this TrayIconStyle style) => style switch
    {
        TrayIconStyle.DesktopTaskbar => "Desktop + Taskbar",
        TrayIconStyle.StackedDesktops => "Stacked Desktops",
        TrayIconStyle.Monitor => "Monitor",
        TrayIconStyle.RoundedBadge => "Rounded Badge",
        TrayIconStyle.Carousel => "Desktop Carousel",
        TrayIconStyle.Laptop => "Laptop",
        TrayIconStyle.PlainNumber => "Plain Number",
        _ => style.ToString(),
    };
}
