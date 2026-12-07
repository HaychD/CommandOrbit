namespace CommandOrbit.Core;

public static class AppPaths
{
    public static string Root { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CommandOrbit");

    public static string Features => Path.Combine(Root, "Features");
    public static string SettingsFile => Path.Combine(Root, "settings.json");
    public static string LogFile => Path.Combine(Root, "error.log");

    public static string BuildCache { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CommandOrbit", "BuildCache");

    public static bool Ensure()
    {
        bool firstRun = !Directory.Exists(Features);
        Directory.CreateDirectory(Root);
        Directory.CreateDirectory(Features);
        return firstRun;
    }

    public static bool IsPrivateAssembly(string fileName) =>
        fileName.StartsWith("Microsoft.CodeAnalysis", StringComparison.OrdinalIgnoreCase)
        || fileName.StartsWith("ICSharpCode.", StringComparison.OrdinalIgnoreCase);

    public static void Log(Exception ex, string context = "")
    {
        try
        {
            File.AppendAllText(LogFile, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {context}{Environment.NewLine}{ex}{Environment.NewLine}{Environment.NewLine}");
        }
        catch { }
    }
}
