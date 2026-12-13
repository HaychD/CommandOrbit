namespace CommandOrbit.Core;

public static class AppInfo
{
    public const string Author = "Khôra";

    public static string Version { get; } =
        typeof(AppInfo).Assembly.GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "1.0.0";

    public static string Runtime { get; } = $".NET {Environment.Version.Major}";

    public static string TargetFramework { get; } = $"net{Environment.Version.Major}.0";
}
