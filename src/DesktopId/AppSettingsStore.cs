using System.Text.Json;

namespace DesktopId;

internal sealed class AppSettingsStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
    };

    public AppSettingsStore(string? settingsPath = null)
    {
        SettingsPath = string.IsNullOrWhiteSpace(settingsPath)
            ? GetDefaultSettingsPath()
            : settingsPath;
    }

    public string SettingsPath { get; }

    public static string GetDefaultSettingsPath()
    {
        string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(userProfile, ".config", "desktop-id", "settings.json");
    }

    public AppSettings Load()
    {
        try
        {
            if (!File.Exists(SettingsPath))
            {
                return new AppSettings();
            }

            string json = File.ReadAllText(SettingsPath);
            SettingsDocument? doc = JsonSerializer.Deserialize<SettingsDocument>(json, SerializerOptions);
            if (doc is null)
            {
                return new AppSettings();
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
            return new AppSettings(style, highlightOnSwitch, highlightDurationMs);
        }
        catch
        {
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        string? tempPath = null;
        try
        {
            string? directory = Path.GetDirectoryName(SettingsPath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var doc = new SettingsDocument(
                settings.IconStyle.ToString(),
                settings.HighlightOnSwitch,
                AppSettings.NormalizeHighlightDurationMs(settings.HighlightDurationMs));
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

    private sealed record SettingsDocument(
        string? IconStyle,
        bool? HighlightOnSwitch = null,
        int? HighlightDurationMs = null);
}
