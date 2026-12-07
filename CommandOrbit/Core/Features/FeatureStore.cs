using System.Text.Json;

namespace CommandOrbit.Core;

public sealed class FeatureStore
{
    public const string CodeFileName = "Feature.cs";
    public const string ManifestFileName = "feature.json";

    private readonly string _root;
    private List<Feature> _features = [];

    public FeatureStore(string root) => _root = root;

    public string Root => _root;
    public IReadOnlyList<Feature> All => _features;

    public void Reload()
    {
        Directory.CreateDirectory(_root);
        ImportLooseScripts();

        var list = new List<Feature>();

        foreach(var dir in Directory.EnumerateDirectories(_root))
        {
            var code = Path.Combine(dir, CodeFileName);

            if(!File.Exists(code)) continue;

            FeatureManifest? manifest = null;
            var manifestPath = Path.Combine(dir, ManifestFileName);

            try
            {
                if(File.Exists(manifestPath))
                    manifest = JsonSerializer.Deserialize(File.ReadAllText(manifestPath), OrbitJson.Default.FeatureManifest);
            }
            catch(Exception ex)
            {
                AppPaths.Log(ex, $"Bad manifest: {manifestPath}");
            }

            manifest ??= new FeatureManifest();

            if(string.IsNullOrWhiteSpace(manifest.Name)) manifest.Name = Path.GetFileName(dir);

            list.Add(new Feature(dir, manifest));
        }

        _features = list;
    }

    private void ImportLooseScripts()
    {
        foreach(var file in Directory.EnumerateFiles(_root, "*.cs"))
        {
            try
            {
                var name = Path.GetFileNameWithoutExtension(file);
                var dir = Path.Combine(_root, SafeFolderName(name));

                if(Directory.Exists(dir)) continue;

                Directory.CreateDirectory(dir);
                File.Move(file, Path.Combine(dir, CodeFileName));
                WriteManifest(dir, new FeatureManifest { Name = name });
            }
            catch(Exception ex)
            {
                AppPaths.Log(ex, $"Failed to import {file}");
            }
        }
    }

    public IReadOnlyList<Feature> Search(string query, bool favoritesOnTop = false)
    {
        query = query.Trim();

        if(query.Length == 0)
        {
            return _features
                .OrderByDescending(f => favoritesOnTop && f.Manifest.Favorite)
                .ThenByDescending(f => f.Manifest.LastRun ?? DateTime.MinValue)
                .ThenBy(f => f.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        return _features
            .Select(f => (Feature: f, Score: Score(f, query)))
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score)
            .ThenByDescending(x => x.Feature.Manifest.RunCount)
            .ThenBy(x => x.Feature.Name, StringComparer.OrdinalIgnoreCase)
            .Select(x => x.Feature)
            .ToList();
    }

    private static int Score(Feature f, string q)
    {
        const StringComparison ic = StringComparison.OrdinalIgnoreCase;
        var name = f.Name;

        if(name.Equals(q, ic)) return 1000;

        if(name.StartsWith(q, ic)) return 800;

        if(name.Split(' ', '-', '_', '.').Any(w => w.StartsWith(q, ic))) return 650;

        if(name.Contains(q, ic)) return 500;

        if(f.Manifest.Keywords.Any(k => k.StartsWith(q, ic))) return 350;

        if(f.Manifest.Keywords.Any(k => k.Contains(q, ic))) return 300;

        if(f.Manifest.Description.Contains(q, ic)) return 150;

        return IsSubsequence(q, name) ? 100 : 0;
    }

    private static bool IsSubsequence(string q, string text)
    {
        int i = 0;

        foreach(var c in text)
            if(i < q.Length && char.ToLowerInvariant(c) == char.ToLowerInvariant(q[i])) i++;

        return i == q.Length;
    }

    public Feature? FindByName(string name) =>
        _features.FirstOrDefault(f => f.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase));

    public Feature Save(Feature? existing, string name, string description, string[] keywords, string code,
                        string? newIconSource, bool clearIcon, IReadOnlyList<string>? references = null)
    {
        name = name.Trim();

        if(name.Length == 0) throw new InvalidOperationException("A feature needs a name.");

        if(existing is not null && !Directory.Exists(existing.Folder)) existing = null;

        var clash = FindByName(name);
        var targetDir = Path.Combine(_root, SafeFolderName(name));

        bool sameFolder = existing is not null && string.Equals(
            Path.GetFullPath(existing.Folder), Path.GetFullPath(targetDir), StringComparison.OrdinalIgnoreCase);

        if(clash is not null && clash != existing && clash.Folder != existing?.Folder)
            throw new InvalidOperationException($"A feature named \"{clash.Name}\" already exists.");

        if(!sameFolder && Directory.Exists(targetDir))
            throw new InvalidOperationException($"The folder \"{Path.GetFileName(targetDir)}\" already exists.");

        var manifest = existing?.Manifest ?? new FeatureManifest();

        if(existing is not null)
        {
            try
            {
                if(File.Exists(existing.ManifestPath)
                    && JsonSerializer.Deserialize(File.ReadAllText(existing.ManifestPath), OrbitJson.Default.FeatureManifest) is { } onDisk)
                {
                    manifest.RunCount = onDisk.RunCount;
                    manifest.LastRun = onDisk.LastRun;
                    manifest.Favorite = onDisk.Favorite;
                }
            }
            catch(Exception ex) when(ex is IOException or JsonException) { }
        }

        if(existing is null)
            Directory.CreateDirectory(targetDir);
        else if(!string.Equals(existing.Folder, targetDir, StringComparison.Ordinal))
        {
            var temp = targetDir + ".renaming-" + Guid.NewGuid().ToString("N")[..6];
            Directory.Move(existing.Folder, temp);
            Directory.Move(temp, targetDir);
        }

        manifest.Name = name;
        manifest.Description = description.Trim();
        manifest.Keywords = keywords;

        if(references is not null) manifest.References = FeatureReferences.Import(references, targetDir);

        if(clearIcon || newIconSource is not null)
        {
            if(manifest.Icon is not null)
            {
                var old = Path.Combine(targetDir, manifest.Icon);

                if(File.Exists(old)) File.Delete(old);
            }

            manifest.Icon = null;
        }

        if(newIconSource is not null)
        {
            var iconName = "icon" + Path.GetExtension(newIconSource).ToLowerInvariant();
            File.Copy(newIconSource, Path.Combine(targetDir, iconName), overwrite: true);
            manifest.Icon = iconName;
        }

        File.WriteAllText(Path.Combine(targetDir, CodeFileName), code);
        WriteManifest(targetDir, manifest);
        Reload();
        return _features.First(f => string.Equals(f.Folder, targetDir, StringComparison.OrdinalIgnoreCase));
    }

    public void Delete(Feature feature)
    {
        try
        {
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(feature.Folder,
                Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
        }
        catch(Exception ex)
        {
            AppPaths.Log(ex, "Recycle failed; deleting permanently.");
            Directory.Delete(feature.Folder, recursive: true);
        }

        Reload();
    }

    public void RecordRun(Feature feature)
    {
        feature.Manifest.RunCount++;
        feature.Manifest.LastRun = DateTime.Now;

        try { WriteManifest(feature.Folder, feature.Manifest); }
        catch(Exception ex) { AppPaths.Log(ex, "Failed to record run"); }
    }

    public void SetFavorite(Feature feature, bool favorite)
    {
        feature.Manifest.Favorite = favorite;
        WriteManifest(feature.Folder, feature.Manifest);
    }

    private static void WriteManifest(string dir, FeatureManifest manifest) =>
        File.WriteAllText(Path.Combine(dir, ManifestFileName), JsonSerializer.Serialize(manifest, OrbitJson.Default.FeatureManifest));

    public static string SafeFolderName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(name.Trim().Select(c => invalid.Contains(c) ? '_' : c).ToArray()).TrimEnd('.', ' ');

        if(cleaned.Length == 0) return "Feature";

        int dot = cleaned.IndexOf('.');
        int stem = dot >= 0 ? dot : cleaned.Length;
        return IsReservedName(cleaned[..stem].TrimEnd()) ? cleaned.Insert(stem, "_") : cleaned;
    }

    private static bool IsReservedName(string stem) =>
        stem.ToUpperInvariant() is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$"
        || (stem.Length == 4 && (stem.StartsWith("COM", StringComparison.OrdinalIgnoreCase) || stem.StartsWith("LPT", StringComparison.OrdinalIgnoreCase))
            && stem[3] is >= '0' and <= '9' or '¹' or '²' or '³');

    public void SeedSamples()
    {
        foreach(var (name, desc, keywords, code) in SampleFeatures.All)
        {
            if(Directory.Exists(Path.Combine(_root, SafeFolderName(name)))) continue;

            try { Save(null, name, desc, keywords, code, null, false); }
            catch(Exception ex) { AppPaths.Log(ex, $"Seeding {name}"); }
        }
    }
}
