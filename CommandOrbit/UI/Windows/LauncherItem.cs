using System.ComponentModel;
using System.Windows.Media;
using CommandOrbit.Core;

namespace CommandOrbit.UI;

public enum ItemKind { Feature, Option, Create }

public sealed class LauncherItem : INotifyPropertyChanged
{
    private bool _pendingDelete;

    public required ItemKind Kind { get; init; }
    public required string Title { get; init; }
    public string Subtitle { get; init; } = "";
    public ImageSource? Icon { get; init; }
    public string Seed { get; init; } = "";
    public string Initial { get; init; } = "";
    public Feature? Feature { get; init; }
    public string? Option { get; init; }
    public string? CreateName { get; init; }

    public bool IsFavorite { get; init; }

    public string FavoriteGlyph => IsFavorite ? "" : "";
    public string FavoriteTip => IsFavorite ? "Remove from favourites  (Ctrl+D)" : "Add to favourites  (Ctrl+D)";

    public bool IsFeature => Kind == ItemKind.Feature;
    public bool HasSubtitle => !string.IsNullOrEmpty(Subtitle);

    public bool PendingDelete
    {
        get => _pendingDelete;
        set
        {
            if(_pendingDelete == value) return;

            _pendingDelete = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PendingDelete)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public static LauncherItem ForFeature(Feature f) => new()
    {
        Kind = ItemKind.Feature,
        Title = f.Name,
        Subtitle = f.Manifest.Description,
        Icon = IconCache.Load(f.IconPath),
        Seed = f.Name,
        Initial = f.Name,
        Feature = f,
        IsFavorite = f.Manifest.Favorite,
    };

    public static LauncherItem ForOption(string option, int index) => new()
    {
        Kind = ItemKind.Option,
        Title = option,
        Subtitle = index < 9 ? $"Alt+{index + 1}" : "",
        Seed = option,
        Initial = option,
        Option = option,
    };

    public static LauncherItem ForCreate(string? name) => new()
    {
        Kind = ItemKind.Create,
        Title = string.IsNullOrWhiteSpace(name) ? "Create a new feature" : $"Create feature “{name.Trim()}”",
        Subtitle = "Write it in C#: it's compiled and checked before it runs",
        Seed = "create-new",
        Initial = "+",
        CreateName = name?.Trim(),
    };
}
