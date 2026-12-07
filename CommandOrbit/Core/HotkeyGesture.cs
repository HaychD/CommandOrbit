using System.Windows.Input;

namespace CommandOrbit.Core;

public readonly record struct HotkeyGesture(ModifierKeys Modifiers, Key Key)
{
    public static bool TryParse(string? text, out HotkeyGesture gesture)
    {
        gesture = default;

        if(string.IsNullOrWhiteSpace(text)) return false;

        var mods = ModifierKeys.None;
        Key? key = null;

        foreach(var raw in text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            switch(raw.ToLowerInvariant())
            {
                case "ctrl" or "control": mods |= ModifierKeys.Control; break;
                case "alt": mods |= ModifierKeys.Alt; break;
                case "shift": mods |= ModifierKeys.Shift; break;
                case "win" or "windows": mods |= ModifierKeys.Windows; break;
                default:
                    var token = raw.Length == 1 && char.IsDigit(raw[0]) ? "D" + raw : raw;

                    if(!Enum.TryParse(token, ignoreCase: true, out Key k)) return false;

                    key = k;
                    break;
            }
        }

        if(key is null || mods == ModifierKeys.None) return false;

        gesture = new HotkeyGesture(mods, key.Value);
        return true;
    }

    public override string ToString()
    {
        var parts = new List<string>();

        if(Modifiers.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");

        if(Modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");

        if(Modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");

        if(Modifiers.HasFlag(ModifierKeys.Windows)) parts.Add("Win");

        var k = Key.ToString();

        if(k.Length == 2 && k[0] == 'D' && char.IsDigit(k[1])) k = k[1..];

        parts.Add(k);
        return string.Join("+", parts);
    }
}
