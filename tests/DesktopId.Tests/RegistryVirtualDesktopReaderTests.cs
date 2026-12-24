using DesktopId;
using Xunit;

namespace DesktopId.Tests;

public sealed class RegistryVirtualDesktopReaderTests
{
    [Fact]
    public void ParseSnapshot_WhenRegistryValuesMissing_DefaultsToDesktopOne()
    {
        VirtualDesktopInfo info = RegistryVirtualDesktopReader.ParseSnapshot(null, null);

        Assert.Equal(1, info.Index);
        Assert.Equal(1, info.TotalCount);
        Assert.Null(info.Id);
        Assert.Null(info.CustomName);
        Assert.Equal("1", info.DisplayNumber);
        Assert.Equal("Desktop ID — Desktop 1", info.FormatTooltip());
    }

    [Fact]
    public void ParseSnapshot_WithMultipleDesktops_ReturnsOneBasedActiveIndex()
    {
        Guid g1 = Guid.NewGuid();
        Guid g2 = Guid.NewGuid();
        Guid g3 = Guid.NewGuid();
        byte[] ids = CombineGuids(g1, g2, g3);

        VirtualDesktopInfo info = RegistryVirtualDesktopReader.ParseSnapshot(
            ids,
            g2.ToByteArray(),
            id => id == g2 ? "Work" : null);

        Assert.Equal(2, info.Index);
        Assert.Equal(3, info.TotalCount);
        Assert.Equal(g2, info.Id);
        Assert.Equal("Work", info.CustomName);
        Assert.Equal("2", info.DisplayNumber);
        Assert.Equal("Desktop ID — Desktop 2: Work", info.FormatTooltip());
    }

    [Fact]
    public void ParseSnapshot_WhenDesktopsReordered_UpdatesIndexToMatchOrder()
    {
        Guid g1 = Guid.NewGuid();
        Guid g2 = Guid.NewGuid();
        Guid g3 = Guid.NewGuid();
        byte[] reorderedIds = CombineGuids(g2, g1, g3);

        VirtualDesktopInfo info = RegistryVirtualDesktopReader.ParseSnapshot(
            reorderedIds,
            g2.ToByteArray());

        Assert.Equal(1, info.Index);
        Assert.Equal(3, info.TotalCount);
        Assert.Equal(g2, info.Id);
    }

    [Fact]
    public void ParseSnapshot_WhenCurrentGuidUnmatched_FallsBackToFirstDesktop()
    {
        Guid g1 = Guid.NewGuid();
        Guid g2 = Guid.NewGuid();
        Guid unknown = Guid.NewGuid();
        byte[] ids = CombineGuids(g1, g2);

        VirtualDesktopInfo info = RegistryVirtualDesktopReader.ParseSnapshot(
            ids,
            unknown.ToByteArray());

        Assert.Equal(1, info.Index);
        Assert.Equal(2, info.TotalCount);
        Assert.Equal(g1, info.Id);
    }

    [Fact]
    public void ParseSnapshot_WithTrailingPartialBytes_IgnoresMalformedRemainder()
    {
        Guid g1 = Guid.NewGuid();
        Guid g2 = Guid.NewGuid();
        byte[] valid = CombineGuids(g1, g2);
        byte[] withTrailingGarbage = [.. valid, 0x01, 0x02, 0x03];

        VirtualDesktopInfo info = RegistryVirtualDesktopReader.ParseSnapshot(
            withTrailingGarbage,
            g2.ToByteArray());

        Assert.Equal(2, info.Index);
        Assert.Equal(2, info.TotalCount);
        Assert.Equal(g2, info.Id);
    }

    [Fact]
    public void FormatTooltip_WithVeryLongCustomName_TruncatesWithinNotifyIconLimit()
    {
        string longName = new('A', 120);
        var info = new VirtualDesktopInfo(3, 4, Guid.NewGuid(), longName);

        string tooltip = info.FormatTooltip();

        Assert.True(tooltip.Length <= VirtualDesktopInfo.DefaultMaxTooltipLength);
        Assert.StartsWith("Desktop ID — Desktop 3: ", tooltip);
        Assert.EndsWith("…", tooltip);
    }

    [Theory]
    [InlineData(6, 1, 7601, false)]   // Windows 7 SP1
    [InlineData(6, 3, 9600, false)]   // Windows 8.1
    [InlineData(10, 0, 10240, false)] // Windows 10 1507
    [InlineData(10, 0, 10586, false)] // Windows 10 1511
    [InlineData(10, 0, 14393, true)]  // Windows 10 1607 (minimum)
    [InlineData(10, 0, 19045, true)]  // Windows 10 22H2
    [InlineData(10, 0, 22000, true)]  // Windows 11 21H2
    [InlineData(10, 0, 26300, true)]  // Windows 11 Insider
    [InlineData(11, 0, 0, true)]      // Future Windows major version
    public void IsSupportedWindowsVersion_EnforcesLowerBoundOnly(int major, int minor, int build, bool expected)
    {
        bool actual = Program.IsSupportedWindowsVersion(new Version(major, minor, build));

        Assert.Equal(expected, actual);
    }

    private static byte[] CombineGuids(params Guid[] guids)
    {
        byte[] buffer = new byte[guids.Length * 16];
        for (int i = 0; i < guids.Length; i++)
        {
            guids[i].TryWriteBytes(buffer.AsSpan(i * 16, 16));
        }

        return buffer;
    }
}
