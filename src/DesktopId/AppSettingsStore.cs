using System.Text.Json;

namespace DesktopId;

internal sealed class AppSettingsStore : IDisposable
{
    private const int DefaultWatchDebounceMs = 100;
    private const int FileReadMaxAttempts = 3;
    private const int FileReadRetryDelayMs = 40;

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
    };

    private readonly Lock _syncLock = new();
    private readonly int _watchDebounceMs;
    private FileSystemWatcher? _watcher;
    private System.Threading.Timer? _debounceTimer;
    private AppSettings? _lastKnownSettings;
    private bool _disposed;

    public AppSettingsStore(string? settingsPath = null, int watchDebounceMs = DefaultWatchDebounceMs)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(watchDebounceMs, 10);

        SettingsPath = Path.GetFullPath(
            string.IsNullOrWhiteSpace(settingsPath)
                ? GetDefaultSettingsPath()
                : settingsPath);
        _watchDebounceMs = watchDebounceMs;
    }

    public string SettingsPath { get; }

    public event EventHandler<AppSettings>? SettingsChanged;

    public static string GetDefaultSettingsPath()
    {
        string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(userProfile, ".config", "desktop-id", "settings.json");
    }

    public AppSettings Load()
    {
        AppSettings loaded = LoadCore();
        lock (_syncLock)
        {
            _lastKnownSettings = loaded;
        }

        return loaded;
    }

    private AppSettings LoadCore()
    {
        try
        {
            if (!File.Exists(SettingsPath))
            {
                return new AppSettings();
            }

            string json = ReadAllTextShared(SettingsPath);
            if (!TryParseSettings(json, out AppSettings parsed))
            {
                return new AppSettings();
            }

            return parsed;
        }
        catch
        {
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        AppSettings normalized = settings with
        {
            HighlightDurationMs = AppSettings.NormalizeHighlightDurationMs(settings.HighlightDurationMs),
        };

        lock (_syncLock)
        {
            _lastKnownSettings = normalized;
        }

        string? tempPath = null;
        try
        {
            string? directory = Path.GetDirectoryName(SettingsPath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var doc = new SettingsDocument(
                normalized.IconStyle.ToString(),
                normalized.HighlightOnSwitch,
                normalized.HighlightDurationMs);
            string json = JsonSerializer.Serialize(doc, SerializerOptions);

            tempPath = $"{SettingsPath}.{Guid.NewGuid():N}.tmp";
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, SettingsPath, overwrite: true);
            tempPath = null;
        }
        catch
        {
            // Keep the tray app responsive even if the settings path is read-only or unavailable.
        }
        finally
        {
            if (tempPath is not null)
            {
                try
                {
                    File.Delete(tempPath);
                }
                catch
                {
                    // Best-effort temp file cleanup.
                }
            }
        }
    }

    public void StartWatching()
    {
        lock (_syncLock)
        {
            if (_disposed || _watcher is not null)
            {
                return;
            }

            _lastKnownSettings ??= LoadCore();

            string? directory = Path.GetDirectoryName(SettingsPath);
            if (string.IsNullOrWhiteSpace(directory))
            {
                return;
            }

            try
            {
                Directory.CreateDirectory(directory);

                _debounceTimer = new System.Threading.Timer(OnDebounceTimerElapsed, null, Timeout.Infinite, Timeout.Infinite);

                var watcher = new FileSystemWatcher(directory)
                {
                    NotifyFilter = NotifyFilters.FileName
                        | NotifyFilters.LastWrite
                        | NotifyFilters.Size
                        | NotifyFilters.CreationTime,
                    IncludeSubdirectories = false,
                };

                watcher.Changed += OnFileSystemEvent;
                watcher.Created += OnFileSystemEvent;
                watcher.Deleted += OnFileSystemEvent;
                watcher.Renamed += OnFileSystemRenamed;
                watcher.EnableRaisingEvents = true;

                _watcher = watcher;
            }
            catch
            {
                _debounceTimer?.Dispose();
                _debounceTimer = null;
                _watcher?.Dispose();
                _watcher = null;
            }
        }
    }

    private void OnFileSystemEvent(object sender, FileSystemEventArgs e)
    {
        if (IsTargetFile(e.Name))
        {
            ScheduleReload();
        }
    }

    private void OnFileSystemRenamed(object sender, RenamedEventArgs e)
    {
        if (IsTargetFile(e.Name) || IsTargetFile(e.OldName))
        {
            ScheduleReload();
        }
    }

    private bool IsTargetFile(string? candidateName)
    {
        if (string.IsNullOrWhiteSpace(candidateName))
        {
            return false;
        }

        string targetName = Path.GetFileName(SettingsPath);
        return string.Equals(candidateName, targetName, StringComparison.OrdinalIgnoreCase);
    }

    private void ScheduleReload()
    {
        lock (_syncLock)
        {
            if (_disposed || _debounceTimer is null)
            {
                return;
            }

            try
            {
                _debounceTimer.Change(_watchDebounceMs, Timeout.Infinite);
            }
            catch (ObjectDisposedException)
            {
                // Ignore race during disposal.
            }
        }
    }

    private void OnDebounceTimerElapsed(object? state)
    {
        AppSettings? changedSettings = null;

        try
        {
            AppSettings candidate;
            if (!File.Exists(SettingsPath))
            {
                candidate = new AppSettings();
            }
            else
            {
                string? json = TryReadAllTextWithRetry(SettingsPath);
                if (string.IsNullOrWhiteSpace(json) || !TryParseSettings(json, out candidate))
                {
                    // Ignore transient empty/incomplete saves while an editor is mid-write.
                    return;
                }
            }

            lock (_syncLock)
            {
                if (_disposed || candidate == _lastKnownSettings)
                {
                    return;
                }

                _lastKnownSettings = candidate;
                changedSettings = candidate;
            }
        }
        catch
        {
            return;
        }

        if (changedSettings is not null)
        {
            SettingsChanged?.Invoke(this, changedSettings);
        }
    }

    private static string ReadAllTextShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static string? TryReadAllTextWithRetry(string path)
    {
        for (int attempt = 1; attempt <= FileReadMaxAttempts; attempt++)
        {
            try
            {
                if (!File.Exists(path))
                {
                    return null;
                }

                return ReadAllTextShared(path);
            }
            catch (IOException) when (attempt < FileReadMaxAttempts)
            {
                Thread.Sleep(FileReadRetryDelayMs);
            }
        }

        return ReadAllTextShared(path);
    }

    private static bool TryParseSettings(string json, out AppSettings settings)
    {
        settings = new AppSettings();
        if (string.IsNullOrWhiteSpace(json))
        {
            return false;
        }

        SettingsDocument? doc;
        try
        {
            doc = JsonSerializer.Deserialize<SettingsDocument>(json, SerializerOptions);
        }
        catch (JsonException)
        {
            return false;
        }

        if (doc is null)
        {
            return false;
        }

        TrayIconStyle style = AppSettings.DefaultIconStyle;
        if (!string.IsNullOrWhiteSpace(doc.IconStyle)
            && Enum.TryParse(doc.IconStyle.Trim(), ignoreCase: true, out TrayIconStyle parsed)
            && Enum.IsDefined(parsed))
        {
            style = parsed;
        }

        bool highlightOnSwitch = doc.HighlightOnSwitch ?? AppSettings.DefaultHighlightOnSwitch;
        int highlightDurationMs = AppSettings.NormalizeHighlightDurationMs(doc.HighlightDurationMs);
        settings = new AppSettings(style, highlightOnSwitch, highlightDurationMs);
        return true;
    }

    public void Dispose()
    {
        FileSystemWatcher? watcher;
        System.Threading.Timer? timer;

        lock (_syncLock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            watcher = _watcher;
            timer = _debounceTimer;
            _watcher = null;
            _debounceTimer = null;
        }

        if (watcher is not null)
        {
            watcher.EnableRaisingEvents = false;
            watcher.Changed -= OnFileSystemEvent;
            watcher.Created -= OnFileSystemEvent;
            watcher.Deleted -= OnFileSystemEvent;
            watcher.Renamed -= OnFileSystemRenamed;
            watcher.Dispose();
        }

        timer?.Dispose();
    }

    private sealed record SettingsDocument(
        string? IconStyle,
        bool? HighlightOnSwitch = null,
        int? HighlightDurationMs = null);
}
