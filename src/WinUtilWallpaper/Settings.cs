using System.Text.Json;

namespace WinUtilWallpaper;

class MonitorSettings
{
    public bool Slideshow { get; set; }
    public int IntervalMinutes { get; set; } = 30;
    public bool Shuffle { get; set; } = true;
    public bool MatchOrientation { get; set; } = true;
}

/// <summary>Saved to %APPDATA%\win-util-wallpaper\settings.json.</summary>
class Settings
{
    public string Folder { get; set; } = "";
    public bool IncludeSubfolders { get; set; }
    public bool Paused { get; set; }
    public Dictionary<string, MonitorSettings> Monitors { get; set; } = new();

    public static string FilePath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "win-util-wallpaper", "settings.json");

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public MonitorSettings For(string monitorId)
    {
        if (!Monitors.TryGetValue(monitorId, out var ms)) Monitors[monitorId] = ms = new MonitorSettings();
        return ms;
    }

    public static Settings Load()
    {
        Settings? settings = null;
        try
        {
            if (File.Exists(FilePath)) settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath));
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            // Keep the unreadable file for a look instead of silently overwriting it.
            try { File.Copy(FilePath, FilePath + ".bad", overwrite: true); } catch (IOException) { }
        }
        settings ??= new Settings();
        settings.Monitors ??= new();
        if (string.IsNullOrWhiteSpace(settings.Folder))
        {
            // First run: remember the folder Windows uses today, before we change anything.
            settings.Folder = Desktop.DefaultFolder();
            settings.Save();
        }
        return settings;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            string temp = FilePath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(this, Json));
            File.Move(temp, FilePath, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
