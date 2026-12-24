using DesktopId;
using Xunit;

namespace DesktopId.Tests;

public sealed class WindowsVersionInfoTests
{
    [Theory]
    [InlineData(10, 0, 26300, "26H2", 10251, "Windows 11 26H2 (Build 26300.10251)")]
    [InlineData(10, 0, 22631, "23H2", null, "Windows 11 23H2 (Build 22631)")]
    [InlineData(10, 0, 22000, null, null, "Windows 11 (Build 22000)")]
    [InlineData(10, 0, 19045, "22H2", 4894, "Windows 10 22H2 (Build 19045.4894)")]
    [InlineData(10, 0, 14393, null, null, "Windows 10 (Build 14393)")]
    [InlineData(11, 0, 1000, "27H2", 50, "Windows 27H2 (11.0.1000.50)")]
    [InlineData(11, 0, 1000, null, null, "Windows (11.0.1000)")]
    public void Format_ReturnsHumanReadableWindowsVersion(
        int major,
        int minor,
        int build,
        string? displayVersion,
        int? ubr,
        string expected)
    {
        string actual = WindowsVersionInfo.Format(new Version(major, minor, build), displayVersion, ubr);

        Assert.Equal(expected, actual);
    }
}
