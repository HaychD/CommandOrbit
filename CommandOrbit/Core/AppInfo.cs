namespace CommandOrbit.Core;

public static class AppInfo
{
    public const string Author = "Khôra";

    public static string Version { get; } =
        typeof(AppInfo).Assembly.GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "1.0.0";
}
