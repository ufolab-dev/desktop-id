using DesktopId;
using Xunit;

namespace DesktopId.Tests;

public sealed class AppSettingsStoreTests : IDisposable
{
    private readonly string _tempDir;

    public AppSettingsStoreTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"desktop-id-tests-{Guid.NewGuid():N}");
    }

    [Fact]
    public void DefaultSettingsPath_UsesUserProfileDotConfigDesktopId()
    {
        string expected = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".config",
            "desktop-id",
            "settings.json");

        Assert.Equal(expected, AppSettingsStore.GetDefaultSettingsPath());
    }

    [Fact]
    public void DefaultIconStyle_IsDesktopTaskbar()
    {
        var defaults = new AppSettings();
        Assert.Equal(TrayIconStyle.DesktopTaskbar, defaults.IconStyle);
    }

    [Fact]
    public void Load_WhenFileDoesNotExist_ReturnsDefaultSettings()
    {
        string path = Path.Combine(_tempDir, "nested", "settings.json");
        var store = new AppSettingsStore(path);

        AppSettings loaded = store.Load();

        Assert.Equal(AppSettings.DefaultIconStyle, loaded.IconStyle);
    }

    [Theory]
    [MemberData(nameof(AllIconStyles))]
    public void SaveAndLoad_RoundTripsAllIconStyles(TrayIconStyle style)
    {
        string path = Path.Combine(_tempDir, style.ToString(), "settings.json");
        var store = new AppSettingsStore(path);

        store.Save(new AppSettings(style));

        Assert.True(File.Exists(path));
        string json = File.ReadAllText(path);
        Assert.Contains("\"iconStyle\"", json);
        Assert.Contains(style.ToString(), json);

        AppSettings loaded = store.Load();
        Assert.Equal(style, loaded.IconStyle);
    }

    [Fact]
    public void Load_CaseInsensitiveHandEditedJson_ParsesStyle()
    {
        Directory.CreateDirectory(_tempDir);
        string path = Path.Combine(_tempDir, "settings.json");
        File.WriteAllText(path, """{ "IconStyle": "monitor" }""");

        var store = new AppSettingsStore(path);
        AppSettings loaded = store.Load();

        Assert.Equal(TrayIconStyle.Monitor, loaded.IconStyle);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not valid json")]
    [InlineData("{}")]
    [InlineData("""{ "iconStyle": "" }""")]
    [InlineData("""{ "iconStyle": "UnknownStyle" }""")]
    [InlineData("""{ "iconStyle": "999" }""")]
    public void Load_InvalidOrCorruptedContent_FallsBackToDefault(string content)
    {
        Directory.CreateDirectory(_tempDir);
        string path = Path.Combine(_tempDir, "settings.json");
        File.WriteAllText(path, content);

        var store = new AppSettingsStore(path);
        AppSettings loaded = store.Load();

        Assert.Equal(AppSettings.DefaultIconStyle, loaded.IconStyle);
    }

    public static IEnumerable<object[]> AllIconStyles()
    {
        foreach (TrayIconStyle style in Enum.GetValues<TrayIconStyle>())
        {
            yield return [style];
        }
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            try
            {
                Directory.Delete(_tempDir, recursive: true);
            }
            catch
            {
                // Ignore temp cleanup errors.
            }
        }
    }
}
