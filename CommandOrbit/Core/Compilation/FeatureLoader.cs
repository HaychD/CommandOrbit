using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text;
using CommandOrbit.Sdk;

namespace CommandOrbit.Core;

public static class FeatureLoader
{
    private static readonly string BuildStamp =
        typeof(FeatureLoader).Assembly.ManifestModule.ModuleVersionId.ToString("N");

    public static string CacheKey(string code, ResolvedReferences? references = null)
    {
        string text = BuildStamp + "\n" + code;

        if(references is { Dlls.Count: > 0 }) text += "\n#refs\n" + FeatureReferences.Stamp(references);

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..32];
    }

    public static ResolvedReferences ReferencesOf(Feature feature) =>
        feature.Manifest.References is { Length: > 0 } refs ? FeatureReferences.Resolve(refs, feature.Folder) : ResolvedReferences.None;

    public static CompileResult GetBuild(Feature feature)
    {
        string code = File.ReadAllText(feature.CodePath);
        var references = ReferencesOf(feature);

        if(references.Problems.Count > 0)
        {
            return new CompileResult
            {
                Success = false,
                Diagnostics = [.. references.Problems.Select(p => new CompileDiagnostic(true, 0, 0, "ORBIT02", p))],
            };
        }

        string key = CacheKey(code, references);
        string dll = Path.Combine(AppPaths.BuildCache, key + ".dll");
        string typeFile = Path.Combine(AppPaths.BuildCache, key + ".type");

        try
        {
            if(File.Exists(dll) && File.Exists(typeFile))
            {
                return new CompileResult
                {
                    Success = true,
                    Diagnostics = [],
                    Assembly = File.ReadAllBytes(dll),
                    TypeName = File.ReadAllText(typeFile).Trim(),
                    References = references,
                };
            }
        }
        catch(IOException ex)
        {
            AppPaths.Log(ex, "Reading build cache");
        }

        var result = Compile(feature.Name, code, references);
        CacheBuild(code, result);
        return result;
    }

    public static void CacheBuild(string code, CompileResult result)
    {
        if(result is not { Success: true, Assembly: { } bytes, TypeName: { } typeName }) return;

        string key = CacheKey(code, result.References);

        try
        {
            Directory.CreateDirectory(AppPaths.BuildCache);
            File.WriteAllBytes(Path.Combine(AppPaths.BuildCache, key + ".dll"), bytes);
            File.WriteAllText(Path.Combine(AppPaths.BuildCache, key + ".type"), typeName);
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
        {
            AppPaths.Log(ex, "Writing build cache");
        }
    }

    // The NoInlining wrappers keep Roslyn out of the callers, so it only loads when one of them runs.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static CompileResult Compile(string name, string code, ResolvedReferences? references = null)
    {
        references ??= ResolvedReferences.None;
        var result = FeatureCompiler.Compile(name, code, references.Dlls);

        if(references.Problems.Count > 0)
        {
            result = new CompileResult
            {
                Success = false,
                Diagnostics = [.. references.Problems.Select(p => new CompileDiagnostic(true, 0, 0, "ORBIT02", p)), .. result.Diagnostics],
            };
        }

        result.References = references;
        return result;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void WarmupCompiler() => FeatureCompiler.Warmup();

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static CompletionSet Complete(string code, int offset, ResolvedReferences references, bool explicitRequest, CancellationToken ct) =>
        FeatureCompiler.Complete(code, offset, references.Dlls, explicitRequest, ct);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void EndCompletion() => FeatureCompiler.EndAssist();

    public static LoadedFeature Load(CompileResult build)
    {
        if(build is not { Success: true, Assembly: { } bytes, TypeName: { } typeName })
            throw new InvalidOperationException("The feature has not been built successfully.");

        var context = build.References.Dlls.Count + build.References.NativeDlls.Count == 0
            ? new AssemblyLoadContext("Feature", isCollectible: true)
            : new FeatureLoadContext(build.References);

        try
        {
            using var stream = new MemoryStream(bytes, writable: false);
            Assembly asm = context.LoadFromStream(stream);
            Type type = asm.GetType(typeName, throwOnError: true)!;

            if(!typeof(IOrbitFeature).IsAssignableFrom(type))
                throw new InvalidOperationException($"{typeName} does not implement IOrbitFeature.");

            return new LoadedFeature(context, type);
        }
        catch
        {
            context.Unload();
            throw;
        }
    }

    public static int PruneCache(IEnumerable<Feature> features)
    {
        int ready = 0;

        try
        {
            if(!Directory.Exists(AppPaths.BuildCache)) return 0;

            var live = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach(var f in features)
            {
                try { live.Add(CacheKey(File.ReadAllText(f.CodePath), ReferencesOf(f))); }
                catch(IOException) { }
            }

            foreach(var file in Directory.EnumerateFiles(AppPaths.BuildCache))
            {
                if(!live.Contains(Path.GetFileNameWithoutExtension(file))) File.Delete(file);
                else if(file.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) ready++;
            }
        }
        catch(Exception ex)
        {
            AppPaths.Log(ex, "Pruning build cache");
        }

        return ready;
    }
}
