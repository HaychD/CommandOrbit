using System.Reflection;
using System.Runtime.Loader;

namespace CommandOrbit.Core;

internal sealed class FeatureLoadContext(ResolvedReferences references) : AssemblyLoadContext("Feature", isCollectible: true)
{
    private static HashSet<string>? _framework;

    protected override Assembly? Load(AssemblyName name)
    {
        if(name.Name is null) return null;

        string file = name.Name + ".dll";

        _framework ??= ((AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string) ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(Path.GetFileName)
            .OfType<string>()
            .Where(f => !AppPaths.IsPrivateAssembly(f))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        if(_framework.Contains(file)) return null;

        string? path = references.Dlls.FirstOrDefault(d => Path.GetFileName(d).Equals(file, StringComparison.OrdinalIgnoreCase))
            ?? references.Dlls.Select(Path.GetDirectoryName).Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(dir => Path.Combine(dir ?? "", file))
                .FirstOrDefault(File.Exists);

        if(path is null) return null;

        // From bytes, so the DLL file stays unlocked while the feature is loaded.
        using var stream = new MemoryStream(File.ReadAllBytes(path), writable: false);
        return LoadFromStream(stream);
    }

    protected override IntPtr LoadUnmanagedDll(string unmanagedDllName)
    {
        string file = unmanagedDllName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? unmanagedDllName : unmanagedDllName + ".dll";
        var path = references.NativeDlls.FirstOrDefault(d => Path.GetFileName(d).Equals(file, StringComparison.OrdinalIgnoreCase));
        return path is null ? IntPtr.Zero : LoadUnmanagedDllFromPath(path);
    }
}
