using System.Windows.Media;

namespace CommandOrbit.UI;

internal static class Palette
{
    private static readonly Color[] Tones =
    [
        Color.FromRgb(0x8C, 0xA0, 0xC0),
        Color.FromRgb(0xA4, 0x97, 0xC7),
        Color.FromRgb(0x86, 0xB3, 0xA0),
        Color.FromRgb(0xC7, 0xA5, 0x7D),
        Color.FromRgb(0xC4, 0x8E, 0x8E),
        Color.FromRgb(0x7F, 0xAE, 0xC2),
    ];

    public static readonly Brush[] Fill = Tones.Select(c => Frozen(Color.FromArgb(0x1E, c.R, c.G, c.B))).ToArray();
    public static readonly Pen[] Outline = Tones.Select(c => FrozenPen(Color.FromArgb(0x38, c.R, c.G, c.B))).ToArray();
    public static readonly Brush[] Ink = Tones.Select(c => Frozen(c)).ToArray();

    public static int IndexFor(string? seed)
    {
        uint h = 2166136261;

        foreach(var c in (seed ?? "").ToLowerInvariant()) h = (h ^ c) * 16777619;

        return (int)(h % (uint)Tones.Length);
    }

    public static Brush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    private static Pen FrozenPen(Color c)
    {
        var p = new Pen(Frozen(c), 1);
        p.Freeze();
        return p;
    }
}
