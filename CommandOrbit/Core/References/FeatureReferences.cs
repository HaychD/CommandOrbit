using System.Runtime.InteropServices;

namespace CommandOrbit.Core;

public static class FeatureReferences
{
    public const string NuGetPrefix = "nuget:";
    public const string LibFolder = "lib";

    public static string PackagesRoot => Path.Combine(AppPaths.Root, "Packages");

    internal const string ClosureFile = "closure.txt";

    internal const string RuntimesFolder = "runtimes";

    internal const string NativeFolder = "native";

    internal static readonly string[] WindowsRids = ["win-x86", "win-x64", "win-arm64"];

    internal static string CurrentRid => RuntimeInformation.ProcessArchitecture switch
    {
        Architecture.X86 => "win-x86",
        Architecture.Arm64 => "win-arm64",
        _ => "win-x64",
    };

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

            if(!AddPackageFiles(folder, CurrentRid, dlls, native))
                problems.Add($"{id} {version} was downloaded for 64-bit Windows only. Add the package again in References to fix it.");
        }

        return new ResolvedReferences([.. dlls.Values.Order(StringComparer.OrdinalIgnoreCase)], native, problems);
    }

    internal static bool AddPackageFiles(string folder, string rid, Dictionary<string, string> dlls, List<string> native)
    {
        var ridFolder = Path.Combine(folder, RuntimesFolder, rid);

        foreach(var dir in new[] { ridFolder, folder })
        {
            if(!Directory.Exists(dir)) continue;

            foreach(var dll in Directory.EnumerateFiles(dir, "*.dll"))
                dlls.TryAdd(Path.GetFileName(dll), dll);
        }

        foreach(var dir in new[] { Path.Combine(ridFolder, NativeFolder), Path.Combine(folder, RuntimesFolder, "win", NativeFolder) })
        {
            if(!Directory.Exists(dir)) continue;

            foreach(var dll in Directory.EnumerateFiles(dir, "*.dll"))
            {
                if(!native.Exists(n => Path.GetFileName(n).Equals(Path.GetFileName(dll), StringComparison.OrdinalIgnoreCase)))
                    native.Add(dll);
            }
        }

        var legacy = Path.Combine(folder, NativeFolder);

        if(!Directory.Exists(legacy)) return true;

        if(rid != "win-x64") return false;

        native.AddRange(Directory.EnumerateFiles(legacy, "*.dll"));
        return true;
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
