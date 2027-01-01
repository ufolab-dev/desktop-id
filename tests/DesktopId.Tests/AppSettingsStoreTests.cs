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

    [Fact]
    public async Task StartWatching_ExternalEditAndAtomicRename_RaisesSettingsChanged()
    {
        string path = Path.Combine(_tempDir, "watched", "settings.json");
        using var store = new AppSettingsStore(path, watchDebounceMs: 25);

        AppSettings initial = store.Load();
        Assert.Equal(AppSettings.DefaultIconStyle, initial.IconStyle);

        var firstChange = new TaskCompletionSource<AppSettings>(TaskCreationOptions.RunContinuationsAsynchronously);
        EventHandler<AppSettings> handler1 = (_, updated) => firstChange.TrySetResult(updated);
        store.SettingsChanged += handler1;
        store.StartWatching();

        // 1. Direct in-place creation/write when directory did not exist initially
        await File.WriteAllTextAsync(
            path,
            """{ "iconStyle": "Monitor", "highlightOnSwitch": true, "highlightDurationMs": 1250 }""");

        AppSettings afterDirectWrite = await firstChange.Task.WaitAsync(TimeSpan.FromSeconds(3));
        store.SettingsChanged -= handler1;

        Assert.Equal(TrayIconStyle.Monitor, afterDirectWrite.IconStyle);
        Assert.True(afterDirectWrite.HighlightOnSwitch);
        Assert.Equal(1250, afterDirectWrite.HighlightDurationMs);

        // 2. Atomic temp-file move (simulating VS Code / Vim atomic save)
        var secondChange = new TaskCompletionSource<AppSettings>(TaskCreationOptions.RunContinuationsAsynchronously);
        EventHandler<AppSettings> handler2 = (_, updated) => secondChange.TrySetResult(updated);
        store.SettingsChanged += handler2;

        string tempFile = $"{path}.editor.tmp";
        await File.WriteAllTextAsync(
            tempFile,
            """{ "iconStyle": "Laptop", "highlightOnSwitch": false, "highlightDurationMs": 300 }""");
        File.Move(tempFile, path, overwrite: true);

        AppSettings afterAtomicMove = await secondChange.Task.WaitAsync(TimeSpan.FromSeconds(3));
        store.SettingsChanged -= handler2;

        Assert.Equal(TrayIconStyle.Laptop, afterAtomicMove.IconStyle);
        Assert.False(afterAtomicMove.HighlightOnSwitch);
        Assert.Equal(300, afterAtomicMove.HighlightDurationMs);
    }

    [Fact]
    public async Task StartWatching_DeletingFile_RevertsToDefaults()
    {
        string path = Path.Combine(_tempDir, "delete-watch", "settings.json");
        using var store = new AppSettingsStore(path, watchDebounceMs: 25);
        store.Save(new AppSettings(TrayIconStyle.Carousel, HighlightOnSwitch: false, HighlightDurationMs: 900));

        var deletedChange = new TaskCompletionSource<AppSettings>(TaskCreationOptions.RunContinuationsAsynchronously);
        store.SettingsChanged += (_, updated) => deletedChange.TrySetResult(updated);
        store.StartWatching();

        File.Delete(path);

        AppSettings reverted = await deletedChange.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal(new AppSettings(), reverted);
    }

    [Fact]
    public async Task StartWatching_OwnSaveAndTransientInvalidJson_DoNotEmitSpuriousEvents()
    {
        string path = Path.Combine(_tempDir, "ignore-self", "settings.json");
        using var store = new AppSettingsStore(path, watchDebounceMs: 25);
        store.Load();

        var received = new List<AppSettings>();
        var validExternalEdit = new TaskCompletionSource<AppSettings>(TaskCreationOptions.RunContinuationsAsynchronously);

        store.SettingsChanged += (_, updated) =>
        {
            lock (received)
            {
                received.Add(updated);
            }

            if (updated.IconStyle == TrayIconStyle.RoundedBadge)
            {
                validExternalEdit.TrySetResult(updated);
            }
        };

        store.StartWatching();

        // Own Save() should not fire SettingsChanged
        store.Save(new AppSettings(TrayIconStyle.StackedDesktops, HighlightOnSwitch: true, HighlightDurationMs: 600));
        await Task.Delay(120);

        // Transient malformed JSON (e.g., mid-typing with editor auto-save) should be ignored
        await File.WriteAllTextAsync(path, """{ "iconStyle": """);
        await Task.Delay(120);

        lock (received)
        {
            Assert.Empty(received);
        }

        // Subsequent valid external save should fire cleanly
        await File.WriteAllTextAsync(path, """{ "iconStyle": "RoundedBadge", "highlightDurationMs": 800 }""");
        AppSettings finalSettings = await validExternalEdit.Task.WaitAsync(TimeSpan.FromSeconds(3));

        Assert.Equal(TrayIconStyle.RoundedBadge, finalSettings.IconStyle);
        Assert.Equal(800, finalSettings.HighlightDurationMs);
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
