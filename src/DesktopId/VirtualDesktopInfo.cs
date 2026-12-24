namespace DesktopId;

internal sealed record VirtualDesktopInfo(
    int Index,
    int TotalCount,
    Guid? Id,
    string? CustomName)
{
    public const int DefaultMaxTooltipLength = 63;

    public static VirtualDesktopInfo Default { get; } = new(
        Index: 1,
        TotalCount: 1,
        Id: null,
        CustomName: null);

    public string DisplayNumber => Index.ToString();

    public string FormatTooltip(int maxLength = DefaultMaxTooltipLength)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxLength, 1);

        string fullText = string.IsNullOrWhiteSpace(CustomName)
            ? $"Desktop ID — Desktop {Index}"
            : $"Desktop ID — Desktop {Index}: {CustomName.Trim()}";

        if (fullText.Length <= maxLength)
        {
            return fullText;
        }

        if (maxLength == 1)
        {
            return "…";
        }

        return $"{fullText[..(maxLength - 1)].TrimEnd()}…";
    }
}
