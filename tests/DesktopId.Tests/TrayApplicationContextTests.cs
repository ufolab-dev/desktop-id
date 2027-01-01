using DesktopId;
using Xunit;

namespace DesktopId.Tests;

public sealed class TrayApplicationContextTests
{
    [Fact]
    public void IsDesktopSwitch_DifferentIds_ReturnsTrue()
    {
        var first = new VirtualDesktopInfo(1, 2, Guid.Parse("11111111-1111-1111-1111-111111111111"), null);
        var second = new VirtualDesktopInfo(2, 2, Guid.Parse("22222222-2222-2222-2222-222222222222"), null);

        Assert.True(TrayApplicationContext.IsDesktopSwitch(first, second));
    }

    [Fact]
    public void IsDesktopSwitch_SameIdAndIndexWhenRenamedOrTotalCountChanged_ReturnsFalse()
    {
        Guid id = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var original = new VirtualDesktopInfo(2, 3, id, null);
        var renamed = new VirtualDesktopInfo(2, 3, id, "Work");
        var trailingClosed = new VirtualDesktopInfo(2, 2, id, "Work");

        Assert.False(TrayApplicationContext.IsDesktopSwitch(original, renamed));
        Assert.False(TrayApplicationContext.IsDesktopSwitch(renamed, trailingClosed));
    }

    [Fact]
    public void IsDesktopSwitch_SameIdButDisplayedIndexShifted_ReturnsTrue()
    {
        Guid id = Guid.Parse("22222222-2222-2222-2222-222222222222");
        var beforeClosingDesktop1 = new VirtualDesktopInfo(2, 2, id, null);
        var afterClosingDesktop1 = new VirtualDesktopInfo(1, 1, id, null);

        Assert.True(TrayApplicationContext.IsDesktopSwitch(beforeClosingDesktop1, afterClosingDesktop1));
    }

    [Fact]
    public void IsDesktopSwitch_NullIds_ComparesIndex()
    {
        var d1 = new VirtualDesktopInfo(1, 2, null, null);
        var d1Renamed = new VirtualDesktopInfo(1, 3, null, "Dev");
        var d2 = new VirtualDesktopInfo(2, 3, null, null);

        Assert.False(TrayApplicationContext.IsDesktopSwitch(d1, d1Renamed));
        Assert.True(TrayApplicationContext.IsDesktopSwitch(d1, d2));
    }
}
