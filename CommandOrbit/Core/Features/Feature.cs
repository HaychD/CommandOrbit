namespace CommandOrbit.Core;

public sealed class FeatureManifest
{
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string[] Keywords { get; set; } = [];
    public string? Icon { get; set; }
    public int RunCount { get; set; }
    public DateTime? LastRun { get; set; }
    public bool Favorite { get; set; }

    public string[] References { get; set; } = [];
    public DateTime Created { get; set; } = DateTime.Now;
}

public sealed class Feature
{
    public Feature(string folder, FeatureManifest manifest)
    {
        Folder = folder;
        Manifest = manifest;
    }

    public string Folder { get; }
    public FeatureManifest Manifest { get; }
    public string Name => Manifest.Name;
    public string CodePath => Path.Combine(Folder, FeatureStore.CodeFileName);
    public string ManifestPath => Path.Combine(Folder, FeatureStore.ManifestFileName);
    public string? IconPath => string.IsNullOrEmpty(Manifest.Icon) ? null : Path.Combine(Folder, Manifest.Icon);
}
