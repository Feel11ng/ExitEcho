using System.IO;
using System.Text.Json;
using Microsoft.Win32;
using ExitEcho.App.Localization;

namespace ExitEcho.App;

internal sealed class AppSettings
{
    public string Language { get; set; } = "system";
    public string Motion { get; set; } = "auto";
    public string Theme { get; set; } = "system";
    public bool CheckUpdates { get; set; }
    public bool StartWithWindows { get; set; }
    public bool GameMode { get; set; }
    public string[] GamePaths { get; set; } = [];
    public bool ShowNotifications { get; set; } = true;
    public int NotificationDelaySeconds { get; set; } = 8;
}

internal static class SettingsStore
{
    private const string StartupName = "ExitEcho";
    private const string StartupKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ExitEcho", "settings.json");

    internal static string ReleaseCache => Path.ChangeExtension(FilePath, "release-" + ReleaseCheck.Arch);

    public static AppSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath))
                return new AppSettings();
            var settings = JsonSerializer.Deserialize(File.ReadAllText(FilePath), TrayJson.Default.AppSettings) ?? new AppSettings();
            settings.GamePaths = (settings.GamePaths ?? []).Where(p => !string.IsNullOrWhiteSpace(p) &&
                Path.IsPathFullyQualified(p) && p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            settings.Language = Loc.IsSupported(settings.Language) ? settings.Language : "system";
            settings.Theme = ThemePalettes.IsSupported(settings.Theme) ? settings.Theme : "system";
            settings.NotificationDelaySeconds = Math.Clamp(settings.NotificationDelaySeconds, 3, 60);
            return settings;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return new AppSettings();
        }
    }

    public static void Save(AppSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var temp = FilePath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(settings, TrayJson.Default.AppSettings));
        File.Move(temp, FilePath, true);
    }

    public static void SetStartup(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(StartupKey)
            ?? throw new IOException("Windows startup registry key is unavailable.");
        if (enabled)
            key.SetValue(StartupName, $"\"{NativeChannel.Launcher}\"");
        else
            key.DeleteValue(StartupName, throwOnMissingValue: false);
    }

    public static bool IsStartupEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(StartupKey);
        return key?.GetValue(StartupName) is string value &&
            string.Equals(value, $"\"{NativeChannel.Launcher}\"", StringComparison.OrdinalIgnoreCase);
    }
}
