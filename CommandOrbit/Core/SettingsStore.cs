using System.Text.Json;
using Microsoft.Win32;

namespace CommandOrbit.Core;

public static class SettingsStore
{
    public static AppSettings Load()
    {
        try
        {
            if(File.Exists(AppPaths.SettingsFile))
                return JsonSerializer.Deserialize(File.ReadAllText(AppPaths.SettingsFile), OrbitJson.Default.AppSettings) ?? new();
        }
        catch(Exception ex)
        {
            AppPaths.Log(ex, "Failed to read settings.json; using defaults.");
        }

        return new AppSettings();
    }

    public static void Save(AppSettings settings)
    {
        settings.MaxVisibleResults = Math.Clamp(settings.MaxVisibleResults, 3, 15);
        settings.EditorFontSize = AppSettings.ClampFontSize(settings.EditorFontSize);
        File.WriteAllText(AppPaths.SettingsFile, JsonSerializer.Serialize(settings, OrbitJson.Default.AppSettings));
    }

    public static void ApplyStartWithWindows(bool enabled)
    {
        const string runKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        using var key = Registry.CurrentUser.OpenSubKey(runKey, writable: true);

        if(key is null) return;

        if(enabled && Environment.ProcessPath is { } exe)
            key.SetValue("CommandOrbit", $"\"{exe}\" --autostart");
        else
            key.DeleteValue("CommandOrbit", throwOnMissingValue: false);
    }
}
