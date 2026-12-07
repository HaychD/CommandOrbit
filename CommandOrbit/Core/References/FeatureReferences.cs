namespace CommandOrbit.Core;

public static class FeatureReferences
{
    public const string NuGetPrefix = "nuget:";
    public const string LibFolder = "lib";

    public static string PackagesRoot => Path.Combine(AppPaths.Root, "Packages");

    internal const string ClosureFile = "closure.txt";

    internal const string NativeFolder = "native";

    public static string NuGet(string id, string version) => $"{NuGetPrefix}{id}/{version}";

    public static bool TryParseNuGet(string reference, out string id, out string version)
    {
        id = version = "";

        if(!reference.StartsWith(NuGetPrefix, StringComparison.OrdinalIgnoreCase)) return false;

        var parts = reference[NuGetPrefix.Length..].Split('/', 2, StringSplitOptions.TrimEntries);

        if(parts.Length != 2 || parts[0].Length == 0 || parts[1].Length == 0) return false;

        (id, version) = (parts[0], parts[1]);
        return true;
    }

    public static string PackageFolder(string id, string version) =>
        Path.Combine(PackagesRoot, id.ToLowerInvariant(), version.ToLowerInvariant());

    public static string Display(string reference) =>
        TryParseNuGet(reference, out var id, out var v) ? $"{id} {v}" : Path.GetFileName(reference);

    public static string FullPath(string reference, string? featureFolder) =>
        Path.IsPathRooted(reference) || featureFolder is null
            ? reference
            : Path.GetFullPath(Path.Combine(featureFolder, reference));

    public static ResolvedReferences Resolve(IEnumerable<string> references, string? featureFolder)
    {
        var dlls = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var native = new List<string>();
        var problems = new List<string>();
        var packages = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach(var reference in references)
        {
            if(TryParseNuGet(reference, out var id, out var version))
            {
                var closure = Path.Combine(PackageFolder(id, version), ClosureFile);

                if(!File.Exists(closure))
                {
                    problems.Add($"Package {id} {version} isn't downloaded. Open References to add it again.");
                    continue;
                }

                foreach(var line in File.ReadLines(closure))
                {
                    var parts = line.Split('/', 2, StringSplitOptions.TrimEntries);

                    if(parts.Length != 2 || parts[0].Length == 0) continue;

                    if(!packages.TryGetValue(parts[0], out var have) || NuGetVersion.Compare(parts[1], have) > 0)
                        packages[parts[0]] = parts[1];
                }
            }
            else
            {
                var path = FullPath(reference, featureFolder);

                if(File.Exists(path)) dlls.TryAdd(Path.GetFileName(path), path);
                else problems.Add($"Reference not found: {reference}");
            }
        }

        foreach(var (id, version) in packages)
        {
            var folder = PackageFolder(id, version);

            if(!Directory.Exists(folder))
            {
                problems.Add($"Package {id} {version} is missing from {PackagesRoot}.");
                continue;
            }

            foreach(var dll in Directory.EnumerateFiles(folder, "*.dll"))
                dlls.TryAdd(Path.GetFileName(dll), dll);

            var nativeDir = Path.Combine(folder, NativeFolder);

            if(Directory.Exists(nativeDir)) native.AddRange(Directory.EnumerateFiles(nativeDir, "*.dll"));
        }

        return new ResolvedReferences([.. dlls.Values.Order(StringComparer.OrdinalIgnoreCase)], native, problems);
    }

    internal static string[] Import(IEnumerable<string> references, string featureFolder)
    {
        var result = new List<string>();
        string root = Path.GetFullPath(featureFolder).TrimEnd('\\') + "\\";

        foreach(var reference in references)
        {
            if(TryParseNuGet(reference, out _, out _) || !Path.IsPathRooted(reference))
            {
                result.Add(reference);
                continue;
            }

            if(Path.GetFullPath(reference).StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                result.Add(Path.GetRelativePath(featureFolder, reference).Replace('\\', '/'));
                continue;
            }

            var lib = Path.Combine(featureFolder, LibFolder);
            Directory.CreateDirectory(lib);
            var name = Path.GetFileName(reference);
            File.Copy(reference, Path.Combine(lib, name), overwrite: true);

            foreach(var extra in new[] { ".xml", ".pdb" })
            {
                var side = Path.ChangeExtension(reference, extra);

                if(File.Exists(side)) File.Copy(side, Path.Combine(lib, Path.GetFileName(side)), overwrite: true);
            }

            result.Add(LibFolder + "/" + name);
        }

        return [.. result.Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    internal static string Stamp(ResolvedReferences resolved)
    {
        if(resolved.Dlls.Count == 0) return "";

        var sb = new System.Text.StringBuilder();

        foreach(var dll in resolved.Dlls)
        {
            var info = new FileInfo(dll);
            sb.Append(dll).Append('|').Append(info.Length).Append('|').Append(info.LastWriteTimeUtc.Ticks).Append('\n');
        }

        return sb.ToString();
    }
}
