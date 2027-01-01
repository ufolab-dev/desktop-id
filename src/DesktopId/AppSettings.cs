namespace DesktopId;

internal sealed record AppSettings(
    TrayIconStyle IconStyle = AppSettings.DefaultIconStyle,
    bool HighlightOnSwitch = AppSettings.DefaultHighlightOnSwitch,
    int HighlightDurationMs = AppSettings.DefaultHighlightDurationMs)
{
    public const TrayIconStyle DefaultIconStyle = TrayIconStyle.DesktopTaskbar;
    public const bool DefaultHighlightOnSwitch = true;
    public const int DefaultHighlightDurationMs = 500;
    public const int MinHighlightDurationMs = 50;
    public const int MaxHighlightDurationMs = 10_000;

    public static int NormalizeHighlightDurationMs(int? durationMs) =>
        durationMs is null or <= 0
            ? DefaultHighlightDurationMs
            : Math.Clamp(durationMs.Value, MinHighlightDurationMs, MaxHighlightDurationMs);
}
