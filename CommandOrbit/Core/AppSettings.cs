using System.Text.Json;
using System.Text.Json.Serialization;

namespace CommandOrbit.Core;

public sealed class AppSettings
{
    public string Hotkey { get; set; } = "Ctrl+Alt+Space";
    public bool HideOnFocusLoss { get; set; } = true;
    public bool StartWithWindows { get; set; }
    public bool ShowStarfield { get; set; } = true;

    public bool ExtraAnimations { get; set; }
    public int MaxVisibleResults { get; set; } = 7;

    public bool GpuRendering { get; set; }

    public bool ShowSplash { get; set; } = true;

    public bool FavoritesOnTop { get; set; } = true;

    public bool SmoothCaret { get; set; } = true;

    public double EditorFontSize { get; set; } = DefaultEditorFontSize;

    public const double DefaultEditorFontSize = 13, MinEditorFontSize = 8, MaxEditorFontSize = 32;

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Extra { get; set; }

    public AppSettings Clone() => (AppSettings)MemberwiseClone();

    public static double ClampFontSize(double size) =>
        double.IsFinite(size) ? Math.Clamp(Math.Round(size), MinEditorFontSize, MaxEditorFontSize) : DefaultEditorFontSize;
}
