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
        Assert.True(defaults.HighlightOnSwitch);
        Assert.Equal(AppSettings.DefaultHighlightDurationMs, defaults.HighlightDurationMs);
    }

    [Theory]
    [InlineData(150)]
    [InlineData(500)]
    [InlineData(1500)]
    public void SaveAndLoad_RoundTripsHighlightDurationMs(int durationMs)
    {
        string path = Path.Combine(_tempDir, $"duration-{durationMs}", "settings.json");
        var store = new AppSettingsStore(path);

        store.Save(new AppSettings(TrayIconStyle.Monitor, HighlightOnSwitch: true, HighlightDurationMs: durationMs));

        string json = File.ReadAllText(path);
        Assert.Contains("\"highlightDurationMs\"", json);

        AppSettings loaded = store.Load();
        Assert.Equal(TrayIconStyle.Monitor, loaded.IconStyle);
        Assert.True(loaded.HighlightOnSwitch);
        Assert.Equal(durationMs, loaded.HighlightDurationMs);
    }

    [Theory]
    [InlineData(0, AppSettings.DefaultHighlightDurationMs)]
    [InlineData(-250, AppSettings.DefaultHighlightDurationMs)]
    [InlineData(10, AppSettings.MinHighlightDurationMs)]
    [InlineData(50, 50)]
    [InlineData(10_000, 10_000)]
    [InlineData(60_000, AppSettings.MaxHighlightDurationMs)]
    public void Load_OutOfRangeHighlightDurationMs_NormalizesSafely(int rawValue, int expected)
    {
        Directory.CreateDirectory(_tempDir);
        string path = Path.Combine(_tempDir, "settings.json");
        File.WriteAllText(path, $$"""{ "iconStyle": "Laptop", "highlightDurationMs": {{rawValue}} }""");

        var store = new AppSettingsStore(path);
        AppSettings loaded = store.Load();

        Assert.Equal(TrayIconStyle.Laptop, loaded.IconStyle);
        Assert.Equal(expected, loaded.HighlightDurationMs);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SaveAndLoad_RoundTripsHighlightOnSwitch(bool highlightOnSwitch)
    {
        string path = Path.Combine(_tempDir, $"highlight-{highlightOnSwitch}", "settings.json");
        var store = new AppSettingsStore(path);

        store.Save(new AppSettings(TrayIconStyle.RoundedBadge, highlightOnSwitch));

        string json = File.ReadAllText(path);
        Assert.Contains("\"highlightOnSwitch\"", json);

        AppSettings loaded = store.Load();
        Assert.Equal(TrayIconStyle.RoundedBadge, loaded.IconStyle);
        Assert.Equal(highlightOnSwitch, loaded.HighlightOnSwitch);
    }

    [Fact]
    public void Load_LegacyJsonWithoutHighlightOnSwitch_PreservesStyleAndDefaultsHighlightToTrue()
    {
        Directory.CreateDirectory(_tempDir);
        string path = Path.Combine(_tempDir, "settings.json");
        File.WriteAllText(path, """{ "iconStyle": "Carousel" }""");

        var store = new AppSettingsStore(path);
        AppSettings loaded = store.Load();

        Assert.Equal(TrayIconStyle.Carousel, loaded.IconStyle);
        Assert.True(loaded.HighlightOnSwitch);
    }

    [Fact]
    public void Load_OnlyHighlightOnSwitchSpecified_DefaultsStyleAndParsesHighlight()
    {
        Directory.CreateDirectory(_tempDir);
        string path = Path.Combine(_tempDir, "settings.json");
        File.WriteAllText(path, """{ "highlightOnSwitch": false }""");

        var store = new AppSettingsStore(path);
        AppSettings loaded = store.Load();

        Assert.Equal(AppSettings.DefaultIconStyle, loaded.IconStyle);
        Assert.False(loaded.HighlightOnSwitch);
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
